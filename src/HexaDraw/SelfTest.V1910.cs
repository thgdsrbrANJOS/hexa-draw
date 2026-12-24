using HexaDraw.Chemistry;
using System.IO;

namespace HexaDraw;

/// <summary>Testes da 1.9.10: sanduíches de areno na otimização 3D, comparados com cristais publicados.</summary>
public static partial class SelfTest
{
    private static (bool Ok, string Note) SandwichTest(string folder)
    {
        var notes = new List<string>();
        var (ok, note) = Checked(check =>
        {
            // Distância do metal ao centro do areno (Å). Cr, Ru e Fe(Cp): cristais do COD 1505734, 4103814, 2227892 e 2222877; [Fe(C6H6)2]2+:
            // Chem. Eur. J. 2024, e202400105. Ni, V e Ti: a partir de M–C 2,26 (cristal), 2,195 e 2,25 (DFT), com o raio do anel de 1,40.
            foreach (var (name, expected) in new[] { ("(C6H6)2Cr", 1.605), ("(C6H6)Cr(CO)3", 1.728), ("[(C6H6)2Fe]2+", 1.585), ("[CpFe(C6H6)]+", 1.573), ("[Cp*Ru(C6H6)]+", 1.705),
                ("[(C6H6)2Ni]2+", 1.774), ("(C6H6)2V", 1.691), ("(C6H6)2Ti", 1.761), ("(C6H6)2Nb", 0), ("(C6H6)2Mo", 0), ("(C6H6)2W", 0) })
            {
                var s = Structure3D.FromMolecule(Inorganic.Build(name)!);
                var m = s.Atoms.FindIndex(a => a.IsMetal);
                var arenes = HaptoGeometry.Groups(s, m).Where(g => g.Length == 6).ToList();
                check(arenes.Count > 0 && s.Bonds.Count(b => b.Hapto) == HaptoGeometry.Groups(s, m).Sum(g => g.Length), $"{name}: faltam ligações metal–carbono");
                var g0 = ForceField.For(s).GradientCheck(s.Positions());
                var r = ForceField.Optimize(s);
                var e = HaptoShape(s);
                var center = arenes[0].Aggregate(V3.Zero, (a, i) => a + s.Atoms[i].P) / 6;
                var d = (center - s.Atoms[m].P).Length;
                notes.Add($"{name}: metal–centro {d:0.000}{(expected > 0 ? $" ({expected:0.000})" : "")}, entre planos {e.Tilt:0.0}°");
                check(g0 < 1e-3, $"{name}: gradiente {g0:0.0e0}");
                check(r.Converged, $"{name}: não convergiu");
                check(expected == 0 || Math.Abs(d - expected) < 0.03, $"{name}: metal–centro {d:0.000}, esperado {expected:0.000}");
                check(e.Plane < 0.02 && e.Tilt < 1, $"{name}: anéis tortos (plano {e.Plane:0.000} Å, {e.Tilt:0.0}°)");
            }
            // Areno η⁴: dobra, em qualquer forma de Kekulé; o outro anel continua plano.
            foreach (var metal in new[] { "Fe", "Ru" })
                foreach (var first in new[] { 0, 1 })
                {
                    var mol = Inorganic.Build($"(C6H6)2{metal}")!;
                    var h = mol.Haptos[1];
                    var ring = h.Atoms.ToList();
                    mol.Haptos.Remove(h);
                    mol.Haptos.Add(new HaptoBond(ring.Take(4), h.Metal));
                    for (var k = 0; k < 6; k++) mol.FindBond(ring[k], ring[(k + 1) % 6])!.Order = k % 2 == first ? 2 : 1;
                    var s = Structure3D.FromMolecule(mol);
                    var g0 = ForceField.For(s).GradientCheck(s.Positions());
                    var r = ForceField.Optimize(s);
                    var p = ring.Select(a => s.Atoms[mol.Atoms.IndexOf(a)].P).ToArray();
                    V3 Normal(params int[] at) => (p[at[1]] - p[at[0]]).Cross(p[at[2]] - p[at[0]]).Normalized();
                    var fold = Math.Acos(Math.Clamp(Math.Abs(Normal(0, 1, 3).Dot(Normal(3, 4, 0))), 0, 1)) * 180 / Math.PI;
                    var free = (p[4] - p[5]).Length;
                    notes.Add($"{metal}(η6)(η4), Kekulé {first}: dobra {fold:0}°, dupla livre {free:0.000} Å");
                    check(g0 < 1e-3 && r.Converged, $"{metal} η4: gradiente {g0:0.0e0}, convergiu {r.Converged}");
                    check(fold is > 24 and < 42 && free < 1.38, $"{metal} η4: dobra {fold:0}°, dupla livre {free:0.000} Å");
                    check(mol.Bonds.All(b => b.Order is 1 or 2) && mol.FindBond(ring[0], ring[1])!.Order == (first == 0 ? 2 : 1), $"{metal} η4: o desenho mudou");
                }
            foreach (var gfn in new[] { 1, 2 })
            {
                var text = QuantumTools.XtbFailure("#4  0x46d0b4b5\n-1- scf: Self consistent charge iterator did not converge\n#9  0xffffffff", gfn);
                check(!text.Contains("0x") && text.Contains(gfn == 1 ? "GFN2" : "GFN1"), "mensagem do xTB: " + text);
            }
        }, "distâncias dos cristais, anéis paralelos e η⁴ dobrado");
        File.WriteAllLines(Path.Combine(folder, "sanduiches.txt"), notes);
        return (ok, note);
    }
}

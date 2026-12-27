using Context = HexaDraw.Chemistry.DrugProperties.Context;

namespace HexaDraw.Chemistry;

/// <summary>
/// logP e refratividade molar por contribuição de átomos, pelo método de Wildman e Crippen (1999). Cada átomo entra
/// num dos 68 tipos, definidos pelo elemento, pelos vizinhos e pela aromaticidade, e o valor do composto é a soma.
/// Os tipos são conferidos na ordem da publicação: vale o primeiro que serve.
/// </summary>
internal static class Crippen
{
    /// <summary>Elementos que contam como "heteroátomo" nos tipos de carbono (os da publicação).</summary>
    private static bool Het(Context c, Atom a) => !c.Aromatic(a) && a.Element is "N" or "O" or "P" or "S" or "F" or "Cl" or "Br" or "I";

    private static bool AliphaticC(Context c, Atom a) => a.Element == "C" && !c.Aromatic(a);
    private static bool Halogen(Atom a) => a.Element is "F" or "Cl" or "Br" or "I";

    /// <summary>Átomo pesado: ligado ao metal, ao silício e afins, isto é, nada de C, N, O, S, halogênio nem H.</summary>
    private static bool Exotic(Context c, Atom a) => !c.Aromatic(a) && a.Element is not ("C" or "N" or "O" or "S" or "H") && !Halogen(a);

    public static (double LogP, double Mr) Atom(Context c, Atom a) => a.Element switch
    {
        "C" => Carbon(c, a),
        "N" => Nitrogen(c, a),
        "O" => Oxygen(c, a),
        "F" => a.Charge == 0 ? (0.4202, 1.108) : (-2.996, 0),
        "Cl" => a.Charge == 0 ? (0.6895, 5.853) : (-2.996, 0),
        "Br" => a.Charge == 0 ? (0.8456, 8.927) : (-2.996, 0),
        "I" => a.Charge == 0 ? (0.8857, 14.02) : (-2.996, 0),
        "P" => (0.8612, 6.92),
        "S" => Sulfur(c, a),
        _ => Other(c, a),
    };

    // ------------------------------------------------------------------ carbono (C1 a C27, CS)

    private static (double, double) Carbon(Context c, Atom a)
    {
        var heavy = c.Heavy(a);
        var h = c.Hydrogens(a);
        var connections = c.Connections(a);
        var aromatic = c.Aromatic(a);

        if (!aromatic)
        {
            var allC = heavy.All(x => AliphaticC(c, x));
            var hets = heavy.Count(x => Het(c, x));
            var otherHeavy = heavy.Count(x => !c.Aromatic(x));
            // C1, C2: só carbono alifático em volta.
            if (connections == 4 && allC)
            {
                if (h >= 2) return (0.1441, 2.503);
                if (h == 1 || heavy.Count == 4) return (0, 2.433);
            }
            // C3, C4: um heteroátomo, o resto pesado e alifático.
            if (connections == 4 && hets >= 1 && otherHeavy == heavy.Count)
            {
                if (h == 3 || (h == 2 && heavy.Count == 2)) return (-0.2035, 2.753);
                if (h <= 1) return (-0.2051, 2.731);
            }
            // C5: dupla com um não-carbono alifático (C=O, C=N, C=S).
            if (c.DoubleTo(a).Any(x => x.Element != "C" && !c.Aromatic(x) && x.Element != "H")) return (-0.2783, 5.007);
            // C6: alqueno comum.
            var dblC = c.DoubleTo(a).Count(x => AliphaticC(c, x));
            if (dblC >= 1)
            {
                var rest = heavy.Where(x => !c.DoubleTo(a).Contains(x)).ToList();
                if (dblC == 2) return (0.1551, 3.513);                                   // aleno
                if (rest.All(x => AliphaticC(c, x)) && !rest.Any(c.Aromatic))
                {
                    if (h >= 2 || rest.Count == 0) return (0.1551, 3.513);
                    if (rest.All(x => !c.Aromatic(x))) return (0.1551, 3.513);
                }
                // C26: dupla C=C com um aromático por perto.
                if (rest.Any(c.Aromatic) || c.DoubleTo(a).Any(c.Aromatic)) return (0.264, 4.305);
                return (0.1551, 3.513);
            }
            if (c.DoubleTo(a).Any(c.Aromatic)) return (0.264, 4.305);                    // C26: [C]=c
            // C7: carbono sp.
            if (connections == 2 && c.TripleTo(a).Any(x => x.Element != "H")) return (0.0017, 3.888);
            // C8 a C12: ligado a anel aromático.
            var ar = heavy.Where(c.Aromatic).ToList();
            if (ar.Count > 0 && connections == 4)
            {
                if (h == 3) return ar.Any(x => x.Element == "C") ? (0.08452, 2.464) : (-0.1444, 2.412);
                if (h == 2) return (-0.0516, 2.488);
                if (h == 1) return (0.1193, 2.582);
                return (-0.0967, 2.576);
            }
            // C27: sp3 preso a silício, boro, metal.
            if (connections == 4 && heavy.Any(x => Exotic(c, x) && x.Element != "P")) return (0.2148, 2.693);
            return (0.08129, 3.243);                                                     // CS
        }

        // Carbono aromático.
        var single = c.SingleTo(a).Where(x => x.Element != "H").ToList();
        if (h == 0 && single.Any(x => Exotic(c, x))) return (-0.5443, 4.041);           // C13 (inclui o fósforo)
        if (single.Any(x => x.Element == "F")) return (0, 3.257);                        // C14
        if (single.Any(x => x.Element == "Cl")) return (0.245, 3.564);                   // C15
        if (single.Any(x => x.Element == "Br")) return (0.198, 3.18);                    // C16
        if (single.Any(x => x.Element == "I")) return (0, 3.104);                        // C17
        if (h >= 1) return (0.1581, 3.35);                                               // C18
        var aromaticNeighbors = heavy.Count(c.Aromatic);
        var outside = single.FirstOrDefault(x => !InSameAromatic(c, a, x));
        if (aromaticNeighbors >= 3 && outside is null) return (0.2955, 4.346);           // C19
        if (outside is not null)
        {
            if (c.Aromatic(outside)) return (0.2713, 3.904);                             // C20
            return outside.Element switch
            {
                "C" => (0.136, 3.509),                                                   // C21
                "N" => (0.4619, 4.067),                                                  // C22
                "O" => (0.5437, 3.853),                                                  // C23
                "S" => (0.1893, 2.673),                                                  // C24
                _ => (0.08129, 3.243),
            };
        }
        if (c.DoubleTo(a).Any(x => x.Element is "C" or "N" or "O")) return (-0.8186, 3.135);  // C25
        return (0.08129, 3.243);
    }

    /// <summary>O vizinho faz parte do mesmo sistema aromático (a ligação é do anel, não um substituinte)?</summary>
    private static bool InSameAromatic(Context c, Atom a, Atom other) =>
        c.Aromatic(other) && c.Mol.FindBond(a, other) is { } b && c.InRing(b);

    // ------------------------------------------------------------------ nitrogênio (N1 a N14, NS)

    private static (double, double) Nitrogen(Context c, Atom a)
    {
        var h = c.Hydrogens(a);
        var heavy = c.Heavy(a);
        if (c.Aromatic(a)) return a.Charge > 0 ? (-1.119, 0) : (-0.3239, 2.202);         // N11, N12
        if (a.Charge > 0 && h >= 1) return (-1.95, 0);                                   // N10
        if (a.Charge > 0)
        {
            if (c.TripleTo(a).Any()) return (0.2887, 3.359);                             // N14
            return (-0.3396, 0.2604);                                                    // N13
        }
        if (a.Charge < 0) return (0.2887, 3.359);                                        // N14
        var arNeighbors = heavy.Count(c.Aromatic);
        if (c.TripleTo(a).Any(x => x.Element != "H")) return (0.01508, 1.725);           // N9
        var dbl = c.DoubleTo(a).Where(x => x.Element != "H").ToList();
        if (dbl.Count > 0)
        {
            if (h >= 1) return (0.08387, 1.757);                                         // N5
            return (0.1836, 2.428);                                                      // N6
        }
        if (h == 2) return arNeighbors > 0 ? (-1.027, 2.827) : (-1.019, 2.262);          // N3, N1
        if (h == 1) return arNeighbors > 0 ? (-0.5188, 3.0) : (-0.7096, 2.173);          // N4, N2
        if (heavy.Count >= 3) return arNeighbors > 0 ? (-0.4458, 2.819) : (-0.3187, 1.839);  // N8, N7
        return (-0.4806, 2.134);                                                         // NS
    }

    // ------------------------------------------------------------------ oxigênio (O1 a O12, OS)

    private static (double, double) Oxygen(Context c, Atom a)
    {
        var h = c.Hydrogens(a);
        var heavy = c.Heavy(a);
        if (c.Aromatic(a)) return (0.1552, 1.08);                                        // O1
        var dbl = c.DoubleTo(a).Where(x => x.Element != "H").ToList();
        if (h >= 1 && a.Charge == 0 && dbl.Count == 0) return (-0.2893, 0.8238);         // O2
        if (a.Charge == 0 && dbl.Count == 0 && heavy.Count == 2)
            return heavy.Any(c.Aromatic) ? (-0.4195, 1.182) : (-0.0684, 1.085);          // O4, O3
        if (dbl.Count > 0)
        {
            var to = dbl[0];
            if (to.Element is "N" or "O") return (0.0335, 3.367);                        // O5
            if (to.Element == "S") return (-0.3339, 0.7774);                             // O6
            if (c.Aromatic(to)) return (0.1788, 3.135);                                  // O8
            if (to.Element == "C")
            {
                var rest = c.Heavy(to).Where(x => x != a).ToList();
                var hc = c.Hydrogens(to);
                // O9: aldeído e cetona comuns; O10: ligado a aromático; O11: entre dois heteroátomos (éster, amida).
                if (rest.All(x => x.Element is not ("C" or "H")) && rest.Count == 2) return (0.4833, 0.389);
                if (rest.Any(c.Aromatic)) return (0.1129, 0.2215);
                if (hc >= 1 || rest.Any(x => x.Element == "C")) return (-0.1526, 0);
                return (0.4833, 0.389);
            }
            return (-0.1188, 0.6865);                                                    // OS
        }
        if (a.Charge < 0)
        {
            // O12: o carboxilato; O7: os outros ânions de oxigênio; O6: no enxofre.
            var to = heavy.FirstOrDefault();
            if (to is null) return (-0.1188, 0.6865);
            if (to.Element == "C" && c.DoubleTo(to).Any(x => x.Element == "O")) return (-1.326, 0);
            if (to.Element == "S") return (-0.3339, 0.7774);
            if (to.Element == "N") return (0.0335, 3.367);
            return (-1.189, 0);
        }
        return (-0.1188, 0.6865);                                                        // OS
    }

    private static (double, double) Sulfur(Context c, Atom a)
    {
        if (c.Aromatic(a)) return (0.6237, 6.691);                                       // S3
        if (a.Charge != 0) return (-0.0024, 7.365);                                      // S2
        if (c.DoubleTo(a).Any(x => x.Element is "N" or "O" or "P" or "S")) return (-0.0024, 7.365);
        return (0.6482, 7.591);                                                          // S1
    }

    /// <summary>Metais e semimetais: Me1 (grupos principais) e Me2 (metais de transição).</summary>
    private static (double, double) Other(Context c, Atom a)
    {
        var z = Elements.Get(a.Element)?.Number ?? 0;
        var group = ElectronCount.Group(a.Element);
        if (group is >= 3 and <= 12 && z > 20) return (-0.0025, 0);                      // Me2
        if (z is 3 or 11 or 19 or 37 or 55 && a.Charge > 0) return (-2.996, 0);          // Hal (cátions alcalinos)
        return (-0.3808, 5.754);                                                         // Me1
    }

    // ------------------------------------------------------------------ hidrogênio (H1 a H4, HS)

    /// <summary>Contribuição de um hidrogênio ligado a <paramref name="a"/>.</summary>
    public static (double LogP, double Mr) Hydrogen(Context c, Atom a)
    {
        if (a.Element is "C") return (0.123, 1.057);                                     // H1
        if (a.Element is "N") return (0.2142, 0.9627);                                   // H3
        if (a.Element is "O")
        {
            var to = c.Heavy(a).FirstOrDefault();
            if (to is null) return (-0.2677, 1.395);
            if (to.Element == "N") return (0.2142, 0.9627);                              // H3: H–O–N
            // H4: ácido carboxílico, enol, hidroperóxido.
            if (to.Element == "C" && !c.Aromatic(to) && c.DoubleTo(to).Any(x => x.Element is "C" or "N" or "O" or "S")) return (0.298, 1.805);
            if (to.Element is "O" or "S") return (0.298, 1.805);
            if (to.Element == "C" || c.Aromatic(to)) return (-0.2677, 1.395);            // H2: álcool e fenol
            if (to.Element is not ("C" or "N" or "O" or "S")) return (-0.2677, 1.395);   // H2: H–O–P, H–O–Si
            return (0.1125, 1.112);                                                      // HS
        }
        return (-0.2677, 1.395);                                                         // H2: S–H, Si–H, P–H
    }
}

/// <summary>
/// Área de superfície polar (tPSA) pelo método de Ertl, Rohde e Selzer (2000): cada nitrogênio e cada oxigênio
/// contribui com um valor que depende dos hidrogênios, da carga, das ligações e do anel.
/// </summary>
internal static class Polar
{
    public static double Area(Context c, Atom a)
    {
        if (a.Element is not ("N" or "O")) return 0;
        var h = c.Hydrogens(a);
        var q = a.Charge;
        // Nitro e N-óxido escritos com cargas separadas ([N+](=O)[O-]) são a mesma coisa que N(=O)=O: a conta tem de dar o
        // mesmo número nos dois desenhos.
        if (Nitro(c, a) is { } pair)
        {
            if (a.Element == "O") return 17.07;
            q = 0;
            h = 0;
            return pair ? 11.68 : 8.39;
        }
        var threeRing = c.SmallestRing(a) == 3;
        var aromatic = c.AromaticForPolar(a);
        // Num anel aromático só contam as ligações que saem dele: as do próprio anel são "aromáticas".
        bool Own(Bond b) => aromatic && c.InRing(b) && c.Aromatic(b.Other(a));
        var singles = c.Bonds(a).Count(b => b.Order == 1 && b.Other(a).Element != "H" && !Own(b));
        var doubles = c.Bonds(a).Count(b => b.Order == 2 && b.Other(a).Element != "H" && !Own(b));
        var triples = c.Bonds(a).Count(b => b.Order == 3 && b.Other(a).Element != "H" && !Own(b));

        if (aromatic)
        {
            if (a.Element == "O") return 13.14;
            if (q > 0) return h >= 1 ? 14.14 : singles + doubles > 0 ? 3.88 : 4.41;
            if (h >= 1) return 15.79;
            if (doubles > 0) return 8.39;                                    // N-óxido e afins
            if (singles > 0) return 4.93;                                    // N com três ligações (cafeína)
            return c.Heavy(a).Count >= 3 ? 4.41 : 12.89;
        }

        if (a.Element == "O")
        {
            if (q < 0) return 23.06;
            if (doubles > 0) return 17.07;
            if (h >= 1) return 20.23;
            return threeRing ? 12.53 : 9.23;
        }

        // Nitrogênio.
        if (q > 0)
        {
            if (h == 0) return triples > 0 ? 4.36 : doubles > 0 ? 3.01 : 0.00;
            if (h == 1) return doubles > 0 ? 13.97 : 4.44;
            if (h == 2) return doubles > 0 ? 25.59 : 16.61;
            return 27.64;
        }
        if (h == 0)
        {
            if (triples > 0) return 23.79;
            if (doubles == 2) return 11.68;
            if (doubles == 1) return singles >= 2 ? 11.68 : 12.36;
            return threeRing ? 3.01 : 3.24;
        }
        if (h == 1) return doubles > 0 ? 23.85 : threeRing ? 21.94 : 12.03;
        return 26.02;
    }

    /// <summary>
    /// O átomo faz parte de um nitro ou N-óxido com cargas separadas? Devolve null se não; true se é (ou pertence a) um
    /// nitro (dois oxigênios), false se é um N-óxido.
    /// </summary>
    private static bool? Nitro(Context c, Atom a)
    {
        var n = a.Element == "N" && a.Charge == 1 ? a
            : a.Element == "O" && a.Charge == -1 ? c.Heavy(a).FirstOrDefault(x => x.Element == "N" && x.Charge == 1 && c.Heavy(x).Count >= 2)
            : null;
        if (n is null || c.Hydrogens(n) > 0) return null;
        var minus = c.Heavy(n).Count(x => x.Element == "O" && x.Charge == -1 && c.Heavy(x).Count == 1);
        if (minus == 0) return null;
        return minus + c.DoubleTo(n).Count(x => x.Element == "O") >= 2;
    }
}

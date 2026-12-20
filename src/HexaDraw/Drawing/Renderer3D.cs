using HexaDraw.Chemistry;
using System.Windows.Media;

namespace HexaDraw.Drawing;

public enum Style3D { BallAndStick, Sticks, Spacefill, Wireframe }

/// <summary>Opções de aparência da janela 3D.</summary>
public sealed record Render3DOptions
{
    public Style3D Style { get; init; } = Style3D.BallAndStick;
    public bool Hydrogens { get; init; } = true;
    public bool MultipleBonds { get; init; } = true;
    public bool Shadows { get; init; } = true;
    public bool AmbientOcclusion { get; init; } = true;
    public bool Outline { get; init; }   // sem contorno preto por padrão (pedido da 1.7)
    /// <summary>Espessura do contorno em pixels de tela.</summary>
    public double OutlineWidth { get; init; } = 1.6;
    public double Specular { get; init; } = 0.55;
    public bool DepthCue { get; init; }
    public Color Background { get; init; } = Colors.White;
    public bool Transparent { get; init; }
    /// <summary>Amostras por pixel em cada direção (2 = antisserrilhado 4×).</summary>
    public int Supersample { get; init; } = 1;
}

/// <summary>Câmera ortográfica: rotação (mundo → vista), zoom em pixels por Å, deslocamento e centro de giro.</summary>
public sealed class Camera3D
{
    public double[] R { get; private set; } = [1, 0, 0, 0, 1, 0, 0, 0, 1];
    public double Zoom { get; set; } = 40;
    public double PanX { get; set; }
    public double PanY { get; set; }
    public V3 Center { get; set; }

    public Camera3D Copy() => new() { R = (double[])R.Clone(), Zoom = Zoom, PanX = PanX, PanY = PanY, Center = Center };

    public V3 ToView(V3 p)
    {
        var d = p - Center;
        return new V3(R[0] * d.X + R[1] * d.Y + R[2] * d.Z, R[3] * d.X + R[4] * d.Y + R[5] * d.Z, R[6] * d.X + R[7] * d.Y + R[8] * d.Z);
    }

    /// <summary>Gira em torno dos eixos da tela (radianos): <paramref name="ax"/> no eixo vertical, <paramref name="ay"/> no horizontal, <paramref name="az"/> no eixo de visão.</summary>
    public void Rotate(double ax, double ay, double az = 0)
    {
        double[] Ry = [Math.Cos(ax), 0, Math.Sin(ax), 0, 1, 0, -Math.Sin(ax), 0, Math.Cos(ax)];
        double[] Rx = [1, 0, 0, 0, Math.Cos(ay), -Math.Sin(ay), 0, Math.Sin(ay), Math.Cos(ay)];
        double[] Rz = [Math.Cos(az), -Math.Sin(az), 0, Math.Sin(az), Math.Cos(az), 0, 0, 0, 1];
        R = Mul(Rz, Mul(Ry, Mul(Rx, R)));
        Orthonormalize();
    }

    public void Reset() => R = [1, 0, 0, 0, 1, 0, 0, 0, 1];

    private static double[] Mul(double[] a, double[] b)
    {
        var c = new double[9];
        for (var i = 0; i < 3; i++)
            for (var j = 0; j < 3; j++)
                c[3 * i + j] = a[3 * i] * b[j] + a[3 * i + 1] * b[3 + j] + a[3 * i + 2] * b[6 + j];
        return c;
    }

    private void Orthonormalize()
    {
        var x = new V3(R[0], R[1], R[2]).Normalized();
        var y = new V3(R[3], R[4], R[5]);
        y = (y - x * x.Dot(y)).Normalized();
        var z = x.Cross(y);
        R = [x.X, x.Y, x.Z, y.X, y.Y, y.Z, z.X, z.Y, z.Z];
    }

    /// <summary>Centra a molécula e ajusta o zoom para caber em <paramref name="width"/>×<paramref name="height"/> pixels.</summary>
    public void Fit(IReadOnlyList<V3> positions, double width, double height, double margin = 1.3)
    {
        if (positions.Count == 0) return;
        Center = positions.Aggregate(V3.Zero, (a, b) => a + b) / positions.Count;
        PanX = PanY = 0;
        double maxX = 0, maxY = 0;
        foreach (var p in positions)
        {
            var v = ToView(p);
            maxX = Math.Max(maxX, Math.Abs(v.X));
            maxY = Math.Max(maxY, Math.Abs(v.Y));
        }
        Zoom = Math.Clamp(Math.Min(width / (2 * (maxX + margin)), height / (2 * (maxY + margin))), 4, 400);
    }
}

/// <summary>
/// Renderizador 3D por pixel, feito para moléculas: esferas e cilindros desenhados analiticamente num z-buffer (a
/// superfície é exata, sem polígonos), luz de Blinn-Phong, sombras por mapa de sombra com filtro suave, oclusão
/// ambiente no espaço da tela, contorno nas bordas de profundidade (como no QuteMol e no PyMOL) e antisserrilhado por
/// superamostragem. Não depende de placa de vídeo: roda em paralelo nos núcleos do processador.
/// </summary>
public sealed class Renderer3D
{
    private struct Sphere { public float X, Y, Z, R; public int C; }
    private struct Cylinder { public float Ax, Ay, Az, Bx, By, Bz, R; public int Ca, Cb; }

    private float[] _depth = [];
    private float[] _nx = [], _ny = [], _nz = [];
    private int[] _color = [];
    private float[] _shadow = [];
    private float[] _rgba = [];

    private readonly List<Sphere> _spheres = [];
    private readonly List<Cylinder> _cylinders = [];
    private readonly List<float> _palette = [];
    private readonly Dictionary<string, int> _paletteIndex = [];

    private static readonly (float X, float Y)[] AoKernel = BuildKernel(16);

    private static (float, float)[] BuildKernel(int n)
    {
        var k = new (float, float)[n];
        for (var i = 0; i < n; i++)
        {
            var r = Math.Sqrt((i + 0.5) / n);
            var a = i * 2.39996323;   // ângulo de ouro: amostras bem espalhadas no disco
            k[i] = ((float)(r * Math.Cos(a)), (float)(r * Math.Sin(a)));
        }
        return k;
    }

    private int ColorIndex(string hex)
    {
        if (_paletteIndex.TryGetValue(hex, out var i)) return i;
        var c = (Color)ColorConverter.ConvertFromString(hex);
        i = _palette.Count / 3;
        _palette.Add(c.R / 255f); _palette.Add(c.G / 255f); _palette.Add(c.B / 255f);
        _paletteIndex[hex] = i;
        return i;
    }

    // ------------------------------------------------------------------ cena

    /// <summary>Raios dos átomos e das ligações (Å) em cada estilo.</summary>
    public static (double Atom, double Bond) Radii(Style3D style, string element) => style switch
    {
        Style3D.Spacefill => (Elements3D.Get(element).Vdw, 0),
        Style3D.Sticks => (Elements.IsMetal(element) ? 0.34 : 0.17, 0.17),
        Style3D.Wireframe => (0.045, 0.045),
        _ => (Math.Max(0.22, 0.23 * Elements3D.Get(element).Vdw), 0.12),
    };

    private void BuildScene(Structure3D s, IReadOnlyList<V3> pos, Camera3D cam, Render3DOptions o, double scale, double cx, double cy)
    {
        _spheres.Clear();
        _cylinders.Clear();
        bool Visible(int i) => o.Hydrogens || !s.Atoms[i].IsHydrogen;
        var view = new V3[pos.Count];
        for (var i = 0; i < pos.Count; i++)
        {
            var v = cam.ToView(pos[i]);
            view[i] = new V3(cx + v.X * scale, cy - v.Y * scale, v.Z * scale);   // tela: y para baixo, z para quem olha
        }
        var bonded = new bool[pos.Count];
        if (o.Style != Style3D.Spacefill)
        {
            foreach (var b in s.Bonds)
            {
                if (!Visible(b.I) || !Visible(b.J)) continue;
                bonded[b.I] = bonded[b.J] = true;
                int ca = ColorIndex(Elements3D.Get(s.Atoms[b.I].Element).Color), cb = ColorIndex(Elements3D.Get(s.Atoms[b.J].Element).Color);
                var baseR = Radii(o.Style, "C").Bond;
                if (b.Hapto)
                {
                    var gray = ColorIndex("#A8ADAA");
                    AddCylinder(view[b.I], view[b.J], baseR * 0.45 * scale, gray, gray);
                    continue;
                }
                var order = o.MultipleBonds && o.Style is Style3D.BallAndStick or Style3D.Wireframe ? Math.Clamp(b.Order, 1, 3) : 1;
                if (order == 1) { AddCylinder(view[b.I], view[b.J], baseR * scale, ca, cb); continue; }
                // Ligação dupla ou tripla: cilindros finos lado a lado, no plano dos vizinhos.
                var axis = pos[b.J] - pos[b.I];
                var reference = s.SigmaNeighbors(b.I).Where(k => k != b.J).Select(k => pos[k]).Concat(s.SigmaNeighbors(b.J).Where(k => k != b.I).Select(k => pos[k])).FirstOrDefault(pos[b.I] + axis.AnyPerpendicular());
                var normal = axis.Cross(reference - pos[b.I]);
                var side = (normal.Length < 1e-6 ? axis.AnyPerpendicular() : normal.Cross(axis).Normalized());
                var sv = cam.ToView(cam.Center + side);
                var off = new V3(sv.X, -sv.Y, sv.Z) * scale;
                double gap = o.Style == Style3D.Wireframe ? 0.10 : order == 2 ? 0.13 : 0.17;
                var thin = (o.Style == Style3D.Wireframe ? 0.8 : order == 2 ? 0.62 : 0.5) * baseR * scale;
                if (order == 2)
                {
                    AddCylinder(view[b.I] + off * gap, view[b.J] + off * gap, thin, ca, cb);
                    AddCylinder(view[b.I] - off * gap, view[b.J] - off * gap, thin, ca, cb);
                }
                else
                {
                    AddCylinder(view[b.I], view[b.J], thin, ca, cb);
                    AddCylinder(view[b.I] + off * gap, view[b.J] + off * gap, thin, ca, cb);
                    AddCylinder(view[b.I] - off * gap, view[b.J] - off * gap, thin, ca, cb);
                }
            }
        }
        for (var i = 0; i < pos.Count; i++)
        {
            if (!Visible(i)) continue;
            var r = Radii(o.Style, s.Atoms[i].Element).Atom;
            if (o.Style == Style3D.Wireframe && !bonded[i]) r = 0.18;
            _spheres.Add(new Sphere { X = (float)view[i].X, Y = (float)view[i].Y, Z = (float)view[i].Z, R = (float)(r * scale), C = ColorIndex(Elements3D.Get(s.Atoms[i].Element).Color) });
        }
    }

    private void AddCylinder(V3 a, V3 b, double r, int ca, int cb) =>
        _cylinders.Add(new Cylinder { Ax = (float)a.X, Ay = (float)a.Y, Az = (float)a.Z, Bx = (float)b.X, By = (float)b.Y, Bz = (float)b.Z, R = (float)r, Ca = ca, Cb = cb });

    // ------------------------------------------------------------------ rasterização

    private static void RasterSphere(in Sphere sp, int w, int h, float[] depth, float[]? nx, float[]? ny, float[]? nz, int[]? color)
    {
        var r = sp.R;
        if (r <= 0) return;
        int x0 = Math.Max(0, (int)(sp.X - r)), x1 = Math.Min(w - 1, (int)(sp.X + r) + 1);
        int y0 = Math.Max(0, (int)(sp.Y - r)), y1 = Math.Min(h - 1, (int)(sp.Y + r) + 1);
        var r2 = r * r;
        var inv = 1 / r;
        for (var y = y0; y <= y1; y++)
        {
            var dy = y + 0.5f - sp.Y;
            var row = y * w;
            for (var x = x0; x <= x1; x++)
            {
                var dx = x + 0.5f - sp.X;
                var d2 = dx * dx + dy * dy;
                if (d2 >= r2) continue;
                var dz = MathF.Sqrt(r2 - d2);
                var z = sp.Z + dz;
                var k = row + x;
                if (z <= depth[k]) continue;
                depth[k] = z;
                if (nx is null) continue;
                nx[k] = dx * inv; ny![k] = dy * inv; nz![k] = dz * inv;
                color![k] = sp.C;
            }
        }
    }

    private static void RasterCylinder(in Cylinder c, int w, int h, float[] depth, float[]? nx, float[]? ny, float[]? nz, int[]? color)
    {
        float dxl = c.Bx - c.Ax, dyl = c.By - c.Ay, dzl = c.Bz - c.Az;
        var len = MathF.Sqrt(dxl * dxl + dyl * dyl + dzl * dzl);
        if (len < 1e-4f || c.R <= 0) return;
        float ux = dxl / len, uy = dyl / len, uz = dzl / len;
        // Raio de visão ao longo de z: |perp(u0 + z k)|² = R², com perp(v) = v - (v·u)u.
        float pkx = -uz * ux, pky = -uz * uy, pkz = 1 - uz * uz;
        var a = pkz;   // |perp(k)|² = 1 - uz²
        if (a < 1e-5f) return;   // ligação apontando para quem olha: as esferas cobrem
        var r2 = c.R * c.R;
        int x0 = Math.Max(0, (int)(MathF.Min(c.Ax, c.Bx) - c.R)), x1 = Math.Min(w - 1, (int)(MathF.Max(c.Ax, c.Bx) + c.R) + 1);
        int y0 = Math.Max(0, (int)(MathF.Min(c.Ay, c.By) - c.R)), y1 = Math.Min(h - 1, (int)(MathF.Max(c.Ay, c.By) + c.R) + 1);
        var half = len * 0.5f;
        var inv = 1 / c.R;
        for (var y = y0; y <= y1; y++)
        {
            var wy = y + 0.5f - c.Ay;
            var row = y * w;
            for (var x = x0; x <= x1; x++)
            {
                var wx = x + 0.5f - c.Ax;
                var wz0 = -c.Az;
                var d0 = wx * ux + wy * uy + wz0 * uz;
                float p0x = wx - d0 * ux, p0y = wy - d0 * uy, p0z = wz0 - d0 * uz;
                var b = 2 * (p0x * pkx + p0y * pky + p0z * pkz);
                var cc = p0x * p0x + p0y * p0y + p0z * p0z - r2;
                var disc = b * b - 4 * a * cc;
                if (disc < 0) continue;
                var z = (-b + MathF.Sqrt(disc)) / (2 * a);
                var k = row + x;
                if (z <= depth[k]) continue;
                var wz = z - c.Az;
                var t = wx * ux + wy * uy + wz * uz;
                if (t < 0 || t > len) continue;
                depth[k] = z;
                if (nx is null) continue;
                nx[k] = (wx - t * ux) * inv; ny![k] = (wy - t * uy) * inv; nz![k] = (wz - t * uz) * inv;
                color![k] = t < half ? c.Ca : c.Cb;
            }
        }
    }

    private static void Ensure(ref float[] a, int n) { if (a.Length < n) a = new float[n]; }
    private static void Ensure(ref int[] a, int n) { if (a.Length < n) a = new int[n]; }

    // ------------------------------------------------------------------ desenho

    /// <summary>Desenha e devolve pixels BGRA pré-multiplicados (<paramref name="width"/>×<paramref name="height"/>, 4 bytes por pixel).</summary>
    public byte[] Render(Structure3D s, IReadOnlyList<V3> positions, Camera3D cam, Render3DOptions o, int width, int height)
    {
        width = Math.Max(1, width);
        height = Math.Max(1, height);
        var ss = Math.Clamp(o.Supersample, 1, 4);
        int w = width * ss, h = height * ss, n = w * h;
        var scale = cam.Zoom * ss;
        BuildScene(s, positions, cam, o, scale, w / 2.0 + cam.PanX * ss, h / 2.0 + cam.PanY * ss);

        Ensure(ref _depth, n); Ensure(ref _nx, n); Ensure(ref _ny, n); Ensure(ref _nz, n); Ensure(ref _color, n); Ensure(ref _rgba, n * 4);
        var depth = _depth;
        Array.Fill(depth, float.NegativeInfinity, 0, n);
        foreach (var c in _cylinders) RasterCylinder(c, w, h, depth, _nx, _ny, _nz, _color);
        foreach (var sp in _spheres) RasterSphere(sp, w, h, depth, _nx, _ny, _nz, _color);

        // Luz: de cima, à esquerda e da frente (espaço da tela: y para baixo).
        var L = new V3(-0.45, -0.6, 0.66).Normalized();
        var H = (L + new V3(0, 0, 1)).Normalized();
        float lx = (float)L.X, ly = (float)L.Y, lz = (float)L.Z, hx = (float)H.X, hy = (float)H.Y, hz = (float)H.Z;

        // Mapa de sombra: a mesma cena vista da luz.
        var shadowMap = o.Shadows && (_spheres.Count + _cylinders.Count) > 0 ? BuildShadowMap(L, scale) : null;

        float zMin = float.MaxValue, zMax = float.MinValue;
        foreach (var sp in _spheres) { zMin = Math.Min(zMin, sp.Z - sp.R); zMax = Math.Max(zMax, sp.Z + sp.R); }
        var zRange = Math.Max(1f, zMax - zMin);

        float bgR = o.Background.R / 255f, bgG = o.Background.G / 255f, bgB = o.Background.B / 255f;
        var aoRadius = (float)(1.1 * scale);
        var outlineW = (float)(o.OutlineWidth * ss);
        var outlineThreshold = (float)(0.45 * scale);
        var spec = (float)o.Specular;
        var nxA = _nx; var nyA = _ny; var nzA = _nz; var colA = _color; var rgba = _rgba;
        var palette = _palette.ToArray();
        var lum = (bgR * 0.3f + bgG * 0.59f + bgB * 0.11f);
        float olR = lum < 0.4f ? 0.03f : 0.08f, olG = olR, olB = olR;

        Parallel.For(0, h, y =>
        {
            for (var x = 0; x < w; x++)
            {
                var k = y * w + x;
                var z = depth[k];
                var o4 = 4 * k;
                if (float.IsNegativeInfinity(z))
                {
                    rgba[o4] = bgR; rgba[o4 + 1] = bgG; rgba[o4 + 2] = bgB; rgba[o4 + 3] = o.Transparent ? 0 : 1;
                    continue;
                }
                float nx = nxA[k], ny = nyA[k], nz = nzA[k];
                var ci = 3 * colA[k];
                float cr = palette[ci], cg = palette[ci + 1], cb = palette[ci + 2];
                var diff = MathF.Max(0, nx * lx + ny * ly + nz * lz);
                var sh = MathF.Pow(MathF.Max(0, nx * hx + ny * hy + nz * hz), 48);
                var lit = shadowMap is null ? 1f : shadowMap.Lit(x + 0.5f, y + 0.5f, z);
                var ao = 1f;
                if (o.AmbientOcclusion)
                {
                    float occ = 0;
                    var rot = ((x & 3) * 4 + (y & 3)) * 0.3926991f;
                    float cs = MathF.Cos(rot), sn = MathF.Sin(rot);
                    foreach (var (kx, ky) in AoKernel)
                    {
                        var sx = (int)(x + (kx * cs - ky * sn) * aoRadius);
                        var sy = (int)(y + (kx * sn + ky * cs) * aoRadius);
                        if ((uint)sx >= (uint)w || (uint)sy >= (uint)h) continue;
                        var dz = depth[sy * w + sx] - z;
                        if (dz <= 0.02f * aoRadius || dz > 2.5f * aoRadius) continue;
                        occ += MathF.Min(1, dz / aoRadius);
                    }
                    ao = MathF.Max(0.3f, 1 - occ / AoKernel.Length * 1.35f);
                }
                var ambient = 0.34f * ao;
                var direct = 0.78f * diff * (0.25f + 0.75f * lit);
                float r = cr * (ambient + direct) + spec * sh * lit * 0.9f;
                float g = cg * (ambient + direct) + spec * sh * lit * 0.9f;
                float b = cb * (ambient + direct) + spec * sh * lit * 0.9f;
                if (o.DepthCue)
                {
                    var f = MathF.Min(0.7f, (zMax - z) / zRange * 0.75f);
                    r += (bgR - r) * f; g += (bgG - g) * f; b += (bgB - b) * f;
                }
                if (o.Outline && IsEdge(depth, w, h, x, y, z, outlineW, outlineThreshold))
                {
                    r = olR; g = olG; b = olB;
                }
                rgba[o4] = Math.Clamp(r, 0, 1); rgba[o4 + 1] = Math.Clamp(g, 0, 1); rgba[o4 + 2] = Math.Clamp(b, 0, 1); rgba[o4 + 3] = 1;
            }
        });

        // Reduz a superamostragem para o tamanho final (BGRA pré-multiplicado).
        var output = new byte[width * height * 4];
        var inv = 1f / (ss * ss);
        Parallel.For(0, height, oy =>
        {
            for (var ox = 0; ox < width; ox++)
            {
                float r = 0, g = 0, b = 0, a = 0;
                for (var sy = 0; sy < ss; sy++)
                    for (var sx = 0; sx < ss; sx++)
                    {
                        var k = 4 * ((oy * ss + sy) * w + ox * ss + sx);
                        var al = rgba[k + 3];
                        r += rgba[k] * al; g += rgba[k + 1] * al; b += rgba[k + 2] * al; a += al;
                    }
                var o4 = 4 * (oy * width + ox);
                output[o4] = (byte)(b * inv * 255 + 0.5f);
                output[o4 + 1] = (byte)(g * inv * 255 + 0.5f);
                output[o4 + 2] = (byte)(r * inv * 255 + 0.5f);
                output[o4 + 3] = (byte)(a * inv * 255 + 0.5f);
            }
        });
        return output;
    }

    private static readonly (float X, float Y)[] EdgeDirs = Enumerable.Range(0, 12).Select(i => ((float)Math.Cos(i * Math.PI / 6), (float)Math.Sin(i * Math.PI / 6))).ToArray();

    /// <summary>Borda: algum vizinho a <paramref name="width"/> pixels é fundo ou está bem mais longe.</summary>
    private static bool IsEdge(float[] depth, int w, int h, int x, int y, float z, float width, float threshold)
    {
        for (var pass = 0; pass < 2; pass++)
        {
            var radius = pass == 0 ? width : width * 0.5f;
            foreach (var (dx, dy) in EdgeDirs)
            {
                var sx = (int)MathF.Round(x + dx * radius);
                var sy = (int)MathF.Round(y + dy * radius);
                if ((uint)sx >= (uint)w || (uint)sy >= (uint)h) return true;
                var d = depth[sy * w + sx];
                if (float.IsNegativeInfinity(d) || d < z - threshold) return true;
            }
        }
        return false;
    }

    // ------------------------------------------------------------------ sombras

    private sealed class ShadowMap(float[] depth, int size, V3 lx, V3 ly, V3 lz, float minX, float minY, float scale, float bias)
    {
        public float Lit(float x, float y, float z)
        {
            var p = new V3(x, y, z);
            var u = ((float)p.Dot(lx) - minX) * scale;
            var v = ((float)p.Dot(ly) - minY) * scale;
            var d = (float)p.Dot(lz) * scale;
            var lit = 0;
            var total = 0;
            for (var oy = -1; oy <= 1; oy++)
                for (var ox = -1; ox <= 1; ox++)
                {
                    var sx = (int)(u + ox * 1.25f);
                    var sy = (int)(v + oy * 1.25f);
                    total++;
                    if ((uint)sx >= (uint)size || (uint)sy >= (uint)size) { lit++; continue; }
                    if (depth[sy * size + sx] <= d + bias) lit++;
                }
            return (float)lit / total;
        }
    }

    private ShadowMap BuildShadowMap(V3 L, double screenScale)
    {
        var lz = L;
        var lx = new V3(0, 1, 0).Cross(lz).Normalized();
        var ly = lz.Cross(lx).Normalized();
        float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
        void Bound(double x, double y, double z, double r)
        {
            var p = new V3(x, y, z);
            float u = (float)p.Dot(lx), v = (float)p.Dot(ly);
            minX = Math.Min(minX, u - (float)r); maxX = Math.Max(maxX, u + (float)r);
            minY = Math.Min(minY, v - (float)r); maxY = Math.Max(maxY, v + (float)r);
        }
        foreach (var sp in _spheres) Bound(sp.X, sp.Y, sp.Z, sp.R);
        foreach (var c in _cylinders) { Bound(c.Ax, c.Ay, c.Az, c.R); Bound(c.Bx, c.By, c.Bz, c.R); }
        var extent = Math.Max(maxX - minX, maxY - minY) + 4;
        var size = (int)Math.Clamp(extent, 256, 2048);
        var scale = Math.Min(1.5f, (size - 4) / extent);
        minX -= 2; minY -= 2;
        Ensure(ref _shadow, size * size);
        var depth = _shadow;
        Array.Fill(depth, float.NegativeInfinity, 0, size * size);
        V3 ToLight(double x, double y, double z)
        {
            var p = new V3(x, y, z);
            return new V3(((float)p.Dot(lx) - minX) * scale, ((float)p.Dot(ly) - minY) * scale, (float)p.Dot(lz) * scale);
        }
        foreach (var c in _cylinders)
        {
            V3 a = ToLight(c.Ax, c.Ay, c.Az), b = ToLight(c.Bx, c.By, c.Bz);
            var lc = new Cylinder { Ax = (float)a.X, Ay = (float)a.Y, Az = (float)a.Z, Bx = (float)b.X, By = (float)b.Y, Bz = (float)b.Z, R = c.R * scale };
            RasterCylinder(lc, size, size, depth, null, null, null, null);
        }
        foreach (var sp in _spheres)
        {
            var p = ToLight(sp.X, sp.Y, sp.Z);
            RasterSphere(new Sphere { X = (float)p.X, Y = (float)p.Y, Z = (float)p.Z, R = sp.R * scale }, size, size, depth, null, null, null, null);
        }
        var bias = (float)(0.08 * screenScale * scale) + 1.5f * scale;
        return new ShadowMap(depth, size, lx, ly, lz, minX, minY, scale, bias);
    }
}

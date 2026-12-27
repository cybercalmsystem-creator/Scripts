// The stone ring asteroid. The outline and the large lumps come from a picture of it (front view, 1536 x 1024, 24 bit): the lumps are found from
// light and shade. The relief and the colour of the stone come from a seamless picture of rock (RockTile.cs), laid round the body in pieces that
// are shifted and turned over, so that it does not repeat. Needs CrateredAsteroids.cs (vectors, noise, png), RockTile.cs. See RingLowPoly.cs for the light mesh and the baked pictures.
using System;
using System.IO;
using System.Threading.Tasks;

class RingRock
{
    public const int NT = 12288, NP = 1024;          // points around the ring and around its body
    const int W = 1536, H = 1024, MF = 32, NF = 768;          // the picture; relief points across the front
    public const float Unit = 470f;                  // picture points in one unit (about the outer radius)
    public V[] P = new V[NT * NP], N = new V[NT * NP], Col = new V[NT * NP]; public float[] Ao;
    public float[] Mid = new float[NT], Half = new float[NT], Lift = new float[NT];
    public static float Deep = 0.80f, Bend = 7f, Thick = 0.05f; const float Even = 0.66f, Mean = 0.52f; readonly float[] lum = new float[W * H]; readonly V[] rgb = new V[W * H]; float cx, cy; V light;
    float[] hf;                                      // relief of the front, NF x (MF + 1): height / half width / sin

    static int Wrap(int i, int n) => ((i % n) + n) % n;
    static float Lin(float g) => g <= 0.04045f ? g / 12.92f : MathF.Pow((g + 0.055f) / 1.055f, 2.4f);
    static float Smooth(float a, float b, float t) { t = Math.Clamp((t - a) / (b - a), 0, 1); return t * t * (3 - 2 * t); }
    static float Sample(float[] a, float x, float y) { x = Math.Clamp(x, 0, W - 1.01f); y = Math.Clamp(y, 0, H - 1.01f); int i = (int)x, j = (int)y; x -= i; y -= j; int k = j * W + i; return (a[k] * (1 - x) + a[k + 1] * x) * (1 - y) + (a[k + W] * (1 - x) + a[k + W + 1] * x) * y; }
    V Sample(float x, float y) { x = Math.Clamp(x, 0, W - 1.01f); y = Math.Clamp(y, 0, H - 1.01f); int i = (int)x, j = (int)y; x -= i; y -= j; int k = j * W + i; return (rgb[k] * (1 - x) + rgb[k + 1] * x) * (1 - y) + (rgb[k + W] * (1 - x) + rgb[k + W + 1] * x) * y; }

    readonly RockTile tile; public static float Amp = 0.0062f, Mass = 1.15f, Bright = 0.135f;
    public RingRock(string file, string rock)
    {
        var b = File.ReadAllBytes(file); var grey = new float[W * H];
        for (int i = 0; i < W * H; i++) { rgb[i] = new V(Lin(b[i * 3 + 2] / 255f), Lin(b[i * 3 + 1] / 255f), Lin(b[i * 3] / 255f)); lum[i] = rgb[i].x * 0.3f + rgb[i].y * 0.59f + rgb[i].z * 0.11f; grey[i] = (b[i * 3] + b[i * 3 + 1] + b[i * 3 + 2]) / 765f; }
        tile = new RockTile(rock); Outline(grey); Relief(); Build();
    }

    void Outline(float[] grey)
    {
        double sx = 0, sy = 0, sn = 0; for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) if (grey[y * W + x] < 0.75f) { sx += x; sy += y; sn++; }
        cx = (float)(sx / sn); cy = (float)(sy / sn); var a = new float[NT]; var o = new float[NT];
        for (int pass = 0; pass < 2; pass++)
        {
            Parallel.For(0, NT, i =>
            {
                float t = i * MathF.Tau / NT, c = MathF.Cos(t), s = MathF.Sin(t); float G(float r) => Sample(grey, cx + c * r, cy - s * r); float r0 = 250; while (G(r0) > 0.8f && r0 < 560) r0 += 0.25f; float r1 = 560; while (r1 > 250) { float x = cx + c * r1, y = cy - s * r1; if (x > 0 && y > 0 && x < W - 1 && y < H - 1 && G(r1) < 0.8f) break; r1 -= 0.25f; }
                a[i] = r0; o[i] = r1;
            });
            if (pass == 0) { double ex = 0, ey = 0; for (int i = 0; i < NT; i++) { float t = i * MathF.Tau / NT, m = (a[i] + o[i]) / 2; ex += m * MathF.Cos(t); ey += m * MathF.Sin(t); } cx += (float)(2 * ex / NT); cy -= (float)(2 * ey / NT); }
        }
        float mn = 1e9f, mx = 0, av = 0; for (int i = 0; i < NT; i++) { float m = 0, h = 0, w = 0; for (int k = -170; k <= 170; k++) { float g = MathF.Exp(-k * k / 6400f); int j = Wrap(i + k, NT); m += g * (a[j] + o[j]) / 2; h += g * (o[j] - a[j]) / 2; w += g; } Mid[i] = m / w; Half[i] = h / w; mn = MathF.Min(mn, Half[i]); mx = MathF.Max(mx, Half[i]); av += Mid[i] / NT; }
        Console.WriteLine($"ring: middle {cx:F1} {cy:F1}, radius {av:F1}, half width {mn:F1}..{mx:F1} picture points");
    }

    // heights whose light and shade are those of the picture
    void Relief()
    {
        // soft picture, without the finest grain
        var soft = new float[W * H]; { var tmp = new float[W * H]; float[] g = { 0.06f, 0.24f, 0.4f, 0.24f, 0.06f }; Parallel.For(0, H, y => { for (int x = 0; x < W; x++) { float v = 0; for (int k = -2; k <= 2; k++) v += g[k + 2] * MathF.Min(0.45f, lum[y * W + Math.Clamp(x + k, 0, W - 1)]); tmp[y * W + x] = v; } }); Parallel.For(0, H, y => { for (int x = 0; x < W; x++) { float v = 0; for (int k = -2; k <= 2; k++) v += g[k + 2] * tmp[Math.Clamp(y + k, 0, H - 1) * W + x]; soft[y * W + x] = v; } }); }
        float[] z = null; int pt = 0, pm = 0; double k0 = 0, k1 = 0;
        for (int level = 0; level < 4; level++)
        {
            int T = 384 << level, M = 16 << level; if (T > NF) break; var X = new float[T * (M + 1)]; var Y = new float[X.Length]; var Hw = new float[T]; var want = new float[X.Length]; var hh = new float[X.Length]; int st = NT / T;
            for (int i = 0; i < T; i++)
            {
                float m = 0, h = 0; for (int k = -st / 2; k <= st / 2; k++) { int q = Wrap(i * st + k, NT); m += Mid[q]; h += Half[q]; } m /= st / 2 * 2 + 1; h /= st / 2 * 2 + 1; Hw[i] = h; float t = i * MathF.Tau / T;
                for (int j = 0; j <= M; j++) { float f = MathF.PI * j / M, r = m + h * MathF.Cos(f), rs = m + (h - 4f) * MathF.Cos(f); int o = i * (M + 1) + j; X[o] = r * MathF.Cos(t); Y[o] = r * MathF.Sin(t); want[o] = Sample(soft, cx + rs * MathF.Cos(t), cy - rs * MathF.Sin(t)); hh[o] = z == null ? 1 : Up(z, pt, pm, i * (float)pt / T, j * (float)pm / M); }
            }
            if (level == 0)
            {
                // where the light comes from: the smooth ring against the picture
                var A = new double[4, 5]; for (int i = 0; i < T; i++) for (int j = 1; j < M; j++) { float t = i * MathF.Tau / T, f = MathF.PI * j / M; double[] v = { 1, MathF.Cos(f) * MathF.Cos(t), MathF.Cos(f) * MathF.Sin(t), MathF.Sin(f), want[i * (M + 1) + j] }; double w = MathF.Sin(f); for (int a = 0; a < 4; a++) for (int b = 0; b < 5; b++) A[a, b] += w * v[a] * v[b]; }
                for (int a = 0; a < 4; a++) { double d = A[a, a]; for (int b = 0; b < 5; b++) A[a, b] /= d; for (int c = 0; c < 4; c++) if (c != a) { double e = A[c, a]; for (int b = 0; b < 5; b++) A[c, b] -= e * A[a, b]; } }
                Console.WriteLine($"light by the picture: base {A[0, 4]:F3}, x {A[1, 4]:F3}, y {A[2, 4]:F3}, z {A[3, 4]:F3}"); float gx = (float)A[1, 4], gy = (float)A[2, 4], gl = MathF.Sqrt(gx * gx + gy * gy); light = new V(gx / gl * 0.74f, gy / gl * 0.74f, 0.67f).Norm;
            }
            var sorted = new float[T * (M - 1)]; for (int i = 0, q = 0; i < T; i++) for (int j = 1; j < M; j++) sorted[q++] = want[i * (M + 1) + j]; Array.Sort(sorted); k0 = sorted[(int)(sorted.Length * 0.03)]; k1 = sorted[(int)(sorted.Length * 0.985)];
            for (int o = 0; o < want.Length; o++) { float v = Math.Clamp((float)((want[o] - k0) / (k1 - k0)), 0, 1.05f); want[o] = Even + (MathF.Pow(v, 0.65f) - Mean) * Deep; }
            var m1 = new float[hh.Length]; var m2 = new float[hh.Length]; int steps = level < 2 ? 500 : level == 2 ? 300 : 160; float lr0 = level == 0 ? 0.03f : 0.012f; double err = 0; var sin = new float[M + 1]; for (int j = 0; j <= M; j++) sin[j] = MathF.Sin(MathF.PI * j / M);
            for (int s = 1; s <= steps; s++)
            {
                var gr = new float[hh.Length]; var errs = new double[T]; float lr = lr0 * (1 - 0.8f * s / steps);
                for (int odd = 0; odd < 2; odd++) Parallel.For(0, T / 2, ii =>
                {
                    int i = ii * 2 + odd, i1 = (i + 1) % T, a = i * (M + 1), b = i1 * (M + 1);
                    for (int j = 0; j < M; j++)
                    {
                        // a cell of four points: slopes along both ways
                        int p0 = a + j, p1 = b + j, p2 = b + j + 1, p3 = a + j + 1; float z0 = hh[p0] * sin[j] * Hw[i], z1 = hh[p1] * sin[j] * Hw[i1], z2 = hh[p2] * sin[j + 1] * Hw[i1], z3 = hh[p3] * sin[j + 1] * Hw[i];
                        float xa = (X[p1] - X[p0] + X[p2] - X[p3]) * 0.5f, ya = (Y[p1] - Y[p0] + Y[p2] - Y[p3]) * 0.5f, za = (z1 - z0 + z2 - z3) * 0.5f, xb = (X[p3] - X[p0] + X[p2] - X[p1]) * 0.5f, yb = (Y[p3] - Y[p0] + Y[p2] - Y[p1]) * 0.5f, zb = (z3 - z0 + z2 - z1) * 0.5f;
                        float nx = ya * zb - za * yb, ny = za * xb - xa * zb, nz = xa * yb - ya * xb, l = 1 / MathF.Sqrt(nx * nx + ny * ny + nz * nz + 1e-9f); nx *= l; ny *= l; nz *= l; float c = nx * light.x + ny * light.y + nz * light.z, sh = (c + 0.25f) / 1.25f;
                        float t = (want[p0] + want[p1] + want[p2] + want[p3]) * 0.25f, e = sh - t; if (sh < 0) e = MathF.Min(0, -t * 0.4f); float w = 0.5f * (sin[j] + sin[j + 1]); w = MathF.Sqrt(w); errs[i] += e * e * w; float de = 2 * e * w / 1.25f * l;
                        float dx = (light.x - c * nx) * de, dy = (light.y - c * ny) * de, ga = -yb * dx + xb * dy, gb = ya * dx - xa * dy;
                        gr[p0] += (-ga - gb) * 0.5f * sin[j] * Hw[i]; gr[p1] += (ga - gb) * 0.5f * sin[j] * Hw[i1]; gr[p2] += (ga + gb) * 0.5f * sin[j + 1] * Hw[i1]; gr[p3] += (-ga + gb) * 0.5f * sin[j + 1] * Hw[i];
                    }
                });
                // not rougher than it must be, and a body as thick as it is wide
                float bend = Bend, thick = Thick / (1 << level); var g2 = gr;
                Parallel.For(0, T, i =>
                {
                    int a = i * (M + 1), u = Wrap(i - 1, T) * (M + 1), d = Wrap(i + 1, T) * (M + 1), uu = Wrap(i - 2, T) * (M + 1), dd = Wrap(i + 2, T) * (M + 1);
                    for (int j = 0; j <= M; j++)
                    {
                        float C(int r, int q) => hh[r + (q < 0 ? -q : q > M ? 2 * M - q : q)]; float v = hh[a + j]; float bt = 6 * v - 4 * (hh[u + j] + hh[d + j]) + hh[uu + j] + hh[dd + j], bp = 6 * v - 4 * (C(a, j - 1) + C(a, j + 1)) + C(a, j - 2) + C(a, j + 2);
                        float side = 1 + 6 * (1 - sin[j]) * (1 - sin[j]); g2[a + j] += bend * side * (bt + bp) + thick * (v - 1.0f) * side;
                    }
                });
                float c1 = 1 - MathF.Pow(0.9f, s), c2 = 1 - MathF.Pow(0.99f, s);
                Parallel.For(0, T, i => { for (int o = i * (M + 1); o <= i * (M + 1) + M; o++) { m1[o] = 0.9f * m1[o] + 0.1f * gr[o]; m2[o] = 0.99f * m2[o] + 0.01f * gr[o] * gr[o]; hh[o] = Math.Clamp(hh[o] - lr * (m1[o] / c1) / (MathF.Sqrt(m2[o] / c2) + 1e-5f), 0.35f, 1.7f); } });
                err = 0; foreach (var e in errs) err += e;
            }
            Console.WriteLine($"relief {T} x {M}: shade off by {Math.Sqrt(err / (T * M)) * 100:F1}% on average"); z = hh; pt = T; pm = M;
        }
        hf = z;
    }
    static float Up(float[] z, int T, int M, float x, float y)
    {
        int i = (int)MathF.Floor(x), j = Math.Clamp((int)y, 0, M - 1); x -= i; y -= j; float R(int a) { a = Wrap(a, T) * (M + 1); return z[a + j] * (1 - y) + z[a + j + 1] * y; } return R(i) * (1 - x) + R(i + 1) * x;
    }
    // smooth between the points, for the fine surface
    float Front(float i, float f)
    {
        float y = Math.Clamp(f / MathF.PI, 0, 1) * MF; int j = Math.Clamp((int)y, 0, MF - 1); y -= j; i *= NF / (float)NT; int a = (int)MathF.Floor(i); float x = i - a;
        float Row(int r, int q) { q = q < 0 ? -q : q > MF ? 2 * MF - q : q; return hf[Wrap(r, NF) * (MF + 1) + q]; }
        float Cub(float p0, float p1, float p2, float p3, float t) => p1 + 0.5f * t * (p2 - p0 + t * (2 * p0 - 5 * p1 + 4 * p2 - p3 + t * (3 * (p1 - p2) + p3 - p0)));
        float C(int r) => Cub(Row(r, j - 1), Row(r, j), Row(r, j + 1), Row(r, j + 2), y); return Cub(C(a - 1), C(a), C(a + 1), C(a + 2), x);
    }

    // the rock picture round the body: pieces, each with its own shift, some turned over; one tile goes round the body, so it closes there
    const int Pieces = 11; readonly (float u, float v, float fu, float fv)[] piece = new (float, float, float, float)[Pieces];
    void Lay(float a, float b, out float h, out V c)       // a, b: 0..1 along the ring and round the body
    {
        const float Tiles = 7.7f; float x = a * Pieces; int i = (int)MathF.Floor(x); float t = x - i; var p = piece[Wrap(i, Pieces)]; var q = piece[Wrap(i + 1, Pieces)]; float X = (x - i) * Tiles / Pieces;
        float pu = p.u + X * p.fu, pv = p.v + b * p.fv, qu = q.u + (X - Tiles / Pieces) * q.fu, qv = q.v + b * q.fv; float wave = 0.22f * MathF.Sin(MathF.Tau * (b + p.v)) + 0.1f * MathF.Sin(MathF.Tau * (3 * b + q.u));
        float m = t + wave * 4 * t * (1 - t); if (m < 0.25f) { h = tile.Height(pu, pv); c = tile.Colour(pu, pv); return; } if (m > 0.75f) { h = tile.Height(qu, qv); c = tile.Colour(qu, qv); return; }
        float h0 = tile.Height(pu, pv), h1 = tile.Height(qu, qv), k = Smooth(0.25f, 0.75f, m), w = Smooth(-0.35f, 0.35f, (k - 0.5f) * 2.6f + (h1 - h0) * 0.35f * 4 * k * (1 - k)); h = h0 * (1 - w) + h1 * w; c = tile.Colour(pu, pv) * (1 - w) + tile.Colour(qu, qv) * w;      // the higher stone lies on top
    }

    void Build()
    {
        // only the large lumps of the ring stay
        var soft = new float[hf.Length]; Parallel.For(0, NF, i => { for (int j = 0; j <= MF; j++) { float v = 0, w = 0; for (int a = -16; a <= 16; a++) for (int b = -3; b <= 3; b++) { float g = MathF.Exp(-a * a / 90f - b * b / 4f); int q = j + b; q = q < 0 ? -q : q > MF ? 2 * MF - q : q; v += g * hf[Wrap(i + a, NF) * (MF + 1) + q]; w += g; } soft[i * (MF + 1) + j] = 1 + (v / w - 1) * Mass; } }); hf = soft;
        var rnd = new Random(41); for (int i = 0; i < Pieces; i++) piece[i] = ((float)rnd.NextDouble(), (float)rnd.NextDouble(), rnd.Next(2) * 2 - 1, rnd.Next(2) * 2 - 1);
        for (int i = 0; i < NT; i++) { float t = i * MathF.Tau / NT; V d = new V(MathF.Cos(t), MathF.Sin(t), 0); Lift[i] = Half[i] * (0.34f * Asteroid.Noise(d * 2.7f + new V(5, 8, 3)) + 0.42f * Asteroid.Noise(d * 7.3f + new V(1, 9, 4))); }
        const float turn = 0.37f * NT;
        Parallel.For(0, NT, i =>
        {
            float t = i * MathF.Tau / NT, ct = MathF.Cos(t), st = MathF.Sin(t);
            for (int j = 0; j < NP; j++)
            {
                float f = MathF.Tau * j / NP, c = MathF.Cos(f), s = MathF.Sin(f), h; if (s >= 0) h = Front(i, f); else { float g = MathF.Tau - f, far = Smooth(0.0f, 0.42f, MathF.Min(g, MathF.PI - g)); h = Front(i, g) * (1 - far) + Front(-i + turn, g) * far; }
                float r = Mid[i] + Half[i] * c, z = Half[i] * h * s + Lift[i]; P[i * NP + j] = new V(r * ct, r * st, z) * (1 / Unit);
            }
        });
        Normals();
        Parallel.For(0, NT, i =>
        {
            for (int j = 0; j < NP; j++)
            {
                int o = i * NP + j; float a = i / (float)NT, b = j / (float)NP; Lay(a, b, out float h, out V c); float h2 = tile.Height(a * 31, b * 4 + 0.37f); V c2 = tile.Colour(a * 31, b * 4 + 0.37f); float l2 = c2.x * 0.3f + c2.y * 0.59f + c2.z * 0.11f;
                Col[o] = c * (Bright * (0.72f + 0.28f * MathF.Min(l2, 3f))); N[o] = P[o] + N[o] * (Amp * h + Amp * 0.10f * h2);
            }
        });
        (P, N) = (N, P); Normals(); Shade();
    }
    void Normals() => Parallel.For(0, NT, i => { int u = Wrap(i - 1, NT) * NP, d = Wrap(i + 1, NT) * NP, a = i * NP; for (int j = 0; j < NP; j++) { int l = (j + NP - 1) % NP, r = (j + 1) % NP; N[a + j] = V.Cross(P[d + j] - P[u + j], P[a + r] - P[a + l]).Norm; } });

    // how much of the sky every place sees
    const int RT = 1536, RA = 256; float[] table;
    float Body(int i, float r, float z)     // inside < 0
    {
        float x = r - Mid[i * NT / RT] / Unit, y = z - Lift[i * NT / RT] / Unit, a = MathF.Atan2(y, x) / MathF.Tau * RA; if (a < 0) a += RA; int k = (int)a % RA; a -= (int)a; return MathF.Sqrt(x * x + y * y) - (table[i * RA + k] * (1 - a) + table[i * RA + (k + 1) % RA] * a);
    }
    public float Outside(V q) { float t = MathF.Atan2(q.y, q.x) / MathF.Tau; if (t < 0) t += 1; return Body((int)(t * RT) % RT, MathF.Sqrt(q.x * q.x + q.y * q.y), q.z); }
    void Shade()
    {
        table = new float[RT * RA]; Parallel.For(0, RT, i => { int s = i * NT / RT; var got = new float[RA]; for (int j = 0; j < NP; j++) { V p = P[s * NP + j], q = P[s * NP + (j + 1) % NP]; float px = MathF.Sqrt(p.x * p.x + p.y * p.y) - Mid[s] / Unit, py = p.z - Lift[s] / Unit; int k = (int)MathF.Round(MathF.Atan2(py, px) / MathF.Tau * RA); k = Wrap(k, RA); got[k] = MathF.Max(got[k], MathF.Sqrt(px * px + py * py)); } for (int k = 0; k < RA; k++) { if (got[k] == 0) { int a = 1; while (got[Wrap(k - a, RA)] == 0) a++; int b = 1; while (got[Wrap(k + b, RA)] == 0) b++; table[i * RA + k] = (got[Wrap(k - a, RA)] * b + got[Wrap(k + b, RA)] * a) / (a + b); } else table[i * RA + k] = got[k]; } });
        const int st = 8; int T = NT / st, M = NP / st; var low = new float[T * M]; var rays = new V[40]; for (int i = 0; i < rays.Length; i++) { float r = MathF.Sqrt((i + 0.5f) / rays.Length), h = i * 2.39996f; rays[i] = new V(r * MathF.Cos(h), r * MathF.Sin(h), MathF.Sqrt(1 - r * r)); }
        Parallel.For(0, T, i => { for (int j = 0; j < M; j++) { int o = i * st * NP + j * st; V p = P[o], n = N[o], a = V.Cross(n, MathF.Abs(n.y) < 0.9f ? new V(0, 1, 0) : new V(1, 0, 0)).Norm, b = V.Cross(n, a); int open = 0; foreach (var y in rays) { V d = a * y.x + b * y.y + n * y.z; bool free = true; for (float t = 0.006f; t < 0.16f; t *= 1.4f) if (Outside(p + n * 0.003f + d * t) < 0) { free = false; break; } if (free) open++; } low[i * M + j] = open / (float)rays.Length; } });
        Ao = new float[NT * NP]; Parallel.For(0, NT, i => { float x = i / (float)st; int a = (int)x; x -= a; int b = (a + 1) % T; for (int j = 0; j < NP; j++) { float y = j / (float)st; int c = (int)y; y -= c; int d = (c + 1) % M; Ao[i * NP + j] = (low[a * M + c] * (1 - y) + low[a * M + d] * y) * (1 - x) + (low[b * M + c] * (1 - y) + low[b * M + d] * y) * x; } });
    }

    public V Light => light;
    public T At<T>(float i, float j, Func<int, T> get, Func<T, T, float, T> mix) { int a = (int)MathF.Floor(i), b = (int)MathF.Floor(j); float x = i - a, y = j - b; int i0 = Wrap(a, NT) * NP, i1 = Wrap(a + 1, NT) * NP, j0 = Wrap(b, NP), j1 = Wrap(b + 1, NP); return mix(mix(get(i0 + j0), get(i0 + j1), y), mix(get(i1 + j0), get(i1 + j1), y), x); }
}

// pictures of triangles, lit like the reference
static class View
{
    public static byte[] Draw(int wide, int high, float scale, V right, V up, V light, V[] P, int[] tri, Func<int, float, float, float, (V n, V c)> look)
    {
        V eye = V.Cross(right, up); var depth = new float[wide * high]; Array.Fill(depth, -1e9f); var who = new int[wide * high]; var bc = new (float b, float c)[wide * high]; const int bands = 16;
        var X = new V[P.Length]; Parallel.For(0, P.Length, i => X[i] = new V(wide * 0.5f + V.Dot(P[i], right) * scale, high * 0.5f - V.Dot(P[i], up) * scale, V.Dot(P[i], eye)));
        Parallel.For(0, bands, bd => { int ya = high * bd / bands, yb = high * (bd + 1) / bands - 1; for (int t = 0; t < tri.Length; t += 3) { V A = X[tri[t]], B = X[tri[t + 1]], C = X[tri[t + 2]]; float lo = MathF.Min(A.y, MathF.Min(B.y, C.y)), hi = MathF.Max(A.y, MathF.Max(B.y, C.y)); if (hi < ya || lo > yb + 1) continue; float d = (B.x - A.x) * (C.y - A.y) - (C.x - A.x) * (B.y - A.y); if (d >= 0) continue;
            for (int y = Math.Max(ya, (int)lo); y <= Math.Min(yb, (int)hi); y++) for (int x = Math.Max(0, (int)MathF.Min(A.x, MathF.Min(B.x, C.x))); x <= Math.Min(wide - 1, (int)MathF.Max(A.x, MathF.Max(B.x, C.x))); x++) { float px = x + 0.5f - A.x, py = y + 0.5f - A.y, b = (px * (C.y - A.y) - (C.x - A.x) * py) / d, c = ((B.x - A.x) * py - px * (B.y - A.y)) / d; if (b < -1e-4f || c < -1e-4f || b + c > 1.0001f) continue; float z = A.z * (1 - b - c) + B.z * b + C.z * c; int o = y * wide + x; if (z > depth[o]) { depth[o] = z; who[o] = t; bc[o] = (b, c); } } } });
        var img = new byte[wide * high * 3]; Parallel.For(0, wide * high, o => { V c = new V(1, 1, 1); if (depth[o] > -1e8f) { var (n, a) = look(who[o] / 3, 1 - bc[o].b - bc[o].c, bc[o].b, bc[o].c); float s = MathF.Max(0, (V.Dot(n, light) + 0.12f) / 1.12f), lit = 0.16f + 1.45f * s; c = a * lit; } img[o * 3] = Program.B(Program.ToSrgb(c.x)); img[o * 3 + 1] = Program.B(Program.ToSrgb(c.y)); img[o * 3 + 2] = Program.B(Program.ToSrgb(c.z)); });
        return img;
    }
    public static (V[] p, int[] tri, int[] id) Grid(RingRock r, int T, int M)
    {
        var p = new V[T * M]; var id = new int[T * M]; var tri = new int[T * M * 6]; for (int i = 0; i < T; i++) for (int j = 0; j < M; j++) { int o = i * M + j; id[o] = i * (RingRock.NT / T) * RingRock.NP + j * (RingRock.NP / M); p[o] = r.P[id[o]]; int a = ((i + 1) % T) * M + j, b = ((i + 1) % T) * M + (j + 1) % M, c = i * M + (j + 1) % M, k = o * 6; tri[k] = o; tri[k + 1] = a; tri[k + 2] = b; tri[k + 3] = o; tri[k + 4] = b; tri[k + 5] = c; }
        return (p, tri, id);
    }
    public static readonly (string n, V r, V u)[] Sides = { ("front", new V(1, 0, 0), new V(0, 1, 0)), ("back", new V(-1, 0, 0), new V(0, 1, 0)), ("three", new V(0.77f, 0, -0.64f).Norm, new V(-0.22f, 0.94f, -0.265f)), ("side", new V(0.1f, 0, -0.995f).Norm, new V(0, 1, 0)) };
    public static void Rock(RingRock r, string dir)
    {
        var (p, tri, id) = Grid(r, 3072, 512); foreach (var (n, rt, u0) in Sides) { V up = (u0 - rt * V.Dot(u0, rt)).Norm; Program.Png(Path.Combine(dir, "hi_" + n + ".png"), 1080, 1024, Draw(1080, 1024, RingRock.Unit, rt, up, (rt * r.Light.x + up * r.Light.y + V.Cross(rt, up) * r.Light.z).Norm, p, tri, (t, a, b, c) => { V N(V[] s) => s[id[tri[t * 3]]] * a + s[id[tri[t * 3 + 1]]] * b + s[id[tri[t * 3 + 2]]] * c; float ao = r.Ao[id[tri[t * 3]]]; return (N(r.N).Norm, N(r.Col) * (0.3f + 0.7f * ao)); })); }
    }
}

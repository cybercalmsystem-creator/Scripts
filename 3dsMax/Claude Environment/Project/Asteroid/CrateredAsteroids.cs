// Cratered asteroids: mesh (quads, OBJ), colour map and normal map (OpenGL, Y+), preview picture.
// Usage: CrateredAsteroids <out folder> <first> <last> [texture size 2048] [mesh cells per cube side 80] [preview only: 1]
// Number 0 is the asteroid of the reference picture, 1..30 are the variations. Same number = same asteroid.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading.Tasks;

struct V
{
    public float x, y, z;
    public V(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
    public static V operator +(V a, V b) => new V(a.x + b.x, a.y + b.y, a.z + b.z);
    public static V operator -(V a, V b) => new V(a.x - b.x, a.y - b.y, a.z - b.z);
    public static V operator *(V a, float k) => new V(a.x * k, a.y * k, a.z * k);
    public static float Dot(V a, V b) => a.x * b.x + a.y * b.y + a.z * b.z;
    public static V Cross(V a, V b) => new V(a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x);
    public float Len => MathF.Sqrt(x * x + y * y + z * z);
    public V Norm { get { float l = Len; return l > 1e-12f ? this * (1f / l) : new V(0, 0, 1); } }
}

class Crater { public V c, a, b; public float r, depth, rim, power, dark, sx, sy; }

class Look
{
    public string kind = "round";
    public float ax = 1, ay = 1, az = 1;            // proportions
    public float lumps = 0.10f, lumpFreq = 1.1f;    // large bumps
    public int planes = 16; public float cut = 0.13f;   // flat broken sides
    public float waist = 0;                          // two lobes grown together
    public float bite = 0;                           // a large piece broken off
    public int big = 7, mid = 34, small = 190, tiny = 700;
    public float bigMin = 0.16f, bigMax = 0.30f, deep = 1f;
    public float rough = 1f, ridges = 1f;
    public bool keepFront;                          // the front already has the craters of the picture
    public float[] tint = { 0.66f, 0.61f, 0.53f }; public float dark = 0.80f, patches = 0.16f;
    public float size = 500;                         // radius, scene units
}

class Asteroid
{
    public readonly Look L; readonly Random rnd; readonly V off; readonly List<Crater> craters = new List<Crater>(); readonly List<(V n, float o)> planes = new List<(V, float)>();
    const int Bin = 24; readonly int[][] bins = new int[6 * Bin * Bin][];
    V biteN; float biteO;

    public Asteroid(Look look, int seed, List<Crater> given)
    {
        L = look; rnd = new Random(seed * 7919 + 13); off = new V(F(0, 90), F(0, 90), F(0, 90));
        for (int i = 0; i < L.planes; i++) planes.Add((Dir(), 1f - F(0.15f, 1f) * L.cut));
        biteN = Dir(); biteO = 1f - L.bite;
        if (given != null) craters.AddRange(given);
        Scatter(L.big, L.bigMin, L.bigMax, 0.80f, 1.5f); Scatter(L.mid, 0.055f, 0.13f, 0.85f, 1.9f); Scatter(L.small, 0.020f, 0.050f, 0.75f, 2.2f); Scatter(L.tiny, 0.008f, 0.019f, 0.65f, 2f);
        craters.Sort((p, q) => q.r.CompareTo(p.r));
        var lists = new List<int>[bins.Length]; for (int i = 0; i < lists.Length; i++) lists[i] = new List<int>();
        for (int f = 0; f < 6; f++) for (int j = 0; j < Bin; j++) for (int i = 0; i < Bin; i++)
        {
            V d = Cube.Dir(f, (i + 0.5f) / Bin * 2 - 1, (j + 0.5f) / Bin * 2 - 1); var l = lists[(f * Bin + j) * Bin + i];
            for (int k = 0; k < craters.Count; k++) if ((craters[k].c - d).Len < craters[k].r * 2.5f + 0.13f) l.Add(k);
        }
        for (int i = 0; i < bins.Length; i++) bins[i] = lists[i].ToArray();
    }

    float F(float a, float b) => a + (b - a) * (float)rnd.NextDouble();
    V Dir() { while (true) { var v = new V(F(-1, 1), F(-1, 1), F(-1, 1)); float l = v.Len; if (l > 0.1f && l < 1) return v * (1 / l); } }

    void Scatter(int n, float r0, float r1, float depth, float law)
    {
        for (int i = 0; i < n; i++)
            for (int tries = 0; tries < 30; tries++)
            {
                float r = r0 + (r1 - r0) * MathF.Pow((float)rnd.NextDouble(), law); V c = Dir(); bool ok = !(L.keepFront && r > 0.05f && c.z > -0.05f);
                foreach (var o in craters) if (o.r > r * 0.45f && (o.c - c).Len < (o.r > r * 2.5f ? MathF.Abs(o.r) * (F(0, 1) < 0.72f ? 1.12f : 0f) : (o.r + r) * 0.93f)) { ok = false; break; }
                if (!ok) continue;
                craters.Add(Make(c, r, F(0.75f, 1.2f) * depth, F(0.8f, 1f), F(0, 6.28f))); break;
            }
    }

    public static Crater Make(V c, float r, float depth, float aspect, float turn)
    {
        V a = V.Cross(MathF.Abs(c.y) < 0.9f ? new V(0, 1, 0) : new V(1, 0, 0), c).Norm, b = V.Cross(c, a); float cs = MathF.Cos(turn), sn = MathF.Sin(turn);
        return new Crater { c = c, a = a * cs + b * sn, b = b * cs - a * sn, r = r, depth = depth, rim = 0.16f, power = 2.6f, dark = 1, sx = 1, sy = 1 / aspect };
    }

    static float Hash(int x, int y, int z, V g)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + z * 1274126177); h = (h ^ (h >> 13)) * 1274126177u; h ^= h >> 16;
            float u = (h & 7) < 4 ? g.x : g.y, v = (h & 7) < 4 ? g.y : ((h & 7) == 4 || (h & 7) == 6) ? g.x : g.z; uint k = h & 15;
            u = k < 8 ? g.x : g.y; v = k < 4 ? g.y : (k == 12 || k == 14) ? g.x : g.z;
            return ((k & 1) == 0 ? u : -u) + ((k & 2) == 0 ? v : -v);
        }
    }
    public static float Noise(V p)
    {
        float fx = MathF.Floor(p.x), fy = MathF.Floor(p.y), fz = MathF.Floor(p.z); int X = (int)fx, Y = (int)fy, Z = (int)fz; float x = p.x - fx, y = p.y - fy, z = p.z - fz;
        float u = x * x * x * (x * (x * 6 - 15) + 10), v = y * y * y * (y * (y * 6 - 15) + 10), w = z * z * z * (z * (z * 6 - 15) + 10);
        float L(float a, float b, float t) => a + (b - a) * t;
        float a0 = L(Hash(X, Y, Z, new V(x, y, z)), Hash(X + 1, Y, Z, new V(x - 1, y, z)), u), a1 = L(Hash(X, Y + 1, Z, new V(x, y - 1, z)), Hash(X + 1, Y + 1, Z, new V(x - 1, y - 1, z)), u);
        float b0 = L(Hash(X, Y, Z + 1, new V(x, y, z - 1)), Hash(X + 1, Y, Z + 1, new V(x - 1, y, z - 1)), u), b1 = L(Hash(X, Y + 1, Z + 1, new V(x, y - 1, z - 1)), Hash(X + 1, Y + 1, Z + 1, new V(x - 1, y - 1, z - 1)), u);
        return L(L(a0, a1, v), L(b0, b1, v), w);
    }
    static float SMin(float a, float b, float k) { float h = MathF.Max(k - MathF.Abs(a - b), 0) / k; return MathF.Min(a, b) - h * h * k * 0.25f; }
    static float Smooth(float a, float b, float t) { t = Math.Clamp((t - a) / (b - a), 0, 1); return t * t * (3 - 2 * t); }

    // radius in direction d; cell > 0: only what a mesh with cells of this size can show. pit: 0..1 how deep in a crater, dust: fine grain
    public float Radius(V d, float cell, out float pit, out float grain)
    {
        // the body
        var e = new V(d.x / L.ax, d.y / L.ay, d.z / L.az); float r = 1f / e.Len;
        V p = d * r + off;
        float lump = Noise(p * L.lumpFreq) + 0.5f * Noise(p * (L.lumpFreq * 2.1f) + new V(7, 3, 1));
        r *= 1 + lump * L.lumps;
        if (L.waist > 0) r *= 1 - L.waist * MathF.Exp(-d.x * d.x * 9f) + L.waist * 0.25f * d.x * d.x;
        V wob = new V(Noise(p * 3.1f), Noise(p * 3.1f + new V(31, 0, 0)), Noise(p * 3.1f + new V(0, 57, 0)));
        V dw = (d + wob * 0.05f).Norm;
        foreach (var q in planes) { float k = V.Dot(dw, q.n); if (k > 0.35f) r = SMin(r, q.o * (L.kind == "round" ? 1f : 1f / new V(q.n.x / L.ax, q.n.y / L.ay, q.n.z / L.az).Len) / k, 0.05f); }
        if (L.bite > 0) { float k = V.Dot(dw, biteN); if (k > 0.2f) r = SMin(r, biteO / k + 0.05f * Noise(p * 5f), 0.04f); }

        // the craters, large to small, with ragged outlines
        V n1 = new V(Noise(p * 7f), Noise(p * 7f + new V(13, 0, 0)), Noise(p * 7f + new V(0, 17, 0))), n2 = new V(Noise(p * 24f), Noise(p * 24f + new V(13, 0, 0)), Noise(p * 24f + new V(0, 17, 0)));
        Cube.Face(d, out int f, out float s, out float t); int bi = Math.Clamp((int)((s + 1) * 0.5f * Bin), 0, Bin - 1), bj = Math.Clamp((int)((t + 1) * 0.5f * Bin), 0, Bin - 1);
        float hole = 0, rim = 0; pit = 0;
        foreach (int i in bins[(f * Bin + bj) * Bin + bi])
        {
            var c = craters[i]; if (c.r < cell * 1.8f) break;
            V q = d + n1 * (MathF.Min(c.r, 0.2f) * 0.16f) + n2 * (MathF.Min(c.r, 0.12f) * 0.10f) - c.c;
            float x = V.Dot(q, c.a) * c.sx, y = V.Dot(q, c.b) * c.sy, dist = MathF.Sqrt(x * x + y * y) / c.r;
            if (dist > 2.3f || V.Dot(d, c.c) < 0) continue;
            float keep = 1 - 0.75f * Smooth(0.1f, 0.7f, pit) * 0.6f;       // new craters are shallower on the floor of an old one
            if (dist < 1)
            {
                float b = MathF.Pow(dist, c.power), dep = c.depth * c.r * (1 - b) * L.deep * keep;
                hole = MathF.Max(hole, dep) + 0.4f * MathF.Min(hole, dep); rim += c.rim * c.r * b * keep; pit = MathF.Max(pit, Smooth(1.02f, 0.72f, dist) * Math.Clamp(0.55f + c.r * 6f, 0.6f, 1f));
            }
            else rim += c.rim * c.r * MathF.Exp(-(dist - 1) * 3.2f) * (1 - Smooth(1.7f, 2.3f, dist)) * keep;
        }
        r += rim - hole;

        // the rock itself: sharp creases and grain, running round the craters
        V pp = p + n1 * 0.05f; float sum = 0, amp = 0.030f * L.rough, fr = 4.2f, sig = 1; grain = 0;
        float max = cell > 0 ? 0.45f / cell : 1e9f; int oct = 0;
        for (; fr < 260f; fr *= 1.93f, amp *= 0.56f, oct++)
        {
            float fade = 1; if (fr > max * 0.5f) { fade = Math.Clamp(2 - fr / (max * 0.5f), 0, 1); if (fade <= 0) break; }
            float n = Noise(pp * fr + new V(oct * 11.3f, oct * 5.7f, oct * 3.1f)), rg = 1 - MathF.Min(1, MathF.Abs(n) * 2.1f); rg = rg * rg;
            float w = 0.55f * L.ridges; float o = (n * (1 - w) + (rg - 0.42f) * w) * sig;
            sum += o * amp * fade; sig = Math.Clamp(0.55f + rg * 0.9f, 0.5f, 1.3f); if (oct >= 3) grain += n * 0.5f;
        }
        float soft = 1 - 0.55f * Smooth(0.5f, 1f, pit);
        return r + sum * soft;
    }

    // colour in linear light
    public V Colour(V d, float r, float pit, float grain, float slope)
    {
        V p = d * 1.0f + off; float big = Noise(p * 2.3f) + 0.5f * Noise(p * 5.1f), spots = Noise(p * 17f) * 0.5f + Noise(p * 41f) * 0.35f;
        float k = 1 + L.patches * big + 0.13f * spots + 0.10f * grain;
        k *= 1 - L.dark * pit; k *= 1 - 0.30f * Smooth(0.55f, 1.3f, slope);
        float warm = 1 + 0.05f * Noise(p * 3.7f);
        return new V(Math.Clamp(L.tint[0] * k * warm, 0.012f, 0.95f), Math.Clamp(L.tint[1] * k, 0.012f, 0.95f), Math.Clamp(L.tint[2] * k / warm, 0.011f, 0.95f));
    }
}

static class Cube
{
    // side f: normal, right, up; right x up = normal
    static readonly V[] N = { new V(0, 0, 1), new V(1, 0, 0), new V(0, 0, -1), new V(-1, 0, 0), new V(0, 1, 0), new V(0, -1, 0) };
    static readonly V[] A = { new V(1, 0, 0), new V(0, 0, -1), new V(-1, 0, 0), new V(0, 0, 1), new V(1, 0, 0), new V(1, 0, 0) };
    static readonly V[] B = { new V(0, 1, 0), new V(0, 1, 0), new V(0, 1, 0), new V(0, 1, 0), new V(0, 0, -1), new V(0, 0, 1) };
    const float Q = MathF.PI / 4;
    public static V Dir(int f, float s, float t) => (N[f] + A[f] * MathF.Tan(s * Q) + B[f] * MathF.Tan(t * Q)).Norm;
    public static void Face(V d, out int f, out float s, out float t)
    {
        float x = MathF.Abs(d.x), y = MathF.Abs(d.y), z = MathF.Abs(d.z);
        f = z >= x && z >= y ? (d.z > 0 ? 0 : 2) : x >= y ? (d.x > 0 ? 1 : 3) : (d.y > 0 ? 4 : 5);
        float k = 1 / V.Dot(d, N[f]); s = MathF.Atan(V.Dot(d, A[f]) * k) / Q; t = MathF.Atan(V.Dot(d, B[f]) * k) / Q;
    }
}

class Baked
{
    // the six sides lie in the picture 3 x 2, with a border of Gut points around each that repeats the neighbour
    public int T, CW, CH; public const int Gut = 10; public float[] R; public V[] Col, Pos;
    public Baked(Asteroid a, int size)
    {
        T = size; CW = T / 3; CH = T / 2; R = new float[6 * CW * CH]; Col = new V[R.Length]; Pos = new V[R.Length]; var pit = new float[R.Length]; var gr = new float[R.Length];
        Parallel.For(0, 6 * CH, row =>
        {
            int f = row / CH, j = row % CH;
            for (int i = 0; i < CW; i++) { V d = Dir(f, i, j); int k = row * CW + i; R[k] = a.Radius(d, 0, out pit[k], out gr[k]); Pos[k] = d * R[k]; }
        });
        Parallel.For(0, 6 * CH, row =>
        {
            int f = row / CH, j = row % CH;
            for (int i = 0; i < CW; i++) { int k = row * CW + i; V d = Dir(f, i, j), n = NormalAt(f, i, j); float c = V.Dot(n, d); Col[k] = a.Colour(d, R[k], pit[k], gr[k], c > 0.05f ? MathF.Sqrt(MathF.Max(0, 1 - c * c)) / c : 9); }
        });
    }
    public float S(int i) => ((i + 0.5f - Gut) / (CW - 2 * Gut)) * 2 - 1;
    public float Tt(int j) => ((j + 0.5f - Gut) / (CH - 2 * Gut)) * 2 - 1;       // j up
    V Dir(int f, int i, int j) => Cube.Dir(f, S(i), Tt(j));
    int K(int f, int i, int j) => (f * CH + j) * CW + i;
    public V NormalAt(int f, int i, int j)
    {
        int i0 = Math.Max(0, i - 1), i1 = Math.Min(CW - 1, i + 1), j0 = Math.Max(0, j - 1), j1 = Math.Min(CH - 1, j + 1);
        return V.Cross(Pos[K(f, i1, j)] - Pos[K(f, i0, j)], Pos[K(f, i, j1)] - Pos[K(f, i, j0)]).Norm;
    }
    void At(V d, out int k, out float x, out float y)
    {
        Cube.Face(d, out int f, out float s, out float t); x = (s + 1) * 0.5f * (CW - 2 * Gut) + Gut - 0.5f; y = (t + 1) * 0.5f * (CH - 2 * Gut) + Gut - 0.5f;
        int i = Math.Clamp((int)x, 0, CW - 2), j = Math.Clamp((int)y, 0, CH - 2); x -= i; y -= j; k = K(f, i, j);
    }
    public float Rad(V d) { At(d, out int k, out float x, out float y); return (R[k] * (1 - x) + R[k + 1] * x) * (1 - y) + (R[k + CW] * (1 - x) + R[k + CW + 1] * x) * y; }
    public V Colour(V d) { At(d, out int k, out float x, out float y); return (Col[k] * (1 - x) + Col[k + 1] * x) * (1 - y) + (Col[k + CW] * (1 - x) + Col[k + CW + 1] * x) * y; }
}

static class Program
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    static V Px(float x, float y) { float a = (x - 205) / 180f, b = (197 - y) / 180f, q = a * a + b * b; if (q > 0.97f) { float k = MathF.Sqrt(0.97f / q); a *= k; b *= k; q = 0.97f; } return new V(a, b, MathF.Sqrt(1 - q)); }
    internal static List<Crater> Reference()
    {
        // the craters of the picture: place and half axes in its pixels, turn in degrees
        var t = new float[,] { { 190, 123, 35, 29, 0 }, { 208, 186, 47, 31, -8 }, { 317, 127, 34, 31, 60 }, { 301, 255, 28, 25, 90 }, { 262, 229, 19, 14, 80 }, { 305, 306, 24, 17, 40 }, { 247, 321, 21, 16, 10 }, { 247, 278, 15, 13, 90 },
            { 101, 148, 17, 14, 80 }, { 106, 102, 12, 9, 0 }, { 215, 92, 11, 10, 0 }, { 210, 43, 16, 8, 0 }, { 245, 150, 9, 12, 0 }, { 222, 277, 10, 12, 0 }, { 200, 248, 9, 11, 0 }, { 366, 146, 9, 11, 0 }, { 272, 69, 9, 6, 0 }, { 128, 92, 11, 8, 20 },
            { 246, 111, 7, 6, 0 }, { 145, 216, 7, 6, 0 }, { 111, 172, 8, 6, 0 }, { 314, 197, 8, 9, 0 }, { 346, 212, 7, 8, 0 }, { 356, 257, 9, 6, 70 }, { 150, 130, 9, 6, 0 }, { 282, 168, 6, 6, 0 }, { 134, 180, 7, 5, 0 }, { 95, 181, 5, 5, 0 }, { 339, 178, 5, 5, 0 }, { 176, 60, 8, 5, 10 }, { 145, 62, 7, 4, 10 }, { 250, 68, 6, 4, 0 }, { 330, 285, 8, 6, 40 }, { 290, 205, 5, 6, 0 }, { 60, 200, 16, 14, 0 }, { 95, 262, 24, 19, 30 }, { 160, 300, 20, 16, 0 }, { 75, 300, 14, 12, 0 }, { 188, 337, 14, 9, 0 } };
        var l = new List<Crater>();
        for (int i = 0; i < t.GetLength(0); i++)
        {
            V c = Px(t[i, 0], t[i, 1]); float a = MathF.Max(t[i, 2], t[i, 3]) / 180f, b = MathF.Min(t[i, 2], t[i, 3]) / 180f; bool tall = t[i, 3] > t[i, 2];
            V ax = (new V(1, 0, 0) - c * c.x).Norm, bx = V.Cross(c, ax); float g = t[i, 4] * MathF.PI / 180 + (tall ? MathF.PI / 2 : 0), cs = MathF.Cos(g), sn = MathF.Sin(g);
            l.Add(new Crater { c = c, a = ax * cs + bx * sn, b = bx * cs - ax * sn, r = a, depth = a > 0.12f ? 0.95f : 1.0f, rim = a > 0.12f ? 0.15f : 0.17f, power = 3.0f, dark = 1, sx = 1, sy = Math.Clamp(a / b, 1, 1.7f) });
        }
        return l;
    }

    static readonly float[][] Tints = { new[] { 0.50f, 0.445f, 0.37f }, new[] { 0.42f, 0.41f, 0.39f }, new[] { 0.34f, 0.30f, 0.26f }, new[] { 0.44f, 0.34f, 0.25f }, new[] { 0.20f, 0.195f, 0.20f }, new[] { 0.54f, 0.51f, 0.46f }, new[] { 0.40f, 0.285f, 0.215f }, new[] { 0.36f, 0.375f, 0.40f } };

    internal static Look Variation(int n)
    {
        if (n == 0) return new Look { keepFront = true, size = 1100, ax = 0.99f, ay = 1.04f, az = 0.98f, planes = 13, cut = 0.17f, lumps = 0.11f, lumpFreq = 1.25f, big = 6, mid = 40, small = 420, tiny = 1500, deep = 1.25f, dark = 0.93f, rough = 1.25f, ridges = 1.15f, tint = new[] { 0.50f, 0.445f, 0.37f } };
        string[] kinds = { "round", "potato", "faceted", "lobes", "broken", "flat", "porous", "long", "smooth", "ragged" };
        var r = new Random(n * 104729 + 5); float F(float a, float b) => a + (b - a) * (float)r.NextDouble();
        var l = new Look { kind = kinds[(n - 1) % 10], tint = Tints[(n * 3 + (n - 1) / 10) % Tints.Length], patches = F(0.10f, 0.26f), dark = F(0.84f, 0.93f), deep = 1.2f, size = F(330, 620), lumpFreq = F(0.9f, 1.4f), lumps = F(0.07f, 0.13f), planes = r.Next(11, 20), cut = F(0.08f, 0.16f), big = r.Next(9, 14), bigMin = 0.17f, bigMax = 0.29f, mid = r.Next(36, 58), small = r.Next(280, 440), tiny = r.Next(1000, 1500), rough = F(1.0f, 1.3f), ridges = F(0.7f, 1.2f) };
        switch (l.kind)
        {
            case "round": l.ax = F(0.96f, 1.05f); l.ay = F(0.94f, 1.02f); l.bigMax = F(0.26f, 0.36f); break;
            case "potato": l.ax = F(1.22f, 1.38f); l.ay = F(0.84f, 0.95f); l.az = F(0.86f, 0.98f); l.lumps = F(0.12f, 0.17f); break;
            case "faceted": l.planes = r.Next(9, 13); l.cut = F(0.24f, 0.32f); l.ax = F(1.0f, 1.15f); l.az = F(0.88f, 1f); l.big = r.Next(5, 8); l.mid = r.Next(24, 36); l.small = r.Next(200, 300); break;
            case "lobes": l.ax = F(1.42f, 1.60f); l.ay = F(0.86f, 0.98f); l.az = F(0.84f, 0.95f); l.waist = F(0.24f, 0.36f); l.cut = 0.07f; break;
            case "broken": l.bite = F(0.32f, 0.48f); l.cut = F(0.14f, 0.22f); l.ax = F(1.0f, 1.18f); break;
            case "flat": l.ay = F(0.58f, 0.70f); l.ax = F(1.05f, 1.2f); l.az = F(1.0f, 1.12f); break;
            case "porous": l.big = r.Next(14, 19); l.mid = r.Next(70, 95); l.small = r.Next(420, 560); l.bigMin = 0.14f; l.bigMax = 0.24f; l.deep = 1.3f; break;
            case "long": l.ax = F(1.65f, 1.95f); l.ay = F(0.72f, 0.84f); l.az = F(0.72f, 0.86f); l.lumps = F(0.12f, 0.17f); l.bigMax = 0.24f; break;
            case "smooth": l.big = r.Next(7, 10); l.mid = r.Next(24, 34); l.small = r.Next(170, 240); l.tiny = 800; l.rough = F(0.75f, 0.9f); l.ridges = 0.6f; l.bigMin = 0.22f; l.bigMax = 0.38f; l.deep = 0.8f; break;
            case "ragged": l.rough = F(1.7f, 2.1f); l.ridges = 1.35f; l.lumps = F(0.15f, 0.2f); l.cut = F(0.18f, 0.24f); l.big = r.Next(7, 11); break;
        }
        return l;
    }

    internal static float ToSrgb(float x) => x <= 0.0031308f ? x * 12.92f : 1.055f * MathF.Pow(x, 1 / 2.4f) - 0.055f;
    internal static byte B(float x) => (byte)Math.Clamp((int)(x * 255 + 0.5f), 0, 255);

    internal static void Png(string path, int w, int h, byte[] rgb)
    {
        using var fs = File.Create(path); fs.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
        uint[] tab = new uint[256]; for (uint i = 0; i < 256; i++) { uint c = i; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1; tab[i] = c; }
        void Chunk(string type, byte[] data) { var t = Encoding.ASCII.GetBytes(type); void Be(uint v) => fs.Write(new[] { (byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v }); Be((uint)data.Length); uint c = ~0u; foreach (var b in t) c = tab[(c ^ b) & 255] ^ (c >> 8); foreach (var b in data) c = tab[(c ^ b) & 255] ^ (c >> 8); fs.Write(t); fs.Write(data); Be(~c); }
        Chunk("IHDR", new byte[] { (byte)(w >> 24), (byte)(w >> 16), (byte)(w >> 8), (byte)w, (byte)(h >> 24), (byte)(h >> 16), (byte)(h >> 8), (byte)h, 8, 2, 0, 0, 0 });
        var raw = new byte[h * (w * 3 + 1)];
        Parallel.For(0, h, y => { int o = y * (w * 3 + 1); raw[o] = (byte)(y > 0 ? 2 : 0); for (int i = 0; i < w * 3; i++) raw[o + 1 + i] = (byte)(rgb[y * w * 3 + i] - (y > 0 ? rgb[(y - 1) * w * 3 + i] : 0)); });
        using var ms = new MemoryStream(); using (var z = new ZLibStream(ms, CompressionLevel.Optimal, true)) z.Write(raw); Chunk("IDAT", ms.ToArray()); Chunk("IEND", Array.Empty<byte>());
    }

    // a picture of the finished surface, lit like the reference
    static void Preview(Baked b, string path, int size, float half, V light)
    {
        light = light.Norm; float top = 0; foreach (var r in b.R) top = MathF.Max(top, r); var img = new byte[size * size * 3];
        Parallel.For(0, size, py =>
        {
            for (int px = 0; px < size; px++)
            {
                float x = ((px + 0.5f) / size * 2 - 1) * half, y = (1 - (py + 0.5f) / size * 2) * half; var acc = new V(0.004f, 0.003f, 0.003f);
                if (x * x + y * y < top * top)
                {
                    float z = MathF.Sqrt(top * top - x * x - y * y); V p = default; bool hit = false;
                    for (int s = 0; s < 3000 && z > -top; s++) { p = new V(x, y, z); float f = p.Len; f -= f > 1e-3f ? b.Rad(p * (1 / f)) : 0; if (f < 0.0008f) { hit = true; break; } z -= MathF.Max(0.0006f, f * 0.22f); }
                    if (hit)
                    {
                        V d = p.Norm, a = V.Cross(d, MathF.Abs(d.y) < 0.9f ? new V(0, 1, 0) : new V(1, 0, 0)).Norm, c = V.Cross(d, a); const float e = 0.0022f;
                        V At(V q) { q = q.Norm; return q * b.Rad(q); }
                        V n = V.Cross(At(d + a * e) - At(d - a * e), At(d + c * e) - At(d - c * e)).Norm; if (V.Dot(n, d) < 0) n = n * -1;
                        float lit = MathF.Max(0, V.Dot(n, light));
                        if (lit > 0) { float t = 0.006f, sh = 1; for (int s = 0; s < 260 && t < 1.6f; s++) { V q = p + n * 0.003f + light * t; float l = q.Len; if (l > top) break; float f = l - b.Rad(q * (1 / l)); if (f < 0) { sh = 0; break; } sh = MathF.Min(sh, 60 * f / t + 0.15f); t += MathF.Max(0.003f, f * 0.4f); } lit *= MathF.Min(1, sh); }
                        V k = b.Colour(d); float amb = 0.016f + 0.016f * MathF.Max(0, n.y); acc = new V(k.x * (lit * 2.0f + amb), k.y * (lit * 1.9f + amb), k.z * (lit * 1.75f + amb));
                    }
                }
                int o = (py * size + px) * 3; img[o] = B(ToSrgb(1 - MathF.Exp(-acc.x * 1.25f))); img[o + 1] = B(ToSrgb(1 - MathF.Exp(-acc.y * 1.25f))); img[o + 2] = B(ToSrgb(1 - MathF.Exp(-acc.z * 1.25f)));
            }
        });
        Png(path, size, size, img);
    }

    static void Export(Asteroid a, Baked b, string dir, string name, int N)
    {
        // the mesh: a cube blown up to a ball, quads only, welded at the edges
        float cell = MathF.PI / 2 / N; int M = N + 1; var id = new int[6 * M * M]; var pos = new List<V>(); var map = new Dictionary<(int, int, int), int>();
        for (int f = 0; f < 6; f++) for (int j = 0; j < M; j++) for (int i = 0; i < M; i++)
        {
            V d = Cube.Dir(f, i * 2f / N - 1, j * 2f / N - 1); var key = ((int)MathF.Round(d.x * 20000), (int)MathF.Round(d.y * 20000), (int)MathF.Round(d.z * 20000));
            if (!map.TryGetValue(key, out int v)) { v = pos.Count; map[key] = v; pos.Add(d); } id[(f * M + j) * M + i] = v;
        }
        var P = new V[pos.Count]; Parallel.For(0, P.Length, i => P[i] = pos[i] * a.Radius(pos[i], cell, out _, out _));
        var nrm = new V[P.Length];
        for (int f = 0; f < 6; f++) for (int j = 0; j < N; j++) for (int i = 0; i < N; i++)
        {
            int o = (f * M + j) * M + i; int p0 = id[o], p1 = id[o + 1], p2 = id[o + 1 + M], p3 = id[o + M]; V n = V.Cross(P[p2] - P[p0], P[p3] - P[p1]);
            nrm[p0] += n; nrm[p1] += n; nrm[p2] += n; nrm[p3] += n;
        }
        for (int i = 0; i < nrm.Length; i++) nrm[i] = nrm[i].Norm;

        var sb = new StringBuilder(); float U(int f, float s) => ((f % 3) * b.CW + Baked.Gut + (s + 1) * 0.5f * (b.CW - 2 * Baked.Gut)) / b.T; float Vv(int f, float t) => ((f / 3) * b.CH + Baked.Gut + (t + 1) * 0.5f * (b.CH - 2 * Baked.Gut)) / b.T;
        sb.Append("mtllib ").Append(name).Append(".mtl\ng ").Append(name).Append('\n');
        foreach (var p in P) { V q = p * a.L.size; sb.Append("v ").Append(q.x.ToString("F3", Inv)).Append(' ').Append(q.y.ToString("F3", Inv)).Append(' ').Append(q.z.ToString("F3", Inv)).Append('\n'); }
        for (int f = 0; f < 6; f++) for (int j = 0; j < M; j++) for (int i = 0; i < M; i++) sb.Append("vt ").Append(U(f, i * 2f / N - 1).ToString("F6", Inv)).Append(' ').Append(Vv(f, j * 2f / N - 1).ToString("F6", Inv)).Append('\n');
        sb.Append("usemtl ").Append(name).Append("\ns 1\n");
        for (int f = 0; f < 6; f++) for (int j = 0; j < N; j++) for (int i = 0; i < N; i++) { int o = (f * M + j) * M + i; sb.Append('f'); foreach (int k in new[] { o, o + 1, o + 1 + M, o + M }) sb.Append(' ').Append(id[k] + 1).Append('/').Append(k + 1); sb.Append('\n'); }
        File.WriteAllText(Path.Combine(dir, name + ".obj"), sb.ToString());
        File.WriteAllText(Path.Combine(dir, name + ".mtl"), $"newmtl {name}\nKd 1 1 1\nmap_Kd {name}_albedo.png\n");

        // the maps
        int T = b.T; var alb = new byte[T * T * 3]; var nm = new byte[T * T * 3];
        for (int i = 0; i < T * T; i++) { nm[i * 3] = nm[i * 3 + 1] = 128; nm[i * 3 + 2] = 255; alb[i * 3] = 128; alb[i * 3 + 1] = 122; alb[i * 3 + 2] = 112; }
        Parallel.For(0, 6 * b.CH, row =>
        {
            int f = row / b.CH, j = row % b.CH;
            for (int i = 0; i < b.CW; i++)
            {
                float gx = Math.Clamp((b.S(i) + 1) * 0.5f * N, 0, N - 0.0001f), gy = Math.Clamp((b.Tt(j) + 1) * 0.5f * N, 0, N - 0.0001f); int cx = (int)gx, cy = (int)gy; gx -= cx; gy -= cy; int o = (f * M + cy) * M + cx;
                int p0 = id[o], p1 = id[o + 1], p2 = id[o + 1 + M], p3 = id[o + M];
                V n = ((nrm[p0] * (1 - gx) + nrm[p1] * gx) * (1 - gy) + (nrm[p3] * (1 - gx) + nrm[p2] * gx) * gy).Norm;
                V du = (P[p1] - P[p0]) * (1 - gy) + (P[p2] - P[p3]) * gy; V t = (du - n * V.Dot(du, n)).Norm, bt = V.Cross(n, t), h = b.NormalAt(f, i, j);
                float x = V.Dot(h, t), y = V.Dot(h, bt), z = MathF.Max(0.05f, V.Dot(h, n)); float l = 1 / MathF.Sqrt(x * x + y * y + z * z);
                int py = T - 1 - ((f / 3) * b.CH + j), q = (py * T + (f % 3) * b.CW + i) * 3; nm[q] = B(x * l * 0.5f + 0.5f); nm[q + 1] = B(y * l * 0.5f + 0.5f); nm[q + 2] = B(z * l * 0.5f + 0.5f);
                V c = b.Col[row * b.CW + i]; alb[q] = B(ToSrgb(c.x)); alb[q + 1] = B(ToSrgb(c.y)); alb[q + 2] = B(ToSrgb(c.z));
            }
        });
        Png(Path.Combine(dir, name + "_albedo.png"), T, T, alb); Png(Path.Combine(dir, name + "_normal.png"), T, T, nm);
        Console.Write($" {P.Length} points, {6 * N * N} quads;");
    }

    static void Main(string[] a)
    {
        string dir = a[0]; int first = int.Parse(a[1]), last = int.Parse(a[2]), tex = a.Length > 3 ? int.Parse(a[3]) : 2048, cells = a.Length > 4 ? int.Parse(a[4]) : 80; bool only = a.Length > 5 && a[5] == "1";
        Directory.CreateDirectory(Path.Combine(dir, "preview"));
        for (int n = first; n <= last; n++)
        {
            var w = System.Diagnostics.Stopwatch.StartNew(); var look = Variation(n); string name = n == 0 ? "asteroid_main" : $"asteroid_{n:00}";
            var ast = new Asteroid(look, n + 1, n == 0 ? Reference() : null); var b = new Baked(ast, tex);
            Console.Write($"{name} {look.kind}:"); if (!only) Export(ast, b, dir, name, cells);
            float top = 0; foreach (var r in b.R) top = MathF.Max(top, r);
            Preview(b, Path.Combine(dir, "preview", name + ".png"), n == 0 ? 900 : 480, MathF.Max(1.12f, top * 1.03f), n == 0 ? new V(0.66f, 0.56f, 0.44f) : new V(0.62f, 0.55f, 0.56f)); Console.WriteLine($" {w.ElapsedMilliseconds / 1000f:F1} s");
        }
    }
}

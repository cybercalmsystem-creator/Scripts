// A seamless picture of rock (1024 x 1024) as a relief and a colour: heights are found from its light and shade, the colour is freed of a part of them.
using System;
using System.IO;
using System.Threading.Tasks;

class RockTile
{
    public const int S = 1024; public readonly float[] H; public readonly V[] C; public static float Big = 2f; readonly float[] lum = new float[S * S];
    static float Lin(float g) => g <= 0.04045f ? g / 12.92f : MathF.Pow((g + 0.055f) / 1.055f, 2.4f);
    static float[] Soft(float[] a, int n, float sigma)
    {
        int r = (int)MathF.Ceiling(sigma * 2.5f); var g = new float[r * 2 + 1]; float s = 0; for (int i = -r; i <= r; i++) s += g[i + r] = MathF.Exp(-i * i / (2 * sigma * sigma)); var t = new float[n * n]; var o = new float[n * n]; int m = n - 1;
        Parallel.For(0, n, y => { for (int x = 0; x < n; x++) { float v = 0; for (int k = -r; k <= r; k++) v += g[k + r] * a[y * n + ((x + k) & m)]; t[y * n + x] = v / s; } }); Parallel.For(0, n, y => { for (int x = 0; x < n; x++) { float v = 0; for (int k = -r; k <= r; k++) v += g[k + r] * t[((y + k) & m) * n + x]; o[y * n + x] = v / s; } }); return o;
    }
    public RockTile(string file)
    {
        var b = File.ReadAllBytes(file); C = new V[S * S]; for (int y = 0; y < S; y++) for (int x = 0; x < S; x++) { int o = ((S - 1 - y) * S + x) * 3, k = y * S + x; C[k] = new V(Lin(b[o + 2] / 255f), Lin(b[o + 1] / 255f), Lin(b[o] / 255f)); lum[k] = C[k].x * 0.3f + C[k].y * 0.59f + C[k].z * 0.11f; }      // y up
        double seam = 0, inside = 0; for (int i = 0; i < S; i++) { seam += Math.Abs(lum[i * S] - lum[i * S + S - 1]) + Math.Abs(lum[i] - lum[(S - 1) * S + i]); inside += Math.Abs(lum[i * S + 300] - lum[i * S + 301]) + Math.Abs(lum[300 * S + i] - lum[301 * S + i]); } Console.WriteLine($"tile: step over the border {seam / inside:F2} of a step inside");
        // even light over the tile
        var wide = Soft(lum, S, 150); double mean = 0; foreach (float v in lum) mean += v; mean /= lum.Length; var want = new float[S * S]; for (int k = 0; k < want.Length; k++) want[k] = MathF.Pow(lum[k] / wide[k], 0.6f); want = Soft(want, S, 0.9f); var so = (float[])want.Clone(); Array.Sort(so); float p0 = so[(int)(so.Length * 0.02)], p1 = so[(int)(so.Length * 0.985)], md = so[so.Length / 2]; V L = new V(-0.38f, 0.62f, 0.69f).Norm;
        for (int k = 0; k < want.Length; k++) want[k] = Math.Clamp(L.z + (want[k] - md) / (p1 - p0) * 0.95f, 0.08f, 1f);
        float[] h = null; for (int n = 64; n <= S; n *= 2)
        {
            int f = S / n, m = n - 1; var w = new float[n * n]; for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) { float v = 0; for (int j = 0; j < f; j++) for (int i = 0; i < f; i++) v += want[(y * f + j) * S + x * f + i]; w[y * n + x] = v / (f * f); }
            var z = new float[n * n]; if (h != null) { int q = n / 2; for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) { float X = (x - 0.5f) / 2 + 0.0f, Y = (y - 0.5f) / 2; int i = (int)MathF.Floor(X), j = (int)MathF.Floor(Y); float a = X - i, c = Y - j; float G(int u, int t) => h[((t + q) & (q - 1)) * q + ((u + q) & (q - 1))]; z[y * n + x] = 2 * ((G(i, j) * (1 - a) + G(i + 1, j) * a) * (1 - c) + (G(i, j + 1) * (1 - a) + G(i + 1, j + 1) * a) * c); } }
            var m1 = new float[n * n]; var m2 = new float[n * n]; int steps = n <= 256 ? 400 : n == 512 ? 200 : 110; double err = 0;       // heights in cells of this size
            for (int s = 1; s <= steps; s++)
            {
                var ga = new float[n * n]; var gb = new float[n * n]; var er = new double[n];
                Parallel.For(0, n, y => { for (int x = 0; x < n; x++) { int o = y * n + x; float dx = z[y * n + ((x + 1) & m)] - z[o], dy = z[((y + 1) & m) * n + x] - z[o], l = 1 / MathF.Sqrt(dx * dx + dy * dy + 1), c = (-dx * L.x - dy * L.y + L.z) * l, e = c - w[o]; er[y] += e * e; ga[o] = 2 * e * l * (-L.x - c * dx * l); gb[o] = 2 * e * l * (-L.y - c * dy * l); } }); err = 0; foreach (double e in er) err += e;
                float lr = (n == 64 ? 0.08f : 0.05f) * (1 - 0.85f * s / steps), c1 = 1 - MathF.Pow(0.9f, s), c2 = 1 - MathF.Pow(0.99f, s); var zz = z; var nz = new float[n * n]; float flat = 0.0012f * (64f / n) * (64f / n);
                Parallel.For(0, n, y => { for (int x = 0; x < n; x++) { int o = y * n + x, l = y * n + ((x - 1) & m), r = y * n + ((x + 1) & m), d = ((y - 1) & m) * n + x, u = ((y + 1) & m) * n + x; float g = ga[l] - ga[o] + gb[d] - gb[o] + 0.05f * (4 * zz[o] - zz[l] - zz[r] - zz[d] - zz[u]) + flat * zz[o]; m1[o] = 0.9f * m1[o] + 0.1f * g; m2[o] = 0.99f * m2[o] + 0.01f * g * g; nz[o] = zz[o] - lr * m1[o] / c1 / (MathF.Sqrt(m2[o] / c2) + 1e-5f); } }); z = nz;
            }
            h = z; if (n == S) Console.WriteLine($"tile relief: shade off by {Math.Sqrt(err / (n * n)) * 100:F1}%");
        }
        // cracks are dark: a little of the brightness goes into the height
        var fl = Soft(lum, S, 6); var bw = Soft(h, S, 170); H = new float[S * S]; double sq = 0; for (int k = 0; k < H.Length; k++) { H[k] = h[k] - bw[k] + 14f * Math.Clamp(fl[k] / wide[k] - 1, -0.8f, 1.2f); sq += H[k] * H[k]; } float dev = (float)Math.Sqrt(sq / H.Length); for (int k = 0; k < H.Length; k++) { float v = H[k] / dev; H[k] = v / MathF.Sqrt(1 + v * v / 9f); } var big = Soft(H, S, 22); var low = Soft(H, S, 60); for (int k = 0; k < H.Length; k++) H[k] = H[k] - big[k] + (big[k] - low[k]) * Big + low[k] * Big * 1.3f;       // large chips stand out more than the grain Console.WriteLine($"tile heights: {dev:F1} points on average");
        for (int k = 0; k < C.Length; k++) { float sh = Math.Clamp(want[k] / L.z, 0.2f, 1.5f); C[k] = C[k] * (float)(1 / mean * MathF.Pow((float)mean / wide[k], 0.6f) / MathF.Pow(sh, 0.55f)); }      // average brightness about 1
    }
    static float Cub(float a, float b, float c, float d, float t) => b + 0.5f * t * (c - a + t * (2 * a - 5 * b + 4 * c - d + t * (3 * (b - c) + d - a)));
    public float Height(float u, float v) { u = (u - MathF.Floor(u)) * S - 0.5f; v = (v - MathF.Floor(v)) * S - 0.5f; int i = (int)MathF.Floor(u), j = (int)MathF.Floor(v); u -= i; v -= j; const int m = S - 1; float R(int y) { y = (y & m) * S; return Cub(H[y + ((i - 1) & m)], H[y + (i & m)], H[y + ((i + 1) & m)], H[y + ((i + 2) & m)], u); } return Cub(R(j - 1), R(j), R(j + 1), R(j + 2), v); }
    public V Colour(float u, float v) { u = (u - MathF.Floor(u)) * S - 0.5f; v = (v - MathF.Floor(v)) * S - 0.5f; int i = (int)MathF.Floor(u), j = (int)MathF.Floor(v); u -= i; v -= j; const int m = S - 1; int a = (j & m) * S, b = ((j + 1) & m) * S, c = i & m, d = (i + 1) & m; return (C[a + c] * (1 - u) + C[a + d] * u) * (1 - v) + (C[b + c] * (1 - u) + C[b + d] * u) * v; }
}

// Which cells of the hexagon sphere shine now, and how bright its seams are: the same for the sphere (HexSphere.shader) and for the
// glow around it (HexSphereGlow.shader). No scripts: everything follows from the number of the cell and the time.
#ifndef HEX_SPHERE_INCLUDED
#define HEX_SPHERE_INCLUDED

float HexHash (float2 p) { float3 q = frac(p.xyx * float3(0.1031, 0.1030, 0.0973)); q += dot(q, q.yzx + 33.33); return frac((q.x + q.y) * q.z); }
float HexHash3 (float3 p) { p = frac(p * 0.1031); p += dot(p, p.zyx + 31.32); return frac((p.x + p.y) * p.z); }
float HexNoise (float3 p)
{
    float3 i = floor(p), f = p - i; f = f * f * (3 - 2 * f);
    float4 a = float4(HexHash3(i), HexHash3(i + float3(1, 0, 0)), HexHash3(i + float3(0, 1, 0)), HexHash3(i + float3(1, 1, 0)));
    float4 b = float4(HexHash3(i + float3(0, 0, 1)), HexHash3(i + float3(1, 0, 1)), HexHash3(i + float3(0, 1, 1)), HexHash3(i + float3(1, 1, 1)));
    a = lerp(a, b, f.z); a.xy = lerp(a.xy, a.zw, f.y); return lerp(a.x, a.y, f.x);
}

// 0..1: every cell lives in turns of its own length; at each turn chance decides whether it lights up. It always starts and ends dark
half HexPulse (float cell, float time, float seconds, float chance)
{
    float turn = seconds * lerp(0.7, 1.4, HexHash(float2(cell, 7.3))), t = time / turn + 17.0 * HexHash(float2(cell, 2.1)), n = floor(t), f = t - n;
    float r = HexHash(float2(cell + 0.37, fmod(n, 4096.0) + 11.0));
    half up = smoothstep(0.0, 0.38, f) * (1.0 - smoothstep(0.55, 1.0, f));
    return r < chance ? up * (0.65 + 0.35 * HexHash(float2(n, cell))) : 0.0;
}

// 0..1: light of the seams at a place of the sphere (direction from its middle): bright patches, dim ones, torn lines between them
half HexSeams (float3 dir, float time, float uneven)
{
    float wide = HexNoise(dir * 2.1 + float3(0, time * 0.13, 9.0)), mid = HexNoise(dir * 5.5 + float3(time * 0.17, 3.0, 0));
    float v = smoothstep(0.34, 0.68, wide * 0.72 + mid * 0.28);
    return lerp(1.0, 0.07 + 1.08 * v, uneven);
}

// the studio in the chrome, the same as HexChrome.osl in 3ds Max: a light floor, a sharp horizon, a dark upper half with three soft boxes
half HexStudio (float3 r)
{
    float h = r.y, e = max(0.006, fwidth(h)), f = frac((atan2(r.z, r.x) / 6.2831853 + 0.5) * 3.0);
    float low = lerp(0.62, 0.05, smoothstep(0.0, 1.0, -h));
    float box = smoothstep(0.08, 0.10, f) * (1.0 - smoothstep(0.78, 0.80, f)) * (1.0 - smoothstep(0.250, 0.256, f) * (1.0 - smoothstep(0.270, 0.276, f)));
    float up = 0.012 + 0.05 * smoothstep(0.75, 1.0, h) + 0.95 * box * smoothstep(0.315 - 2.0 * e, 0.315 + 2.0 * e, h) * (1.0 - smoothstep(0.76 - 3.0 * e, 0.76 + 3.0 * e, h));
    return lerp(low, up, smoothstep(-e, e, h));
}
#endif

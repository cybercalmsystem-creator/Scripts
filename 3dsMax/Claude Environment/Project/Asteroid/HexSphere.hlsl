// Which cells of the hexagon sphere shine now, and how bright its seams are: the same for the sphere (HexSphere.shader) and for the
// glow around it (HexSphereGlow.shader). Everything follows from the number of the cell and the time; the light is on only after the start of the game (HexSphereLight.cs).
#ifndef HEX_SPHERE_INCLUDED
#define HEX_SPHERE_INCLUDED

float _HexPower;      // 0 = dark (the editor, the menu), 1 = shines (the game). Global, set by HexSphereLight.cs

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


// the colour of the light at a place of the sphere: a rainbow that slowly flows over it, with white patches. plain = the one colour without it
half3 HexColour (float3 dir, float time, float speed, float rainbow, half3 plain)
{
    float t = time * speed; float3 bend = float3(HexNoise(dir * 1.7 + float3(t * 0.31, 5.0, 2.0)), HexNoise(dir * 1.7 + float3(8.0, t * 0.27, 4.0)), 0.5) - 0.5;
    float h = HexNoise(dir * 1.9 + bend * 1.6 + float3(3.0, 1.0 - t * 0.23, t * 0.19)) * 3.6 + t * 0.10;      // 3.6: how many colours are seen at once
    half3 c = saturate(abs(frac(h + float3(0.0, 0.6667, 0.3333)) * 6.0 - 3.0) - 1.0);      // even steps: orange, lime, turquoise, azure and violet get as much room as the pure colours
    c = pow(c * 0.97 + 0.03, 1.7 + 2.0 * clamp(bend.x, -0.3, 0.45));      // from pastel to deep shades
    float white = smoothstep(0.68, 0.90, HexNoise(dir * 2.6 + float3(-t * 0.21, 7.0, t * 0.17)));
    c = lerp(c, half3(0.85, 0.92, 1.0), white * 0.5);
    return lerp(plain, c, rainbow);
}
#endif

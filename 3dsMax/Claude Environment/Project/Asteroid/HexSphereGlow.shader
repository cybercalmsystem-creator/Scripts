// The soft glow of the hexagon sphere, drawn without Bloom: a light over every cell (bright while the cell is lit), one over every seam
// and one around the whole sphere. One mesh, made by HexSphereSetup.cs: position and normal of a light, uv = corner of its sprite,
// size and kind (0 cell, 1 seam, 2 the whole sphere), uv2.x = number of the cell.
Shader "SpaceOfWar/Hex Sphere Glow"
{
    Properties
    {
        _Glow ("Colour of the light", Color) = (0.10, 0.72, 1.0, 1)
        _Core ("Colour of the brightest places", Color) = (0.62, 0.98, 1.0, 1)
        _Rainbow ("Rainbow in the light (0 = one colour)", Range(0, 1)) = 1
        _Flow ("Speed of the flow of colours", Range(0, 4)) = 0.45
        _Seam ("Brightness of the seams", Range(0, 6)) = 2.0
        _Uneven ("Unevenness of the seams", Range(0, 1)) = 0.9
        _Cell ("Brightness of the lit cells", Range(0, 6)) = 1.5
        _Chance ("Share of the cells that light up at a turn", Range(0, 1)) = 0.32
        _Seconds ("Length of a turn, s", Range(1, 30)) = 2.5
        _Moment ("Shift of the time, s", Float) = 0
        _Halo ("Brightness of the glow", Range(0, 3)) = 0.5
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-40" "RenderType" = "Transparent" "IgnoreProjector" = "True" "DisableBatching" = "True" }
        Blend One One
        ZWrite Off
        Cull Off

        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "HexSphere.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Glow, _Core; half _Rainbow, _Flow, _Seam, _Uneven, _Cell, _Chance, _Seconds, _Halo; float _Moment;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float4 uv : TEXCOORD0; float2 cell : TEXCOORD1; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float3 uv : TEXCOORD0; half3 col : TEXCOORD1; float4 dir : TEXCOORD2; UNITY_VERTEX_OUTPUT_STEREO };

            Varyings vert (Attributes v)
            {
                Varyings o = (Varyings)0; UNITY_SETUP_INSTANCE_ID(v); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o); if (_HexPower < 0.004) return o;      // dark: nothing is drawn
                float3 c = TransformObjectToWorld(v.positionOS.xyz), toCam = GetCameraPositionWS() - c; float dist = max(length(toCam), 1e-3), time = _Time.y + _Moment;
                toCam /= dist; float size = v.uv.z * length(TransformObjectToWorldDir(float3(1, 0, 0), false)); half k; o.uv = float3(v.uv.xy, 0);
                if (v.uv.w > 1.5)      // around the whole sphere; the sphere itself hides its middle
                {
                    float r = v.cell.y * length(TransformObjectToWorldDir(float3(1, 0, 0), false)); if (dist < r * 1.05) return o;
                    o.uv.z = min(0.95, r * dist / sqrt(dist * dist - r * r) / size);      // the outline of the sphere, as seen from here
                    k = 0.12 * _Seam;
                }
                else
                {
                    float facing = dot(TransformObjectToWorldDir(v.normalOS), toCam);
                    if (v.uv.w < 0.5) k = 0.36 * _Cell * HexPulse(floor(v.cell.x * 92.0), time, _Seconds, _Chance);
                    else { k = HexSeams(normalize(v.positionOS.xyz), time, _Uneven); k = 0.080 * _Seam * k * k; }
                    k *= smoothstep(-0.30, 0.20, facing); if (k < 0.004) return o;      // no area: nothing is drawn
                    float nearer = min(size * 0.7, dist * 0.5); c += toCam * nearer; size *= 1.0 - nearer / dist;      // in front of the sphere, so that it does not cut the light
                }
                float3 right = normalize(cross(toCam, abs(toCam.y) < 0.99 ? float3(0, 1, 0) : float3(1, 0, 0))), up = cross(right, toCam);
                o.positionCS = TransformWorldToHClip(c + (right * v.uv.x + up * v.uv.y) * size);
                bool all = v.uv.w > 1.5; float3 to = all ? TransformWorldToObjectDir(right * v.uv.x + up * v.uv.y) : normalize(v.positionOS.xyz);      // the glow around the sphere takes its colour from the nearest edge, point by point
                o.dir = float4(to, time); o.col = (all ? 1.0 : HexColour(to, time, _Flow, _Rainbow, _Glow.rgb)) * (k * _Halo * _HexPower);
                return o;
            }

            half4 frag (Varyings i) : SV_Target
            {
                half r2 = dot(i.uv.xy, i.uv.xy), end = saturate(1.0 - r2), a = end * end * exp(-3.0 * r2);
                if (i.uv.z > 0) {  i.col *= HexColour(normalize(i.dir.xyz), i.dir.w, _Flow, _Rainbow, _Glow.rgb); half out1 = saturate((sqrt(r2) - i.uv.z) / (1.0 - i.uv.z)); a = (1.0 - out1) * (1.0 - out1) * (0.35 * exp(-4.0 * out1) + 0.65 * exp(-16.0 * out1)); }
                return half4(i.col * a, 0);
            }
            ENDHLSL
        }
    }
}

// The hexagon sphere (hex_sphere.fbx): lit metal cells with baked pictures, glowing seams of uneven brightness, and some cells that
// smoothly light up and go out in random order (HexSphere.hlsl). uv = picture, uv2.x = number of the cell.
Shader "SpaceOfWar/Hex Sphere"
{
    Properties
    {
        [NoScaleOffset] _BaseMap ("Colour", 2D) = "grey" {}
        [NoScaleOffset] [Normal] _BumpMap ("Normals", 2D) = "bump" {}
        [NoScaleOffset] _MaskMap ("R metal, G shade, B way to the seam, A smoothness", 2D) = "white" {}
        _BaseColor ("Tint of the metal", Color) = (0.94, 0.97, 1.0, 1)
        [NoScaleOffset] _Sky ("Sky seen in the chrome (made from the skybox)", Cube) = "black" {}
        _Chrome ("Brightness of the sky in the chrome", Range(0, 4)) = 2.2
        _Blur ("Blur of the reflections (0 = a clean mirror)", Range(0, 6)) = 2.5
        _Lit ("Light and shade: how much the lamps light the metal", Range(0, 1)) = 0.24
        _Silver ("Light of the metal in the shade", Range(0, 1)) = 0.05
        [Header(Light)]
        _Glow ("Colour of the light", Color) = (0.10, 0.72, 1.0, 1)
        _Core ("Colour of the brightest places (without the rainbow)", Color) = (0.62, 0.98, 1.0, 1)
        _Rainbow ("Rainbow in the light (0 = one colour)", Range(0, 1)) = 1
        _Flow ("Speed of the flow of colours", Range(0, 4)) = 0.45
        _Seam ("Brightness of the seams", Range(0, 6)) = 2.0
        _Uneven ("Unevenness of the seams", Range(0, 1)) = 0.9
        _Cell ("Brightness of the lit cells", Range(0, 6)) = 1.5
        _Chance ("Share of the cells that light up at a turn", Range(0, 1)) = 0.32
        _Seconds ("Length of a turn, s", Range(1, 30)) = 2.5
        _Moment ("Shift of the time, s", Float) = 0
        _Halo ("Brightness of the glow around (Hex Sphere Glow)", Range(0, 3)) = 0.5
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" "RenderType" = "Opaque" }

        HLSLINCLUDE
        #pragma target 3.5
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "HexSphere.hlsl"
        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap); TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap); TEXTURE2D(_MaskMap); SAMPLER(sampler_MaskMap); TEXTURECUBE(_Sky); SAMPLER(sampler_Sky);
        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor, _Glow, _Core; half _Rainbow, _Flow, _Chrome, _Blur, _Lit, _Silver, _Seam, _Uneven, _Cell, _Chance, _Seconds, _Halo; float _Moment;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float4 tangentOS : TANGENT; float2 uv : TEXCOORD0; float2 cell : TEXCOORD1; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; nointerpolation float cell : TEXCOORD1; float3 positionWS : TEXCOORD2; float3 normalWS : TEXCOORD3; float4 tangentWS : TEXCOORD4; float3 positionOS : TEXCOORD5; half pulse : TEXCOORD6; UNITY_VERTEX_INPUT_INSTANCE_ID UNITY_VERTEX_OUTPUT_STEREO };

            Varyings vert (Attributes v)
            {
                Varyings o = (Varyings)0; UNITY_SETUP_INSTANCE_ID(v); UNITY_TRANSFER_INSTANCE_ID(v, o); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz); o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS); o.tangentWS = float4(TransformObjectToWorldDir(v.tangentOS.xyz), v.tangentOS.w * GetOddNegativeScale());
                o.uv = v.uv; o.cell = floor(v.cell.x * 92.0); o.positionOS = v.positionOS.xyz;
                o.pulse = HexPulse(o.cell, _Time.y + _Moment, _Seconds, _Chance) * _HexPower;
                return o;
            }

            half4 frag (Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i); UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half4 mask = SAMPLE_TEXTURE2D(_MaskMap, sampler_MaskMap, i.uv);
                half3 nTS = UnpackNormal(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, i.uv));
                float3 n = normalize(i.normalWS), t = i.tangentWS.xyz, b = cross(n, t) * i.tangentWS.w;
                n = normalize(nTS.x * t + nTS.y * b + nTS.z * n);

                // the seams: a bright line in the gap, its light on the frame beside it
                float3 dir = normalize(i.positionOS); half way = mask.b, seam = HexSeams(dir, _Time.y + _Moment, _Uneven);
                half3 glow = HexColour(dir, _Time.y + _Moment, _Flow, _Rainbow, _Glow.rgb), core = lerp(_Core.rgb, lerp(glow, 1.0, 0.35), _Rainbow);
                half blur = fwidth(way), thin = 0.030 + blur;
                half gap = exp(-pow(way / thin, 2.0)) * (0.030 / thin * 0.5 + 0.5), beside = exp(-way / 0.055);
                half3 light = (lerp(glow, core, saturate(gap * seam)) * gap + glow * (beside * 0.16 + _Rainbow * 0.030 * exp(-way / 0.35))) * (_Seam * seam * _HexPower);

                // a lit cell: its panel shines, every facet a little differently, and lights the groove around it
                float2 at = frac(i.uv * 2.0) - 0.5; float side = floor(atan2(at.y, at.x) / (i.uv.x < 0.5 && i.uv.y < 0.5 ? 1.25664 : 1.0472) + 6.001);
                half facet = 0.62 + 0.38 * HexHash(float2(side, i.cell)), inner = smoothstep(0.50, 0.50 + max(0.01, blur), way) * (0.22 * HexHash(float2(side + 9.0, i.cell)) - 0.06);
                half panel = smoothstep(0.262, 0.300, way), spill = exp(-abs(way - 0.27) / 0.07) * (1.0 - panel);
                half3 cell = lerp(glow, core, saturate(i.pulse * (facet + inner) * 0.95)) * (panel * (facet + inner)) + glow * spill * 0.45;
                light += cell * (i.pulse * _Cell);

                InputData d = (InputData)0;
                d.positionWS = i.positionWS; d.positionCS = i.positionCS; d.normalWS = n; d.viewDirectionWS = GetWorldSpaceNormalizeViewDir(i.positionWS);
                d.shadowCoord = TransformWorldToShadowCoord(i.positionWS); d.bakedGI = SampleSH(n); d.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS); d.shadowMask = 1;
                SurfaceData s = (SurfaceData)0;
                s.albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb * _BaseColor.rgb; s.metallic = mask.r * (1.0 - _Lit);      // not all metal: the sun and the earthshine give it a light and a dark side
                s.smoothness = mask.a * (1.0 - 0.035 * _Blur); s.occlusion = mask.g; s.normalTS = nTS; s.alpha = 1; s.emission = light;
                // the chrome is a mirror of the skybox itself, sharper than the reflection of the scene, which it replaces (occlusion 0). Where the sphere shines, it shows less
                float3 look = reflect(-d.viewDirectionWS, n), lx = ddx(look), ly = ddy(look), sx = normalize(cross(look, abs(look.y) < 0.9 ? float3(0, 1, 0) : float3(1, 0, 0))), sy = cross(look, sx);
                float level = max(_Blur + (1.0 - mask.a) * 5.0, 0.5 * log2(max(max(dot(lx, lx), dot(ly, ly)), 1e-12)) + 9.0), wide = _Blur > 0.01 ? exp2(level) * 0.0012 : 0.0;      // 1024 points a side = 512 for a step of 1
                half3 sky = SAMPLE_TEXTURECUBE_LOD(_Sky, sampler_Sky, look, level).rgb * 0.28;      // and eight around it, so that the blur is soft, without squares
                UNITY_UNROLL for (int k = 0; k < 8; k++) { float2 o; sincos(k * 0.785398, o.x, o.y); o *= (k & 1) ? wide : wide * 1.9; sky += SAMPLE_TEXTURECUBE_LOD(_Sky, sampler_Sky, look + sx * o.x + sy * o.y, level).rgb * 0.09; }
                float up = reflect(-d.viewDirectionWS, n).y; half rim = 1.0 - saturate(dot(n, d.viewDirectionWS));
                half3 silver = _Silver * (0.45 + 0.55 * smoothstep(-0.7, 0.9, up) + 0.8 * rim * rim * rim) * half3(0.92, 0.97, 1.0);      // soft: lighter upwards and at the edge of the ball
                s.occlusion = 0; s.emission += s.albedo * mask.g * (sky * _Chrome + silver) * ((1.0 - min(1.0, 1.6 * exp(-way / 0.045))) * (1.0 - 0.85 * i.pulse * panel));
                return half4(UniversalFragmentPBR(d, s).rgb, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection, _LightPosition;
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            float4 vert (Attributes v) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(v); float3 w = TransformObjectToWorld(v.positionOS.xyz), n = TransformObjectToWorldNormal(v.normalOS);
            #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 l = normalize(_LightPosition - w);
            #else
                float3 l = _LightDirection;
            #endif
                return ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(w, n, l)));
            }
            half4 frag () : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            struct Attributes { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            float4 vert (Attributes v) : SV_POSITION { UNITY_SETUP_INSTANCE_ID(v); return TransformObjectToHClip(v.positionOS.xyz); }
            half frag (float4 p : SV_POSITION) : SV_Target { return p.z; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; };
            Varyings vert (Attributes v) { Varyings o; UNITY_SETUP_INSTANCE_ID(v); o.positionCS = TransformObjectToHClip(v.positionOS.xyz); o.normalWS = TransformObjectToWorldNormal(v.normalOS); return o; }
            half4 frag (Varyings i) : SV_Target { return half4(NormalizeNormalPerPixel(i.normalWS), 0); }
            ENDHLSL
        }
    }
}

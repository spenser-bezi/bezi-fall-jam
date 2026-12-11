// Stylized water for the hex tile kit (lakes, rivers, ponds).
//
//  * Lit like URP/Lit (same PBR path, shadows, SSAO, fog) so it sits with the palette art.
//  * Subtle world-space caustics: two drifting Voronoi-edge layers, masked into soft
//    patches so big lakes get broken up without the whole surface crawling.
//  * Lakes (flow = 0): slow wind drift + gentle wave warp + a faint glint normal.
//  * Rivers: flow map from mesh UV1 (TEXCOORD1, object-space XZ), written by the Blender
//    pipeline (FlowUV layer). Two-phase world-space flow-map scrolling.
//    _FlowSign (per renderer via MaterialPropertyBlock) reverses a tile's current.
//
// Everything is sampled in world space, so patterns are continuous across tiles.
Shader "Project/Water Stylized"
{
    Properties
    {
        [Header(Colour)]
        _BaseColor ("Base Colour", Color) = (0.372549, 0.7176471, 0.6901961, 1)
        _DeepColor ("Deep Tint", Color) = (0.27, 0.60, 0.64, 1)
        _ShallowColor ("Shallow Tint", Color) = (0.46, 0.78, 0.70, 1)
        _TintScale ("Tint Noise Scale (1/m)", Float) = 0.045
        _TintStrength ("Tint Strength", Range(0, 1)) = 0.45
        _Smoothness ("Smoothness", Range(0, 1)) = 0.6

        [Header(Caustics)]
        _CausticColor ("Caustic Colour", Color) = (0.86, 1.0, 0.95, 1)
        _CausticStrength ("Caustic Strength", Range(0, 1)) = 0.1
        _CausticScale ("Caustic Cells per Metre", Float) = 0.22
        _CausticWidth ("Caustic Line Width", Range(0.01, 0.4)) = 0.05
        _CausticLayer2 ("Second Layer Weight", Range(0, 1)) = 0.2
        _CausticShimmer ("Caustic Shimmer Speed", Float) = 0.45
        _PatchScale ("Patch Noise Scale (1/m)", Float) = 0.07
        _PatchCoverage ("Patch Coverage", Range(0, 1)) = 0.3

        [Header(Lake Waves)]
        _WindDir ("Wind Direction (XZ)", Vector) = (0.8, 0.6, 0, 0)
        _WindSpeed ("Drift Speed (m/s)", Float) = 0.18
        _WaveWarp ("Wave Warp", Range(0, 1)) = 0.35
        _WaveNormal ("Wave Glint Strength", Range(0, 0.5)) = 0.07
        _WaveScale ("Wave Frequency (1/m)", Float) = 0.55
        _WaveSpeed ("Wave Speed", Float) = 0.9

        [Header(River Flow)]
        _FlowSpeed ("Flow Speed (m/s)", Float) = 1.1
        _FlowSign ("Flow Sign (+1 / -1)", Float) = 1
        _FlowCycle ("Flow Cycle (s)", Float) = 1.6
        _FlowBrighten ("Current Brighten", Range(0, 1)) = 0.25
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Geometry"
            "UniversalMaterialType" = "Lit"
        }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            half4 _DeepColor;
            half4 _ShallowColor;
            float _TintScale;
            half _TintStrength;
            half _Smoothness;

            half4 _CausticColor;
            half _CausticStrength;
            float _CausticScale;
            half _CausticWidth;
            half _CausticLayer2;
            float _CausticShimmer;
            float _PatchScale;
            half _PatchCoverage;

            float4 _WindDir;
            float _WindSpeed;
            half _WaveWarp;
            half _WaveNormal;
            float _WaveScale;
            float _WaveSpeed;

            float _FlowSpeed;
            float _FlowSign;
            float _FlowCycle;
            half _FlowBrighten;
        CBUFFER_END

        // Optional global clock (Shader.SetGlobalFloat): > 0 replaces _Time.y, e.g. for frame-exact captures
        // or pausing the water. Unset globals read as 0, so normal play uses _Time.
        float _WaterTimeOverride;
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            Cull Back
            ZWrite On

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex WaterVertex
            #pragma fragment WaterFragment

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile _ _LIGHT_LAYERS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 flowUV     : TEXCOORD1;   // FlowUV: object-space (x, z) current, |v| <= 1
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3  normalWS   : TEXCOORD1;
                float2 flowWS     : TEXCOORD2;
                half   fogFactor  : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings WaterVertex(Attributes input)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

                VertexPositionInputs pos = GetVertexPositionInputs(input.positionOS.xyz);
                o.positionCS = pos.positionCS;
                o.positionWS = pos.positionWS;
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                // Rotate the object-space current into world space (tile yaw is applied here).
                float3 flow = TransformObjectToWorldDir(float3(input.flowUV.x, 0.0, input.flowUV.y), false);
                o.flowWS = flow.xz * _FlowSign;
                o.fogFactor = ComputeFogFactor(pos.positionCS.z);
                return o;
            }

            // ---- noise ---------------------------------------------------------------

            float2 Hash22(float2 p)
            {
                float3 p3 = frac(float3(p.xyx) * float3(0.1031, 0.1030, 0.0973));
                p3 += dot(p3, p3.yzx + 33.33);
                return frac((p3.xx + p3.yz) * p3.zy);
            }

            float Hash21(float2 p)
            {
                float3 p3 = frac(float3(p.xyx) * 0.1031);
                p3 += dot(p3, p3.yzx + 33.33);
                return frac((p3.x + p3.y) * p3.z);
            }

            float ValueNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);
                float a = Hash21(i);
                float b = Hash21(i + float2(1, 0));
                float c = Hash21(i + float2(0, 1));
                float d = Hash21(i + float2(1, 1));
                return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
            }

            float Fbm2(float2 p)
            {
                return ValueNoise(p) * 0.65 + ValueNoise(p * 2.13 + 17.7) * 0.35;
            }

            // Distance to the nearest Voronoi cell edge (F2 - F1) with gently orbiting points.
            float VoronoiEdge(float2 uv, float t)
            {
                float2 i = floor(uv);
                float2 f = frac(uv);
                float d1 = 8.0;
                float d2 = 8.0;
                [unroll] for (int y = -1; y <= 1; y++)
                {
                    [unroll] for (int x = -1; x <= 1; x++)
                    {
                        float2 g = float2(x, y);
                        float2 h = Hash22(i + g);
                        float2 o = 0.5 + 0.38 * sin(t * (0.6 + 0.4 * h.yx) + 6.2831853 * h);
                        float d = length(g + o - f);
                        d2 = min(d2, max(d1, d));
                        d1 = min(d1, d);
                    }
                }
                return d2 - d1;
            }

            // Thin anti-aliased line from an edge-distance field; fades out once cells
            // shrink below a few pixels so distant water doesn't sparkle.
            half CausticLine(float2 uv, float t, half width)
            {
                float e = VoronoiEdge(uv, t);
                float aa = max(fwidth(e), 1e-4);
                half line_ = 1.0 - smoothstep(width - aa, width + aa, e);
                float cellPx = length(fwidth(uv));
                return line_ * (1.0 - smoothstep(0.12, 0.35, cellPx));
            }

            // Two crossing layers -> the familiar caustic web, kept sparse.
            half CausticPair(float2 p, float t)
            {
                float2 uvA = p * _CausticScale;
                float2 uvB = mul(float2x2(0.766, -0.643, 0.643, 0.766), p) * (_CausticScale * 1.37) + 11.3;
                half a = CausticLine(uvA, t * _CausticShimmer, _CausticWidth);
                half b = CausticLine(uvB, t * _CausticShimmer * 1.3 + 2.0, _CausticWidth * 0.8);
                return saturate(a * 0.8 + b * _CausticLayer2);
            }

            // ---- fragment ------------------------------------------------------------

            half4 WaterFragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float t = _WaterTimeOverride > 0.0 ? _WaterTimeOverride : _Time.y;
                float2 p = input.positionWS.xz;

                float2 wind = _WindDir.xy;
                wind = dot(wind, wind) > 1e-6 ? normalize(wind) : float2(1, 0);
                float2 windPerp = float2(-wind.y, wind.x);

                // Current: magnitude 0 on still water, ~1 mid-river.
                float2 flow = input.flowWS;
                float flowMag = saturate(length(flow));
                float2 along = flowMag > 1e-3 ? flow / max(length(flow), 1e-4) : float2(0, 1);

                // Lake waves: slow drift plus a soft sinusoidal warp travelling with the wind.
                float stillness = 1.0 - flowMag;
                float2 drift = wind * (_WindSpeed * t) * stillness;
                float waveA = dot(p, wind) * _WaveScale - t * _WaveSpeed;
                float waveB = dot(p, windPerp) * _WaveScale * 0.63 + t * _WaveSpeed * 0.71;
                float2 warp = (wind * sin(waveB) + windPerp * sin(waveA)) * (_WaveWarp * stillness);

                float2 basePos = p - drift + warp;

                // River: classic two-phase flow map in world space. Where flow is zero both
                // samples coincide, so still water never pulses.
                float jitter = ValueNoise(p * 0.35) * 0.6;
                float phase0 = frac(t / max(_FlowCycle, 0.05) + jitter);
                float phase1 = frac(phase0 + 0.5);
                half w0 = 1.0 - abs(1.0 - 2.0 * phase0);
                float2 travel = flow * (_FlowSpeed * _FlowCycle);
                float2 pos0 = basePos - travel * phase0;
                float2 pos1 = basePos - travel * phase1 + 5.17 * flowMag;
                half caustic = lerp(CausticPair(pos1, t), CausticPair(pos0, t), w0);

                // Patch mask so caustics come and go in soft islands of light.
                float patchN = Fbm2(p * _PatchScale + wind * (t * 0.012));
                half patchMask = smoothstep(1.0 - _PatchCoverage - 0.18, 1.0 - _PatchCoverage + 0.18, patchN);
                patchMask = lerp(patchMask, 1.0, flowMag * 0.6); // rivers always shimmer a little
                caustic *= patchMask;

                // Low-frequency tint to break up flat expanses.
                float tintN = Fbm2(p * _TintScale + 3.1);
                half3 tint = tintN < 0.5
                    ? lerp(_DeepColor.rgb, _BaseColor.rgb, tintN * 2.0)
                    : lerp(_BaseColor.rgb, _ShallowColor.rgb, tintN * 2.0 - 1.0);
                half3 albedo = lerp(_BaseColor.rgb, tint, _TintStrength);
                albedo = lerp(albedo, _ShallowColor.rgb, _FlowBrighten * flowMag);
                albedo += _CausticColor.rgb * (caustic * _CausticStrength);

                // Gentle analytic wave normal for moving sun glints.
                float2 grad = wind * cos(waveA) * _WaveScale
                            + windPerp * cos(waveB) * (_WaveScale * 0.63)
                            + along * cos(dot(p, along) * 1.3 - t * 3.0) * flowMag;
                half3 n = normalize(input.normalWS);
                half3 normalWS = normalize(n - half3(grad.x, 0, grad.y) * _WaveNormal);

                InputData inputData = (InputData)0;
                inputData.positionWS = input.positionWS;
                inputData.positionCS = input.positionCS;
                inputData.normalWS = normalWS;
                inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                #if defined(MAIN_LIGHT_CALCULATE_SHADOWS)
                    inputData.shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                #else
                    inputData.shadowCoord = float4(0, 0, 0, 0);
                #endif
                inputData.fogCoord = input.fogFactor;
                inputData.bakedGI = SampleSH(normalWS);
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                inputData.shadowMask = half4(1, 1, 1, 1);

                SurfaceData surface = (SurfaceData)0;
                surface.albedo = albedo;
                surface.metallic = 0;
                surface.specular = half3(0, 0, 0);
                surface.smoothness = _Smoothness;
                surface.occlusion = 1;
                surface.emission = _CausticColor.rgb * (caustic * _CausticStrength * 0.25);
                surface.alpha = 1;
                surface.normalTS = half3(0, 0, 1);

                half4 color = UniversalFragmentPBR(inputData, surface);
                color.rgb = MixFog(color.rgb, inputData.fogCoord);
                color.a = 1;
                return color;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex DepthVertex
            #pragma fragment DepthFragment
            #pragma multi_compile_instancing

            struct Attributes { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; UNITY_VERTEX_OUTPUT_STEREO };

            Varyings DepthVertex(Attributes input)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                return o;
            }

            half DepthFragment(Varyings input) : SV_Target
            {
                return input.positionCS.z;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex DepthNormalsVertex
            #pragma fragment DepthNormalsFragment
            #pragma multi_compile_instancing

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half3 normalWS : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings DepthNormalsVertex(Attributes input)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return o;
            }

            half4 DepthNormalsFragment(Varyings input) : SV_Target
            {
                return half4(NormalizeNormalPerPixel(input.normalWS), 0.0);
            }
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}

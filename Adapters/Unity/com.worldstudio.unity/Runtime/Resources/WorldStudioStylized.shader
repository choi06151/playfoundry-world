// Stylized look of World Studio: stepped light, tinted shadows, rim, painted patches, foot-to-top gradient and an optional outline.
// The same rules draw the engine-free preview (core, LookPreview.cs): change both.
//
// TEXCOORD2 of meshes made by MeshBuf (Soft): xyz = smooth outline direction, its length = brightness of this stone; w = height inside the shape
// (0 foot .. 1 top). Meshes without it (user models) are drawn with plain normals, brightness 1 and no gradient.
Shader "World Studio/Stylized"
{
    Properties
    {
        [MainTexture] _BaseMap("Colours", 2D) = "white" {}
        [MainColor] _BaseColor("Colour", Color) = (1, 1, 1, 1)
        [NoScaleOffset] _EmissionMap("Glow", 2D) = "white" {}
        [HDR] _EmissionColor("Glow colour", Color) = (0, 0, 0, 1)
        _ShadowTint("Shadow tint", Color) = (0.6, 0.6, 0.8, 1)
        _Bands("Light steps", Range(1, 6)) = 3
        _BandSoftness("Step softness", Range(0, 1)) = 0.55
        _Rim("Rim light", Range(0, 1)) = 0.35
        _Gradient("Darker foot", Range(0, 1)) = 0.35
        _Paint("Painted patches", Range(0, 1)) = 0.45
        _OutlineWidth("Outline, thousandths of the picture height", Range(0, 10)) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" "IgnoreProjector" = "True" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half4 _EmissionColor;
            half4 _ShadowTint;
            half _Bands;
            half _BandSoftness;
            half _Rim;
            half _Gradient;
            half _Paint;
            half _OutlineWidth;
        CBUFFER_END

        struct Attributes
        {
            float4 positionOS : POSITION;
            float3 normalOS : NORMAL;
            float2 uv : TEXCOORD0;
            float4 shape : TEXCOORD2;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        float WS_Bands(float v, float bands, float softness)
        {
            float s = saturate(v) * bands;
            float i = min(bands - 1, floor(s));
            float e = max(0.02, softness) * 0.5;
            return (i + smoothstep(0.5 - e, 0.5 + e, s - i)) / bands;
        }
        ENDHLSL

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_EmissionMap); SAMPLER(sampler_EmissionMap);

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float3 normalWS : TEXCOORD2;
                float3 tone : TEXCOORD3; // brightness, height, fog
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            float WS_Hash(float3 p)
            {
                p = frac(p * float3(0.1031, 0.1030, 0.0973));
                p += dot(p, p.yxz + 33.33);
                return frac((p.x + p.y) * p.z);
            }

            float WS_Noise(float3 p)
            {
                float3 i = floor(p), f = p - i;
                f = f * f * (3 - 2 * f);
                float4 a = float4(WS_Hash(i), WS_Hash(i + float3(1, 0, 0)), WS_Hash(i + float3(0, 1, 0)), WS_Hash(i + float3(1, 1, 0)));
                float4 b = float4(WS_Hash(i + float3(0, 0, 1)), WS_Hash(i + float3(1, 0, 1)), WS_Hash(i + float3(0, 1, 1)), WS_Hash(i + float3(1, 1, 1)));
                float4 z = lerp(a, b, f.z);
                float2 y = lerp(z.xy, z.zw, f.y);
                return lerp(y.x, y.y, f.x);
            }

            // Broad brush patches: large, few steps, no grain.
            float WS_Patches(float3 p) { return WS_Bands(0.65 * WS_Noise(p * 0.55) + 0.35 * WS_Noise(p * 1.4 + float3(17, 5, 9)), 4, 0.5); }

            Varyings Vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                float bright = length(v.shape.xyz);
                o.tone = bright < 0.01 ? float3(1, 1, 0) : float3(bright, v.shape.w, 0);
                o.tone.z = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 n = normalize(i.normalWS);
                float3 view = GetWorldSpaceNormalizeViewDir(i.positionWS);
                float2 screen = GetNormalizedScreenSpaceUV(i.positionCS);
                half3 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb * _BaseColor.rgb;
                albedo *= i.tone.x * (1 - _Gradient * (1 - i.tone.y)) * (1 + (WS_Patches(i.positionWS) - 0.5) * 0.5 * _Paint);

                half open = 1;
                #if defined(_SCREEN_SPACE_OCCLUSION)
                    open = GetScreenSpaceAmbientOcclusion(screen).indirectAmbientOcclusion;
                #endif

                float4 shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                Light sun = GetMainLight(shadowCoord, i.positionWS, half4(1, 1, 1, 1));
                float lit = WS_Bands(saturate(dot(n, sun.direction)) * sun.shadowAttenuation * sun.distanceAttenuation, _Bands, _BandSoftness);
                float rim = WS_Bands(pow(1 - saturate(dot(n, view)), 3) * 1.4, 1, _BandSoftness) * _Rim * (0.3 + 0.7 * lit);
                half3 light = sun.color * (lit + rim) + (SampleSH(n) + _ShadowTint.rgb * 0.35 * (1 - lit)) * open;

                #if defined(_ADDITIONAL_LIGHTS) || defined(_ADDITIONAL_LIGHTS_VERTEX)
                {
                    InputData inputData = (InputData)0; // the clustered light loop reads these two by name
                    inputData.positionWS = i.positionWS;
                    inputData.normalizedScreenSpaceUV = screen;
                    uint count = GetAdditionalLightsCount();
                    LIGHT_LOOP_BEGIN(count)
                        Light lamp = GetAdditionalLight(lightIndex, i.positionWS, half4(1, 1, 1, 1));
                        float reach = saturate(sqrt(lamp.distanceAttenuation) * 1.2); // wide pools of light, not hard discs, also in the cartoon setting
                        light += lamp.color * (0.55 * WS_Bands(saturate(dot(n, lamp.direction)) * reach * lamp.shadowAttenuation, _Bands, max(0.8, _BandSoftness)));
                    LIGHT_LOOP_END
                }
                #endif

                half3 glow = SAMPLE_TEXTURE2D(_EmissionMap, sampler_EmissionMap, i.uv).rgb * _EmissionColor.rgb;
                return half4(MixFog(albedo * light + glow, i.tone.z), 1);
            }
            ENDHLSL
        }

        // Second hull, back faces only, pushed outwards by a fixed width on the screen. Switched off by the material when the width is 0.
        Pass
        {
            Name "Outline"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Cull Front

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float fog : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 dir = dot(v.shape.xyz, v.shape.xyz) < 0.0001 ? v.normalOS : v.shape.xyz;
                float4 p = TransformObjectToHClip(v.positionOS.xyz);
                float2 d = mul((float3x3)GetWorldToHClipMatrix(), TransformObjectToWorldNormal(dir)).xy;
                d.x *= _ScreenParams.x / _ScreenParams.y; // equal width in both directions
                d = d / max(1e-4, length(d));
                d.x *= _ScreenParams.y / _ScreenParams.x;
                float w = abs(p.w);
                p.xy += d * (_OutlineWidth * 0.002 * w * min(1, 25 / max(0.01, w))); // thinner in the distance, or far places turn black
                o.positionCS = p;
                o.fog = ComputeFogFactor(p.z);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target { return half4(MixFog(_ShadowTint.rgb * 0.06, i.fog), 1); }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            float4 Vert(Attributes v) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(v);
                float3 p = TransformObjectToWorld(v.positionOS.xyz), n = TransformObjectToWorldNormal(v.normalOS);
                #if defined(_CASTING_PUNCTUAL_LIGHT_SHADOW)
                    float3 dir = normalize(_LightPosition - p);
                #else
                    float3 dir = _LightDirection;
                #endif
                return ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(p, n, dir)));
            }

            half4 Frag() : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing

            struct Varyings { float4 positionCS : SV_POSITION; UNITY_VERTEX_OUTPUT_STEREO };

            Varyings Vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                return o;
            }

            half Frag(Varyings i) : SV_Target { return i.positionCS.z; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing

            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };

            Varyings Vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target { return half4(NormalizeNormalPerPixel(i.normalWS), 0); }
            ENDHLSL
        }
    }
    Fallback Off
}

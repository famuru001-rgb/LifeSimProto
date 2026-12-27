// LifeSim の「透ける布」用トゥーン表示（水着のパレオ・レースの縁など）。Universal Render Pipeline 用
// 2026-12-25 キャラY_サラ。塗り方は LifeSim/Toon と同じで、画像の不透明度（アルファ）の分だけ後ろが透ける
// ・材質の名前に Sheer が入っているものだけに使う（ProtoBody.Sheer.cs）。ほかの材質には関係しない
// ・先に奥行きだけを書いて、いちばん手前の1枚だけを塗る（布が重なった所で、奥の面が入れかわって見えないように）
// ・輪郭線・落とす影は付けない（薄い布なので）
Shader "LifeSim/ToonSheer"
{
    Properties
    {
        _BaseMap ("基本色の画像（アルファ＝布の濃さ）", 2D) = "white" {}
        _BaseColor ("基本色", Color) = (1,1,1,1)
        _ShadeColor ("影の色（基本色にかける）", Color) = (0.78,0.70,0.76,1)
        _ShadeStep ("影の境目", Range(-1,1)) = 0.05
        _ShadeSoftness ("影の境目のぼかし", Range(0.001,0.5)) = 0.05
        _AmbientStrength ("まわりの明るさ", Range(0,2)) = 1.0
        _LightStrength ("光の強さ", Range(0,2)) = 1.0
        _OutlineColor ("輪郭線の色（使わない）", Color) = (0.22,0.16,0.16,1)
        _OutlineWidth ("輪郭線の太さ（使わない）", Range(0,0.01)) = 0.0018
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("裏面", Float) = 0
        _ScatterColor ("肌用（使わない）", Color) = (1,0.42,0.32,1)
        _ScatterStrength ("肌用（使わない）", Range(0,1)) = 0
        _ScatterWidth ("肌用（使わない）", Range(0.05,1)) = 0.35
        _RimColor ("肌用（使わない）", Color) = (1,0.9,0.85,1)
        _RimStrength ("肌用（使わない）", Range(0,1)) = 0
        _RimPower ("肌用（使わない）", Range(1,8)) = 3
        _GlossStrength ("肌用（使わない）", Range(0,0.5)) = 0
        _GlossPower ("肌用（使わない）", Range(2,64)) = 12
        _EdgeAlpha ("ななめから見た所を濃くする強さ", Range(0,0.5)) = 0.14
    }

    SubShader
    {
        Tags { "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half4 _ShadeColor;
            half _ShadeStep;
            half _ShadeSoftness;
            half _AmbientStrength;
            half _LightStrength;
            half4 _OutlineColor;
            float _OutlineWidth;
            float _Cull;
            half4 _ScatterColor;
            half _ScatterStrength;
            half _ScatterWidth;
            half4 _RimColor;
            half _RimStrength;
            half _RimPower;
            half _GlossStrength;
            half _GlossPower;
            half _EdgeAlpha;
        CBUFFER_END
        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        float _LSShadowNormalOffset;
        float _LSShadowIgnore;
        float _LSShadeSoftAdd;
        float _LSShadeStepAdd;
        ENDHLSL

        Pass   // 1：奥行きだけ
        {
            Name "SheerDepth"
            Tags { "LightMode"="SRPDefaultUnlit" }
            Cull [_Cull]
            ZWrite On
            ColorMask 0

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings vert(Attributes i)
            {
                Varyings o;
                VertexPositionInputs p = GetVertexPositionInputs(i.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.uv = TRANSFORM_TEX(i.uv, _BaseMap);
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).a - 0.05h);
                return 0;
            }
            ENDHLSL
        }

        Pass   // 2：色（いちばん手前の面だけ）
        {
            Name "SheerForward"
            Tags { "LightMode"="UniversalForward" }
            Cull [_Cull]
            ZWrite Off
            ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _FORWARD_PLUS _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float3 normalWS : TEXCOORD2;
                float fogFactor : TEXCOORD3;
            };

            Varyings vert(Attributes i)
            {
                Varyings o;
                VertexPositionInputs p = GetVertexPositionInputs(i.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.normalWS = TransformObjectToWorldNormal(i.normalOS);
                o.uv = TRANSFORM_TEX(i.uv, _BaseMap);
                o.fogFactor = ComputeFogFactor(p.positionCS.z);
                return o;
            }

            // 薄い布は光を通すので、影の境目をくっきり付けない（近いひだが黒いしみに見えないように）。裏から当たる光も少し明るく見える
            half Ramp(half ndl)
            {
                half st = _ShadeStep + (half)_LSShadeStepAdd;
                return max(smoothstep(st - 0.70h, st + 0.70h, ndl), 0.6h * smoothstep(0.0h, 0.9h, -ndl));
            }

            half4 frag(Varyings i, FRONT_FACE_TYPE face : FRONT_FACE_SEMANTIC) : SV_Target
            {
                half4 baseCol = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv) * _BaseColor;
                clip(baseCol.a - 0.05h);
                float3 n = normalize(i.normalWS);
                n = IS_FRONT_VFACE(face, n, -n);

                half3 ambient = max(SampleSH(n), half3(0,0,0)) * _AmbientStrength;
                half3 shade = baseCol.rgb * _ShadeColor.rgb;
                half3 col = shade * ambient;

                float4 sc = TransformWorldToShadowCoord(i.positionWS + n * _LSShadowNormalOffset);
                Light ml = GetMainLight(sc);
                ml.shadowAttenuation = lerp(ml.shadowAttenuation, 1.0h, (half)saturate(_LSShadowIgnore));
                half ndl = dot(n, ml.direction);
                half lm = Ramp(ndl) * lerp(0.35h, 1.0h, ml.shadowAttenuation);
                col += lerp(shade, baseCol.rgb, lm) * ml.color * _LightStrength * max(lm, 0.40h);

                InputData inputData = (InputData)0;
                inputData.positionWS = i.positionWS;
                inputData.normalWS = n;
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                uint pixelLightCount = GetAdditionalLightsCount();
                LIGHT_LOOP_BEGIN(pixelLightCount)
                    Light l = GetAdditionalLight(lightIndex, i.positionWS, half4(1,1,1,1));
                    half la = Ramp(dot(n, l.direction)) * lerp(0.35h, 1.0h, l.shadowAttenuation);
                    half3 lc = l.color * l.distanceAttenuation * _LightStrength;
                    col += lerp(shade, baseCol.rgb, la) * lc * max(la, 0.40h);
                LIGHT_LOOP_END

                // 薄い布は、ななめから見ると濃く見える
                float3 v = normalize(GetWorldSpaceViewDir(i.positionWS));
                half g = 1.0h - saturate(abs(dot(n, v)));
                half a = saturate(baseCol.a + g * g * g * _EdgeAlpha * step(0.3h, baseCol.a));

                col = MixFog(col, i.fogFactor);
                return half4(col, a);
            }
            ENDHLSL
        }
    }
    FallBack Off
}

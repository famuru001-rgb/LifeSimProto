// LifeSim のキャラ用トゥーン表示・新しい塗り方（2026-12-30 本体。famuru「ゲーム内のトゥーン処理を変更したい」：輪郭線・顔の影・髪や服の質感）
// 今までの LifeSim/Toon に、次を足した物。値は ProtoBody.ToonStyle.cs の表（見た目の種類ごと）で決める
// ・顔の影：頭の丸みの向きで影を作る（面のでこぼこで影が変な形にならない）。前髪の影の地図は顔に落とさない（建物の影は受ける）
// ・輪郭線：画面での太さをそろえる・塗りの色から線の色を作る・内側の細かい線を奥へ下げて消す
// ・髪：頭のまわりのつやの輪（天使の輪）と、毛の流れのつや
// ・服：黒い服でも形が分かる、ふちの光と広いつや
// ・影の色：塗りの色の鮮やかさを残した影・2段めの影
// ・肌の影の赤み（2027-01-01 famuru）：光と影の境目に赤をオーバーレイで重ねる。切りかえと値は ProtoBody.SkinBand.cs
// ・水着の艶（2026-12-30 famuru「水着の質感を絵のような艶のある質感に」）：Renderer ごとの値の 8〜15 ビットが艶の強さ（ProtoBody.ToonStyle.cs の SwimMark）
Shader "LifeSim/ToonStyle"
{
    Properties
    {
        _BaseMap ("基本色の画像", 2D) = "white" {}
        _BaseColor ("基本色", Color) = (1,1,1,1)
        _ShadeColor ("影の色（基本色にかける）", Color) = (0.78,0.70,0.76,1)
        _ShadeStep ("影の境目", Range(-1,1)) = 0.05
        _ShadeSoftness ("影の境目のぼかし", Range(0.001,0.5)) = 0.05
        _AmbientStrength ("まわりの明るさ", Range(0,2)) = 1.0
        _LightStrength ("光の強さ", Range(0,2)) = 1.0
        _OutlineColor ("輪郭線の色", Color) = (0.22,0.16,0.16,1)
        _OutlineWidth ("輪郭線の太さ（0.0018 で _LinePx どおり）", Range(0,0.01)) = 0.0018
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("裏面", Float) = 2
        [Header(Skin)]
        _ScatterColor ("肌：影の境目の赤みの色", Color) = (1,0.42,0.32,1)
        _ScatterStrength ("肌：影の境目の赤みの強さ", Range(0,1)) = 0
        _ScatterWidth ("肌：赤みの幅", Range(0.05,1)) = 0.35
        _SkinBand ("肌：影の赤みを付ける（0＝なし・1＝肌・2＝色で肌を見分ける）", Float) = 0
        _RimColor ("肌：ふちの光の色", Color) = (1,0.9,0.85,1)
        _RimStrength ("肌：ふちの光の強さ", Range(0,1)) = 0
        _RimPower ("肌：ふちの光の細さ", Range(1,8)) = 3
        _GlossStrength ("肌：ツヤの強さ", Range(0,0.5)) = 0
        _GlossPower ("肌：ツヤの広さ（小さいほど広い）", Range(2,64)) = 12
        [Header(Style)]
        _ShadeFloor ("影の中に残す光", Range(0,1)) = 0.25
        _ShadeSat ("影の色の鮮やかさ", Range(0,1)) = 0
        _Shade2Color ("2段めの影の色（1段めにかける）", Color) = (1,1,1,1)
        _Shade2Step ("2段めの影の境目", Range(-1,1)) = -0.45
        _AmbFlat ("まわりの明るさを平らに", Range(0,1)) = 0
        _ShadowSharp ("落ちる影のふちのくっきり", Range(0,1)) = 0
        _FaceSmooth ("顔の影を頭の丸みにする", Range(0,1)) = 0
        _FaceFlat ("顔の影：上からの光を弱める", Range(0,1)) = 0.5
        _FaceShade ("顔の影の色", Color) = (0.96,0.74,0.73,1)
        _FringeShade ("顔：前髪の下のうすい影", Range(0,1)) = 0
        _Rim2Color ("ふちの光の色", Color) = (1,0.97,0.92,1)
        _Rim2Strength ("ふちの光の強さ", Range(0,2)) = 0
        _Rim2Start ("ふちの光の始まり", Range(0,1)) = 0.62
        _Rim2Soft ("ふちの光のぼかし", Range(0.01,0.6)) = 0.12
        _HairRing ("髪のつやの輪の強さ", Range(0,2)) = 0
        _HairRingPos ("つやの輪の高さ", Range(0,1)) = 0.52
        _HairRingWidth ("つやの輪の幅", Range(0.01,0.3)) = 0.07
        _HairFlow ("髪の流れのつやの強さ", Range(0,1)) = 0
        _GlossSharp ("つやのふちのくっきり", Range(0,1)) = 1
        _Sheen ("服の広いつやの強さ", Range(0,1)) = 0
        _SheenColor ("服のつやの色", Color) = (0.8,0.86,1,1)
        [Header(Line)]
        _LinePx ("輪郭線の太さ（画面の高さ1080のときの点）", Range(0,6)) = 1.6
        _LineMax ("輪郭線の太さの上限（m）", Range(0,0.02)) = 0.004
        _LineMin ("これより細くしない（画面の点）。細くなる分は色をうすくする", Range(0,3)) = 1.3
        _LineMix ("線の色に塗りの色を混ぜる", Range(0,1)) = 0.5
        _LineDark ("混ぜる塗りの色の暗さ", Range(0,1)) = 0.35
        _LineBack ("内側の線を奥へ下げる（m）", Range(0,0.03)) = 0
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }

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
            half _SkinBand;
            half4 _RimColor;
            half _RimStrength;
            half _RimPower;
            half _GlossStrength;
            half _GlossPower;
            half _ShadeFloor;
            half _ShadeSat;
            half4 _Shade2Color;
            half _Shade2Step;
            half _AmbFlat;
            half _ShadowSharp;
            half _FaceSmooth;
            half _FaceFlat;
            half _FringeShade;
            half4 _FaceShade;
            half4 _Rim2Color;
            half _Rim2Strength;
            half _Rim2Start;
            half _Rim2Soft;
            half _HairRing;
            half _HairRingPos;
            half _HairRingWidth;
            half _HairFlow;
            half _GlossSharp;
            half _Sheen;
            half4 _SheenColor;
            float _LinePx;
            float _LineMax;
            float _LineMin;
            half _LineMix;
            half _LineDark;
            float _LineBack;
        CBUFFER_END
        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        float _LSShadowNormalOffset;
        float _LSShadowIgnore;
        float _LSShadeSoftAdd;
        float _LSShadeStepAdd;

        // 頭の位置と向き（ProtoBody.ToonStyle.cs が毎コマ入れる）。番号は Renderer ごとの値（SetShaderUserValue）。0＝頭の情報なし
        #define LS_HEADS 128
        float4 _LSHeadPos[LS_HEADS];   // xyz＝頭の真ん中・w＝大きさ（1＝ふつう）
        float4 _LSHeadFwd[LS_HEADS];
        float4 _LSHeadUp[LS_HEADS];

        uint HeadIndex() { uint k = unity_RendererUserValue & 0xFFu; return k < LS_HEADS ? k : 0; }

        // 水着の艶（ProtoBody.ToonStyle.cs の SwimValues が入れる。値が来ていないときは 0＝艶なし）
        float4 _LSSwimA;   // x＝全体の強さ・y＝はっきりした照り・z＝まわりのやわらかい明るみ・w＝地の色を深くする量
        float4 _LSSwimB;   // x＝照りの大きさ・y＝照りのふちのぼかし・z＝たてに伸ばす量・w＝下のふちの照り返し
        half SwimGloss() { return (half)(((unity_RendererUserValue >> 8) & 0xFFu) / 255.0 * _LSSwimA.x); }

        // 肌の影の赤み（ProtoBody.SkinBand.cs が入れる。値が来ていないときは 0＝なし＝前と同じ見た目）
        float4 _LSSkinBandA;    // x＝赤の帯・y＝オレンジの帯・z＝落ちる影のふちの赤み・w＝影の奥を青紫へ寄せる量
        float4 _LSSkinBandRed;  // 重ねる赤（画面の色の値）
        float4 _LSSkinBandOrg;  // 重ねるオレンジ（画面の色の値）
        float4 _LSSkinCool;     // 影の奥の色（2段めの影の色の代わり）

        // 肌の色の所だけ 1（同じ絵に入っている白目・まつげ・布には付けない）
        half SkinTone(half3 c)
        {
            half m = max(max(c.r, c.g), max(c.b, 0.02h));
            half warm = (c.r - min(c.g, c.b)) / m;
            half t = smoothstep(0.06h, 0.16h, warm) * smoothstep(0.22h, 0.42h, m);
            half strict = smoothstep(0.35h, 0.60h, c.r) * smoothstep(0.86h, 0.98h, c.g / max(c.b, 0.02h)) * (1.0h - smoothstep(0.70h, 0.85h, warm));
            return _SkinBand > 1.5h ? t * strict : t;
        }

        // 影の境目からの位置 → x＝赤（影の側）・y＝オレンジ（明るい側）
        half2 SkinBands(half x)
        {
            x /= clamp(_ShadeSoftness / 0.13h, 0.6h, 1.8h);
            return half2(smoothstep(-0.40h, -0.06h, x) * (1.0h - smoothstep(-0.02h, 0.20h, x)), smoothstep(-0.08h, 0.05h, x) * (1.0h - smoothstep(0.06h, 0.26h, x)));
        }

        half3 Overlay3(half3 g, half3 c) { return lerp(2.0h * g * c, 1.0h - 2.0h * (1.0h - g) * (1.0h - c), step(0.5h, g)); }

        // 顔の所だけ 1（頭の真ん中から近く、前を向いた所。首へはなだらかに 0）
        half FaceMask(float3 posWS, uint k)
        {
            if (k == 0) return 0;
            float s = max(_LSHeadPos[k].w, 0.2);
            float3 q = (posWS - _LSHeadPos[k].xyz) / s;
            float up = dot(q, _LSHeadUp[k].xyz), fw = dot(q, _LSHeadFwd[k].xyz);
            return (half)(smoothstep(0.20, 0.155, length(q)) * smoothstep(-0.03, 0.035, fw) * smoothstep(-0.155, -0.115, up));
        }
        ENDHLSL

        Pass
        {
            Name "ToonForward"
            Tags { "LightMode"="UniversalForward" }
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 3.5
            #pragma editor_sync_compilation
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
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

            half Ramp(half ndl, half step0, half softAdd = 0.0h)
            {
                half st = step0 + (half)_LSShadeStepAdd, sf = _ShadeSoftness + (half)_LSShadeSoftAdd + softAdd;
                return smoothstep(st - sf, st + sf, ndl);
            }

            half Edge(half x, half a, half soft, half hard) { half s = lerp(soft, 0.02h, hard); return smoothstep(a - s, a + s, x); }

            half4 frag(Varyings i, FRONT_FACE_TYPE face : FRONT_FACE_SEMANTIC) : SV_Target
            {
                half4 baseCol = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv) * _BaseColor;
                float3 n = normalize(i.normalWS);
                n = IS_FRONT_VFACE(face, n, -n);
                float3 v = normalize(GetWorldSpaceViewDir(i.positionWS));
                uint hk = HeadIndex();
                float3 hU = _LSHeadUp[hk].xyz, hF = _LSHeadFwd[hk].xyz;

                // 顔：面の向きを、頭の丸み（横に広く、上下にゆるい玉）の向きに寄せる
                half fm = _FaceSmooth > 0.001h ? FaceMask(i.positionWS, hk) * _FaceSmooth : 0.0h;
                float3 ns = n;
                if (fm > 0.001h)
                {
                    float3 q = i.positionWS - _LSHeadPos[hk].xyz;
                    q -= hU * dot(q, hU) * 0.55;                       // 上下の丸みは弱く
                    q += hF * 0.035 * _LSHeadPos[hk].w;                // 前の面を平らめに
                    ns = normalize(lerp(n, normalize(q), fm));
                }

                // 塗りの色の鮮やかさを残した影の色
                half mx = max(max(baseCol.r, baseCol.g), max(baseCol.b, 0.02h));
                half3 vivid = baseCol.rgb / mx;
                half swim = SwimGloss();
                baseCol.rgb *= lerp(half3(1,1,1), lerp(vivid, half3(1,1,1), 0.55h) * 0.90h, saturate(swim * (half)_LSSwimA.w));   // 水着：地の色を少し深くして、照りとの差を出す
                half3 shadeTint = lerp(_ShadeColor.rgb, _FaceShade.rgb, fm);      // 顔と服が1枚の絵のキャラでも、顔は肌の影の色に
                half3 shade = baseCol.rgb * shadeTint * lerp(half3(1,1,1), baseCol.rgb / mx, _ShadeSat);

                // まわりの明るさ
                half3 ambient = max(SampleSH(ns * (1.0h - _AmbFlat)), half3(0,0,0)) * _AmbientStrength;

                // 太陽・月の光。顔では、影の地図を引く位置を光の側へ出して、前髪の影を拾わない（建物の影は受ける）
                Light ml0 = GetMainLight();
                float3 sp = i.positionWS + n * _LSShadowNormalOffset + ml0.direction * (0.30 * fm + 0.12 * saturate(swim) * (1.0 - fm));   // 水着も、体の丸みが自分に落とす影の段々を拾わない（腕や髪・建物の影は受ける）
                Light ml = GetMainLight(TransformWorldToShadowCoord(sp));
                ml.shadowAttenuation = lerp(ml.shadowAttenuation, 1.0h, (half)saturate(_LSShadowIgnore));
                half att = lerp(ml.shadowAttenuation, smoothstep(0.22h, 0.78h, ml.shadowAttenuation), _ShadowSharp);
                float3 ld = ml.direction;
                ld = normalize(ld - hU * dot(ld, hU) * (_FaceFlat * fm));
                half ndl = dot(ns, ld);
                half r1 = Ramp(ndl, _ShadeStep, 0.10h * saturate(swim));   // 水着は影の境目をやわらかく
                // 肌の影の赤み：付ける所（sk）と、影の奥の色
                bool band1 = _SkinBand > 0.5h && _LSSkinBandA.x > 0.001;
                half sk = band1 ? SkinTone(baseCol.rgb) : 0.0h;
                half cool = sk * (half)_LSSkinBandA.w;
                half r2 = lerp(Ramp(ndl, _Shade2Step), smoothstep(-0.62h, -0.12h, ndl), cool);   // 青紫は、赤の帯のすぐ奥からなだらかに
                half3 dark = lerp(shade * lerp(_Shade2Color.rgb, (half3)_LSSkinCool.rgb, cool), shade, r2);
                half lm = r1 * att;
                // 前髪の下のうすい影（本当の影の代わりに、おでこの上の方ほど濃く）
                if (fm > 0.001h && _FringeShade > 0.001h)
                {
                    float hy = dot(i.positionWS - _LSHeadPos[hk].xyz, hU) / max(_LSHeadPos[hk].w, 0.2);
                    baseCol.rgb *= lerp(half3(1,1,1), shadeTint, (half)smoothstep(-0.005, 0.055, hy) * _FringeShade * fm);
                }
                half3 lcol = ml.color * _LightStrength;
                half3 col = dark * ambient;
                col += lerp(dark, baseCol.rgb, lm) * lcol * max(lm, _ShadeFloor);

                // 肌：影の境目の赤み（足し算の、前からの物。オーバーレイの赤みを使うときは出さない）
                half band = saturate(1.0h - abs(ndl - _ShadeStep) / _ScatterWidth);
                band *= band * max(att, 0.5h) * (band1 ? 0.0h : 1.0h);
                col += baseCol.rgb * _ScatterColor.rgb * band * _ScatterStrength * lcol;

                // 肌：ふちの光とほんのりツヤ
                half nv = saturate(dot(ns, v));
                half rim = pow(1.0h - nv, _RimPower);
                col += baseCol.rgb * _RimColor.rgb * rim * _RimStrength * (lcol * max(lm, 0.35h) + ambient * 0.5h);
                float3 hv = normalize(ml.direction + v);
                half gloss = pow(saturate(dot(ns, hv)), _GlossPower) * _GlossStrength * lm;
                col += lcol * gloss;

                // 肌の影の赤み：光ごとに帯の位置を出して、明るさの割合で平均する（ランプやろうそくの光でも、その光の影の境目に出る）
                half2 bsum = half2(0.0h, 0.0h); half wsum = 0.01h;
                if (band1)
                {
                    // 影の地図の値を 0〜1 に直す（影の濃さが 1 でないと、影の中でも 0 にならないため）
                    float sst = max(_MainLightShadowParams.x, 0.05);
                    half a01 = (half)saturate((ml.shadowAttenuation - 1.0 + sst) / sst);
                    // 少しだけ光の側へ出した所の影：スカートや建物の影の中では帯を出さない。出す長さは、自分の体の丸みを抜ける分だけ（影の側へ深いほど長く。顔は上の影と同じ 30cm）
                    float outL = lerp(0.02 + 0.28 * saturate(-ndl), 0.30, fm);
                    half ao = GetMainLight(TransformWorldToShadowCoord(i.positionWS + n * (_LSShadowNormalOffset + 0.01) + ml0.direction * outL)).shadowAttenuation;
                    half ao01 = lerp((half)saturate((ao - 1.0 + sst) / sst), 1.0h, (half)saturate(_LSShadowIgnore));
                    half sl = dot(lcol, half3(0.30h, 0.59h, 0.11h));
                    half2 b2 = SkinBands(ndl - _ShadeStep);
                    half edge = smoothstep(0.04h, 0.35h, a01) * (1.0h - smoothstep(0.50h, 0.95h, a01)) * r1;   // 髪や服が肌に落とす影のふち
                    bsum += sl * half2(max(b2.x * ao01, edge * (half)(_LSSkinBandA.z / max(_LSSkinBandA.x, 0.001))), b2.y * a01);
                    wsum += sl * lerp(_ShadeFloor, 1.0h, ao01) + dot(ambient, half3(0.30h, 0.59h, 0.11h));
                }

                half3 wash = lcol * max(lm, 0.30h) + ambient * 0.6h;   // つや・ふちに使う明るさ

                // ふちの光（光の来る側を強く）
                half r = smoothstep(_Rim2Start, _Rim2Start + _Rim2Soft, 1.0h - saturate(dot(n, v)));
                r *= saturate(dot(n, ml.direction) * 0.6h + 0.55h) * (1.0h - fm);
                col += (baseCol.rgb * 0.55h + 0.045h) * _Rim2Color.rgb * r * _Rim2Strength * wash;

                // 髪：頭のまわりのつやの輪・毛の流れのつや
                if (_HairRing + _HairFlow > 0.001h)
                {
                    float3 up = hk > 0 ? hU : float3(0,1,0);
                    float3 tdir = up - n * dot(up, n);
                    tdir = tdir / max(length(tdir), 0.05);
                    half th = dot(tdir, hv);
                    half flow = pow(saturate(sqrt(saturate(1.0h - th * th))), 42.0h) * saturate(dot(n, hv));
                    flow = Edge(flow, 0.55h, 0.40h, _GlossSharp * 0.8h) * _HairFlow;
                    half ring = 0.0h;
                    if (hk > 0)
                    {
                        float s = max(_LSHeadPos[hk].w, 0.2);
                        float3 q = (i.positionWS - _LSHeadPos[hk].xyz) / s;
                        float len = length(q);
                        float3 hR = cross(hU, hF);
                        float el = dot(q, hU) / max(len, 0.01);
                        float an = atan2(dot(q, hR), dot(q, hF));
                        // 上のふちはなめらか、下のふちは毛の束ごとに長さがちがう（天使の輪）
                        float str = sin(an * 23.0) * 0.5 + sin(an * 37.0 + 0.7) * 0.3 + sin(an * 9.0 + 2.1) * 0.35;
                        float jagLow = (str * 0.5 + 0.5) * 0.09, jagUp = sin(an * 11.0) * 0.008;
                        float pos = _HairRingPos + 0.22 * dot(v, hU);          // 見る高さで輪が上下に動く
                        float d1 = el - pos;
                        half soft = lerp(0.07h, 0.012h, _GlossSharp);
                        half b = (half)(smoothstep(_HairRingWidth * 0.5 + soft, _HairRingWidth * 0.5 - soft, d1 + jagUp) * smoothstep(-_HairRingWidth * 0.5 - soft * 1.5, -_HairRingWidth * 0.5 + soft * 1.5, d1 + jagLow - 0.045));
                        ring = b * smoothstep(0.25h, 0.65h, saturate(dot(n, v))) * (half)smoothstep(0.182, 0.150, len);
                        // 頭の丸みに沿った面だけ（犬耳・角・飾りの板には出さない）
                        float along = dot(n, q / max(len, 0.01));
                        ring *= (half)smoothstep(0.55, 0.80, along) * _HairRing;
                        flow *= (half)lerp(1.0, smoothstep(0.35, 0.75, along), smoothstep(0.34, 0.26, len));
                    }
                    half g = saturate(max(flow, ring)) ;
                    half3 hc = baseCol.rgb / mx;                                // 髪の色の、明るく鮮やかな色
                    col += (lerp(hc, half3(1,1,1), 0.35h) * 0.30h + baseCol.rgb * 0.45h) * max(g, 0.0h) * max(_HairRing, _HairFlow) * wash;
                }

                // 服：広いつや（黒い服の形が分かるように）
                if (_Sheen > 0.001h)
                {
                    half sh1 = pow(saturate(dot(n, hv)), 9.0h);
                    sh1 = lerp(sh1, Edge(sh1, 0.5h, 0.35h, 0.5h), _GlossSharp * 0.5h);
                    col += _SheenColor.rgb * (0.05h + baseCol.rgb * 0.10h) * sh1 * _Sheen * (1.0h - fm) * wash;
                }

                // 水着：絵のような艶（照りは見る向きに合わせて上の方に置き、光の来る側へ寄せる。部屋の中でも消えない）
                if (swim > 0.001h)
                {
                    float3 cR = UNITY_MATRIX_V[0].xyz, cU = UNITY_MATRIX_V[1].xyz;
                    float side = clamp(dot(ml.direction, cR) * 2.0, -1.0, 1.0);
                    float3 hg = normalize(v + cU * 0.42 + cR * (0.42 * side));
                    float3 dn = n - hg;
                    dn -= cU * dot(dn, cU) * _LSSwimB.z;
                    float dg = length(dn);
                    half glow = (half)exp(-dg * dg * 3.2);
                    half core = (half)smoothstep(_LSSwimB.x + _LSSwimB.y, _LSSwimB.x - _LSSwimB.y, dg);
                    half3 swash = lcol * lerp(0.42h, 0.72h, att) + ambient * 0.6h;   // 明るさは面の向きで切らず、日なた・日かげのちがいだけ
                    half3 tone = lerp(vivid, half3(1,1,1), 0.62h);
                    half3 g2 = vivid * (0.05h + mx * 0.34h) * glow * (half)_LSSwimA.z + tone * (0.16h + mx * 0.34h) * core * (half)_LSSwimA.y;
                    half edge = smoothstep(0.50h, 0.92h, 1.0h - saturate(dot(n, v))) * saturate(0.45h - (half)dot(n, cU) * 0.75h);
                    g2 += (baseCol.rgb * 0.60h + 0.06h) * half3(0.86h, 0.90h, 1.0h) * edge * (half)_LSSwimB.w;
                    // 白や淡い色は、明るさが上限に近くて照りが見えないので、照りの外側へうすい色の影を足して差を出す
                    half pale = smoothstep(0.50h, 0.92h, dot(baseCol.rgb, half3(0.30h, 0.59h, 0.11h)));
                    half3 veil = half3(0.72h, 0.76h, 0.90h) * lerp(half3(1,1,1), vivid, 0.45h);
                    half open = saturate(smoothstep(0.35h, 0.95h, glow) + core);
                    g2 *= 1.0h - 0.45h * pale * (1.0h - core);
                    col = min(col, 1.0h) * lerp(half3(1,1,1), lerp(veil, half3(1,1,1), open), pale * saturate(swim * (half)_LSSwimA.w));
                    col += g2 * swim * swash;
                }

                // ランプなどの光
                InputData inputData = (InputData)0;
                inputData.positionWS = i.positionWS;
                inputData.normalWS = ns;
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                uint pixelLightCount = GetAdditionalLightsCount();
                LIGHT_LOOP_BEGIN(pixelLightCount)
                    Light l = GetAdditionalLight(lightIndex, i.positionWS, half4(1,1,1,1));
                    float3 d2 = normalize(l.direction - hU * dot(l.direction, hU) * (_FaceFlat * fm));
                    half la = Ramp(dot(ns, d2), _ShadeStep) * lerp(l.shadowAttenuation, 1.0h, fm);
                    half3 lc = l.color * l.distanceAttenuation * _LightStrength;
                    col += lerp(shade, baseCol.rgb, la) * lc * max(la, _ShadeFloor);
                    if (band1) { half ll = dot(lc, half3(0.30h, 0.59h, 0.11h)); bsum += ll * SkinBands(dot(ns, d2) - _ShadeStep) * lerp(l.shadowAttenuation, 1.0h, 0.5h); wsum += ll; }
                LIGHT_LOOP_END

                // 肌の影の赤み：絵をかくソフトのオーバーレイと同じ計算で重ねる。その場の明るさで割ってから計算し、暗い夜でも赤く光って見えないようにする
                if (band1)
                {
                    half ev = clamp(wsum, 0.02h, 1.0h);
                    half2 k = saturate(bsum / wsum * 1.2h) * half2((half)_LSSkinBandA.x, (half)_LSSkinBandA.y) * sk;
                    // 濃い肌は同じ赤でも強く見えるので弱める（サラ）。顔は影の境目の幅が広いので少し弱める
                    k *= lerp(0.50h, 1.0h, smoothstep(0.22h, 0.62h, dot(baseCol.rgb, half3(0.30h, 0.59h, 0.11h)))) * lerp(1.0h, 0.75h, fm);
                    half3 g0 = sqrt(saturate(col / ev));
                    half3 g1 = lerp(g0, Overlay3(g0, (half3)_LSSkinBandRed.rgb), k.x);
                    g1 = lerp(g1, Overlay3(g1, (half3)_LSSkinBandOrg.rgb), k.y);
                    col += (g1 * g1 - g0 * g0) * ev;
                }

                // 画面の上限をこえる明るさは、ここで止める（見た目は同じ。こえたままだと、暗い線との境目の中間の色が作れず、ふちが段々に見える）
                col = min(col, 1.0h);
                col = MixFog(col, i.fogFactor);
                return half4(col, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ToonOutline"
            Tags { "LightMode"="SRPDefaultUnlit" }
            Cull Front

            HLSLPROGRAM
            #pragma target 3.5
            #pragma editor_sync_compilation
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float fogFactor : TEXCOORD1; half3 light : TEXCOORD2; half fade : TEXCOORD3; };

            Varyings vert(Attributes i)
            {
                Varyings o;
                float3 posWS = TransformObjectToWorld(i.positionOS.xyz);
                float3 nWS = normalize(TransformObjectToWorldNormal(i.normalOS));
                float3 toCam = GetCameraPositionWS() - posWS;
                float dist = max(length(toCam), 0.05);
                // 画面の高さ 1080 のときに _LinePx 点になる太さ（m）。太さの上限もある
                // 線が画面の1点より細くなると、とぎれて点線のようにかくつくので、_LineMin 点より細くはせず、その分だけ線の色をうすくする（2026-12-30 famuru「線が少しカクついて見える」）
                float onePx = 2.0 * dist / (abs(UNITY_MATRIX_P._m11) * _ScreenParams.y);
                float want = min(onePx * _LinePx * _ScreenParams.y / 1080.0, _LineMax) * (_OutlineWidth / 0.0018);
                float keep = smoothstep(0.12, 0.5, want / (onePx * _LineMin));   // 遠くの小さな人では、線がじゃまにならないように細らせて消す
                float w = max(want, onePx * _LineMin * keep);
                o.fade = (half)saturate(want / max(onePx * _LineMin, 1e-6));
                posWS += nWS * w;
                posWS -= toCam / dist * _LineBack;       // 奥へ下げる：外の輪郭は残り、内側の細かい線は面にかくれる
                o.positionCS = TransformWorldToHClip(posWS);
                o.uv = TRANSFORM_TEX(i.uv, _BaseMap);
                o.fogFactor = ComputeFogFactor(o.positionCS.z);
                // 線も、まわりの明るさに少し合わせる（暗い部屋で線だけ明るく浮かないように）
                half3 a = max(SampleSH(half3(0,0,0)), half3(0,0,0)) + GetMainLight().color * 0.6h;
                o.light = saturate(a);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half3 b = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb * _BaseColor.rgb;
                half mx = max(max(b.r, b.g), max(b.b, 0.02h));
                half3 tint = b * lerp(half3(1,1,1), b / mx, 0.8h) * _LineDark;   // 塗りの色を濃く鮮やかにした線
                half3 col = lerp(_OutlineColor.rgb, tint, _LineMix) * lerp(half3(1,1,1), i.light, 0.6h);
                col = lerp(b * _ShadeColor.rgb * i.light, col, i.fade);
                col = MixFog(col, i.fogFactor);
                return half4(col, 1);
            }
            ENDHLSL
        }

        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
    FallBack "LifeSim/Toon"
}

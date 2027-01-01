using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace LifeSimProto
{
    /// <summary>
    /// キャラの塗り方の種類（2026-12-30 本体。famuru「ゲーム内のトゥーン処理を変更したい」→ 見比べて決める・キャラだけ・輪郭線と顔の影と髪や服の質感）。
    /// 0＝今まで（LifeSim/Toon）、1〜3＝新しい塗り方（LifeSim/ToonStyle）。
    /// 切りかえ：検証パネル（F7）の「カメラ」、または命令 verify toon 0〜3。Default を変えると、はじめからその塗り方になる。
    /// 材質そのものは ApplyToon が作った物を使い、ここではシェーダーと値だけを入れかえる（0 に戻すと元の値に戻る）。
    /// </summary>
    public partial class ProtoBody
    {
        public static int ToonStyleDefault = 1;   // famuru 決定 2026-12-30「見た目はAが良い」
        public static int ToonStyleNow { get; private set; }
        public static readonly string[] ToonStyleNames = { "今まで", "A アニメ調ゲーム風", "B やわらかいイラスト風", "C セルアニメ風" };

        /// <summary>画面全体のぎざぎざ消し（2026-12-30 famuru「線が少しカクついて見える」）：0＝MSAA だけ（今まで）、1＝仕上げの SMAA も使う。</summary>
        public static int EdgeSmooth = 1;
        public static string SetEdgeSmooth(int k)
        {
            EdgeSmooth = k;
            var cam = Camera.main;
            if (cam == null) return "×カメラがない";
            var d = UnityEngine.Rendering.Universal.CameraExtensions.GetUniversalAdditionalCameraData(cam);
            // ぎざぎざ消し（SMAA）は「仕上げ処理」が入っていないと動かない。色合いが変わらないように、仕上げの効果（Volume）は1つも読ませない
            d.renderPostProcessing = k != 0;
            if (k != 0) { NoGrade(); d.volumeLayerMask = 1 << NoGradeLayer; }
            d.antialiasing = k == 0 ? UnityEngine.Rendering.Universal.AntialiasingMode.None : UnityEngine.Rendering.Universal.AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            d.antialiasingQuality = UnityEngine.Rendering.Universal.AntialiasingQuality.High;
            return "ぎざぎざ消し：" + (k == 0 ? "MSAA だけ" : "MSAA＋SMAA") + "（" + cam.name + "・仕上げ " + d.renderPostProcessing + "・HDR " + cam.allowHDR + "・MSAA " + cam.allowMSAA + "・AA " + d.antialiasing + "・種類 " + d.renderType + "・画面 " + cam.pixelWidth + "x" + cam.pixelHeight + "・カメラの数 " + Camera.allCamerasCount + "）";
        }

        const int NoGradeLayer = 2;
        static GameObject noGrade;
        /// <summary>初期設定に入っている色の補正（トーンマップ・ブルームなど）を、全部「なし」で上書きする。</summary>
        static void NoGrade()
        {
            if (noGrade != null) return;
            noGrade = new GameObject("NoGradeVolume") { layer = NoGradeLayer };
            Object.DontDestroyOnLoad(noGrade);
            noGrade.AddComponent<RenderScaleKeeper>();
            var v = noGrade.AddComponent<Volume>();
            v.isGlobal = true; v.priority = 1000f;
            var p = ScriptableObject.CreateInstance<VolumeProfile>();
            foreach (var t in new[] { typeof(UnityEngine.Rendering.Universal.Tonemapping), typeof(UnityEngine.Rendering.Universal.Bloom), typeof(UnityEngine.Rendering.Universal.Vignette), typeof(UnityEngine.Rendering.Universal.ColorAdjustments),
                typeof(UnityEngine.Rendering.Universal.WhiteBalance), typeof(UnityEngine.Rendering.Universal.LiftGammaGain), typeof(UnityEngine.Rendering.Universal.ShadowsMidtonesHighlights), typeof(UnityEngine.Rendering.Universal.SplitToning),
                typeof(UnityEngine.Rendering.Universal.ColorCurves), typeof(UnityEngine.Rendering.Universal.ChannelMixer), typeof(UnityEngine.Rendering.Universal.ChromaticAberration), typeof(UnityEngine.Rendering.Universal.LensDistortion),
                typeof(UnityEngine.Rendering.Universal.FilmGrain), typeof(UnityEngine.Rendering.Universal.MotionBlur), typeof(UnityEngine.Rendering.Universal.DepthOfField), typeof(UnityEngine.Rendering.Universal.PaniniProjection) })
                p.Add(t, true);   // 作ったばかりの値＝効果なし。true＝全部の項目を上書き
            v.sharedProfile = p;
        }

        public static float ScaleTarget = 1440f;
        /// <summary>画面の大きさが変わったら、描く大きさを合わせ直す。</summary>
        internal static void KeepScale() { if (scaleAuto && EdgeSmooth != 0 && scaleFor > 0 && scaleFor != Screen.height) SetRenderScale(0f); }
        static bool scaleAuto = true; static int scaleFor;
        static void ScaleBack()   // ゲームを止めたら、設定のファイルの値（1倍）に戻す
        {
            var a = GraphicsSettings.currentRenderPipeline as UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset;
            if (a != null) a.renderScale = 1f;
            Application.quitting -= ScaleBack;
        }

        /// <summary>大きく描いてから縮める倍率（1＝そのまま。線や服のふちがなめらかになる。重さは画面の絵を描く分だけ増える）。</summary>
        public static string SetRenderScale(float k)
        {
            var a = GraphicsSettings.currentRenderPipeline as UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset;
            if (a == null) return "×使えない";
            // 0＝自動：画面の高さが 1440 点より小さいとき、1440 点ぶんの細かさで描いて縮める（大きな画面ではそのまま）
            scaleAuto = k <= 0f;
            if (scaleAuto) k = Mathf.Clamp(ScaleTarget / Mathf.Max(200f, Screen.height), 1f, 2f);
            a.renderScale = Mathf.Clamp(Mathf.Round(k * 20f) / 20f, 0.5f, 2f);
            scaleFor = Screen.height;
            return "描く大きさ " + a.renderScale.ToString("0.00") + "倍・MSAA " + a.msaaSampleCount;
        }

        enum ToonPart { Skin, Hair, Cloth, Detail, Mixed }   // Mixed＝肌と服が1枚の絵にまとまった材質（シルヴィエル・ロッテ・セレネ・双子の色の表）。   // Detail＝目・口の中など（つややふちの光を付けない）

        static Shader styleShader; static bool styleLooked;
        static readonly List<ProtoBody> styleBodies = new List<ProtoBody>();
        static readonly Dictionary<Material, Material> styleKeep = new Dictionary<Material, Material>();   // 材質 → 今までの値の控え
        const int HeadSlots = 128;
        static readonly Vector4[] headPos = new Vector4[HeadSlots], headFwd = new Vector4[HeadSlots], headUp = new Vector4[HeadSlots];
        static readonly ProtoBody[] headOwner = new ProtoBody[HeadSlots];
        static bool styleHooked;

        int headSlot; Transform styleHead; Quaternion styleHeadRel = Quaternion.identity; float styleHeadSize = 1f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetToonStyle()
        {
            styleShader = null; styleLooked = false; styleBodies.Clear(); styleKeep.Clear();
            System.Array.Clear(headOwner, 0, HeadSlots);
            ToonStyleNow = ToonStyleDefault; SwimGlossNow = SwimGlossDefault;
            if (styleHooked) { RenderPipelineManager.beginContextRendering -= SendHeads; styleHooked = false; }
        }

        /// <summary>キャラを作ったとき（Create の終わり）に呼ぶ。まだ動きを流す前の基本の姿勢で。</summary>
        void InitToonStyle(string letter)
        {
            if (!real || model == null || !ToonEnabled) return;
            if (Camera.main != null && !styleBodies.Exists(b => b != null)) { SetEdgeSmooth(EdgeSmooth); if (EdgeSmooth != 0) { Application.quitting -= ScaleBack; Application.quitting += ScaleBack; SetRenderScale(0f); } }
            if (!styleHooked) { RenderPipelineManager.beginContextRendering += SendHeads; styleHooked = true; }
            styleBodies.RemoveAll(b => b == null);
            styleBodies.Add(this);
            if (bones != null && bones.TryGetValue("Head", out styleHead) && styleHead != null)
            {
                styleHeadRel = Quaternion.Inverse(styleHead.rotation) * transform.rotation;
                Transform top;
                if (bones.TryGetValue("HeadTop_End", out top) && top != null) styleHeadSize = Mathf.Clamp(model.lossyScale.y, 0.5f, 1.5f);
                for (int i = 1; i < HeadSlots; i++) if (headOwner[i] == null) { headOwner[i] = this; headSlot = i; break; }
            }
            foreach (var r in model.GetComponentsInChildren<Renderer>(true))
            {
                uint mark = (uint)headSlot | ((letter != null && SwimGlossFor.Contains(letter) ? SwimMark(r) : 0u) << 8);
                var sk = r as SkinnedMeshRenderer; if (sk != null) { sk.SetShaderUserValue(mark); continue; }
                var mr = r as MeshRenderer; if (mr != null) mr.SetShaderUserValue(mark);
            }
            SetSwimGloss(SwimGlossNow);
            InitSkinBand();   // 肌の影の赤み（ProtoBody.SkinBand.cs。2027-01-01）
            if (ToonStyleNow != 0) StyleMaterials(this, new HashSet<Material>());
        }

        // ---- 水着の艶（2026-12-30 famuru「水着の質感を絵のような艶のある質感に」）
        // 材質は制服や下着と同じ物を使っている子がいるので、材質ではなく部品（Outfit_Swim_…）に印を付けて、シェーダーの中で艶を足す
        /// <summary>艶を付ける水着の名簿（キャラの記号）。famuru 決定 2026-12-30：ルピナ C・サラ Y・コーデリア AA だけ。ほかの水着は艶なし。足すときはここに記号を足す。</summary>
        static readonly HashSet<string> SwimGlossFor = new HashSet<string> { "C", "Y", "AA" };
        public static int SwimGlossDefault = 2;
        public static int SwimGlossNow = SwimGlossDefault;
        public static readonly string[] SwimGlossNames = { "なし", "ひかえめ", "しっかり" };

        /// <summary>水着の部品なら艶の強さ（0〜255）。肌の部品・透けるパレオ・水着でない部品は 0。フリルやひもは弱く。</summary>
        static uint SwimMark(Renderer r)
        {
            string n = r.gameObject.name;
            if (!n.StartsWith("Outfit_Swim_") || n.Contains("Skin") || n.Contains("Pareo")) return 0;
            foreach (var m in r.sharedMaterials) if (m != null && PartOf(m.name, n) != ToonPart.Cloth) return 0;
            return n.Contains("Trim") ? 150u : 255u;
        }

        public static string SetSwimGloss(int k)
        {
            SwimGlossNow = Mathf.Clamp(k, 0, SwimGlossNames.Length - 1);
            SwimValues(SwimGlossNow == 0 ? 0f : SwimGlossNow == 1 ? 0.55f : 1f, 1.25f, 1.1f, 1f, 0.16f, 0.065f, 0.6f, 1.2f);
            return "水着の艶：" + SwimGlossNames[SwimGlossNow];
        }

        /// <summary>値を直に入れる（見ながら合わせる用）。強さ・照り・明るみ・地の色の深さ・照りの大きさ・ふちのぼかし・たて伸ばし・照り返し。</summary>
        public static string SwimValues(float all, float core, float glow, float deep, float size, float soft, float tall, float edge)
        {
            Shader.SetGlobalVector("_LSSwimA", new Vector4(all, core, glow, deep));
            Shader.SetGlobalVector("_LSSwimB", new Vector4(size, Mathf.Max(0.01f, soft), Mathf.Clamp01(tall), edge));
            return "水着の艶の値 " + all + " " + core + " " + glow + " " + deep + " " + size + " " + soft + " " + tall + " " + edge;
        }

        /// <summary>頭の位置と向きを、描く直前にまとめて送る。</summary>
        static void SendHeads(ScriptableRenderContext ctx, List<Camera> cams)
        {
            if (ToonStyleNow == 0) return;
            for (int i = 1; i < HeadSlots; i++)
            {
                var b = headOwner[i];
                if (b == null || b.styleHead == null) continue;
                Quaternion q = b.styleHead.rotation * b.styleHeadRel;
                Vector3 up = q * Vector3.up, fw = q * Vector3.forward;
                Vector3 p = b.styleHead.position + up * (0.075f * b.styleHeadSize) + fw * (0.01f * b.styleHeadSize);
                headPos[i] = new Vector4(p.x, p.y, p.z, b.styleHeadSize); headFwd[i] = fw; headUp[i] = up;
            }
            Shader.SetGlobalVectorArray("_LSHeadPos", headPos); Shader.SetGlobalVectorArray("_LSHeadFwd", headFwd); Shader.SetGlobalVectorArray("_LSHeadUp", headUp);
        }

        /// <summary>塗り方を切りかえる（ゲーム中でもよい）。</summary>
        public static string SetToonStyle(int k)
        {
            k = Mathf.Clamp(k, 0, ToonStyleNames.Length - 1);
            if (k != 0 && !StyleShaderOk()) return "×新しい塗り方のシェーダーが使えない";
            ToonStyleNow = k;
            styleBodies.RemoveAll(b => b == null);
            var done = new HashSet<Material>();
            foreach (var b in styleBodies) StyleMaterials(b, done);
            return "塗り方：" + ToonStyleNames[k] + "（材質 " + done.Count + "）";
        }

        static bool StyleShaderOk()
        {
            if (!styleLooked) { styleLooked = true; styleShader = Shader.Find("LifeSim/ToonStyle"); if (styleShader != null && !styleShader.isSupported) styleShader = null; }
            return styleShader != null;
        }

        static void StyleMaterials(ProtoBody b, HashSet<Material> done)
        {
            if (b.model == null || !StyleShaderOk()) return;
            foreach (var r in b.model.GetComponentsInChildren<Renderer>(true))
                foreach (var m in r.sharedMaterials)
                {
                    if (m == null || m.shader == null || !done.Add(m)) continue;
                    string sn = m.shader.name;
                    if (sn == "LifeSim/ToonSheer") { SheerStyle(m); continue; }
                    if (sn != "LifeSim/Toon" && sn != "LifeSim/ToonStyle") continue;
                    ApplyStyle(m, r.gameObject.name);
                }
        }

        static ToonPart PartOf(string mat, string obj)
        {
            if (mat.Contains("SharedPalette") || mat.Contains("CharK_Body") || (!obj.StartsWith("Face_") && (mat.Contains("CharB_Uniform") || (mat.Contains("tripo_mat") && obj.StartsWith("Body_"))))) return ToonPart.Mixed;
            if (obj.StartsWith("Hair_") || mat.Contains("Hair") || mat.Contains("Tail") || mat.Contains("Fur") || mat.Contains("EarInner") || mat.Contains("Wing")) return ToonPart.Hair;
            if (!mat.Contains("FaceEyes") && !mat.Contains("FaceMouth") && (mat.Contains("Mouth") || mat.Contains("Eyes") || mat.Contains("Teeth") || mat.Contains("Expression") || mat.Contains("FaceParts") || mat.Contains("Detail"))) return ToonPart.Detail;
            if (IsSkinMat(mat) || obj == "Body_MobHead" || obj.StartsWith("Face_")) return ToonPart.Skin;
            return ToonPart.Cloth;
        }

        static void ApplyStyle(Material m, string obj)
        {
            Material keep;
            if (!styleKeep.TryGetValue(m, out keep) || keep == null) { ToonTune.Restore(m); keep = new Material(m); styleKeep[m] = keep; }
            m.shader = ToonStyleNow == 0 ? toonShader : styleShader;
            m.CopyPropertiesFromMaterial(keep);
            bool noLine = m.name.EndsWith("_ToonNoLine");
            if (ToonStyleNow != 0) StyleValues(m, PartOf(m.name, obj), obj.StartsWith("Face_"));
            m.SetShaderPassEnabled("SRPDefaultUnlit", !noLine);
            ToonTune.Rebase(m);
        }

        /// <summary>透ける布（ToonSheer）：シェーダーはそのまま、影の色と境目だけを服に合わせる。</summary>
        static void SheerStyle(Material m)
        {
            Material keep;
            if (!styleKeep.TryGetValue(m, out keep) || keep == null) { ToonTune.Restore(m); keep = new Material(m); styleKeep[m] = keep; }
            m.CopyPropertiesFromMaterial(keep);
            if (ToonStyleNow != 0)
            {
                m.SetColor("_ShadeColor", ToonStyleNow == 2 ? C(0.76f, 0.74f, 0.86f) : ToonStyleNow == 1 ? C(0.68f, 0.67f, 0.84f) : C(0.70f, 0.68f, 0.78f));
                m.SetFloat("_ShadeSoftness", ToonStyleNow == 2 ? 0.36f : 0.045f);
                m.SetFloat("_LightStrength", 0.9f);
            }
            ToonTune.Rebase(m);
        }

        static Color C(float r, float g, float b) { return new Color(r, g, b, 1f); }

        /// <summary>見た目の種類ごとの値の表。</summary>
        static void StyleValues(Material m, ToonPart p, bool facePart)
        {
            bool skin = p == ToonPart.Skin, hair = p == ToonPart.Hair, cloth = p == ToonPart.Cloth, mixed = p == ToonPart.Mixed;
            // 今までの材質に無い項目は、写すと値が決まらないので、ここで全部入れる（新しい項目を足したら、ここにも足す）
            m.SetColor("_ScatterColor", C(1f, 0.42f, 0.32f)); m.SetColor("_RimColor", C(1f, 0.9f, 0.85f));
            m.SetColor("_Shade2Color", Color.white); m.SetFloat("_Shade2Step", -0.45f); m.SetFloat("_ShadeSat", 0f); m.SetFloat("_ShadeFloor", 0.25f);
            m.SetFloat("_AmbFlat", 0f); m.SetFloat("_ShadowSharp", 0f); m.SetFloat("_FringeShade", 0f);
            m.SetColor("_Rim2Color", C(1f, 0.97f, 0.92f)); m.SetFloat("_Rim2Strength", 0f); m.SetFloat("_Rim2Start", 0.62f); m.SetFloat("_Rim2Soft", 0.12f);
            m.SetFloat("_HairRing", 0f); m.SetFloat("_HairRingPos", 0.52f); m.SetFloat("_HairRingWidth", 0.07f); m.SetFloat("_HairFlow", 0f); m.SetFloat("_GlossSharp", 1f);
            m.SetFloat("_Sheen", 0f); m.SetColor("_SheenColor", C(0.80f, 0.86f, 1f));
            m.SetFloat("_LinePx", 1.6f); m.SetFloat("_LineMax", 0.004f); m.SetFloat("_LineMin", 1.4f); m.SetFloat("_LineMix", 0.5f); m.SetFloat("_LineDark", 0.35f);
            m.SetFloat("_SkinBand", ToonStyleNow == 3 ? 0f : skin ? 1f : mixed ? 2f : 0f);   // 肌の影の赤み（ProtoBody.SkinBand.cs）。2＝肌と服が1枚の絵のキャラは、色で肌を見分ける
            // 種類によらず同じ所
            m.SetFloat("_FaceSmooth", skin || mixed || p == ToonPart.Detail ? 0.92f : 0f); m.SetColor("_FaceShade", ToonStyleNow == 2 ? C(0.97f, 0.80f, 0.78f) : ToonStyleNow == 1 ? C(0.96f, 0.74f, 0.73f) : C(0.93f, 0.72f, 0.70f));
            m.SetFloat("_FaceFlat", 0.55f);
            m.SetFloat("_LineBack", hair ? 0.006f : (skin ? 0.004f : 0.003f));
            switch (ToonStyleNow)
            {
                case 1:   // A アニメ調ゲーム風：くっきりした影・部位ごとの影の色・つやとふちの光・色つきの線
                    m.SetFloat("_LightStrength", 0.90f); m.SetFloat("_FringeShade", skin ? 0.42f : 0f);
                    m.SetColor("_ShadeColor", skin ? C(0.96f, 0.74f, 0.73f) : hair ? C(0.74f, 0.66f, 0.76f) : C(0.68f, 0.67f, 0.84f));
                    m.SetFloat("_ShadeSat", hair ? 0.45f : 0.1f);
                    m.SetFloat("_ShadeSoftness", skin ? 0.13f : 0.045f);
                    m.SetFloat("_ShadeStep", skin ? 0f : 0.05f);
                    m.SetFloat("_ShadeFloor", 0.42f);
                    m.SetColor("_Shade2Color", skin ? C(0.97f, 0.88f, 0.90f) : C(0.80f, 0.78f, 0.88f));
                    m.SetFloat("_AmbFlat", 0.6f); m.SetFloat("_ShadowSharp", 0.8f);
                    m.SetFloat("_ScatterStrength", skin ? 0.12f : 0f); m.SetFloat("_ScatterWidth", 0.22f);
                    m.SetFloat("_RimStrength", skin ? 0.10f : 0f); m.SetFloat("_GlossStrength", 0f);
                    m.SetFloat("_Rim2Strength", skin ? 0.25f : hair ? 0.55f : cloth ? 1.0f : 0f); m.SetFloat("_Rim2Start", 0.66f); m.SetFloat("_Rim2Soft", 0.08f);
                    m.SetFloat("_HairRing", hair ? 0.8f : 0f); m.SetFloat("_HairFlow", hair ? 0.24f : 0f); m.SetFloat("_GlossSharp", 0.85f);
                    m.SetFloat("_Sheen", cloth ? 0.8f : 0f);
                    m.SetFloat("_LinePx", facePart || skin ? 1.3f : 1.7f); m.SetFloat("_LineMax", 0.0032f);
                    m.SetColor("_OutlineColor", skin ? C(0.42f, 0.20f, 0.18f) : C(0.13f, 0.10f, 0.14f));
                    m.SetFloat("_LineMix", hair ? 0.75f : skin ? 0.25f : 0.5f); m.SetFloat("_LineDark", 0.30f);
                    break;
                case 2:   // B やわらかいイラスト風：なめらかな影・細い色つきの線・ふんわりしたつや
                    m.SetFloat("_LightStrength", 0.88f); m.SetFloat("_FringeShade", skin ? 0.36f : 0f);
                    m.SetColor("_ShadeColor", skin ? C(0.97f, 0.80f, 0.78f) : hair ? C(0.82f, 0.74f, 0.80f) : C(0.76f, 0.74f, 0.86f));
                    m.SetFloat("_ShadeSat", hair ? 0.35f : 0.05f);
                    m.SetFloat("_ShadeSoftness", skin ? 0.45f : 0.36f);
                    m.SetFloat("_ShadeStep", 0.08f);
                    m.SetFloat("_ShadeFloor", 0.48f);
                    m.SetColor("_Shade2Color", C(0.92f, 0.88f, 0.94f)); m.SetFloat("_Shade2Step", -0.4f);
                    m.SetFloat("_AmbFlat", 0.45f); m.SetFloat("_ShadowSharp", 0f);
                    m.SetFloat("_ScatterStrength", skin ? 0.20f : 0f); m.SetFloat("_ScatterWidth", 0.45f);
                    m.SetFloat("_RimStrength", skin ? 0.20f : 0f); m.SetFloat("_GlossStrength", skin ? 0.03f : 0f);
                    m.SetFloat("_Rim2Strength", skin ? 0.10f : hair ? 0.45f : cloth ? 0.7f : 0f); m.SetFloat("_Rim2Start", 0.45f); m.SetFloat("_Rim2Soft", 0.5f);
                    m.SetFloat("_HairRing", hair ? 0.55f : 0f); m.SetFloat("_HairRingWidth", 0.12f); m.SetFloat("_HairFlow", hair ? 0.25f : 0f); m.SetFloat("_GlossSharp", 0f);
                    m.SetFloat("_Sheen", cloth ? 0.7f : 0f);
                    m.SetFloat("_LinePx", facePart || skin ? 0.9f : 1.1f); m.SetFloat("_LineMax", 0.0022f);
                    m.SetColor("_OutlineColor", skin ? C(0.62f, 0.34f, 0.30f) : C(0.26f, 0.20f, 0.24f));
                    m.SetFloat("_LineMix", hair ? 0.85f : skin ? 0.35f : 0.6f); m.SetFloat("_LineDark", 0.42f);
                    break;
                default:  // C セルアニメ風：影は1段だけではっきり・つやと光なし・はっきりした線
                    m.SetFloat("_LightStrength", 0.90f); m.SetFloat("_FringeShade", skin ? 0.30f : 0f);
                    m.SetColor("_ShadeColor", skin ? C(0.93f, 0.72f, 0.70f) : hair ? C(0.72f, 0.64f, 0.70f) : C(0.70f, 0.68f, 0.78f));
                    m.SetFloat("_ShadeSat", hair ? 0.25f : 0f);
                    m.SetFloat("_ShadeSoftness", skin ? 0.05f : 0.015f);
                    m.SetFloat("_ShadeStep", skin ? -0.05f : 0f);
                    m.SetFloat("_ShadeFloor", 0.45f);
                    m.SetFloat("_AmbFlat", 1f); m.SetFloat("_ShadowSharp", 1f);
                    m.SetFloat("_ScatterStrength", 0f); m.SetFloat("_RimStrength", 0f); m.SetFloat("_GlossStrength", 0f);
                    m.SetFloat("_LinePx", facePart || skin ? 1.7f : 2.1f); m.SetFloat("_LineMax", 0.004f);
                    m.SetColor("_OutlineColor", skin ? C(0.24f, 0.12f, 0.12f) : C(0.07f, 0.06f, 0.08f));
                    m.SetFloat("_LineMix", 0.15f); m.SetFloat("_LineDark", 0.25f);
                    break;
            }
            if (p == ToonPart.Detail)   // 目や口の部品：まわりの肌と同じ影にする
            {
                m.SetColor("_ShadeColor", m.GetColor("_FaceShade")); m.SetFloat("_ShadeSat", 0.1f); m.SetFloat("_ShadeSoftness", 0.13f);
                m.SetFloat("_FringeShade", ToonStyleNow == 1 ? 0.42f : ToonStyleNow == 2 ? 0.36f : 0.30f);
                m.SetColor("_Shade2Color", C(0.97f, 0.88f, 0.90f));
            }
            if (mixed)   // 肌も服も入っているので、間を取る（顔の所だけは FaceMask で肌の影になる）
            {
                m.SetColor("_ShadeColor", C(0.86f, 0.71f, 0.75f));
                m.SetFloat("_FringeShade", 0.38f);
                if (ToonStyleNow == 1) { m.SetFloat("_ShadeSoftness", 0.10f); m.SetFloat("_Sheen", 0.3f); m.SetFloat("_Rim2Strength", 0.45f); m.SetColor("_Shade2Color", C(0.93f, 0.86f, 0.90f)); }
            }
        }

        /// <summary>確認用：材質の名前と、肌・髪・服のどれとして塗るか。</summary>
        public static string ToonPartList()
        {
            var sb = new System.Text.StringBuilder();
            foreach (var b in styleBodies)
            {
                if (b == null || b.model == null) continue;
                sb.AppendLine("■ " + b.gameObject.name + "（頭の番号 " + b.headSlot + "）");
                foreach (var r in b.model.GetComponentsInChildren<Renderer>(true))
                    foreach (var m in r.sharedMaterials) if (m != null) sb.AppendLine("  " + r.gameObject.name + "｜" + m.name + "｜" + PartOf(m.name, r.gameObject.name) + "｜" + m.shader.name);
            }
            return sb.ToString();
        }
    }

    /// <summary>ぎざぎざ消しの置き場（NoGradeVolume）に付ける。画面の大きさを見るだけ。</summary>
    public class RenderScaleKeeper : MonoBehaviour { void Update() { ProtoBody.KeepScale(); } }
}

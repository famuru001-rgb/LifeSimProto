using UnityEngine;

namespace LifeSimProto
{
    /// <summary>
    /// 肌の影の赤み（2027-01-01。famuru「ゲーム内で肌に光が当たる時にこの表現をできる？」→「進めて」）。
    /// 光と影の境目に、赤をオーバーレイで重ねる（血の通った肌に見せる描き方）。塗り方 A・B（LifeSim/ToonStyle）の肌だけに効く。
    /// 0＝なし（前と同じ見た目）、1＝赤の帯だけ、2＝赤の帯＋影の奥を青紫へ（はじめの設定）、3＝2＋明るい側に細いオレンジの帯。
    /// 切りかえ：検証パネル（F7）の「カメラ」→「肌の影の赤み」、または命令 verify skinband 0〜3（強さ 0＝ひかえめ・1＝しっかり）。
    /// どの材質に付けるかは ProtoBody.ToonStyle.cs の _SkinBand（1＝肌、2＝肌と服が1枚の絵のキャラ：色で肌を見分ける）。
    /// </summary>
    public partial class ProtoBody
    {
        public static int SkinBandDefault = 2, SkinBandPowerDefault = 0;
        public static int SkinBandNow { get; private set; }
        public static int SkinBandPower { get; private set; }
        public static readonly string[] SkinBandNames = { "なし（前と同じ）", "① 赤の帯だけ", "② 赤＋影の奥を青紫", "③ ②＋オレンジの帯" };
        public static readonly string[] SkinBandPowerNames = { "ひかえめ", "しっかり" };

        // 重ねる色は「画面の色の値」（絵をかくソフトのオーバーレイと同じ計算にするため）
        static Color skinRed = new Color(0.88f, 0.47f, 0.49f), skinOrange = new Color(0.85f, 0.52f, 0.36f), skinCool = new Color(0.84f, 0.87f, 1f);
        static Vector4 skinBandV;   // 赤・オレンジ・落ちる影のふち・影の奥
        static bool skinBandReady;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetSkinBand() { skinBandReady = false; SkinBandNow = SkinBandDefault; SkinBandPower = SkinBandPowerDefault; Shader.SetGlobalVector("_LSSkinBandA", Vector4.zero); }

        /// <summary>最初のキャラを作ったときに1回だけ送る（InitToonStyle から）。</summary>
        static void InitSkinBand() { if (!skinBandReady) SetSkinBand(SkinBandNow, SkinBandPower); }

        /// <summary>肌の影の赤みを切りかえる（ゲーム中でもよい）。</summary>
        public static string SetSkinBand(int kind, int power)
        {
            SkinBandNow = Mathf.Clamp(kind, 0, SkinBandNames.Length - 1);
            SkinBandPower = Mathf.Clamp(power, 0, SkinBandPowerNames.Length - 1);
            float k = SkinBandPower == 0 ? 0.34f : 0.62f;   // 2027-01-01 昼の写真で合わせた（0.55 と赤 1,.56,.57 では日焼けのように見えた）
            SkinBandValues(SkinBandNow >= 1 ? k : 0f, SkinBandNow >= 3 ? k * 0.8f : 0f, SkinBandNow >= 1 ? k * 0.85f : 0f, SkinBandNow >= 2 ? 1f : 0f);
            return "肌の影の赤み：" + SkinBandNames[SkinBandNow] + (SkinBandNow == 0 ? "" : "・" + SkinBandPowerNames[SkinBandPower]);
        }

        /// <summary>値を直に入れる（見ながら合わせる用）。赤の帯・オレンジの帯・落ちる影のふちの赤み・影の奥を青紫へ寄せる量（どれも 0〜1）。</summary>
        public static string SkinBandValues(float red, float orange, float cast, float cool)
        {
            skinBandReady = true;
            skinBandV = new Vector4(Mathf.Clamp01(red), Mathf.Clamp01(orange), Mathf.Clamp01(cast), Mathf.Clamp01(cool));
            Shader.SetGlobalVector("_LSSkinBandA", skinBandV);
            Shader.SetGlobalVector("_LSSkinBandRed", skinRed);
            Shader.SetGlobalVector("_LSSkinBandOrg", skinOrange);
            Shader.SetGlobalVector("_LSSkinCool", skinCool.linear);
            return "肌の影の赤みの値 赤 " + skinBandV.x + "・オレンジ " + skinBandV.y + "・落ちる影のふち " + skinBandV.z + "・影の奥 " + skinBandV.w;
        }
    }
}

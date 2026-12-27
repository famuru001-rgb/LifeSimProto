using UnityEngine;

namespace LifeSimProto
{
    /// <summary>
    /// 透ける布（2026-12-25 キャラY_サラ。水着のパレオと、ブラのレースの縁）。
    /// 材質の名前に Sheer が入っているものだけ、LifeSim/ToonSheer（画像の不透明度の分だけ透ける）で塗る。
    /// ほかの材質は今までどおり LifeSim/Toon。シェーダーが無い・使えないときも LifeSim/Toon（透けない）に戻る。
    /// SheerEnabled = false で、全部を今までどおりにする。
    /// </summary>
    public partial class ProtoBody
    {
        public static bool SheerEnabled = true;
        static Shader sheerShader;
        static bool sheerLooked;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetSheer() { sheerShader = null; sheerLooked = false; }

        /// <summary>その材質に使うトゥーンのシェーダー（ApplyToon から呼ぶ）</summary>
        static Shader ToonShaderFor(string materialName)
        {
            if (!SheerEnabled || materialName == null || !materialName.Contains("Sheer")) return toonShader;
            if (!sheerLooked)
            {
                sheerLooked = true;
                sheerShader = Shader.Find("LifeSim/ToonSheer");
                if (sheerShader == null || !sheerShader.isSupported) { Debug.LogWarning("透ける布のシェーダーが使えません（透けない塗り方で出します）"); sheerShader = null; }
            }
            return sheerShader != null ? sheerShader : toonShader;
        }
    }
}

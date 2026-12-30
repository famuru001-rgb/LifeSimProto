using System.Collections.Generic;
using UnityEngine;

namespace LifeSimProto
{
    /// <summary>
    /// 歩く時の腕の通り道を、キャラと服ごとの幅で決める（2026-12-27 famuru「ミレイユだけで試す」。キャラD_ミレイユ）。
    /// 市販のゲームの歩き（わき 約3〜15度・ひじから先 約0〜20度）に近づけるため、手をすその すぐ外に通す。
    /// 表に無いキャラは、今までどおり ProtoBody.Walk.cs の WalkingRoom の幅で動く（ここは何もしない）。
    /// キャラを足す時は WalkFits に1行足す。数字は、腰の真ん中から手首までの幅（m）。
    /// </summary>
    public partial class ProtoBody
    {
        public static bool WalkFitEnabled = true;

        public sealed class WalkFit
        {
            public float uniform, casual, swim, underwear;
            public bool casualShoes;            // 私服でも靴をはいている（素足の表を使わない）
            public float For(string outfit)
            {
                switch (outfit)
                {
                    case "Casual": return casual;
                    case "Swim": return swim;
                    case "Underwear": return underwear;
                    default: return uniform;
                }
            }
        }
        public static readonly Dictionary<string, WalkFit> WalkFits = new Dictionary<string, WalkFit>
        {
            { "D", new WalkFit { uniform = .238f, casual = .250f, swim = .205f, underwear = .192f, casualShoes = true } },
            { "T", new WalkFit { uniform = .220f, casual = .222f, swim = .212f, underwear = .192f, casualShoes = true } },   // ハンナ（2026-12-30 famuru「OK」。すその半分 196mm＋24mm。私服はすその折り返しの半分 198mm＋24mm・スニーカー）
        };

        WalkFit CurrentFit()
        {
            WalkFit fit;
            string letter = testMode ? testLetter : sim != null ? sim.Letter : null;
            return WalkFitEnabled && real && letter != null && WalkFits.TryGetValue(letter, out fit) ? fit : null;
        }

        /// <summary>手首を通す幅（m）。表に無いキャラは今までの式のまま。</summary>
        float SleeveWidth(WalkSide s)
        {
            WalkFit fit = CurrentFit();
            return fit != null ? fit.For(curOutfit) : (s.sole == s.shoes ? 1f : .85f) * walkRoom.x;
        }

        /// <summary>素足の足裏の表を使う服か。表に無いキャラは今までどおり、制服のほかは素足の表。</summary>
        bool BareSoles()
        {
            if (!real || curOutfit == null || curOutfit == "Uniform") return false;
            WalkFit fit = curOutfit == "Casual" ? CurrentFit() : null;
            return fit == null || !fit.casualShoes;
        }
    }
}

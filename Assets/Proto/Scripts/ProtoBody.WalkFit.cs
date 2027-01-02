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
            { "T", new WalkFit { uniform = .220f, casual = .216f, swim = .212f, underwear = .192f, casualShoes = true } },   // ハンナ（2026-12-30 famuru「OK」。すその半分 196mm＋24mm。私服はすその折り返しの半分 192mm＋24mm・スニーカー）
            { "N", new WalkFit { uniform = .242f, casual = .252f, swim = .213f, underwear = .211f, casualShoes = true } },   // モニカ（2027-01-01 試し11 で +9mm したが、試し12 で腰の横幅を戻したので元の数字。2026-12-31 famuru「OK」。すその半分 228mm。手首はすそより 9cm 上を通るので＋14mm。水着・下着は腰まわりの半分 189mm＋22〜24mm。私服は手首の高さで 10mm 広いので＋10mm（試し13）。寝間着・タオルは制服の数）
            { "G", new WalkFit { uniform = .216f, casual = .200f, swim = .191f, underwear = .182f, casualShoes = true } },   // ロッテ 試し13（2027-01-01 famuru「OK」）。すその半分 192mm・水着のひもの外 167mm・腰の半分 158mm に 24mm ずつ。私服は 試し15（2027-01-02）。折り返しのすその外 168mm ＋そで口の分
            { "X", new WalkFit { uniform = .220f, casual = .220f, swim = .203f, underwear = .200f, casualShoes = true } },   // デイジー（2027-01-01）。すその半分 196mm・水着のひもの外 179mm・下着のひもの外 176mm に 24mm ずつ。私服はまだ無いので制服と同じ
            { "AD", new WalkFit { uniform = .213f, casual = .213f, swim = .188f, underwear = .188f, casualShoes = true } },   // スカーレット（2027-01-01）。すその半分 189mm・腰の肌の外 164mm に 24mm ずつ。私服はまだ無いので制服と同じ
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

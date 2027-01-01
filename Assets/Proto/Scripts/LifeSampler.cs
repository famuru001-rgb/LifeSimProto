using System.IO;
using System.Text;
using UnityEngine;

namespace LifeSimProto
{
    /// <summary>
    /// 試験用：寮生が、いつ・どこで・何の服でいるかを、ゲームの2分ごとに書き出す（命令 verify sample on／off → Logs\暮らしの記録.csv。2027-01-02 本体）。
    /// 服の使い分けと、ほかの人の部屋への出入りを数で確かめるため。ふだんは動かない。
    /// </summary>
    public class LifeSampler : MonoBehaviour
    {
        static LifeSampler now;
        StringBuilder sb = new StringBuilder();
        double next; int rows;
        static string PathOf { get { return Path.GetFullPath(Path.Combine(Application.dataPath, "../Logs/暮らしの記録.csv")); } }

        public static string Switch(bool on)
        {
            if (on)
            {
                if (now != null) Destroy(now.gameObject);
                now = new GameObject("LifeSampler").AddComponent<LifeSampler>();
                now.sb.AppendLine("日,分,休日,記号,状態,服,着る物,場所,ほかの人の部屋,行動");
                SimCharacter.VisitAloneSec = 0f; SimCharacter.VisitCancels = SimCharacter.VisitLeaves = SimCharacter.VisitDoorWaits = SimCharacter.VisitEnters = 0;
                return "記録を始めた";
            }
            if (now == null) return "記録していない";
            File.WriteAllText(PathOf, now.sb.ToString(), new UTF8Encoding(false));
            string s = "Logs\\暮らしの記録.csv に " + now.rows + " 行（入った " + SimCharacter.VisitEnters + "・やめた " + SimCharacter.VisitCancels + "・帰った " + SimCharacter.VisitLeaves + "・扉で待った " + SimCharacter.VisitDoorWaits + "・主のいない部屋にいた " + SimCharacter.VisitAloneSec.ToString("0.0") + "秒）";
            Destroy(now.gameObject); now = null;
            return s;
        }

        void Update()
        {
            var w = LoungeWorld.Instance;
            if (w == null || w.Now < next && next - w.Now < 10) return;
            next = w.Now + 2;
            foreach (var c in w.residents)
            {
                if (c == null) continue;
                rows++;
                sb.Append(w.Day).Append(',').Append((int)w.MinuteOfDay).Append(',').Append(w.IsHolidayToday ? 1 : 0).Append(',').Append(c.letter).Append(',').Append(c.state).Append(',').Append(c.OutfitNow).Append(',').Append(c.WearNow).Append(',')
                  .Append(c.Present ? w.AreaName(c.transform.position) : "外出").Append(',').Append(c.VisitDebug ?? "").Append(',').AppendLine((c.actionText ?? "").Replace(',', '・').Replace('\n', ' '));
            }
        }
    }
}

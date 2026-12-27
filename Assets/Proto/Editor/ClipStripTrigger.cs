using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace LifeSimProto.EditorTools
{
    /// <summary>
    /// 確認用（2026-12-25 キャラY_サラ）：Logs\clipstrip_request.txt を置くと、再生中に ClipStripShots を動かす。結果は Logs\clipstrip_result.txt。
    /// 1行目「記号 服 保存先」、2行目から「姿勢 動きの名前」（姿勢：Stand／Walk／Sit／SitFloor）
    /// </summary>
    [InitializeOnLoad]
    public static class ClipStripTrigger
    {
        static double next;
        static readonly string Logs = Path.GetFullPath(Path.Combine(Application.dataPath, "../Logs"));
        static ClipStripTrigger() { EditorApplication.update += Tick; }
        static void Tick()
        {
            if (EditorApplication.timeSinceStartup < next || EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            next = EditorApplication.timeSinceStartup + 1;
            string req = Path.Combine(Logs, "clipstrip_request.txt");
            if (!File.Exists(req)) return;
            string[] ls;
            try { ls = File.ReadAllLines(req); File.Delete(req); } catch (IOException) { return; }
            string res;
            try
            {
                if (!EditorApplication.isPlaying) throw new Exception("not playing");
                var a = ls[0].Trim().Split(new[] { ' ' }, 3, StringSplitOptions.RemoveEmptyEntries);
                LifeSimProto.ClipStripShots.Letter = a[0]; LifeSimProto.ClipStripShots.Outfit = a[1]; LifeSimProto.ClipStripShots.SubDir = a[2];
                LifeSimProto.ClipStripShots.Clips.Clear();
                for (int i = 1; i < ls.Length; i++)
                {
                    var b = ls[i].Trim().Split(new[] { ' ' }, 2, StringSplitOptions.RemoveEmptyEntries);
                    if (b.Length == 2) LifeSimProto.ClipStripShots.Clips.Add(new System.Collections.Generic.KeyValuePair<string, string>(b[0], b[1]));
                }
                new GameObject("ClipStripShots").AddComponent<LifeSimProto.ClipStripShots>();
                res = "started " + LifeSimProto.ClipStripShots.Clips.Count;
            }
            catch (Exception ex) { res = "error " + ex.Message; }
            File.WriteAllText(Path.Combine(Logs, "clipstrip_result.txt"), DateTime.Now.ToString("s") + " " + res + "\n", new UTF8Encoding(false));
        }
    }
}

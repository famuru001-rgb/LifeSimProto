using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace LifeSimProto.EditorTools
{
    /// <summary>
    /// 確認用（2026-11-14 取り込みのチャット）：Logs\posedump_request.txt に「（記号） （保存先：Unity確認からの相対）」を置くと、
    /// 再生中に PoseDumpShots（立ち姿・歩く姿勢の書き出し）を動かす。結果は Logs\posedump_result.txt。
    /// </summary>
    [InitializeOnLoad]
    public static class PoseDumpTrigger
    {
        static double next;
        static readonly string Logs = Path.GetFullPath(Path.Combine(Application.dataPath, "../Logs"));
        static PoseDumpTrigger() { EditorApplication.update += Tick; }
        static void Tick()
        {
            if (EditorApplication.timeSinceStartup < next || EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            next = EditorApplication.timeSinceStartup + 1;
            string req = Path.Combine(Logs, "posedump_request.txt");
            if (!File.Exists(req)) return;
            string[] a;
            try { a = File.ReadAllText(req).Trim().Split(new[] { ' ' }, 2, StringSplitOptions.RemoveEmptyEntries); File.Delete(req); }
            catch (IOException) { return; }   // 書いている途中なら次の回に読む（エラーを出すと再生が一時停止するため。2026-11-14）
            var result = new StringBuilder(DateTime.Now.ToString("s") + "\n");
            try
            {
                if (!EditorApplication.isPlaying) throw new Exception("not playing");
                if (a.Length > 0 && (a[0] == "close" || a[0] == "sway"))   // 2026-11-25：寄りの写真（CloseShots）・揺れの写真（SwayShots）をどのキャラでも（close （記号）／sway （記号））
                {
                    string L = a.Length > 1 ? a[1].Trim().ToUpperInvariant() : "H";
                    if (a[0] == "close") { LifeSimProto.CloseShots.Letter = L; new GameObject("CloseShots").AddComponent<LifeSimProto.CloseShots>(); }
                    else { LifeSimProto.SwayShots.Letters = L; LifeSimProto.SwayShots.Tag = L.ToLowerInvariant(); new GameObject("SwayShots").AddComponent<LifeSimProto.SwayShots>(); }
                    result.AppendLine(a[0] + ": started " + L);
                    File.WriteAllText(Path.Combine(Logs, "posedump_result.txt"), result.ToString(), new UTF8Encoding(false));
                    return;
                }
                if (a.Length > 0 && a[0] == "face")   // 2026-11-29 取り込み：表情の形のキーの写真（face （記号） （保存先））
                {
                    string[] r = a.Length > 1 ? a[1].Split(new[] { ' ' }, 2, StringSplitOptions.RemoveEmptyEntries) : new string[0];
                    LifeSimProto.FaceKeyShots.Letter = r.Length > 0 ? r[0].ToUpperInvariant() : "C";
                    LifeSimProto.FaceKeyShots.SubDir = r.Length > 1 ? r[1] : "表情_" + LifeSimProto.FaceKeyShots.Letter;
                    new GameObject("FaceKeyShots").AddComponent<LifeSimProto.FaceKeyShots>();
                    result.AppendLine("face: started " + LifeSimProto.FaceKeyShots.Letter + " " + LifeSimProto.FaceKeyShots.SubDir);
                    File.WriteAllText(Path.Combine(Logs, "posedump_result.txt"), result.ToString(), new UTF8Encoding(false));
                    return;
                }
                if (a.Length > 0 && a[0] == "outfit")   // 2026-11-16：服ごとの全身（outfit （記号） （保存先））
                {
                    string[] r = a.Length > 1 ? a[1].Split(new[] { ' ' }, 2, StringSplitOptions.RemoveEmptyEntries) : new string[0];
                    LifeSimProto.OutfitShots.Letter = r.Length > 0 ? r[0].ToUpperInvariant() : "H";
                    LifeSimProto.OutfitShots.SubDir = r.Length > 1 ? r[1] : "服_" + LifeSimProto.OutfitShots.Letter;
                    new GameObject("OutfitShots").AddComponent<LifeSimProto.OutfitShots>();
                    result.AppendLine("outfit: started " + LifeSimProto.OutfitShots.Letter + " " + LifeSimProto.OutfitShots.SubDir);
                    File.WriteAllText(Path.Combine(Logs, "posedump_result.txt"), result.ToString(), new UTF8Encoding(false));
                    return;
                }
                if (a.Length > 0 && a[0] == "skirtrec")   // 2026-12-26 キャラE_ラフィーナ：本番の住人の骨の動きを毎コマ記録（skirtrec （記号） （保存名） （秒））
                {
                    string[] r = a.Length > 1 ? a[1].Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries) : new string[0];
                    LifeSimProto.SkirtRec.Letter = r.Length > 0 ? r[0].ToUpperInvariant() : "E"; LifeSimProto.SkirtRec.Tag = r.Length > 1 ? r[1] : "a"; LifeSimProto.SkirtRec.Test = LifeSimProto.SkirtRec.Tag.StartsWith("test");
                    float sec; LifeSimProto.SkirtRec.Seconds = r.Length > 2 && float.TryParse(r[2], out sec) ? sec : 60f;
                    new GameObject("SkirtRec").AddComponent<LifeSimProto.SkirtRec>();
                    result.AppendLine("skirtrec: started " + LifeSimProto.SkirtRec.Letter);
                    File.WriteAllText(Path.Combine(Logs, "posedump_result.txt"), result.ToString(), new UTF8Encoding(false));
                    return;
                }
                if (a.Length > 0 && a[0] == "posture")   // 2026-12-25 キャラE_ラフィーナ：立ち姿の姿勢を起こす前と後のくらべ（posture （記号） （保存先））
                {
                    string[] r = a.Length > 1 ? a[1].Split(new[] { ' ' }, 2, StringSplitOptions.RemoveEmptyEntries) : new string[0];
                    LifeSimProto.PostureShots.Letter = r.Length > 0 ? r[0].ToUpperInvariant() : "E";
                    LifeSimProto.PostureShots.SubDir = r.Length > 1 ? r[1] : "姿勢を起こす_" + LifeSimProto.PostureShots.Letter;
                    new GameObject("PostureShots").AddComponent<LifeSimProto.PostureShots>();
                    result.AppendLine("posture: started " + LifeSimProto.PostureShots.Letter + " " + LifeSimProto.PostureShots.SubDir);
                    File.WriteAllText(Path.Combine(Logs, "posedump_result.txt"), result.ToString(), new UTF8Encoding(false));
                    return;
                }
                LifeSimProto.PoseDumpShots.Letter = a.Length > 0 ? a[0].ToUpperInvariant() : "H";
                LifeSimProto.PoseDumpShots.SubDir = a.Length > 1 ? a[1] : "姿勢_" + LifeSimProto.PoseDumpShots.Letter;
                new GameObject("PoseDumpShots").AddComponent<LifeSimProto.PoseDumpShots>();
                result.AppendLine("posedump: started " + LifeSimProto.PoseDumpShots.Letter + " " + LifeSimProto.PoseDumpShots.SubDir);
            }
            catch (Exception ex) { result.AppendLine("posedump: " + ex.Message); }
            File.WriteAllText(Path.Combine(Logs, "posedump_result.txt"), result.ToString(), new UTF8Encoding(false));
        }
    }
}

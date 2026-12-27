using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace LifeSimProto
{
    public partial class ProtoBody { public string Letter0 { get { return testMode ? testLetter : sim != null ? sim.Letter : ""; } } }

    /// <summary>
    /// 確認用（2026-12-26 キャラE_ラフィーナ）：本番の住人の骨の動き（揺れの骨も）と座りの補正の値を、毎コマ記録する。
    /// 合図：再生中に Logs\posedump_request.txt へ「skirtrec 記号 保存名 秒」。結果：Logs\skirtrec_（保存名）.bin と .txt（コマごとの時刻・動きの名前・補正の値）
    /// 住人・セーブは変えない。
    /// </summary>
    public class SkirtRec : MonoBehaviour
    {
        public static string Letter = "E", Tag = "a"; public static float Seconds = 60f; public static bool Test;
        IEnumerator Start()
        {
            ProtoBody pb = null; GameObject made = null; float keepCap = Time.captureDeltaTime;
            if (Test)   // 撮影用の体：立つ→椅子→立つ→床→立つ→歩く
            {
                made = new GameObject("SkirtRecTest"); made.transform.position = new Vector3(60f, 0f, 300f);
                pb = ProtoBody.Create(made, CharLook.Get(Letter, false, Color.gray), Letter);
                if (pb != null) { pb.testMode = true; pb.testLetter = Letter; pb.testOutfit = "Uniform"; pb.testFace = ""; pb.testPose = BodyPose.Stand; }
                Time.captureDeltaTime = 1f / 60f;
                for (int i = 0; i < 60; i++) yield return null;
            }
            else foreach (var p in FindObjectsByType<ProtoBody>(FindObjectsSortMode.None)) if (!p.testMode && p.Letter0 == Letter) { pb = p; break; }
            string path = Path.Combine(Application.dataPath, "../Logs/skirtrec_" + Tag);
            if (pb == null) { File.WriteAllText(path + ".txt", "見つからない " + Letter); Destroy(gameObject); yield break; }
            var root = pb.transform; var bones = new List<Transform>(); var binds = new List<Matrix4x4>(); var seen = new HashSet<string>(); SkinnedMeshRenderer key = null;
            foreach (var smr in pb.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var m = smr.sharedMesh; if (m == null) continue;
                if (smr.name == "Outfit_Uniform_Skirt") key = smr;
                var bp = m.bindposes; var bs = smr.bones;
                for (int i = 0; i < bs.Length && i < bp.Length; i++)
                    if (bs[i] != null && seen.Add(bs[i].name)) { bones.Add(bs[i]); binds.Add(bp[i]); }
            }
            int ks = key != null ? key.sharedMesh.GetBlendShapeIndex("Corrective_Skirt_Sit") : -1, kf = key != null ? key.sharedMesh.GetBlendShapeIndex("Corrective_Skirt_SitFloor") : -1;
            var txt = new StringBuilder(); var names = new List<string>(); foreach (var b in bones) names.Add(b.name);
            txt.AppendLine("骨\t" + string.Join(",", names.ToArray()));
            using (var w = new BinaryWriter(File.Create(path + ".bin")))
            {
                float t0 = Time.time, end = t0 + (Test ? 31f : Seconds);
                while (Time.time < end && pb != null)
                {
                    if (Test)
                    {
                        float t = Time.time - t0;
                        pb.testPose = t > 1.5f && t < 7f ? BodyPose.Sit : t > 11f && t < 19f ? BodyPose.SitFloor : BodyPose.Stand;
                        pb.testStandUp = (t >= 7f && t < 8.75f) || (t >= 19f && t < 21.8f);
                        pb.testSpeed = t > 25f && t < 29.5f ? 1.4f : 0f;
                    }
                    yield return new WaitForEndOfFrame();
                    var inv = Matrix4x4.TRS(root.position, root.rotation, Vector3.one).inverse;
                    for (int i = 0; i < bones.Count; i++)
                    {
                        var m = inv * bones[i].localToWorldMatrix * binds[i];
                        for (int r = 0; r < 3; r++) for (int c = 0; c < 4; c++) w.Write(m[r, c]);
                    }
                    var p = root.position;
                    txt.AppendLine(Time.time.ToString("0.0000") + "\t" + pb.DebugClipNow() + "\t" + (ks >= 0 ? key.GetBlendShapeWeight(ks) : 0f).ToString("0.0") + "\t" + (kf >= 0 ? key.GetBlendShapeWeight(kf) : 0f).ToString("0.0")
                        + "\t" + (key != null && key.gameObject.activeInHierarchy ? 1 : 0) + "\t" + p.x.ToString("0.000") + "\t" + p.y.ToString("0.000") + "\t" + p.z.ToString("0.000") + "\t" + root.eulerAngles.y.ToString("0.0") + "\t" + string.Join(",", System.Array.ConvertAll(pb.SkirtKeyNow, x => x.ToString("0.000"))) + "\t" + pb.SkirtDriveDebug);
                }
            }
            File.WriteAllText(path + ".txt", txt.ToString(), new UTF8Encoding(false));
            Time.captureDeltaTime = keepCap; if (made != null) Destroy(made);
            Destroy(gameObject);
        }
    }
}

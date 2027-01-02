#if UNITY_EDITOR
using System.Collections;
using System.IO;
using System.Text;
using UnityEngine;

namespace LifeSimProto
{
    /// <summary>
    /// 確認用（2027-01-02 キャラN_モニカ 試し16）：モニカの私服で、本番の座り方（SitFloor_Girl）で床に座りこむ途中・立つ途中を 0.1秒ごとに撮る（上・横・後ろから）。
    /// 合図：再生中に Logs\N_fallshots.txt（1行目：保存先の名前）。結果：仮モデル\Unity確認\（名前）\ と 数値.txt（床のキー・N_Fall の強さ）。ゲームの進行には影響しない。
    /// </summary>
    public sealed class MonikaNShots : MonoBehaviour
    {
        static double next;
        string tag0, clip0; float keep;

        [UnityEditor.InitializeOnLoadMethod]
        static void Register() { UnityEditor.EditorApplication.update -= Check; UnityEditor.EditorApplication.update += Check; }

        static void Check()
        {
            if (!Application.isPlaying || UnityEditor.EditorApplication.timeSinceStartup < next) return;
            next = UnityEditor.EditorApplication.timeSinceStartup + 1.0;
            string f = Path.Combine(Application.dataPath, "../Logs/N_fallshots.txt");
            if (!File.Exists(f)) return;
            string s = File.ReadAllText(f).Trim();
            if (s.Length == 0 || s.StartsWith("済み")) return;
            File.WriteAllText(f, "済み " + s);
            new GameObject("MonikaNShots").AddComponent<MonikaNShots>().tag0 = s;
        }

        void OnDisable() { Time.captureDeltaTime = keep; if (clip0 != null) { ProtoBody.SitFloorClip = clip0; clip0 = null; } }

        IEnumerator Start()
        {
            keep = Time.captureDeltaTime;
            string dir = Path.Combine(ProtoPhotoBooth.OutDir, tag0); Directory.CreateDirectory(dir);
            var cam = new GameObject("MonikaNCam").AddComponent<Camera>();
            cam.enabled = false; cam.fieldOfView = 30f; cam.nearClipPlane = 0.02f; cam.cullingMask = 1 << 31; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.3f, 0.32f, 0.36f);
            var rt = new RenderTexture(480, 480, 24); cam.targetTexture = rt;
            var lamp = new GameObject("MonikaNLamp").AddComponent<Light>(); lamp.type = LightType.Point; lamp.range = 12f; lamp.intensity = 1.0f;
            var go = new GameObject("MonikaNFall"); go.transform.position = new Vector3(60f, 0f, 320f);
            var pb = ProtoBody.Create(go, CharLook.Get("N", false, Color.gray), "N"); var log = new StringBuilder();
            if (pb != null)
            {
                pb.testMode = true; pb.testLetter = "N"; pb.testOutfit = "Casual"; pb.testFace = ""; pb.testPose = BodyPose.Stand;
                foreach (var r in go.GetComponentsInChildren<Renderer>(true)) r.gameObject.layer = 31;
                SkinnedMeshRenderer sk = null;
                foreach (var r in go.GetComponentsInChildren<SkinnedMeshRenderer>(true)) if (r.sharedMesh != null && r.sharedMesh.GetBlendShapeIndex("N_Fall_0") >= 0) sk = r;
                yield return new WaitForSecondsRealtime(1f);
                Time.captureDeltaTime = 1f / 60f;
                for (int i = 0; i < 30; i++) yield return null;
                // 骨の動きも毎コマ残す（SkirtRec と同じ並び。服の形を合わせ直す時に使う）
                var bl = new System.Collections.Generic.List<Transform>(); var bd = new System.Collections.Generic.List<Matrix4x4>(); var nm = new System.Collections.Generic.List<string>();
                foreach (var r in go.GetComponentsInChildren<SkinnedMeshRenderer>(true)) { if (r.sharedMesh == null) continue; var bp = r.sharedMesh.bindposes; var bs = r.bones; for (int i = 0; i < bs.Length && i < bp.Length; i++) if (bs[i] != null && !nm.Contains(bs[i].name)) { nm.Add(bs[i].name); bl.Add(bs[i]); bd.Add(bp[i]); } }
                log.AppendLine("骨\t" + string.Join(",", nm.ToArray()));
                var bw = new BinaryWriter(File.Create(Path.Combine(dir, "骨.bin")));
                clip0 = ProtoBody.SitFloorClip; ProtoBody.SitFloorClip = "SitFloor_Girl";      // 本番のモニカの座り方（撮り終わったら戻す）
                pb.testPose = BodyPose.SitFloor; var root = go.transform; var hip = pb.Bone("Hips");
                for (int f = 0; f < 500; f++)
                {
                    if (f == 300) { pb.testPose = BodyPose.Stand; pb.testStandUp = true; }
                    yield return new WaitForEndOfFrame();
                    var w2l = Matrix4x4.TRS(root.position, root.rotation, Vector3.one).inverse;
                    for (int i = 0; i < bl.Count; i++) { var q = w2l * bl[i].localToWorldMatrix * bd[i]; for (int r0 = 0; r0 < 3; r0++) for (int c0 = 0; c0 < 4; c0++) bw.Write(q[r0, c0]); }
                    if (sk != null)
                    {
                        var m = sk.sharedMesh; log.Append(f);
                        foreach (var n in new[] { "Corrective_Skirt_SitFloor", "N_Fall_0", "N_Fall_L", "N_Fall_R", "N_Fall_S", "N_Rise_0", "N_Rise_L", "N_Rise_R" }) { int k = m.GetBlendShapeIndex(n); log.Append("\t" + (k < 0 ? 0f : sk.GetBlendShapeWeight(k)).ToString("0.0")); }
                        log.AppendLine("\t" + pb.DebugClipNow());
                    }
                    if (f % 6 != 0 || (f > 198 && f < 300)) continue;
                    Vector3 c = (hip != null ? hip.position : root.position + Vector3.up) + root.forward * 0.12f; string name = f.ToString("000") + "_";
                    Vector3 a = (root.forward + root.right * 0.8f).normalized;
                    SwayShots.Shot(cam, rt, lamp, c + a * 1.75f + Vector3.up * 1.05f, c, Path.Combine(dir, name + "a.png"));
                    SwayShots.Shot(cam, rt, lamp, c + root.right * 2.0f + Vector3.up * 0.55f, c, Path.Combine(dir, name + "b.png"));
                    SwayShots.Shot(cam, rt, lamp, c - (root.forward - root.right * 0.6f).normalized * 1.9f + Vector3.up * 0.6f, c, Path.Combine(dir, name + "c.png"));
                }
                bw.Close();
            }
            Time.captureDeltaTime = keep;
            File.WriteAllText(Path.Combine(dir, "数値.txt"), log.ToString(), new UTF8Encoding(false));
            Destroy(go); Destroy(cam.gameObject); Destroy(lamp.gameObject); Destroy(gameObject);
        }
    }
}
#endif

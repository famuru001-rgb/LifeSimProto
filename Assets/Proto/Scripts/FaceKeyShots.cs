using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace LifeSimProto
{
    /// <summary>
    /// 確認用（2026-11-29 取り込みのチャット）：表情の形のキーの写真。撮影用の体だけを作って動かす（住人・セーブは触らない）。
    /// 1. ゲームのしくみのまま：自動のまばたき・口パク（話す）・笑顔が、どのメッシュのキーを動かすかを数える
    /// 2. キーを1つずつ 100 にして顔の前・左前（ほかのキーは 0。LateUpdate でゲームの後に上書きする）
    /// 3. 立つ・椅子（いすなし）・床で、顔と上半身（目と口の部品が頭からずれないか・髪の影）
    /// 合図：Logs\posedump_request.txt に「face （記号） （保存先：Unity確認からの相対）」（Editor\PoseDumpTrigger.cs）。
    /// </summary>
    [DefaultExecutionOrder(32000)]
    public class FaceKeyShots : MonoBehaviour
    {
        public static string Letter = "C";
        public static string SubDir = "表情_C";
        const int PhotoLayer = 31;
        static readonly string[] AllKeys = { "Blink", "Smile", "MouthOpen", "Sad", "Angry", "Surprised", "Blink_L", "Blink_R" };
        Camera cam; RenderTexture rt; Light lamp; string dir;
        readonly StringBuilder log = new StringBuilder();
        ProtoBody cur;
        Dictionary<string, float> force;   // null のときはゲームのしくみのまま

        ProtoBody Make(string name, int i, BodyPose pose)
        {
            var go = new GameObject("FaceKey_" + name);
            go.transform.position = new Vector3(60f + i * 4f, 0f, 236f);
            var pb = ProtoBody.Create(go, CharLook.Get(Letter, Letter == "F", Color.gray), Letter);
            if (pb == null) { Destroy(go); return null; }
            pb.testMode = true; pb.testLetter = Letter; pb.testPose = pose; pb.testOutfit = "Uniform"; pb.testFace = "";
            foreach (var r in go.GetComponentsInChildren<Renderer>(true)) r.gameObject.layer = PhotoLayer;
            return pb;
        }

        void LateUpdate()
        {
            if (cur == null || force == null) return;
            foreach (var smr in cur.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var m = smr.sharedMesh; if (m == null) continue;
                foreach (var kv in force) { int i = m.GetBlendShapeIndex(kv.Key); if (i >= 0) smr.SetBlendShapeWeight(i, kv.Value); }
            }
        }

        Dictionary<string, float> Only(string key)
        {
            var d = new Dictionary<string, float>();
            foreach (var k in AllKeys) d[k] = k == key ? 100f : 0f;
            return d;
        }

        SkinnedMeshRenderer Find(ProtoBody pb, string name)
        {
            foreach (var smr in pb.GetComponentsInChildren<SkinnedMeshRenderer>(true)) if (smr.name == name) return smr;
            return null;
        }

        static float W(SkinnedMeshRenderer smr, string key)
        {
            if (smr == null || smr.sharedMesh == null) return -1f;
            int i = smr.sharedMesh.GetBlendShapeIndex(key);
            return i < 0 ? -1f : smr.GetBlendShapeWeight(i);
        }

        void S(Vector3 from, Vector3 at, string file) { SwayShots.Shot(cam, rt, lamp, from, at, Path.Combine(dir, file + ".png")); }
        IEnumerator Wait(int frames) { for (int i = 0; i < frames; i++) yield return null; }

        void Face(ProtoBody pb, string tag, bool side)
        {
            var tr = pb.transform;
            Vector3 h = pb.HeadPos - tr.up * 0.06f;
            S(h + tr.forward * 0.55f, h, tag + "_前");
            S(h + (tr.forward - tr.right).normalized * 0.55f, h, tag + "_左前");
            if (side) S(h + tr.right * 0.55f, h, tag + "_横");
        }

        void Upper(ProtoBody pb, string tag)
        {
            var tr = pb.transform;
            Vector3 h = pb.HeadPos - tr.up * 0.2f;
            S(h + tr.forward * 1.3f + tr.up * 0.1f, h, tag + "_上半身_前");
            S(h + (tr.forward - tr.right).normalized * 1.3f + tr.up * 0.1f, h, tag + "_上半身_左前");
        }

        IEnumerator Start()
        {
            dir = Path.Combine(ProtoPhotoBooth.OutDir, SubDir);
            Directory.CreateDirectory(dir);
            cam = new GameObject("FaceKeyCam").AddComponent<Camera>();
            cam.enabled = false; cam.fieldOfView = 30f; cam.nearClipPlane = 0.02f;
            cam.cullingMask = 1 << PhotoLayer; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.3f, 0.32f, 0.36f);
            rt = new RenderTexture(600, 600, 24); cam.targetTexture = rt;
            lamp = new GameObject("FaceKeyLamp").AddComponent<Light>(); lamp.type = LightType.Point; lamp.range = 10f; lamp.intensity = 1.0f;
            float keepCapture = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f / 30f;
            log.AppendLine(System.DateTime.Now + " " + Letter + "（撮影用の体だけ。住人・セーブは触らない。1コマ 1/30 秒）");

            var pb = Make("立つ", 0, BodyPose.Stand);
            if (pb != null)
            {
                cur = pb; force = null;
                yield return Wait(30);
                // どのメッシュに表情のキーがあるか
                foreach (var smr in pb.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    var m = smr.sharedMesh; if (m == null) continue;
                    var have = new List<string>();
                    foreach (var k in AllKeys) if (m.GetBlendShapeIndex(k) >= 0) have.Add(k);
                    if (have.Count > 0 || smr.name.StartsWith("Face_"))
                    {
                        var mats = new List<string>();
                        foreach (var mt in smr.sharedMaterials) mats.Add(mt == null ? "なし" : mt.name + (mt.HasProperty("_BaseMap") && mt.GetTexture("_BaseMap") != null ? "（絵 " + mt.GetTexture("_BaseMap").name + "）" : "（絵なし）"));
                        log.AppendLine("メッシュ " + smr.name + "：" + (smr.gameObject.activeInHierarchy ? "表示" : "非表示") + "・影を落とす " + smr.shadowCastingMode + "・キー " + string.Join(",", have.ToArray()) + "・材質 " + string.Join(" / ", mats.ToArray()));
                    }
                }
                var lids = Find(pb, "Face_Lids"); var mouthR = Find(pb, "Face_Mouth");
                if (SubDir.EndsWith("しらべ"))
                {
                    yield return StartCoroutine(Diagnose(pb));
                    force = null; cur = null;
                    Destroy(pb.gameObject);
                    Finish(keepCapture);
                    yield break;
                }
                // 1. 自動のまばたき（約8秒）
                float bmax = 0f; int bclosed = 0, blinks = 0; bool was = false;
                for (int f = 0; f < 240; f++)
                {
                    yield return null;
                    float b = W(lids, "Blink"); if (b > bmax) bmax = b;
                    bool c = b > 50f; if (c) bclosed++; if (c && !was) blinks++; was = c;
                    if (c && blinks == 1 && bclosed == 1) Face(pb, "ゲーム_自動のまばたき", false);
                }
                log.AppendLine("自動のまばたき（Face_Lids の Blink・約8秒）：いちばん大きくて " + bmax.ToString("0") + "・閉じた回数 " + blinks + "・閉じたコマ " + bclosed);
                // 口パク（話す）
                pb.testTalk = true;
                float mmax = 0f, mmin = 999f; bool shot = false;
                for (int f = 0; f < 90; f++)
                {
                    yield return null;
                    float mo = W(mouthR, "MouthOpen"); if (mo > mmax) mmax = mo; if (f > 30 && mo < mmin) mmin = mo;
                    if (!shot && f > 10 && mo > 55f) { shot = true; Face(pb, "ゲーム_話す", false); }
                }
                pb.testTalk = false;
                log.AppendLine("口パク（話す。Face_Mouth の MouthOpen・3秒）：いちばん大きくて " + mmax.ToString("0") + "・小さくて " + mmin.ToString("0") + "（ゲームは いちばん大きくて 70）");
                // 笑顔
                pb.testFace = "Smile";
                yield return Wait(30);
                log.AppendLine("ゲームの笑顔（testFace=Smile）：Face_Lids Smile " + W(lids, "Smile").ToString("0") + "・Face_Mouth Smile " + W(mouthR, "Smile").ToString("0") + "・頭 Smile " + W(Find(pb, "Body_LupinaHead"), "Smile").ToString("0"));
                force = new Dictionary<string, float> { { "Blink", 0f } };
                yield return Wait(2);
                Face(pb, "ゲーム_笑顔", false);
                pb.testFace = "";
                force = null;
                // 2026-12-15：ゲームの表情（目と口を絵で切り替えるキャラ〔材質名に FaceEyes／FaceMouth〕もこれで写る）
                int atlas = 0;
                foreach (var r in pb.GetComponentsInChildren<Renderer>(true)) foreach (var mt in r.sharedMaterials) if (mt != null && (mt.name.Contains("FaceEyes") || mt.name.Contains("FaceMouth"))) atlas++;
                log.AppendLine("目と口を絵で切り替える材質（FaceEyes／FaceMouth）：" + atlas + "個");
                pb.testEyesClosed = true; yield return Wait(10);
                Face(pb, "ゲーム_目を閉じる", false);
                pb.testEyesClosed = false;
                foreach (var gf in new[] { "Sad", "Angry", "Surprised", "Shy" })
                {
                    pb.testFace = gf; yield return Wait(25);
                    Face(pb, "ゲーム_" + gf, false);
                }
                pb.testFace = "Smile"; pb.testTalk = true;
                for (int f = 0; f < 60; f++) { yield return null; if (f == 20 || f == 37) Face(pb, "ゲーム_笑顔で話す_" + f, false); }
                pb.testFace = ""; pb.testTalk = false;
                yield return Wait(30);

                // 2. キーを1つずつ 100
                force = Only("");
                yield return Wait(3);
                Face(pb, "表情_0ふつう", true);
                Upper(pb, "立つ");
                string[] keys = { "Blink", "Smile", "MouthOpen", "Sad", "Angry", "Surprised", "Blink_L", "Blink_R" };
                for (int i = 0; i < keys.Length; i++)
                {
                    force = Only(keys[i]);
                    yield return Wait(3);
                    Face(pb, "表情_" + (i + 1) + keys[i], false);
                }
                force = null; cur = null;
                Destroy(pb.gameObject);
            }

            // 3. 椅子（いすなし）・床
            foreach (var floorSit in new[] { false, true })
            {
                string n = floorSit ? "床" : "椅子";
                pb = Make(n, floorSit ? 2 : 1, floorSit ? BodyPose.SitFloor : BodyPose.Sit);
                if (pb == null) continue;
                cur = pb; force = Only("");
                yield return Wait(150);
                Face(pb, n + "_ふつう", true);
                Upper(pb, n);
                force = Only("Blink"); yield return Wait(3); Face(pb, n + "_Blink", false);
                force = Only("Smile"); yield return Wait(3); Face(pb, n + "_Smile", false);
                log.AppendLine(n + "：" + pb.DebugClipNow());
                force = null; cur = null;
                Destroy(pb.gameObject);
            }

            Finish(keepCapture);
        }

        void Finish(float keepCapture)
        {
            Time.captureDeltaTime = keepCapture;
            File.WriteAllText(Path.Combine(dir, "数値.txt"), log.ToString(), new UTF8Encoding(true));
            File.WriteAllText(Path.Combine(dir, "済み.txt"), System.DateTime.Now.ToString());
            Destroy(cam.gameObject); Destroy(lamp.gameObject); rt.Release();
            Destroy(gameObject);
        }

        // しらべ（2026-11-29）：顔の部品が見えないとき、裏表（面の向き）か、頭との前後かを分ける
        IEnumerator Diagnose(ProtoBody pb)
        {
            var tr = pb.transform;
            var parts = new List<SkinnedMeshRenderer>(); SkinnedMeshRenderer head = null;
            foreach (var smr in pb.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (smr.name.StartsWith("Face_")) parts.Add(smr);
                else if (smr.name.StartsWith("Body") && smr.name.Contains("Head")) head = smr;
            }
            force = Only("");
            yield return Wait(3);
            // 面の向き：前のカメラから見て、表（三角形の並びの向き）が見えている三角形の割合。キャラの右（+right）と左に分ける
            Vector3 eye = pb.HeadPos - tr.up * 0.06f + tr.forward * 0.55f;
            var list = new List<SkinnedMeshRenderer>(parts); if (head != null) list.Add(head);
            foreach (var smr in list)
            {
                var m = new Mesh(); smr.BakeMesh(m, true);
                var M = smr.transform.localToWorldMatrix;
                var vs = m.vertices; var nrm = m.normals;
                for (int sm = 0; sm < m.subMeshCount; sm++)
                {
                    var t = m.GetTriangles(sm);
                    int[] front = new int[2], all = new int[2], agree = new int[2];
                    for (int i = 0; i + 2 < t.Length; i += 3)
                    {
                        Vector3 a = M.MultiplyPoint3x4(vs[t[i]]), b = M.MultiplyPoint3x4(vs[t[i + 1]]), c = M.MultiplyPoint3x4(vs[t[i + 2]]);
                        Vector3 ctr = (a + b + c) / 3f;
                        Vector3 lp = tr.InverseTransformPoint(ctr);
                        if (smr == head && (lp.y < (tr.InverseTransformPoint(pb.HeadPos).y - 0.16f) || lp.z < 0f)) continue;   // 頭は顔の前の所だけ
                        int side = lp.x >= 0f ? 0 : 1;
                        Vector3 cr = Vector3.Cross(b - a, c - a);
                        Vector3 vn = M.MultiplyVector(nrm[t[i]] + nrm[t[i + 1]] + nrm[t[i + 2]]);
                        all[side]++;
                        if (Vector3.Dot(cr, eye - ctr) < 0f) front[side]++;
                        if (Vector3.Dot(cr, vn) < 0f) agree[side]++;
                    }
                    string mat = sm < smr.sharedMaterials.Length && smr.sharedMaterials[sm] != null ? smr.sharedMaterials[sm].name : "?";
                    for (int s = 0; s < 2; s++)
                        if (all[s] > 0)
                            log.AppendLine("面の向き " + smr.name + "（" + mat + "）キャラの" + (s == 0 ? "右" : "左") + "：三角形 " + all[s] + "・並びの向きが前のカメラ側 " + (100f * front[s] / all[s]).ToString("0") + "％・並びの向きと法線が同じ " + (100f * agree[s] / all[s]).ToString("0") + "％");
                }
                Destroy(m);
            }
            // 材質の裏を消す設定
            foreach (var smr in parts) foreach (var mt in smr.sharedMaterials) if (mt != null) log.AppendLine("材質 " + smr.name + " / " + mt.name + "：_Cull " + (mt.HasProperty("_Cull") ? mt.GetFloat("_Cull").ToString("0") : "なし") + "（0＝裏も表示・2＝裏は消す）");
            Face(pb, "しらべ_1そのまま", false);
            // 裏も表示する
            var keep = new List<KeyValuePair<Material, float>>();
            foreach (var smr in parts) foreach (var mt in smr.materials) if (mt != null && mt.HasProperty("_Cull")) { keep.Add(new KeyValuePair<Material, float>(mt, mt.GetFloat("_Cull"))); mt.SetFloat("_Cull", 0f); }
            yield return Wait(2);
            Face(pb, "しらべ_2裏も表示", false);
            force = Only("Blink"); yield return Wait(3); Face(pb, "しらべ_3裏も表示_Blink", false);
            force = Only("MouthOpen"); yield return Wait(3); Face(pb, "しらべ_4裏も表示_MouthOpen", false);
            force = Only("");
            // 頭を消す
            if (head != null)
            {
                head.enabled = false; yield return Wait(2);
                Face(pb, "しらべ_5頭なし_裏も表示", true);
                foreach (var kv in keep) kv.Key.SetFloat("_Cull", kv.Value);
                yield return Wait(2);
                Face(pb, "しらべ_6頭なし_そのまま", true);
                head.enabled = true;
            }
        }
    }
}

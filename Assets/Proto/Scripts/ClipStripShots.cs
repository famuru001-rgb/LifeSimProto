using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace LifeSimProto
{
    /// <summary>
    /// 確認用（2026-12-25 キャラY_サラ）：服を着せた体に、好きな動きをさせて、写真と骨の向き（揺れの骨も）を連続で書き出す。
    /// 撮影用の体だけを作る（住人・セーブは触らない）。服や揺れの骨の配分を、ゲームの本当の動きで確かめるのに使う。
    /// 合図：再生中に Logs\clipstrip_request.txt（1行目：記号 服 保存先（Unity確認からの相対）、2行目から：姿勢（Stand／Walk／Sit／SitFloor） 動きの名前）
    /// 結果：（動き）_前0〜3・横・後ろ.png と、（動き）.json（1コマごとの骨の向き。Unity の座標）、済み.txt
    /// </summary>
    public class ClipStripShots : MonoBehaviour
    {
        public static string Letter = "Y", Outfit = "Swim", SubDir = "動き_Y";
        public static List<KeyValuePair<string, string>> Clips = new List<KeyValuePair<string, string>>();
        const int PhotoLayer = 31, Samples = 24;
        Camera cam; RenderTexture rt; Light lamp; string dir;
        readonly StringBuilder log = new StringBuilder();
        static string F(float v) { return v.ToString("0.#####", CultureInfo.InvariantCulture); }
        static string V(Vector3 v) { return "[" + F(v.x) + "," + F(v.y) + "," + F(v.z) + "]"; }
        static string Q(Quaternion q) { return "[" + F(q.x) + "," + F(q.y) + "," + F(q.z) + "," + F(q.w) + "]"; }

        void S(Vector3 from, Vector3 at, string file) { SwayShots.Shot(cam, rt, lamp, from, at, Path.Combine(dir, file + ".png")); }

        IEnumerator Start()
        {
            dir = Path.Combine(ProtoPhotoBooth.OutDir, SubDir);
            Directory.CreateDirectory(dir);
            cam = new GameObject("ClipStripCam").AddComponent<Camera>();
            cam.enabled = false; cam.fieldOfView = 30f; cam.nearClipPlane = 0.02f;
            cam.cullingMask = 1 << PhotoLayer; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.3f, 0.32f, 0.36f);
            rt = new RenderTexture(600, 700, 24); cam.targetTexture = rt;
            lamp = new GameObject("ClipStripLamp").AddComponent<Light>(); lamp.type = LightType.Point; lamp.range = 12f; lamp.intensity = 1.0f;
            float keepCapture = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f / 30f;
            log.AppendLine(System.DateTime.Now + " " + Letter + " " + Outfit);
            int idx = 0;
            foreach (var kv in Clips)
            {
                var go = new GameObject("ClipStrip_" + kv.Value);
                go.transform.position = new Vector3(60f + idx * 4f, 0f, 290f); idx++;
                var pb = ProtoBody.Create(go, CharLook.Get(Letter, Letter == "F", Color.gray), Letter);
                if (pb == null) { Destroy(go); continue; }
                pb.testMode = true; pb.testLetter = Letter; pb.testOutfit = Outfit; pb.testFace = ""; pb.testClip = kv.Value;
                pb.testPose = kv.Key == "Sit" ? BodyPose.Sit : kv.Key == "SitFloor" ? BodyPose.SitFloor : BodyPose.Stand;
                if (kv.Key == "Walk") pb.testSpeed = 1.4f;
                foreach (var r in go.GetComponentsInChildren<Renderer>(true)) r.gameObject.layer = PhotoLayer;
                for (int i = 0; i < 60; i++) yield return null;
                var bones = new List<Transform>(); var names = new HashSet<string>();
                var sb = new StringBuilder("{\"clip\":\"" + kv.Value + "\",\"pose\":\"" + kv.Key + "\",\"bind\":{");
                bool first = true; var root = go.transform;
                foreach (var smr in go.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    var mesh = smr.sharedMesh; if (mesh == null) continue;
                    var bp = mesh.bindposes; var bs = smr.bones;
                    for (int i = 0; i < bs.Length && i < bp.Length; i++)
                    {
                        var b = bs[i]; if (b == null || names.Contains(b.name)) continue;
                        names.Add(b.name); bones.Add(b);
                        var bind = smr.transform.localToWorldMatrix * bp[i].inverse;   // 体の根もとの向きが 0 なので、そのまま使える
                        sb.Append((first ? "" : ",") + "\"" + b.name + "\":{\"bp\":" + V((Vector3)bind.GetColumn(3) - root.position) + ",\"bq\":" + Q(bind.rotation) + "}");
                        first = false;
                    }
                }
                sb.Append("},\"frames\":[");
                Transform hip = pb.Bone("Hips");
                for (int f = 0; f < Samples; f++)
                {
                    sb.Append((f > 0 ? "," : "") + "{");
                    first = true;
                    foreach (var b in bones)
                    {
                        sb.Append((first ? "" : ",") + "\"" + b.name + "\":[" + Q(Quaternion.Inverse(root.rotation) * b.rotation) + "," + V(Quaternion.Inverse(root.rotation) * (b.position - root.position)) + "]");
                        first = false;
                    }
                    sb.Append("}");
                    if (f % 6 == 0)
                    {
                        Vector3 c = (hip != null ? hip.position : root.position + Vector3.up) + Vector3.up * 0.05f;
                        string n = kv.Value + "_";
                        S(c + (root.forward + root.right * 0.35f).normalized * 2.0f + Vector3.up * 0.25f, c, n + "前" + f / 6);
                        S(c - (root.forward + root.right * 0.35f).normalized * 2.0f + Vector3.up * 0.25f, c, n + "後ろ" + f / 6);
                        S(c + root.right * 2.0f + Vector3.up * 0.15f, c, n + "右" + f / 6);
                        S(c - root.right * 2.0f + Vector3.up * 0.15f, c, n + "左" + f / 6);
                    }
                    for (int i = 0; i < (kv.Key == "Walk" ? 2 : 6); i++) yield return null;
                }
                sb.Append("]}");
                File.WriteAllText(Path.Combine(dir, kv.Value + ".json"), sb.ToString(), new UTF8Encoding(false));
                log.AppendLine(kv.Key + " " + kv.Value + " ok");
                Destroy(go);
                yield return null;
            }
            Time.captureDeltaTime = keepCapture;
            File.WriteAllText(Path.Combine(dir, "済み.txt"), log.ToString(), Encoding.UTF8);
            Destroy(cam.gameObject); Destroy(lamp.gameObject); Destroy(gameObject);
        }
    }
}

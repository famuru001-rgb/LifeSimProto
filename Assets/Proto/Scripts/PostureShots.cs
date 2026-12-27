using System.Collections;
using System.IO;
using System.Text;
using UnityEngine;

namespace LifeSimProto
{
    /// <summary>
    /// 確認用（2026-12-25 キャラE_ラフィーナ）：立ち姿の姿勢を起こす仕組み（ProtoBody.Posture.cs）の、効かせる前と後をくらべる。撮影用の体だけ（住人・セーブは触らない）。
    /// 待機の動きを1秒ごとに最後まで進めて、ひざ・肩・手の入り方を測り、10秒ごとに制服と水着で 前・横・斜め・後ろ を撮る。
    /// 合図：Logs\posedump_request.txt に「posture （記号） （保存先：Unity確認からの相対）」（Editor\PoseDumpTrigger.cs）。
    /// </summary>
    public class PostureShots : MonoBehaviour
    {
        public static string Letter = "E", SubDir = "姿勢を起こす_E";
        const int PhotoLayer = 31;

        IEnumerator Start()
        {
            string dir = Path.Combine(ProtoPhotoBooth.OutDir, SubDir);
            Directory.CreateDirectory(dir);
            var cam = new GameObject("PostureCam").AddComponent<Camera>();
            cam.enabled = false; cam.fieldOfView = 30f; cam.nearClipPlane = 0.02f;
            cam.cullingMask = 1 << PhotoLayer; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.62f, 0.68f, 0.76f);
            var rt = new RenderTexture(600, 800, 24); cam.targetTexture = rt;
            var lamp = new GameObject("PostureLamp").AddComponent<Light>(); lamp.type = LightType.Point; lamp.range = 14f; lamp.intensity = 2.2f;
            float keep = Time.captureDeltaTime; bool was = ProtoBody.PostureEnabled;
            Time.captureDeltaTime = 1f / 30f;
            var log = new StringBuilder();
            string idle = MotionBook.Idle(Letter);
            log.AppendLine(System.DateTime.Now + " " + Letter + " 待機の動き " + idle);
            for (int mode = 0; mode < 2; mode++)
            {
                ProtoBody.PostureEnabled = mode == 1;
                string tag = mode == 0 ? "前" : "後";
                var go = new GameObject("PostureShot_" + tag);
                go.transform.position = new Vector3(60f + mode * 4f, 0f, 290f);
                var pb = ProtoBody.Create(go, CharLook.Get(Letter, Letter == "F", Color.gray), Letter);
                if (pb == null) { Destroy(go); continue; }
                pb.testMode = true; pb.testLetter = Letter; pb.testPose = BodyPose.Stand; pb.testOutfit = "Uniform"; pb.testFace = "";
                foreach (var r in go.GetComponentsInChildren<Renderer>(true)) r.gameObject.layer = PhotoLayer;
                for (int i = 0; i < 40; i++) yield return null;
                var clip = pb.TestFindClip(idle);
                int secs = clip != null ? Mathf.FloorToInt(clip.length) : 50;
                float sumK = 0f, maxK = 0f, sumS = 0f, sumH = 0f, maxH = 0f, maxFoot = 0f, maxJump = 0f; int n = 0;
                Vector3 lastHip = Vector3.zero;
                for (int s = 0; s < secs; s++)
                {
                    pb.TestSetClipTime(s);
                    for (int i = 0; i < 24; i++)
                    {
                        yield return new WaitForEndOfFrame();
                        Vector3 h = pb.Bone("Hips").position;
                        if (i > 3) maxJump = Mathf.Max(maxJump, (h - lastHip).magnitude);
                        lastHip = h;
                    }
                    float kl, kr, sh, hl, hr, fl;
                    pb.PostureMeasure(out kl, out kr, out sh, out hl, out hr, out fl);
                    float k = Mathf.Min(kl, kr); sumK += k; maxK = Mathf.Max(maxK, k); sumS += sh; sumH += Mathf.Max(hl, hr); maxH = Mathf.Max(maxH, Mathf.Max(hl, hr)); maxFoot = Mathf.Max(maxFoot, fl); n++;
                    log.AppendLine(tag + " " + s + "秒：ひざ 左" + kl.ToString("0") + " 右" + kr.ToString("0") + "度・肩 " + (sh * 100f).ToString("0.0") + "cm・手が太ももに 左" + (hl * 100f).ToString("0.0") + " 右" + (hr * 100f).ToString("0.0") + "cm・足首の高さ " + (fl * 100f).ToString("0.0") + "cm｜" + pb.PostureDebug);
                    if (s % 10 != 4) continue;
                    foreach (var outfit in new[] { "Uniform", "Swim" })
                    {
                        if (!pb.HasOutfit(outfit)) continue;
                        pb.testOutfit = outfit; yield return null; yield return null; yield return new WaitForEndOfFrame();
                        var tr = pb.transform; Vector3 c = tr.position + Vector3.up * 0.92f; float d = 3.6f;
                        string f = Path.Combine(dir, (outfit == "Swim" ? "水着" : "制服") + "_" + s.ToString("00") + "_" + tag + "_");
                        SwayShots.Shot(cam, rt, lamp, c + tr.forward * d + Vector3.up * 0.1f, c, f + "正面.png");
                        SwayShots.Shot(cam, rt, lamp, c - tr.right * d + Vector3.up * 0.1f, c, f + "横.png");
                        SwayShots.Shot(cam, rt, lamp, c + (tr.forward - tr.right * 0.8f).normalized * d + Vector3.up * 0.1f, c, f + "斜め.png");
                        SwayShots.Shot(cam, rt, lamp, c - tr.forward * d + Vector3.up * 0.1f, c, f + "後ろ.png");
                    }
                    pb.testOutfit = "Uniform";
                }
                log.AppendLine("■ " + tag + "：軸足のひざ 平均 " + (sumK / n).ToString("0.0") + "・最大 " + maxK.ToString("0.0") + "度／肩（首から）平均 " + (sumS / n * 100f).ToString("0.0") + "cm／手が太ももに入る深さ 平均 " + (sumH / n * 100f).ToString("0.0") + "・最大 " + (maxH * 100f).ToString("0.0") + "cm／足首の高さ 最大 " + (maxFoot * 100f).ToString("0.0") + "cm／腰の1コマの動き 最大 " + (maxJump * 1000f).ToString("0.0") + "mm");
                Destroy(go);
                yield return null;
            }
            ProtoBody.PostureEnabled = was; Time.captureDeltaTime = keep;
            File.WriteAllText(Path.Combine(dir, "数値.txt"), log.ToString(), new UTF8Encoding(true));
            File.WriteAllText(Path.Combine(dir, "済み.txt"), System.DateTime.Now.ToString());
            Destroy(cam.gameObject); Destroy(lamp.gameObject); rt.Release();
            Destroy(gameObject);
        }
    }
}

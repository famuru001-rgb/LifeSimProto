using System.Collections;
using System.IO;
using System.Text;
using UnityEngine;

namespace LifeSimProto
{
    /// <summary>
    /// 確認用（2026-12-30）：生きて見える小さな動き（ProtoBody.Alive.cs）の前と後を、同じ待機の動きで並べて撮る。
    /// 左から 前（正面）・後（正面）・前（斜め後ろ）・後（斜め後ろ）。命令 alive video C,T 名前 → 仮モデル\Unity確認\生きて見える_（名前）\（記号）\f_0000.jpg と 数値.txt
    /// 流れ：0〜6秒 待機／6秒〜 笑顔と跳ねる／9.5〜12.5秒 話す／12.5〜14秒 表情を0.2秒ごとに切りかえる（保てているか）
    /// </summary>
    public class AliveShots : MonoBehaviour
    {
        public static string Letters = "C", Tag = "a";
        const int PhotoLayer = 31, Fps = 30, H = 800;
        const float ColW = 1.0f, ViewH = 2.1f, Secs = 14f;

        IEnumerator Start()
        {
            string root = Path.Combine(ProtoPhotoBooth.OutDir, "生きて見える_" + Tag);
            Directory.CreateDirectory(root);
            float px = H / ViewH; int W = Mathf.RoundToInt(ColW * 4f * px / 2f) * 2;
            var cam = new GameObject("AliveCam").AddComponent<Camera>();
            cam.enabled = false; cam.orthographic = true; cam.orthographicSize = ViewH / 2f; cam.nearClipPlane = 0.1f; cam.farClipPlane = 60f;
            cam.cullingMask = 1 << PhotoLayer; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.62f, 0.68f, 0.76f);
            var rt = new RenderTexture(W, H, 24); rt.antiAliasing = 4; cam.targetTexture = rt;
            var lamp = new GameObject("AliveLamp").AddComponent<Light>(); lamp.type = LightType.Directional; lamp.intensity = 0.9f; lamp.cullingMask = 1 << PhotoLayer;
            lamp.transform.rotation = Quaternion.Euler(35f, 160f, 0f);
            Vector3 origin = new Vector3(-320f, 0f, 300f);
            cam.transform.position = origin + new Vector3(0f, ViewH / 2f - 0.08f, 20f); cam.transform.rotation = Quaternion.LookRotation(Vector3.back);
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
            var all = new StringBuilder();
            float keep = Time.captureDeltaTime;
            foreach (var letter in Letters.Split(','))
            {
                string dir = Path.Combine(root, letter); Directory.CreateDirectory(dir);
                var pbs = new ProtoBody[4];
                for (int i = 0; i < 4; i++)
                {
                    var go = new GameObject("Alive_" + letter + i);
                    go.transform.position = origin + new Vector3((1.5f - i) * ColW, 0f, 0f);        // カメラから見て左から 0,1,2,3
                    go.transform.rotation = Quaternion.Euler(0f, i < 2 ? 12f : 150f, 0f);
                    var pb = ProtoBody.Create(go, CharLook.Get(letter, letter == "F", Color.gray), letter);
                    if (pb == null) { Destroy(go); continue; }
                    pb.testMode = true; pb.testLetter = letter; pb.testPose = BodyPose.Stand; pb.testOutfit = "Uniform"; pb.testFace = "";
                    pb.aliveTest = i % 2 == 1;
                    foreach (var r in go.GetComponentsInChildren<Renderer>(true)) r.gameObject.layer = PhotoLayer;
                    pbs[i] = pb;
                }
                for (int w = 0; w < 20; w++) yield return null;
                foreach (var pb in pbs) if (pb != null) pb.TestSetClipTime(3f);
                Time.captureDeltaTime = 1f / Fps;
                yield return null;
                var log = new StringBuilder("コマ\t前_肩の高さ\t後_肩の高さ\t息\t跳ねる\t前_左足首xyz\t後_左足首xyz\t前_頭の向き\t後_頭の向き\t手が太ももに_前\t_後\t後の様子\n");
                float maxFoot = 0f, maxHop = 0f, handA = 0f, handB = 0f, maxSh = -9f, minSh = 9f; int changes = 0; string lastFace = "";
                for (int f = 0; f < Secs * Fps; f++)
                {
                    float t = f / (float)Fps;
                    string face = t < 6f ? "" : t < 9f ? "Smile" : t < 12.5f ? "" : (Mathf.FloorToInt(t * 5f) % 2 == 0 ? "Smile" : "Sad");
                    foreach (var pb in pbs) if (pb != null) { pb.testFace = face; pb.testTalk = t >= 9.5f && t < 12.5f; }
                    if (f == 6 * Fps + 6) foreach (var pb in pbs) if (pb != null && pb.aliveTest) pb.Hop();
                    yield return new WaitForEndOfFrame();
                    cam.Render();
                    var prev = RenderTexture.active; RenderTexture.active = rt;
                    tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply(); RenderTexture.active = prev;
                    File.WriteAllBytes(Path.Combine(dir, "f_" + f.ToString("0000") + ".jpg"), tex.EncodeToJPG(88));
                    ProtoBody a = pbs[0], b = pbs[1];
                    if (a == null || b == null) continue;
                    Vector3 oa = a.transform.position, ob = b.transform.position;
                    Vector3 fa = a.Bone("LeftFoot").position - oa, fb = b.Bone("LeftFoot").position - ob;
                    float sa = (a.Bone("LeftArm").position.y + a.Bone("RightArm").position.y) / 2f, sb = (b.Bone("LeftArm").position.y + b.Bone("RightArm").position.y) / 2f;
                    float x1, x2, x3, x4, x5, hla, hra, hlb, hrb;
                    a.PostureMeasure(out x1, out x2, out x3, out hla, out hra, out x4); b.PostureMeasure(out x1, out x2, out x3, out hlb, out hrb, out x5);
                    handA = Mathf.Max(handA, Mathf.Max(hla, hra)); handB = Mathf.Max(handB, Mathf.Max(hlb, hrb));
                    if (t < 6f) { maxFoot = Mathf.Max(maxFoot, (fa - fb).magnitude); maxSh = Mathf.Max(maxSh, sb - sa); minSh = Mathf.Min(minSh, sb - sa); }
                    maxHop = Mathf.Max(maxHop, b.AliveHopY);
                    if (t >= 12.5f && b.AliveFaceShown != lastFace) changes++;
                    lastFace = b.AliveFaceShown;
                    log.AppendLine(f + "\t" + sa.ToString("0.0000") + "\t" + sb.ToString("0.0000") + "\t" + b.AliveBreathNow.ToString("0.00") + "\t" + b.AliveHopY.ToString("0.000") + "\t" + fa.ToString("F4") + "\t" + fb.ToString("F4") + "\t"
                        + a.Bone("Head").eulerAngles.ToString("F1") + "\t" + b.Bone("Head").eulerAngles.ToString("F1") + "\t" + Mathf.Max(hla, hra).ToString("0.000") + "\t" + Mathf.Max(hlb, hrb).ToString("0.000") + "\t" + b.AliveDebug);
                }
                Time.captureDeltaTime = keep;
                File.WriteAllText(Path.Combine(dir, "数値.txt"), log.ToString(), new UTF8Encoding(true));
                all.AppendLine(letter + "：待機中の足首の差 最大 " + (maxFoot * 1000f).ToString("0.0") + "mm／肩の高さの差 " + (minSh * 1000f).ToString("0.0") + "〜" + (maxSh * 1000f).ToString("0.0") + "mm／跳ねた高さ " + (maxHop * 100f).ToString("0.0")
                    + "cm／手が太ももに入る深さ 前 " + (handA * 1000f).ToString("0") + "・後 " + (handB * 1000f).ToString("0") + "mm／表情の切りかえ（1.5秒で7回の指示）後 " + changes + "回");
                foreach (var pb in pbs) if (pb != null) Destroy(pb.gameObject);
                yield return null;
            }
            File.WriteAllText(Path.Combine(root, "まとめ.txt"), all.ToString(), new UTF8Encoding(true));
            File.WriteAllText(Path.Combine(root, "済み.txt"), System.DateTime.Now.ToString());
            cam.targetTexture = null; rt.Release(); Destroy(tex); Destroy(cam.gameObject); Destroy(lamp.gameObject);
            Destroy(gameObject);
        }
    }
}

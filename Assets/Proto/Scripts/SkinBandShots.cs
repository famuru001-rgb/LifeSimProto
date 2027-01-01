using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace LifeSimProto
{
    /// <summary>
    /// 確認用（2027-01-01）：肌の影の赤み（ProtoBody.SkinBand.cs）を、なし・①・②・③・②しっかり で、同じ瞬間・同じ光で撮りくらべる。
    /// 命令 verify skinband shots 記号[,記号…] 保存名 [ランプの強さ]。光はその時のゲームの太陽と、ランプ（ろうそくの色。0＝なし）。
    /// 保存先：仮モデル\Unity確認\肌の赤み_（保存名）\（記号）_（所）_（番号）.png。終わると 済み.txt。住人・セーブは触らない。
    /// </summary>
    public class SkinBandShots : MonoBehaviour
    {
        public static string Letters = "Y", Tag = "a";
        public static float LampPower;
        public static bool Busy;
        const int PhotoLayer = 31;
        Camera cam; RenderTexture rt;

        public static string Begin(string letters, string tag, float lamp)
        {
            if (Busy) return "まだ撮っている";
            Letters = letters; Tag = tag; LampPower = lamp;
            new GameObject("SkinBandShots").AddComponent<SkinBandShots>();
            return "肌の赤みの見くらべを撮る：" + letters + " → 肌の赤み_" + tag;
        }

        void Shot(Vector3 from, Vector3 at, string file)
        {
            cam.transform.position = from; cam.transform.LookAt(at);
            cam.Render();
            var prev = RenderTexture.active; RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); tex.Apply();
            RenderTexture.active = prev;
            File.WriteAllBytes(file, tex.EncodeToPNG());
            Destroy(tex);
        }

        IEnumerator Start()
        {
            Busy = true;
            string dir = Path.Combine(ProtoPhotoBooth.OutDir, "肌の赤み_" + Tag);
            Directory.CreateDirectory(dir);
            cam = new GameObject("SkinBandCam").AddComponent<Camera>();
            cam.enabled = false; cam.fieldOfView = 26f; cam.nearClipPlane = 0.02f; cam.farClipPlane = 60f;
            cam.cullingMask = 1 << PhotoLayer; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.55f, 0.56f, 0.58f);
            rt = new RenderTexture(640, 640, 24) { antiAliasing = 4 }; cam.targetTexture = rt;
            Light sun = null;
            foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None)) if (l.type == LightType.Directional && l.name == "Sun") sun = l;
            Vector3 sd = sun != null ? -sun.transform.forward : new Vector3(0.6f, 0.7f, 0.3f); sd.y = 0f; sd = sd.sqrMagnitude > 0.001f ? sd.normalized : Vector3.right;
            Vector3 face = Quaternion.Euler(0f, 62f, 0f) * sd;   // 光が斜め横から当たる向きに立たせる（影の境目が体のまん中に来る）
            Light lamp = null;
            if (LampPower > 0f)
            {
                lamp = new GameObject("SkinBandLamp").AddComponent<Light>();
                lamp.type = LightType.Point; lamp.color = new Color(1f, 0.72f, 0.42f); lamp.range = 8f; lamp.intensity = LampPower; lamp.shadows = LightShadows.None;
            }
            var log = new StringBuilder("肌の影の赤み " + System.DateTime.Now.ToString("yyyy-MM-dd HH:mm") + "・太陽 " + (sun != null ? sun.intensity.ToString("0.00") + " " + sun.color + " 影 " + sun.shadowStrength.ToString("0.00") : "なし") + "・ランプ " + LampPower + "\n");
            int keepK = ProtoBody.SkinBandNow, keepP = ProtoBody.SkinBandPower;
            int li = 0;
            foreach (var raw in Letters.Split(','))
            {
                string letter = raw.Trim().ToUpperInvariant();
                if (letter.Length == 0 || Resources.Load<GameObject>("Chars/" + letter + "/Char" + letter) == null) { log.AppendLine(letter + "：モデルがない"); continue; }
                var go = new GameObject("SkinBand_" + letter);
                go.transform.position = new Vector3(480f + li * 5f, 0f, 220f); li++;
                go.transform.rotation = Quaternion.LookRotation(face);
                var pb = ProtoBody.Create(go, CharLook.Get(letter, false, Color.gray), letter);
                if (pb == null) { Destroy(go); continue; }
                pb.testMode = true; pb.testLetter = letter; pb.testOutfit = "Uniform"; pb.testFace = ""; pb.testSpeed = 0f; pb.testPose = BodyPose.Stand;
                foreach (var r in go.GetComponentsInChildren<Renderer>(true)) r.gameObject.layer = PhotoLayer;
                for (float w = 0f; w < 2.0f; w += Time.unscaledDeltaTime) yield return null;
                foreach (var r in go.GetComponentsInChildren<Renderer>(true)) r.gameObject.layer = PhotoLayer;
                Transform head = pb.Bone("Head"), knee = pb.Bone("LeftLeg"), hand = pb.Bone("RightHand");
                float keepScale = Time.timeScale; Time.timeScale = 0f;
                yield return null;
                var tr = go.transform;
                Vector3 h = (head != null ? head.position : tr.position + Vector3.up * 1.4f) + tr.up * 0.05f;
                Vector3 kn = knee != null ? new Vector3(tr.position.x, knee.position.y + 0.06f, tr.position.z) : tr.position + Vector3.up * 0.5f;
                if (lamp != null) lamp.transform.position = h + sd * 1.1f - Vector3.up * 0.15f;
                int[] ks = { 0, 1, 2, 3, 2 }, ps = { 0, 0, 0, 0, 1 };
                for (int i = 0; i < ks.Length; i++)
                {
                    ProtoBody.SetSkinBand(ks[i], ps[i]);
                    Shot(h + tr.forward * 0.95f, h - tr.up * 0.02f, Path.Combine(dir, letter + "_顔_" + i + ".png"));
                    Shot(h + (tr.forward - tr.right * 0.8f).normalized * 0.95f, h - tr.up * 0.02f, Path.Combine(dir, letter + "_斜め_" + i + ".png"));
                    Shot(kn + tr.forward * 1.35f, kn, Path.Combine(dir, letter + "_脚_" + i + ".png"));
                    if (hand != null) Shot(hand.position + (tr.forward + tr.right * 0.3f).normalized * 0.75f, hand.position, Path.Combine(dir, letter + "_手_" + i + ".png"));
                    Vector3 mid = tr.position + Vector3.up * 0.85f;
                    Shot(mid + tr.forward * 4.2f + Vector3.up * 0.4f, mid, Path.Combine(dir, letter + "_全身_" + i + ".png"));
                }
                Time.timeScale = keepScale;
                log.AppendLine(letter + "：撮った");
                Destroy(go);
                yield return null;
            }
            ProtoBody.SetSkinBand(keepK, keepP);
            File.WriteAllText(Path.Combine(dir, "記録.txt"), log.ToString(), Encoding.UTF8);
            File.WriteAllText(Path.Combine(dir, "済み.txt"), System.DateTime.Now.ToString());
            Destroy(cam.gameObject); if (lamp != null) Destroy(lamp.gameObject); rt.Release();
            Busy = false;
            Destroy(gameObject);
        }
    }
}

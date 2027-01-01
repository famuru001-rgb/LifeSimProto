using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace LifeSimProto
{
    /// <summary>
    /// 新しいモブ（学生90人・先生7人。2027-01-01 モブ_作り直し）：Resources/Chars/MobN/CharMobN。
    /// ・2027-01-02 famuru OK で、ふだんのモブになった。前のモブ（Chars/Mob）に戻す時は MobNextDefault を false にする。Logs\mobnext.txt があると、その1行目（on／off）が優先される（見くらべ用）
    /// ・体・服・髪は全員同じ形と絵を使う。学生：胸3つ×髪3つ×身長（heightCm）。先生：黒いローブ（Outfit_Teacher）、胸は1
    /// ・部品の名前：肌 Body_Mob_Uni（制服の時）・Body_Mob_Bust1〜3（下着・タオルの時）・Body_Mob_Teacher（先生）・Body_MobHead、髪 Hair_Short／Semi／Pony、
    ///   服 Outfit_Uniform_Jacket_Bust1〜3・Skirt・Legwear、Outfit_Underwear_Cloth_Bust1〜3、Outfit_Towel_Cloth_Bust1〜3、Outfit_Teacher
    /// ・揺れの骨は、その子が使う物だけ残す（軽くするため）
    /// ・スカートの布の形・ひざの形・座りの補正は、ヒロインと同じ計算（ProtoBody.Skirt.cs・Knee.cs）を MobCloth から呼ぶ。画面に映っている子だけ、遠い子ほど間を空ける（近い子は毎コマ）
    /// </summary>
    public partial class ProtoBody
    {
        public static bool MobNextDefault = true;   // 2027-01-02 famuru OK。前のモブに戻す時は false
        public static bool MobNext;

        static void ReadMobNext()
        {
            MobNext = MobNextDefault;
            try
            {
                string f = Path.GetFullPath(Path.Combine(Application.dataPath, "../Logs/mobnext.txt"));
                if (File.Exists(f)) { var l = File.ReadAllLines(f); if (l.Length > 0) MobNext = l[0].Trim().ToLower() == "on"; }
            }
            catch (System.Exception) { }
            if (MobNext && Resources.Load<GameObject>("Chars/MobN/CharMobN") == null) MobNext = false;
        }

        void ApplyMobNext(CharProfile p)
        {
            bool tea = p.teacher;
            int bust = tea ? 1 : MobBustOf(p.letter);
            string hair = MobHairOf(p), tail = "_Bust" + bust, body = "Body_Mob_Bust" + bust;
            MobBust = bust; MobHair = hair;
            var uni = new List<GameObject>(); var und = new List<GameObject>(); var tow = new List<GameObject>();
            foreach (var r in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                string n = r.gameObject.name; var g = r.gameObject; bool keep = true;
                if (n == "Body_MobHead") { foreach (var m in r.sharedMaterials) if (m != null && m.shader != null && m.shader.name == "LifeSim/Toon" && m.name.Contains("Skin")) SetSkinLook(m); }
                else if (n.StartsWith("Hair_")) keep = n == hair;
                else if (n == "Body_Mob_Teacher" || n == "Outfit_Teacher") { keep = tea; if (keep) uni.Add(g); }
                else if (n == "Body_Mob_Uni" || n == "Outfit_Uniform_Skirt" || n == "Outfit_Uniform_Legwear") { keep = !tea; if (keep) uni.Add(g); }
                else if (n.StartsWith("Outfit_Uniform_")) { keep = !tea && n.EndsWith(tail); if (keep) uni.Add(g); }
                else if (n.StartsWith("Body_Mob_Bust")) { keep = n == body; if (keep) { und.Add(g); var g2 = Instantiate(g, g.transform.parent, false); g2.name = n + "_T"; tow.Add(g2); } }   // 同じ物を2つの服に入れると、服の切りかえで消えるため
                else if (n.StartsWith("Outfit_Underwear_")) { keep = n.EndsWith(tail); if (keep) und.Add(g); }
                else if (n.StartsWith("Outfit_Towel_")) { keep = n.EndsWith(tail); if (keep) tow.Add(g); }
                if (!keep) g.SetActive(false);
                if (!keep || (tea && n.StartsWith("Outfit_Uniform_")))
                {
                    skirtSitKeys.RemoveAll(x => x.Key == r); skirtFloorKeys.RemoveAll(x => x.Key == r); armDownKeys.RemoveAll(x => x.Key == r);
                }
            }
            outfits.Clear();
            outfits["Uniform"] = uni; outfits["Underwear"] = und; outfits["Towel"] = tow;
            foreach (var g in und) g.SetActive(false);
            foreach (var g in tow) g.SetActive(false);
            curOutfit = null; ShowOutfit("Uniform");

            // 使わない揺れの骨は外す
            string hk = hair == "Hair_Pony" ? "Spring_HairPony" : "Spring_HairBack";
            springs.RemoveAll(s =>
            {
                string b = BaseName(s.bone);
                if (b.StartsWith("Spring_Chest")) return false;
                if (b.StartsWith("Spring_Skirt")) return true;   // スカートは MobCloth が動かす
                if (b.StartsWith("Spring_HairSide")) return !b.EndsWith("_1");
                return !(b.StartsWith(hk) && (b.EndsWith("_1") || (hair == "Hair_Pony" && b.EndsWith("_2"))));
            });
            legShapes.Clear();
            SetupKnee("MobN");
            mobKneeUni = MobKneeOnly("Body_Mob_Bust", false); mobKneeBare = MobKneeOnly("Body_Mob_Bust", true); kneeKeys = null;
            mobSit.Clear(); mobFloor.Clear(); mobSit.AddRange(skirtSitKeys); mobFloor.AddRange(skirtFloorKeys); skirtSitKeys.Clear(); skirtFloorKeys.Clear();
            mobSkirt = tea ? null : skirtMesh; skirtMesh = null;
            gameObject.AddComponent<MobCloth>().Init(this);
            if (tea) foreach (var g in uni) if (g.name == "Outfit_Teacher") g.AddComponent<MobRobe>().Init(this);
        }

        // ---- 布とひざの形（MobCloth から呼ぶ）
        SkinnedMeshRenderer mobSkirt; List<KneeKey> mobKneeUni, mobKneeBare;
        readonly List<KeyValuePair<SkinnedMeshRenderer, int>> mobSit = new List<KeyValuePair<SkinnedMeshRenderer, int>>(), mobFloor = new List<KeyValuePair<SkinnedMeshRenderer, int>>();

        /// <summary>ひざのキーの相手を、全身の肌（bare）か、制服の時の物だけにしぼる。</summary>
        List<KneeKey> MobKneeOnly(string head, bool bare)
        {
            if (kneeKeys == null) return null;
            var l = new List<KneeKey>();
            foreach (var k in kneeKeys)
            {
                var n = new KneeKey { name = k.name, side = k.side, min = k.min, max = k.max, ang = k.ang, w = k.w };
                foreach (var t in k.targets) if (t.Key != null && t.Key.gameObject.name.StartsWith(head) == bare && (!bare || t.Key.gameObject.name.StartsWith(head + MobBust))) n.targets.Add(t);
                if (n.targets.Count > 0) l.Add(n);
            }
            return l.Count > 0 ? l : null;
        }

        internal bool MobVisible() { return AnyVisible(); }

        /// <summary>near：近い子（スカートの揺れも計算する）。</summary>
        internal void MobClothStep(float dt, bool near)
        {
            bool uni = curOutfit == "Uniform";
            kneeKeys = uni ? mobKneeUni : mobKneeBare;
            if (kneeKeys != null) { UpdateKnee(); kneeKeys = null; }
            if (!uni || mobSkirt == null) return;
            bool ring = skirtRingOk; if (!near) skirtRingOk = false;
            skirtMesh = mobSkirt; skirtSitKeys.AddRange(mobSit); skirtFloorKeys.AddRange(mobFloor);
            try { UpdateSkirtDrive(dt, lastPose); }
            finally { skirtMesh = null; skirtRingOk = ring; skirtSitKeys.Clear(); skirtFloorKeys.Clear(); }
        }

        /// <summary>モブの髪の白い輪の強さ。塗り方はヒロインと同じ（ToonStyle A の輪は 0.8）で、大勢が並んだ時に同じ高さの輪が目立ちすぎないよう、モブだけ少し弱くする。</summary>
        public static float MobHairRing = 0.5f;
        internal void MobHairLook()
        {
            foreach (var r in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                if (r.gameObject.name.StartsWith("Hair_")) foreach (var m in r.sharedMaterials) if (m != null && m.HasProperty("_HairRing") && m.GetFloat("_HairRing") > MobHairRing) m.SetFloat("_HairRing", MobHairRing);
        }

        internal Transform MobBone(string n) { return B(n); }
        internal Transform MobHips { get { return hips; } }
    }

    /// <summary>モブの布（スカート）とひざの形を、体の動きのあとに入れる。映っていない子は止め、遠い子は 2〜4コマに1回。</summary>
    [DefaultExecutionOrder(20000)]
    public class MobCloth : MonoBehaviour
    {
        public static float Near = 7f, Middle = 14f;   // カメラまでの距離（m）。Near より近い子は毎コマ
        static int count; int id; ProtoBody body; float wait; bool fresh = true, look;
        public void Init(ProtoBody b) { body = b; id = count++; }
        void LateUpdate()
        {
            if (body == null) return;
            if (!look) { look = true; body.MobHairLook(); }   // 塗り方（InitToonStyle）のあと
            float dt = Time.deltaTime; if (dt <= 0f) return;
            if (!body.MobVisible()) { fresh = true; wait = 0f; return; }
            wait += dt;
            bool near = true; int every = 1;
            if (!body.testMode)
            {
                var w = LoungeWorld.Instance; var cam = w != null && w.mainCamera != null ? w.mainCamera : Camera.main;
                float d = cam != null ? Vector3.Distance(cam.transform.position, transform.position) : 0f;
                near = d < Near; every = near || fresh ? 1 : d < Middle ? 2 : 4;
            }
            if (every > 1 && (Time.frameCount + id) % every != 0) return;
            body.MobClothStep(fresh ? 1f : wait, near); wait = 0f; fresh = false;
        }
    }

    /// <summary>先生のローブ：後ろへ残る脚が後ろの身ごろを内がわから押す形（Robe_BackL／R）と、座った時に太ももに沿う形（Robe_Sit）を、脚の向きに合わせて入れる。</summary>
    [DefaultExecutionOrder(20000)]
    public class MobRobe : MonoBehaviour
    {
        ProtoBody body; SkinnedMeshRenderer smr; int kSit = -1, kL = -1, kR = -1; Transform[] t; float legLen; readonly float[] now = new float[3];
        public void Init(ProtoBody b)
        {
            body = b; smr = GetComponent<SkinnedMeshRenderer>();
            var m = smr != null ? smr.sharedMesh : null; if (m == null) { enabled = false; return; }
            kSit = m.GetBlendShapeIndex("Robe_Sit"); kL = m.GetBlendShapeIndex("Robe_BackL"); kR = m.GetBlendShapeIndex("Robe_BackR");
            t = new[] { b.MobBone("LeftUpLeg"), b.MobBone("LeftLeg"), b.MobBone("LeftFoot"), b.MobBone("RightUpLeg"), b.MobBone("RightLeg"), b.MobBone("RightFoot") };
            foreach (var x in t) if (x == null) { enabled = false; return; }
            if (kSit < 0 || kL < 0 || kR < 0) { enabled = false; return; }
            legLen = Mathf.Max(0.01f, (t[1].position - t[0].position).magnitude + (t[2].position - t[1].position).magnitude);
        }
        float Flex(Transform up, Transform kn, Vector3 f, Vector3 u) { Vector3 v = kn.position - up.position; return Mathf.Atan2(Vector3.Dot(v, f), -Vector3.Dot(v, u)) * Mathf.Rad2Deg; }
        void LateUpdate()
        {
            if (body == null || smr == null) return;   // 先生は7人だけなので、映っていなくても計算する（映った最初のコマから正しい形にするため）
            Vector3 f = body.transform.forward, u = body.transform.up;
            float sit = Mathf.Clamp01(Mathf.Min(Flex(t[0], t[1], f, u), Flex(t[3], t[4], f, u)) / 80f);
            float l = Mathf.Clamp(Vector3.Dot(t[0].position - t[2].position, f) / legLen / 0.36f, 0f, 1.3f), r = Mathf.Clamp(Vector3.Dot(t[3].position - t[5].position, f) / legLen / 0.36f, 0f, 1.3f);
            Put(0, kSit, sit); Put(1, kL, l * (1f - sit)); Put(2, kR, r * (1f - sit));
        }
        void Put(int i, int k, float w) { w *= 100f; if (Mathf.Abs(w - now[i]) < 0.2f) return; now[i] = w; smr.SetBlendShapeWeight(k, w); }
    }
}

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace LifeSimProto
{
    /// <summary>
    /// 検証パネル（F7。VerifyTool.cs。2026-12-27 本体）：選んだ動きを、ゲームの中のその子の体でそのまま流す。
    /// 確認用の testMode を借りる（足の高さ合わせ・座面合わせなど、場所に合わせる仕組みはこの間は止まる。
    /// それも含めて見るときは、パネルの「生活」の動作〔ふだんの仕組みのまま〕を使う）。
    /// </summary>
    public partial class ProtoBody
    {
        string verifyClip;          // 流している動き（全身）
        string verifyUpper;         // 椅子に座って、上半身だけ重ねる動き（食べる・読書など）
        float verifySpeed = 1f;
        bool verifyLoop = true;
        GameObject verifyProp;      // 座る動きのときに出す椅子

        public bool VerifyOn { get { return testMode && (verifyClip != null || verifyUpper != null || verifyWalkIn || verifyStandIn); } }
        bool verifyWalkIn, verifyStandIn;

        /// <summary>動きの名前の一覧（二人きりの時間の H_ は F8 の場があるので入れない）。</summary>
        public static List<string> VerifyClipNames()
        {
            LoadClips();
            var l = new List<string>();
            foreach (var k in clipBook.Keys) if (!k.StartsWith("H_")) l.Add(k);
            l.Sort(System.StringComparer.Ordinal);
            return l;
        }

        /// <summary>大文字・小文字を気にせずに動きを探す。</summary>
        public static string VerifyFindName(string n)
        {
            LoadClips();
            if (string.IsNullOrEmpty(n)) return null;
            if (clipBook.ContainsKey(n)) return n;
            foreach (var k in clipBook.Keys) if (string.Equals(k, n, System.StringComparison.OrdinalIgnoreCase)) return k;
            return null;
        }

        // 椅子に座って上半身だけ重ねる動き（ゲームでもそう使っている）
        static readonly string[] VerifySeatedUpper = { "HY_Eat", "HY_Tea", "HY_Read", "HY_Write", "R_SomethingBehindMeEating", "R_TypingUsingMouse", "R_SitDownUseLaptop", "M_Drinking", "M_Sitting", "SitTalk", "L_Polish", "L_Drink", "L_Knit" };

        void VerifyBase(string letter)
        {
            testMode = true;
            testLetter = letter;
            testSpeed = 0f; testScene = null; testMood = null; testBow = 0f; testSkirtSit = -1f;
            testTalk = testEat = testDoze = testEyesClosed = testStandUp = false;
            testSitFloorClip = null; testClip = null;
            testPose = BodyPose.Stand;
            verifyClip = verifyUpper = null; verifyWalkIn = verifyStandIn = false;
            gestureUntil = 0f; gestureName = null; seatedGestureName = null;
            VerifyClearProp();
        }

        /// <summary>動きを流す。できなければわけを返す。</summary>
        public string VerifyPlay(string clipName, string letter)
        {
            if (!humanOk) return "このモデルでは動きを流せない（人型として読めていない）";
            string n = VerifyFindName(clipName);
            if (n == null) return "「" + clipName + "」という動きがない";
            VerifyBase(letter);
            bool upper = false;
            foreach (var s in VerifySeatedUpper) if (n.StartsWith(s)) upper = true;
            if (upper) { testPose = BodyPose.Sit; verifyUpper = n; VerifyChair(); }
            else
            {
                verifyClip = n;
                testClip = n;
                if (n.StartsWith("SitFloor")) testPose = BodyPose.SitFloor;
                else if (n == "Sit" || n.StartsWith("Sit_")) { testPose = BodyPose.Sit; VerifyChair(); }
                else if (n == "Lie") testPose = BodyPose.LieFloor;
                else if (n == "Soak") testPose = BodyPose.Soak;
                if (curClip == Clip(n)) TestSetClipTime(0f);
                verifyRestart = true;
            }
            return null;
        }
        bool verifyRestart;

        /// <summary>その場で歩く（ゲームが選ぶ、その子の歩き方）。</summary>
        public string VerifyWalkInPlace(string letter, string mood)
        {
            if (!humanOk) return "このモデルでは動きを流せない";
            VerifyBase(letter);
            verifyWalkIn = true; testSpeed = 1.4f; testMood = string.IsNullOrEmpty(mood) ? null : mood;
            return null;
        }

        /// <summary>ふつうに立つ（その子の待ち方）。</summary>
        public string VerifyStand(string letter)
        {
            if (!humanOk) return "このモデルでは動きを流せない";
            VerifyBase(letter);
            verifyStandIn = true;
            return null;
        }

        public void VerifyStop()
        {
            VerifyBase(testLetter);
            testMode = false;
            verifySpeed = 1f;
            if (graph.IsValid() && mixer.GetInput(0).IsValid()) mixer.GetInput(0).SetSpeed(1.0);
        }

        // ---- 椅子 ----
        void VerifyChair()
        {
            var pf = Resources.Load<GameObject>("Furniture/Furn_Chair");
            if (pf == null) return;
            verifyProp = Instantiate(pf);
            verifyProp.name = "VerifyChair";
            foreach (var c in verifyProp.GetComponentsInChildren<Collider>(true)) Destroy(c);
            VerifyMoveProp();
        }

        public void VerifyMoveProp()
        {
            if (verifyProp == null) return;
            var pf = Resources.Load<GameObject>("Furniture/Furn_Chair");
            verifyProp.transform.position = transform.position;
            verifyProp.transform.rotation = transform.rotation * (pf != null ? pf.transform.localRotation : Quaternion.identity);
        }

        void VerifyClearProp() { if (verifyProp != null) { Destroy(verifyProp); verifyProp = null; } }

        // ---- 速さ・時刻 ----
        public float VerifySpeed { get { return verifySpeed; } set { verifySpeed = Mathf.Clamp(value, 0f, 3f); } }
        public bool VerifyLoop { get { return verifyLoop; } set { verifyLoop = value; } }
        public float VerifyLength { get { return curClip != null ? curClip.length : 0f; } }
        public string VerifyNow { get { return verifyUpper ?? (curClip != null ? curClip.name : "なし"); } }
        public bool VerifyCanSeek { get { return verifyUpper == null; } }
        public float VerifyTime
        {
            get
            {
                if (curClip == null || !graph.IsValid() || !mixer.GetInput(0).IsValid()) return 0f;
                float t = (float)mixer.GetInput(0).GetTime();
                return curClip.isLooping ? Mathf.Repeat(t, Mathf.Max(0.01f, curClip.length)) : Mathf.Min(t, curClip.length);
            }
            set { if (graph.IsValid() && mixer.GetInput(0).IsValid()) mixer.GetInput(0).SetTime(value); }
        }

        /// <summary>毎コマ（SimHud.Verify.cs から）：服・表情を合わせ、速さとくり返しを保つ。</summary>
        public void VerifyTick(SimCharacter c)
        {
            if (!testMode) return;
            testOutfit = c.OutfitNow;
            testFace = c.FaceNow;
            if (verifyUpper != null)
            {
                gestureName = verifyUpper; seatedGestureName = verifyUpper; gestureUntil = Time.time + 1f;
                return;
            }
            if (!graph.IsValid() || !mixer.GetInput(0).IsValid()) return;
            var p = mixer.GetInput(0);
            if (verifyRestart && curClip != null && curClip.name == verifyClip) { p.SetTime(0); verifyRestart = false; }
            p.SetSpeed(verifySpeed);
            if (verifyLoop && curClip != null && !curClip.isLooping && p.GetTime() >= curClip.length + 0.4f) p.SetTime(0);
        }
    }
}

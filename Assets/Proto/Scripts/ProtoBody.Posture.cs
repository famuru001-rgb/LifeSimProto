using System.Collections.Generic;
using UnityEngine;

namespace LifeSimProto
{
    /// <summary>
    /// 立ち姿の姿勢を起こす（2026-12-25 famuru「まずラフィーナだけ直して、その様子を見てから他の人も直す」。キャラE_ラフィーナ）。
    /// 立ち姿の動き（Idle・R_…）は録画した人の楽な立ち方なので、ひざが約20度曲がり、肩が首より3cmほど後ろへ引ける。
    /// 動きを流し、足を床に合わせたあとで：
    ///   ・腰を少し上げてひざをのばす（足首の位置と足の向きは変えない。両ひざが曲がっている分だけ。片足に体重をかけた形はそのまま残る）
    ///   ・背骨を後ろへ起こし、首で顔の向きを戻す
    ///   ・肩を前へ戻す（引けている分だけ）。腕の向きは元の動きのまま
    ///   ・下ろした手が太ももに入る分だけ、腕を外へ開く（手を上げている時は開かない）
    /// 効くのは StandFixes にある記号のキャラが、待機・立ち話をしている時だけ。歩く・座る・場面の動き・二人の動きには効かない（なめらかに消える）。
    /// キャラを足すときは StandFixes に1行足す。PostureEnabled = false で今までどおり（命令 posture on／off／info）。
    /// </summary>
    public partial class ProtoBody
    {
        public static bool PostureEnabled = true;

        public sealed class StandFix
        {
            public float knee = 6f;                                         // 軸足のひざの曲がり（度）
            public float spine = 1.5f, spine1 = 3f, spine2 = 3.5f;          // 背骨を後ろへ起こす角度（度）
            public float neck = 3f, head = 0.5f;                            // 首と頭を前へ戻す角度（度）
            public float shoulder = -0.012f;                                // 肩の位置（首から。＋が前、m）
            public float thighTop = 0.108f, thighKnee = 0.062f;             // 太ももの太さ（付け根・ひざの半径、m）
        }
        /// <summary>姿勢を起こすキャラ（記号）。</summary>
        public static readonly Dictionary<string, StandFix> StandFixes = new Dictionary<string, StandFix>
        {
            { "E", new StandFix() },
        };

        float postureW, postureLift, postureLiftV;
        readonly float[] postureOpen = new float[2], postureOpenV = new float[2], postureYaw = new float[2], postureYawV = new float[2];
        int postureFrame = -99;
        static readonly string[] PostureSides = { "Left", "Right" };
        static readonly string[] PostureHand = { "Hand", "HandMiddle1", "HandMiddle3", "HandIndex3", "HandPinky3", "HandThumb3" };
        static readonly float[] PostureHandR = { 0.020f, 0.016f, 0.010f, 0.010f, 0.010f, 0.010f };
        public string PostureDebug
        {
            get
            {
                return "効き " + postureW.ToString("0.00") + "・腰 +" + (postureLift * 100f).ToString("0.0") + "cm・腕を開く 左" + postureOpen[0].ToString("0") + " 右" + postureOpen[1].ToString("0")
                    + "・肩 左" + postureYaw[0].ToString("0") + " 右" + postureYaw[1].ToString("0") + "・ひざ 左" + KneeNow("Left").ToString("0") + " 右" + KneeNow("Right").ToString("0");
            }
        }
        float KneeNow(string s)
        {
            Transform u = B(s + "UpLeg"), l = B(s + "Leg"), f = B(s + "Foot");
            return u == null || l == null || f == null ? -1f : Vector3.Angle(l.position - u.position, f.position - l.position);
        }

        /// <summary>毎コマ、足を床に合わせたあと・手や顔を合わせる前に呼ぶ</summary>
        void UpdateStandPosture(float dt, BodyPose pose, AnimationClip clip, bool talking, bool special)
        {
            StandFix k;
            if (!StandFixes.TryGetValue(LetterNow() ?? "", out k)) return;
            bool calm = PostureEnabled && !special && clip != null && pose == BodyPose.Stand && speed < 0.12f
                && (StandingRest(clip.name) || talking || clip.name == MotionBook.WaitClip || clip.name == MotionBook.FlirtClip)
                && !(gestureName != null && gestureName != "Wave" && Time.time < gestureUntil);
            bool resume = Time.frameCount - postureFrame > 1;
            postureFrame = Time.frameCount;
            postureW = resume && testMode ? (calm ? 1f : 0f) : Mathf.MoveTowards(postureW, calm ? 1f : 0f, dt / (calm ? 0.45f : 0.22f));
            if (postureW <= 0f) { postureLift = postureLiftV = 0f; return; }
            if (!AnyVisible()) return;
            float w = postureW * postureW * (3f - 2f * postureW);

            Transform sp0 = B("Spine"), sp1 = B("Spine1"), sp2 = B("Spine2"), nk = B("Neck"), hd = B("Head");
            Transform lu = B("LeftUpLeg"), ru = B("RightUpLeg");
            if (hips == null || sp0 == null || sp1 == null || sp2 == null || nk == null || hd == null || lu == null || ru == null) return;
            Vector3 up = transform.up;
            Vector3 right = Vector3.ProjectOnPlane(ru.position - lu.position, up).normalized;
            Vector3 fwd = Vector3.Cross(right, up).normalized;
            if (right.sqrMagnitude < 0.5f) return;

            // 1. 腰を上げて、ひざをのばす
            float lift = 0.035f, most = 0.05f;
            foreach (var s in PostureSides)
            {
                Transform u = B(s + "UpLeg"), l = B(s + "Leg"), f = B(s + "Foot");
                if (l == null || f == null) return;
                lift = Mathf.Min(lift, HipRoom(u.position, l.position, f.position, up, k.knee));
                most = Mathf.Min(most, HipRoom(u.position, l.position, f.position, up, 2f));
            }
            lift = Mathf.Max(0f, lift);
            if (resume) { postureLift = lift; postureLiftV = 0f; }
            else postureLift = Mathf.SmoothDamp(postureLift, lift, ref postureLiftV, 0.12f, 10f, dt);
            float rise = Mathf.Clamp(postureLift, 0f, Mathf.Max(0f, most)) * w;
            if (rise > 0.0002f)
            {
                Vector3 la = B("LeftFoot").position, ra = B("RightFoot").position;
                Quaternion lr = B("LeftFoot").rotation, rr = B("RightFoot").rotation;
                hips.position += up * rise;
                PostureLeg("Left", la, lr); PostureLeg("Right", ra, rr);
            }

            // 腕の向きは元の動きのまま残す
            var arm = new[] { B("LeftArm"), B("RightArm") };
            var sh = new[] { B("LeftShoulder"), B("RightShoulder") };
            if (arm[0] == null || arm[1] == null || sh[0] == null || sh[1] == null) return;
            Quaternion a0 = arm[0].rotation, a1 = arm[1].rotation;

            // 2. 背骨を起こし、首と頭で顔を戻す（＋は前へ倒す）
            Lean(sp0, -k.spine * w, right); Lean(sp1, -k.spine1 * w, right); Lean(sp2, -k.spine2 * w, right);
            Lean(nk, k.neck * w, right); Lean(hd, k.head * w, right);

            // 3. 引けている肩を前へ戻す
            float oL = Vector3.Dot(arm[0].position - nk.position, fwd), oR = Vector3.Dot(arm[1].position - nk.position, fwd), mid = (oL + oR) * 0.5f;
            float push = Mathf.Max(0f, k.shoulder - mid);
            for (int i = 0; i < 2; i++)
            {
                float o = i == 0 ? oL : oR, want = mid + push + (o - mid) * (push > 0f ? 0.6f : 1f);
                Vector3 v = arm[i].position - sh[i].position;
                float f = Vector3.Dot(v, fwd), r = Vector3.Dot(v, right), len = Mathf.Sqrt(f * f + r * r), goal = 0f;
                if (len > 0.03f)
                {
                    float nf = Mathf.Clamp(f + want - o, -len * 0.8f, len * 0.8f), nr = Mathf.Sign(r) * Mathf.Sqrt(len * len - nf * nf);
                    goal = Mathf.Clamp(Vector3.SignedAngle(fwd * f + right * r, fwd * nf + right * nr, up), -24f, 24f);
                }
                if (resume) { postureYaw[i] = goal; postureYawV[i] = 0f; }
                else postureYaw[i] = Mathf.SmoothDampAngle(postureYaw[i], goal, ref postureYawV[i], 0.15f, 400f, dt);
                sh[i].rotation = Quaternion.AngleAxis(postureYaw[i] * w, up) * sh[i].rotation;
            }
            arm[0].rotation = a0; arm[1].rotation = a1;

            // 4. 下ろした手が太ももに入る分だけ、腕を外へ開く
            for (int i = 0; i < 2; i++)
            {
                string s = PostureSides[i];
                Transform u = B(s + "UpLeg"), l = B(s + "Leg"), hand = B(s + "Hand");
                if (hand == null) continue;
                Vector3 lat = i == 0 ? -right : right;
                float drop = Vector3.Dot(arm[i].position - hand.position, up), reach = Vector3.Distance(arm[i].position, hand.position);
                float hang = Mathf.InverseLerp(0.72f, 0.88f, reach > 0.05f ? drop / reach : 0f) * (1f - Mathf.Clamp01(Mathf.Max(upperW, talkW)));
                Quaternion from = arm[i].rotation;
                float open = 0f;
                if (hang > 0f)
                    for (int n = 0; n < 5; n++)
                    {
                        float need = 0f;
                        for (int j = 0; j < PostureHand.Length; j++)
                        {
                            Transform p = B(s + PostureHand[j]);
                            if (p != null) need = Mathf.Max(need, HandInThigh(p.position, u.position, l.position, up, fwd, lat, k, PostureHandR[j]));
                        }
                        if (need < 0.001f || open >= 22f) break;
                        open = Mathf.Min(22f, open + Mathf.Asin(Mathf.Min(0.5f, need / Mathf.Max(0.2f, drop))) * Mathf.Rad2Deg);
                        arm[i].rotation = OpenArm(from, lat, up, open);
                    }
                open *= hang;
                if (resume) { postureOpen[i] = open; postureOpenV[i] = 0f; }
                else postureOpen[i] = Mathf.SmoothDamp(postureOpen[i], open, ref postureOpenV[i], 0.18f, 400f, dt);
                arm[i].rotation = OpenArm(from, lat, up, postureOpen[i] * w);
            }
        }

        /// <summary>確認用：ひざの曲がり（度）・肩の前後（首から、m。左右の平均）・手が太ももに入る深さ（m）・足首の高さ（m。高いほう）</summary>
        public void PostureMeasure(out float kneeL, out float kneeR, out float shoulder, out float handL, out float handR, out float ankle)
        {
            kneeL = KneeNow("Left"); kneeR = KneeNow("Right"); shoulder = handL = handR = ankle = 0f;
            Transform lu = B("LeftUpLeg"), ru = B("RightUpLeg"), nk = B("Neck"), la = B("LeftArm"), ra = B("RightArm"), lf = B("LeftFoot"), rf = B("RightFoot");
            if (lu == null || ru == null || nk == null || la == null || ra == null || lf == null || rf == null) return;
            StandFix k; if (!StandFixes.TryGetValue(LetterNow() ?? "", out k)) k = new StandFix();
            Vector3 up = transform.up, right = Vector3.ProjectOnPlane(ru.position - lu.position, up).normalized, fwd = Vector3.Cross(right, up).normalized;
            shoulder = Vector3.Dot((la.position + ra.position) * 0.5f - nk.position, fwd);
            ankle = Mathf.Max(Vector3.Dot(lf.position - transform.position, up), Vector3.Dot(rf.position - transform.position, up));
            for (int j = 0; j < PostureHand.Length; j++)
            {
                Transform a = B("Left" + PostureHand[j]), b = B("Right" + PostureHand[j]);
                if (a != null) handL = Mathf.Max(handL, HandInThigh(a.position, lu.position, B("LeftLeg").position, up, fwd, -right, k, PostureHandR[j]));
                if (b != null) handR = Mathf.Max(handR, HandInThigh(b.position, ru.position, B("RightLeg").position, up, fwd, right, k, PostureHandR[j]));
            }
        }

        static void Lean(Transform t, float deg, Vector3 right) { t.rotation = Quaternion.AngleAxis(deg, right) * t.rotation; }

        /// <summary>下がっている腕を、体の横（lat）へ deg 度開く</summary>
        static Quaternion OpenArm(Quaternion from, Vector3 lat, Vector3 up, float deg) { return Quaternion.AngleAxis(deg, Vector3.Cross(-up, lat).normalized) * from; }

        /// <summary>足首を動かさずに、ひざの曲がりが knee 度になるまで腰を上げられる量（m）</summary>
        static float HipRoom(Vector3 u, Vector3 l, Vector3 f, Vector3 up, float knee)
        {
            float a = Vector3.Distance(u, l), b = Vector3.Distance(l, f), len2 = a * a + b * b + 2f * a * b * Mathf.Cos(knee * Mathf.Deg2Rad);
            Vector3 d = u - f; float h = Vector3.Dot(d, up), side2 = Mathf.Max(0f, d.sqrMagnitude - h * h);
            return Mathf.Sqrt(Mathf.Max(0f, len2 - side2)) - h;
        }

        /// <summary>足首の位置と足の向きを元のままにして、ひざを曲げ直す</summary>
        void PostureLeg(string s, Vector3 ankle, Quaternion foot)
        {
            Transform u = B(s + "UpLeg"), l = B(s + "Leg"), f = B(s + "Foot");
            float a = Vector3.Distance(u.position, l.position), b = Vector3.Distance(l.position, f.position);
            Vector3 d = ankle - u.position; float dist = Mathf.Min(d.magnitude, (a + b) * 0.9999f); Vector3 e = d.normalized;
            Vector3 pole = Vector3.ProjectOnPlane(l.position - u.position, e);
            if (pole.sqrMagnitude < 1e-8f) pole = Vector3.ProjectOnPlane(transform.forward, e);
            pole.Normalize();
            float c = Mathf.Clamp((a * a + dist * dist - b * b) / (2f * a * dist), -1f, 1f);
            Vector3 knee = u.position + e * (a * c) + pole * (a * Mathf.Sqrt(1f - c * c));
            u.rotation = Quaternion.FromToRotation(l.position - u.position, knee - u.position) * u.rotation;
            l.rotation = Quaternion.FromToRotation(f.position - l.position, ankle - l.position) * l.rotation;
            f.rotation = foot;
        }

        /// <summary>手の点が太ももから出るまでに、横へ動かす量（m。入っていなければ 0）</summary>
        static float HandInThigh(Vector3 p, Vector3 u, Vector3 l, Vector3 up, Vector3 fwd, Vector3 lat, StandFix k, float r)
        {
            float h = Vector3.Dot(u - l, up);
            if (h < 0.1f) return 0f;
            float t = Mathf.Clamp01(Vector3.Dot(u - p, up) / h);
            Vector3 q = p - Vector3.Lerp(u, l, t);
            float R = Mathf.Lerp(k.thighTop, k.thighKnee, t) + r, f = Vector3.Dot(q, fwd), x = Vector3.Dot(q, lat);
            return Mathf.Abs(f) >= R ? 0f : Mathf.Max(0f, Mathf.Sqrt(R * R - f * f) - x);
        }
    }
}

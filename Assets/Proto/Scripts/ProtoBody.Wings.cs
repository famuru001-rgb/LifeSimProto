using System.Collections.Generic;
using UnityEngine;

namespace LifeSimProto
{
    /// <summary>
    /// 翼を動かす（2026-12-25 famuru「OK」。キャラE_ラフィーナ）。骨 Wing_Left／Wing_Left_2／Wing_Left_3（右も同じ）があるキャラだけに効く。キャラの記号では分けない。
    ///   ・座る・床に座る・湯につかる：背中にそわせてたたむ。寝る：ベッドの上で左右に広げる
    ///   ・立つ・歩く：うしろと横の壁や家具までの近さを見て、当たりそうな分だけたたむ（見通しの当たり＝層2を使う）
    ///   ・ふだん：ゆっくり息をするように動く。ときどき小さくふるわせる。向きを変えると少し遅れて付いてくる
    ///   ・喜ぶ・驚く：広げる。気分が沈む・疲れている：下がる
    /// 角度は、モデルの形から計算で求めた（3Dモデル作成\キャラE_ラフィーナ\試し16 の tools：wfold.py・wopt.py）。
    /// 翼のあるキャラは、椅子で背もたれから WingSeatGap だけ前に座る（ProtoBody.SeatFit.cs の SeatGoal）。
    /// WingEnabled = false で今までどおり（動かない）。画面に映っている時だけ計算する。乱数は自分用（ゲームの進み方は変えない）。
    /// </summary>
    public partial class ProtoBody
    {
        public static bool WingEnabled = true;
        public static float WingSeatGap = 0.08f;          // 背もたれとの間を、翼の分だけ広げる（m）
        /// <summary>確認用：全員の翼の形を決め打ち（-1 広げる・0 ふつう・1 たたむ・2 しおれる）。NaN で自動</summary>
        public static float WingTest = float.NaN;
        const int WingMask = 1 << 2;                      // 見通しの当たり（LoungeWorld.Fog.cs の SightLayer）

        // 付け根（面の中の折り・うしろへの開き・上のたおれ）、ひじ（折り・ひねり）、手首（折り・ひねり）。度
        static readonly float[] WingFold = { 28.5f, -44.8f, 7.4f, -10.6f, 0.2f, -38.2f, -0.1f };
        static readonly float[] WingWide = { 14f, -6f, 0f, 10f, 0f, 16f, 0f };
        static readonly float[] WingDroop = { -14f, 4f, 0f, -8f, 0f, -12f, 0f };
        // 寝る：体がベッドに約15cm沈む分だけ翼を前へ起こし、ベッドの上で左右に広げる
        static readonly float[] WingLie = { -1.6f, -110.5f, 4.8f, 2.6f, 20.3f, 1.4f, 34.7f };
        static readonly float[] WingLag = { 0.30f, 0.30f, 0.30f, 0.38f, 0.38f, 0.46f, 0.46f };   // 先の骨ほど遅れる

        sealed class WingBone
        {
            public Transform t;
            public Quaternion parentInv, rest;            // 読み込んだときの、親の向き（逆）と自分の向き
            public int part;                              // 0 付け根・1 ひじ・2 手首
            public float side;                            // 左 -1・右 +1（体から見た横）
            public Vector3 up, along, lateral, back, normal;
        }
        readonly List<WingBone> wingBones = new List<WingBone>();
        readonly float[] wingP = new float[7], wingV = new float[7];
        System.Random wingRng;
        float wingTime, wingPhase, wingNear, wingNearGoal, wingNearWait, wingShakeAt, wingShakeT = 9f, wingTurn, wingLastYaw, wingHappy;
        int wingSleptFrame = -99;
        string wingFace = "";
        float wingFaceT;
        public bool HasWings { get { return wingBones.Count > 0; } }
        float WingGap { get { return WingEnabled && wingBones.Count > 0 ? WingSeatGap : 0f; } }
        public string WingDebug { get { return wingBones.Count == 0 ? "翼なし" : "折り " + wingP[0].ToString("0") + "・開き " + wingP[1].ToString("0") + "・壁の近さ " + wingNear.ToString("0.00"); } }

        /// <summary>読み込んだとき（動きを流す前の形）に1回</summary>
        void SetupWings()
        {
            wingBones.Clear();
            Vector3 up = transform.up, right = transform.right, back = -transform.forward;
            foreach (var s in new[] { "Left", "Right" })
            {
                Transform a = B("Wing_" + s), b = B("Wing_" + s + "_2"), c = B("Wing_" + s + "_3");
                if (a == null || b == null || c == null) { wingBones.Clear(); return; }
                float side = Vector3.Dot(b.position - a.position, right) < 0f ? -1f : 1f;
                Vector3 lat = right * side, along = Vector3.ProjectOnPlane(c.position - a.position, up).normalized;
                Vector3 n = Vector3.ProjectOnPlane(lat, along);
                n = Vector3.ProjectOnPlane(n, up).normalized;
                if (along.sqrMagnitude < 0.5f || n.sqrMagnitude < 0.5f) { wingBones.Clear(); return; }
                var ts = new[] { a, b, c };
                for (int i = 0; i < 3; i++)
                    wingBones.Add(new WingBone { t = ts[i], part = i, side = side, up = up, along = along, lateral = lat, back = back, normal = n, parentInv = Quaternion.Inverse(ts[i].parent.rotation), rest = ts[i].rotation });
            }
            int seed = 17;
            foreach (char ch in name) seed = seed * 31 + ch;
            wingRng = new System.Random(seed);
            wingPhase = (float)wingRng.NextDouble() * 10f;
            wingShakeAt = 6f + (float)wingRng.NextDouble() * 12f;
            for (int i = 0; i < 7; i++) { wingP[i] = 0f; wingV[i] = 0f; }
            wingLastYaw = transform.eulerAngles.y;
        }

        /// <summary>from の向きを to の向きへ deg 度まわす</summary>
        static Quaternion WingTurn(Vector3 from, Vector3 to, float deg) { return Quaternion.AngleAxis(deg, Vector3.Cross(from, to).normalized); }

        /// <summary>立っている所で、うしろと横がどれだけふさがっているか（0 ひらけている〜1 たたまないと当たる）</summary>
        float WingBlocked()
        {
            if (sim == null || testMode) return 0f;
            Transform ch = B("Spine2") ?? hips;
            Vector3 b = -transform.forward, r = transform.right, o = ch.position;
            float worst = 0f;
            for (int h = 0; h < 2; h++)
            {
                Vector3 p = o + Vector3.up * (h == 0 ? 0.05f : -0.35f);
                worst = Mathf.Max(worst, WingRay(p, b, 0.74f, 0.26f));
                worst = Mathf.Max(worst, WingRay(p, (b + r * 0.8f).normalized, 0.86f, 0.42f));
                worst = Mathf.Max(worst, WingRay(p, (b - r * 0.8f).normalized, 0.86f, 0.42f));
            }
            return worst;
        }
        /// <summary>open＝広げたままで要る長さ、fold＝たたんでも要る長さ</summary>
        static float WingRay(Vector3 p, Vector3 d, float open, float fold)
        {
            RaycastHit hit;
            if (!Physics.Raycast(p, d, out hit, open, WingMask, QueryTriggerInteraction.Ignore)) return 0f;
            return Mathf.Clamp01((open - hit.distance) / (open - fold));
        }

        /// <summary>毎コマ、動きを流したあと・揺れの前に呼ぶ（映っている時だけ）</summary>
        void UpdateWings(float dt, BodyPose pose, bool special)
        {
            if (wingBones.Count == 0 || !WingEnabled) return;
            bool resume = Time.frameCount - wingSleptFrame > 1;   // 映っていなかった間のあと：いきなり今の形にする
            wingSleptFrame = Time.frameCount;
            dt = Mathf.Min(dt, 0.1f);
            wingTime += dt;

            // 1. 目ざす形
            bool stand = pose == BodyPose.Stand && !special && !(testMode ? testStandUp : sim.StandingUpNow);
            float fold = stand ? 0f : special ? 0.8f : 1f, wide = 0f, droop = 0f;
            if (stand)
            {
                wingNearWait -= dt;
                if (wingNearWait <= 0f || resume) { wingNearWait = 0.18f; wingNearGoal = WingBlocked(); }
                wingNear = resume ? wingNearGoal : Mathf.MoveTowards(wingNear, wingNearGoal, dt * (wingNearGoal > wingNear ? 4f : 0.8f));   // たたむのは早く、開くのはゆっくり
                fold = Mathf.Max(wingNear, 0.16f * Mathf.InverseLerp(0.2f, 1.0f, speed));
            }
            else wingNear = 1f;
            string face = testMode ? testFace : sim.FaceNow, mood = testMode ? testMood : sim.WalkMood;
            if (face != wingFace) { wingFace = face; wingFaceT = 0f; }
            wingFaceT += dt;
            bool joy = Time.time < gestureUntil && gestureName != null && gestureName.StartsWith("Joy");
            wingHappy = Mathf.MoveTowards(wingHappy, joy ? 1f : 0f, dt * (joy ? 5f : 1.2f));
            if (stand)
            {
                wide = wingHappy;
                if (face == "Surprised" && wingFaceT < 1.2f) wide = Mathf.Max(wide, 0.7f);
                else if (face == "Smile") wide = Mathf.Max(wide, 0.15f);
                if (face == "Sad" || mood == "sad") droop = 0.8f; else if (mood == "tired") droop = 0.6f;
            }
            if (!float.IsNaN(WingTest)) { fold = WingTest == 1f ? 1f : 0f; wide = WingTest == -1f ? 1f : 0f; droop = WingTest == 2f ? 1f : 0f; }
            droop *= 1f - wide;

            bool lie = !special && (pose == BodyPose.Lie || pose == BodyPose.LieFloor) && float.IsNaN(WingTest);

            // 2. なめらかに追う（先の骨ほど遅れる）
            for (int i = 0; i < 7; i++)
            {
                float goal = lie ? WingLie[i] : fold * WingFold[i] + (1f - fold) * (wide * WingWide[i] + droop * WingDroop[i]);
                if (resume) { wingP[i] = goal; wingV[i] = 0f; }
                else wingP[i] = Mathf.SmoothDamp(wingP[i], goal, ref wingV[i], WingLag[i], 1000f, dt);
            }

            // 3. 小さな動き：息・歩き・ふるわせる・はばたき・向きを変えた時の遅れ
            float calm = Mathf.Lerp(1f, 0.4f, fold), walk = Mathf.InverseLerp(0.2f, 1.0f, speed);
            wingPhase += dt * Mathf.Lerp(1f / 4.4f, 1f / 1.2f, walk);
            if (wingPhase > 1000f) wingPhase -= 1000f;
            wingShakeT += dt;
            if (wingTime > wingShakeAt) { wingShakeT = 0f; wingShakeAt = wingTime + 14f + (float)wingRng.NextDouble() * 20f; }
            float shake = wingShakeT < 0.9f ? Mathf.Sin(Mathf.PI * wingShakeT / 0.9f) * Mathf.Sin(2f * Mathf.PI * 5f * wingShakeT) * 2.6f * calm : 0f;
            float flap = wingHappy * (1f - fold) * 6f;
            float yaw = transform.eulerAngles.y, rate = resume ? 0f : Mathf.DeltaAngle(wingLastYaw, yaw) / Mathf.Max(dt, 0.001f);
            wingLastYaw = yaw;
            if (Mathf.Abs(rate) > 720f) rate = 0f;   // 向きの飛び
            wingTurn = Mathf.Lerp(wingTurn, Mathf.Clamp(rate * 0.035f, -7f, 7f), 1f - Mathf.Exp(-dt * 6f));

            float w0 = WingWave(0f), w1 = WingWave(0.10f), w2 = WingWave(0.16f), w3 = WingWave(0.30f);
            float f0 = Mathf.Sin(wingTime * 2f * Mathf.PI * 2.2f), f1 = Mathf.Sin((wingTime - 0.07f) * 2f * Mathf.PI * 2.2f), f2 = Mathf.Sin((wingTime - 0.14f) * 2f * Mathf.PI * 2.2f);
            float pFold = wingP[0] + 1.3f * calm * w0 + shake + flap * f0;
            float pYaw = wingP[1] + 1.2f * calm * w1;
            float eFold = wingP[3] + 1.5f * calm * w2 + flap * 0.8f * f1;
            float hFold = wingP[5] + 2.3f * calm * w3 + shake * 1.4f + flap * 1.2f * f2;

            // 4. 骨に入れる（読み込んだときの向きからの回転）
            foreach (var w in wingBones)
            {
                Quaternion q;
                if (w.part == 0)
                {
                    float turn = -wingTurn * w.side * (1f - fold);   // 右へ回ると、両方の翼が左へ残る
                    q = WingTurn(w.lateral, w.back, pYaw + turn) * WingTurn(w.up, w.normal, wingP[2]) * WingTurn(w.along, w.up, pFold);
                }
                else if (w.part == 1) q = WingTurn(w.lateral, w.back, wingP[4]) * WingTurn(w.along, w.up, eFold);
                else q = WingTurn(w.lateral, w.back, wingP[6]) * WingTurn(w.along, w.up, hFold);
                w.t.localRotation = w.parentInv * q * w.rest;
            }
        }
        float WingWave(float lag) { return Mathf.Sin((wingPhase - lag) * 2f * Mathf.PI); }
    }
}

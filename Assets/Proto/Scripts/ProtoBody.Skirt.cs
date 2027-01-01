using System.Collections.Generic;
using UnityEngine;

namespace LifeSimProto
{
    /// <summary>
    /// スカートを、脚の角度に合わせた「布の形」で動かす（2026-12-26 famuru「歩いているときの動きと、座るときに大きく膨らむ動きを直して」。キャラE_ラフィーナ）。
    /// 今までは、揺れの骨8本が1本ずつ別々に脚にはじかれ（歩くと前の骨だけ一瞬で35度）、座りの形（Corrective_Skirt_Sit）は座り始めの0.25秒で全部入っていた（立ったまま大きく膨らむ）。
    /// ここでは、本番の歩く・階段・椅子・床の動きを布の計算で動かして求めた形のキー（Skirt_…）を、左右の太ももの上がり方で混ぜる：
    ///   ・Skirt_L0〜6／R0〜6：歩く・立つ（左右の脚ごと）　・Skirt_S0〜7：椅子（両脚の平均）　・Skirt_FL0〜5／FR0〜5：床に座る（左右の脚ごと）　・Skirt_AL0〜2／AR0〜2：床に座る途中で脚が横へ開く分
    ///   ・上着・ショーツ・腰の肌の座りの補正も、時間ではなく太ももの上がり方に合わせる
    ///   ・揺れ（2026-12-26 10:38 famuru「揺れはかなり強くして、座る動作でスカートの長さが変わらないようにして」）：8本の骨を、となりとつながった輪として揺らす。
    ///     腰の加速・上下・ひざの振り出し・向きを変える速さで振れ、上着のすそも一緒に持ち上がる。強さは SkirtSwayPower（1＝決めた強さ、0＝揺れなし）
    ///   ・形は、腰からすそまでの布の長さが変わらないように計算してある。回すだけなので、揺れても長さは変わらない
    /// 効くのは Skirt_L0 のキーがあるスカートのキャラだけ。ほかのキャラは今までどおり。SkirtDriveEnabled = false（命令 skirtdrive off）で前の動き。
    /// </summary>
    public partial class ProtoBody
    {
        public static bool SkirtDriveEnabled = true;
        static readonly float[] SkirtWalkKnots = { -24f, -12f, 12f, 24f, 36f, 50f, 66f }, SkirtSitKnots = { 15f, 30f, 45f, 58f, 70f, 80f, 90f, 100f }, SkirtFloorKnots = { 15f, 30f, 45f, 60f, 72f, 84f }, SkirtOpenKnots = { 42f, 62f, 86f };   // 太ももの上がり方（度。前が＋）
        const int SkL = 0, SkR = 7, SkS = 14, SkFL = 22, SkFR = 28, SkAL = 34, SkAR = 37, SkN = 40;
        public static float SkirtSwayPower = 1f;                             // 揺れの強さ
        const float SwFreq = 1.55f, SwZeta = 0.14f, SwAcc = 4.2f, SwDrop = 3.6f, SwKick = 0.08f, SwRing = 0.4f, SwLow = -2f, SwHigh = 42f, SwTwist = 0.05f, SwTwistMax = 14f;

        SkinnedMeshRenderer skirtMesh; int skirtSitIdx = -1, skirtFloorIdx = -1;
        int skirtSeatIdx = -1; float skirtSeatW, skirtSeatT;      // 床に座っている間だけの形（Skirt_FS。2027-01-01 キャラW_ヘレナ。このキーがあるスカートだけ）
        readonly int[] skirtKeys = new int[SkN]; readonly float[] skirtKeyW = new float[SkN];
        Vector3 skirtUp, skirtFwd;                       // 腰の骨から見た、読み込んだときの上と前
        readonly float[] skirtFlex = new float[2];        // 太ももの上がり方（なめらかにした値）
        float skirtSitGate, skirtFloorGate, skirtTwist, skirtTwistV, skirtYawRate, skirtYawPrev;
        readonly float[] skirtA = new float[8], skirtAV = new float[8], skirtRate = new float[2], skirtFlexRaw = new float[2], skirtTgt = new float[8];
        readonly SpringBone[] skirtRing = new SpringBone[8]; readonly Vector3[] skirtRad = new Vector3[8]; bool skirtRingOk;
        Vector3 skirtHipPrev, skirtVel; bool skirtFresh = true;
        bool SkirtDriven { get { return SkirtDriveEnabled && skirtMesh != null && !(testMode && testSkirtSit >= 0f); } }
        /// <summary>確認用：今の太ももの角度・混ぜ方・揺れ</summary>
        public string SkirtDriveDebug
        {
            get
            {
                if (skirtMesh == null) return "スカートの形のキーなし";
                return (SkirtDriven ? "効いている" : "切") + "・もも 左" + skirtFlex[0].ToString("0") + " 右" + skirtFlex[1].ToString("0") + "・椅子 " + skirtSitGate.ToString("0.00") + " 床 " + skirtFloorGate.ToString("0.00")
                    + "・揺れ " + Mathf.Max(skirtA).ToString("0") + "度 ひねり " + skirtTwist.ToString("0.0") + "度";
            }
        }
        /// <summary>確認用：スカートの形のキーの今の値（0〜1、40個）</summary>
        public float[] SkirtKeyNow { get { return skirtKeyW; } }

        // SetupSprings の中（読み込んだときの姿勢）で呼ぶ
        void SetupSkirtDrive()
        {
            skirtMesh = null; skirtFresh = true;
            foreach (var r in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var m = r.sharedMesh;
                if (m == null || m.GetBlendShapeIndex("Skirt_L0") < 0) continue;
                for (int i = 0; i < SkN; i++)
                {
                    string n = i < SkR ? "Skirt_L" + i : i < SkS ? "Skirt_R" + (i - SkR) : i < SkFL ? "Skirt_S" + (i - SkS) : i < SkFR ? "Skirt_FL" + (i - SkFL) : i < SkAL ? "Skirt_FR" + (i - SkFR) : i < SkAR ? "Skirt_AL" + (i - SkAL) : "Skirt_AR" + (i - SkAR);
                    skirtKeys[i] = m.GetBlendShapeIndex(n);
                    if (skirtKeys[i] < 0) return;
                }
                skirtMesh = r; skirtSitIdx = m.GetBlendShapeIndex("Corrective_Skirt_Sit"); skirtFloorIdx = m.GetBlendShapeIndex("Corrective_Skirt_SitFloor"); skirtSeatIdx = m.GetBlendShapeIndex("Skirt_FS"); skirtSeatW = skirtSeatT = 0f;
                break;
            }
            Quaternion inv = Quaternion.Inverse(hips.rotation);
            skirtUp = inv * transform.up; skirtFwd = inv * transform.forward;
            // 骨を体のまわりの順（1〜8）に並べ、腰から見た外向きを覚える
            skirtRingOk = true; for (int i = 0; i < 8; i++) skirtRing[i] = null;
            foreach (var s in springs) { if (s.kind != 1) continue; string bn = BaseName(s.bone); int k; if (bn.Length > 12 && int.TryParse(bn.Substring(12, 1), out k) && k >= 1 && k <= 8) skirtRing[k - 1] = s; }
            for (int i = 0; i < 8; i++)
            {
                if (skirtRing[i] == null) { skirtRingOk = false; continue; }
                skirtRad[i] = (inv * Vector3.ProjectOnPlane(skirtRing[i].bone.position - hips.position, transform.up)).normalized;
            }
        }

        float ThighFlex(string side, Quaternion inv)
        {
            Transform u = B(side + "UpLeg"), k = B(side + "Leg");
            if (u == null || k == null) return 0f;
            Vector3 v = inv * (k.position - u.position);
            return Mathf.Atan2(Vector3.Dot(v, skirtFwd), -Vector3.Dot(v, skirtUp)) * Mathf.Rad2Deg;
        }

        /// <summary>太ももが横へ開いた分（0〜1）。6度までは0、24度で1</summary>
        float ThighOpen(string side, Quaternion inv, float sign)
        {
            Transform u = B(side + "UpLeg"), k = B(side + "Leg");
            if (u == null || k == null) return 0f;
            Vector3 v = (inv * (k.position - u.position)).normalized;
            float deg = Mathf.Asin(Mathf.Clamp(sign * Vector3.Dot(v, Vector3.Cross(skirtUp, skirtFwd)), -1f, 1f)) * Mathf.Rad2Deg;
            return Mathf.Clamp01((deg - 6f) / 18.2f);
        }

        // 節の間は直線でつなぐ。0度では全部 0
        static void SkirtHat(float x, float[] kn, int at, float w, float[] outW)
        {
            int zero = 0; while (zero < kn.Length && kn[zero] < 0f) zero++;     // 0度は、節 zero-1 と zero の間
            int dir = x < 0f ? -1 : 1, i = x < 0f ? zero - 1 : zero, end = x < 0f ? -1 : kn.Length;
            if (i == end) return;
            float prev = 0f;
            for (; i != end; i += dir)
            {
                bool last = i + dir == end;
                if (Mathf.Abs(x) <= Mathf.Abs(kn[i]) || last)
                {
                    float t = Mathf.Clamp01((x - prev) / (kn[i] - prev));
                    outW[at + i] += w * t;
                    if (prev != 0f) outW[at + i - dir] += w * (1f - t);
                    return;
                }
                prev = kn[i];
            }
        }

        /// <summary>毎コマ、脚の動きが決まったあと・揺れの前に呼ぶ</summary>
        void UpdateSkirtDrive(float dt, BodyPose pose)
        {
            if (skirtMesh == null) return;
            if (!SkirtDriven)
            {
                if (!skirtFresh) { for (int i = 0; i < SkN; i++) skirtMesh.SetBlendShapeWeight(skirtKeys[i], 0f); if (skirtSeatIdx >= 0) skirtMesh.SetBlendShapeWeight(skirtSeatIdx, 0f); skirtFresh = true; }
                return;
            }
            Quaternion inv = Quaternion.Inverse(hips.rotation);
            float l = ThighFlex("Left", inv), r = ThighFlex("Right", inv);
            bool reset = skirtFresh || dt > 0.1f || (hips.position - skirtHipPrev).sqrMagnitude > 0.25f;
            if (reset) { skirtFlex[0] = l; skirtFlex[1] = r; }
            else for (int i = 0; i < 2; i++)
            {
                float x = i == 0 ? l : r, now = skirtFlex[i];
                bool push = Mathf.Abs(x) > Mathf.Abs(now) || x * now < 0f;      // 脚が布を押す時はすぐ、離れる時は布が少し遅れて落ちる
                skirtFlex[i] = Mathf.Lerp(now, x, 1f - Mathf.Exp(-dt / (push ? 0.012f : 0.055f)));
            }
            float mean = (l + r) * 0.5f, low = Mathf.Min(l, r);
            bool walking = speed > 0.25f;
            bool sit = pose == BodyPose.Sit || (pose != BodyPose.SitFloor && low > 48f) || (pose == BodyPose.Stand && skirtSitGate > 0f && mean > 14f && !walking && skirtFloorGate <= skirtSitGate);
            bool floor = pose == BodyPose.SitFloor || (pose == BodyPose.Stand && skirtFloorGate > 0f && mean > 14f && !walking && skirtFloorGate > skirtSitGate);
            if (floor) sit = false;
            float step = reset ? 1f : dt / 0.28f;
            skirtSitGate = Mathf.MoveTowards(skirtSitGate, sit ? 1f : 0f, step);
            skirtFloorGate = Mathf.MoveTowards(skirtFloorGate, floor ? 1f : 0f, step);
            float quick = Mathf.Clamp01((mean - 10f) / 30f);                      // 素早く座る時は、時間を待たずに脚の上がり方で切りかえる
            if (sit && !walking) skirtSitGate = Mathf.Max(skirtSitGate, quick); if (floor) skirtFloorGate = Mathf.Max(skirtFloorGate, quick);
            float gs = skirtSitGate * skirtSitGate * (3f - 2f * skirtSitGate), gf = skirtFloorGate * skirtFloorGate * (3f - 2f * skirtFloorGate), sum = gs + gf;
            if (sum > 1f) { gs /= sum; gf /= sum; }
            float gw = Mathf.Max(0f, 1f - gs - gf);
            for (int i = 0; i < SkN; i++) skirtKeyW[i] = 0f;
            if (gw > 0f) { SkirtHat(skirtFlex[0], SkirtWalkKnots, SkL, gw, skirtKeyW); SkirtHat(skirtFlex[1], SkirtWalkKnots, SkR, gw, skirtKeyW); }
            if (gs > 0f) SkirtHat((skirtFlex[0] + skirtFlex[1]) * 0.5f, SkirtSitKnots, SkS, gs, skirtKeyW);
            if (gf > 0f) { SkirtHat(skirtFlex[0], SkirtFloorKnots, SkFL, gf, skirtKeyW); SkirtHat(skirtFlex[1], SkirtFloorKnots, SkFR, gf, skirtKeyW);
                SkirtHat(skirtFlex[0], SkirtOpenKnots, SkAL, gf * ThighOpen("Left", inv, -1f), skirtKeyW); SkirtHat(skirtFlex[1], SkirtOpenKnots, SkAR, gf * ThighOpen("Right", inv, 1f), skirtKeyW); }
            for (int i = 0; i < SkN; i++) skirtMesh.SetBlendShapeWeight(skirtKeys[i], skirtKeyW[i] * 100f);
            // 座る・立つ途中の形は、太ももが突き抜けない余裕があって布が浮く。座って落ち着いたら、布を太ももの上へ下ろす（立つ時は、脚が動き始めたらすぐ戻す）
            if (skirtSeatIdx >= 0)
            {
                string cn = curClip != null ? curClip.name : "";
                bool still = low > 73.5f && Mathf.Max(l, r) < 82.5f, seated = still && FloorFits.ContainsKey(cn), rising = still && skirtSeatW > 0f && cn.EndsWith("_Up");
                skirtSeatT = seated ? (reset ? 1f : skirtSeatT + dt) : 0f;
                float want = (seated && skirtSeatT > 0.35f) || rising ? 1f : 0f;
                skirtSeatW = reset ? want : Mathf.MoveTowards(skirtSeatW, want, dt / (want > skirtSeatW ? 0.45f : 0.14f));
                skirtMesh.SetBlendShapeWeight(skirtSeatIdx, gf * skirtSeatW * skirtSeatW * (3f - 2f * skirtSeatW) * 100f);
            }
            // 上着・ショーツ・腰の肌の座りの補正：太ももの上がり方に合わせる。スカートでは使わない
            float cs = gs * Mathf.Clamp01((mean - 12f) / 70f) * 100f, cf = gf * Mathf.Clamp01((mean - 12f) / 52f) * 100f;
            foreach (var kv in skirtSitKeys) kv.Key.SetBlendShapeWeight(kv.Value, kv.Key == skirtMesh ? 0f : cs);
            foreach (var kv in skirtFloorKeys) kv.Key.SetBlendShapeWeight(kv.Value, kv.Key == skirtMesh ? 0f : cf);

            // 揺れ
            Vector3 hp = hips.position; float yaw = transform.eulerAngles.y;
            float free = 1f - 0.8f * Mathf.Max(gs * Mathf.Clamp01(mean / 60f), gf * Mathf.Clamp01(mean / 40f));   // 座っている時は布が脚の上に乗っているので、あまり振れない
            if (reset)
            {
                skirtVel = Vector3.zero; skirtTwist = skirtTwistV = skirtYawRate = skirtRate[0] = skirtRate[1] = 0f;
                for (int k = 0; k < 8; k++) skirtA[k] = skirtAV[k] = 0f;
            }
            else
            {
                Vector3 v = (hp - skirtHipPrev) / dt, nv = Vector3.Lerp(skirtVel, v, 1f - Mathf.Exp(-dt / 0.045f)), acc = Vector3.ClampMagnitude((nv - skirtVel) / dt, 14f); skirtVel = nv;
                skirtYawRate = Mathf.Lerp(skirtYawRate, Mathf.Clamp(Mathf.DeltaAngle(skirtYawPrev, yaw), -9f, 9f) / dt, 1f - Mathf.Exp(-dt / 0.08f));
                for (int k = 0; k < 2; k++) skirtRate[k] = Mathf.Lerp(skirtRate[k], ((k == 0 ? l : r) - skirtFlexRaw[k]) / dt, 1f - Mathf.Exp(-dt / 0.03f));
                float w = 2f * Mathf.PI * SwFreq, turn = skirtYawRate / 190f; Vector3 right = Vector3.Cross(skirtUp, skirtFwd);
                float common = Mathf.Clamp(-acc.y, -4f, 8f) * SwDrop + Mathf.Min(9f, turn * turn * 9f);
                if (skirtRingOk) for (int k = 0; k < 8; k++)
                {
                    Vector3 rw = hips.rotation * skirtRad[k];
                    float f = Vector3.Dot(skirtRad[k], skirtFwd), left = Mathf.Clamp01(0.5f - Vector3.Dot(skirtRad[k], right) * 1.2f);
                    float kick = Mathf.Clamp01(f * 1.6f) * (left * Mathf.Max(skirtRate[0], 0f) + (1f - left) * Mathf.Max(skirtRate[1], 0f)) + Mathf.Clamp01(-f * 1.6f) * (left * Mathf.Max(-skirtRate[0], 0f) + (1f - left) * Mathf.Max(-skirtRate[1], 0f));
                    skirtTgt[k] = (-(rw.x * acc.x + rw.z * acc.z) * SwAcc / (w * w) / 0.24f * Mathf.Rad2Deg + common + SwKick * kick) * free * SkirtSwayPower;
                }
                int n = Mathf.Clamp(Mathf.CeilToInt(dt * 120f), 1, 12); float h = dt / n, tt = Mathf.Clamp(-skirtYawRate * SwTwist, -SwTwistMax, SwTwistMax) * free * SkirtSwayPower;
                for (int i = 0; i < n; i++)
                {
                    float first = skirtA[0], before = skirtA[7];
                    for (int k = 0; k < 8; k++)
                    {
                        float now = skirtA[k], next = k == 7 ? first : skirtA[k + 1];
                        skirtAV[k] += (w * w * (skirtTgt[k] - now) + SwRing * w * w * (before + next - 2f * now) - 2f * SwZeta * w * skirtAV[k]) * h;
                        before = now; now += skirtAV[k] * h;
                        if (now < SwLow) { now = SwLow; skirtAV[k] = Mathf.Abs(skirtAV[k]) * 0.35f; }      // 脚に当たってはね返る
                        else if (now > SwHigh) { now = SwHigh; skirtAV[k] *= -0.2f; }
                        skirtA[k] = now;
                    }
                    skirtTwistV += (w * w * (tt - skirtTwist) - 2f * SwZeta * w * skirtTwistV) * h; skirtTwist = Mathf.Clamp(skirtTwist + skirtTwistV * h, -SwTwistMax, SwTwistMax);
                }
            }
            skirtHipPrev = hp; skirtYawPrev = yaw; skirtFlexRaw[0] = l; skirtFlexRaw[1] = r; skirtFresh = false;
            if (!skirtRingOk) return;
            Vector3 up = hips.rotation * skirtUp;
            // 床に座る途中：内側へは振らせず、いちばん深くしゃがむ間だけ少し外へ浮かせる（太ももが布から出ないように）
            float lowNow = SwLow * (1f - gf * Mathf.Clamp01(mean / 60f)), lift = gf * 4.5f * Mathf.Clamp01((mean - 77f) / 7f);
            for (int k = 0; k < 8; k++)
            {
                var s = skirtRing[k]; Vector3 rad = hips.rotation * skirtRad[k];
                s.bone.localRotation = s.restLocal;
                s.bone.rotation = Quaternion.AngleAxis(skirtTwist, rad) * Quaternion.AngleAxis(-(Mathf.Max(skirtA[k], lowNow) + lift), Vector3.Cross(up, rad)) * s.bone.rotation;
                s.tip = s.goalPrev = s.child.position; s.rootPrev = s.bone.position; s.vel = Vector3.zero; s.swing = Mathf.Abs(skirtA[k]);
            }
        }
    }
}

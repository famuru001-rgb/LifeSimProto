using System.Collections.Generic;
using UnityEngine;

namespace LifeSimProto
{
    /// <summary>
    /// 椅子に座る前後の位置を、座面に合わせる（2026-12-25 famuru「直して」。キャラY_サラ）。
    /// 座る動き（Sit_〇〇）は、腰が体の基準の点より 12〜33cm 後ろにある。基準の点は座面の真ん中に置かれるので、背中が背もたれを通り抜けていた。
    /// しくみ：その席の座面の前のふち・後ろのふち・背もたれを1回測り、腰の骨の行き先を決めて、足りない分だけ見た目の体を前へ送る。
    ///   ・ひざの裏が、座面の前のふちから少し出る所。ただし背中が背もたれに入らない所まで
    ///   ・会話で体ごと相手のほうへ回っても、椅子では見た目の体を座席の向きの近くに保つ（足や背中が椅子を通り抜けないように）。相手は首で見る
    ///   ・机の椅子（「机で勉強」など、席ではなく場所として使う椅子）も同じ
    ///   ・座る途中（_Down）と立つ途中（_Up）は送る量を変えない。座っている間は、話す動きなどに変わっても腰を同じ所に保つ
    /// 確認用の部屋（testMode）では働かない。SeatFitEnabled = false で今までどおり。体の本当の位置（transform）・ほかの仕組みは変えない。
    /// </summary>
    public partial class ProtoBody
    {
        public static bool SeatFitEnabled = true;
        public static float SeatFitBack = 0.085f;    // 腰の骨から背中の面まで（背の高さに対する割合）
        public static float SeatFitKnee = 0.10f;     // ひざを、座面の前のふちから出す長さ（m）
        public static float SeatYawChair = 10f, SeatYawWide = 30f;   // 座席の向きからずれてよい角度（度）：背もたれのある1人用の椅子／ソファ・ベンチ
        const float SeatFitMax = 0.45f;              // 送る量の上限（m）

        sealed class SeatShape { public float front, rear, back; public bool hasBack; }
        static readonly Dictionary<Seat, SeatShape> seatShapes = new Dictionary<Seat, SeatShape>();
        static readonly Dictionary<string, float> seatHipZ = new Dictionary<string, float>();   // 記号/動き → 座ったときの腰の前後（基準の点から）

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetSeatFit() { seatShapes.Clear(); seatHipZ.Clear(); SimCharacter.ResetDeskSeats(); }

        bool seatFitOn, seatFitOk;
        float seatFit, seatFitGoal, seatFitHip, seatFitRetry;
        float seatRiseT, seatShiftKeep, seatFade = 1f;   // 立ち始めてからの秒・座っていたときの体の上げ下げ・前のコマの動きの切りかえの進み
        float seatYaw, seatFitTime;                  // 見た目の体を座席の向きへ戻している角度・座ってからの秒
        Seat seatFitSeat;
        Vector3 seatFitDir, seatBase;                // 座席の向き・本当の位置から座席の点までのずれ（机の椅子は、少し離れた所で座り始めることがある）
        /// <summary>見た目の体の向き（椅子に座っているときは、座席の向きに寄せた分も入れる）</summary>
        Quaternion BodyYaw { get { return Mathf.Abs(seatYaw) < 0.05f ? transform.rotation : Quaternion.AngleAxis(seatYaw, Vector3.up) * transform.rotation; } }
        string seatFitInfo = "";

        /// <summary>体の置き場所を決めたあと、動きの後始末（足・ひざ・揺れ）の前に呼ぶ。jumped＝遠くへ移った（つながない）</summary>
        void UpdateSeatFit(float dt, BodyPose pose, bool special, bool jumped)
        {
            bool can = SeatFitEnabled && !testMode && !special && sim != null && humanOk && hips != null && model != null;
            bool sit = can && pose == BodyPose.Sit;
            bool rise = can && !sit && seatFitOn && pose == BodyPose.Stand && sim.StandingUpNow;
            if (!sit && !rise)
            {
                if (seatFitOn && !jumped && !special)
                {
                    // 立ち終わり：いま見えている腰の位置から、なめらかに本当の位置へ
                    // 立つ動きをはさまずに歩き出すとき（机の椅子など）は、まだ座った姿からつなぐので、送っていた分だけを残す
                    bool direct = seatRiseT <= 0f && pose == BodyPose.Stand;
                    Vector3 keep = seatFitDir * (direct ? seatFit : seatFit + seatFitHip) + seatBase;
                    if (direct && sim.state == SimCharacter.State.Walking) speed = Mathf.Max(speed, 0.3f);   // 1コマだけ立ち姿がはさまって、体が急に伸び上がらないように
                    snapStart = snapOff + keep; snapT = 0f; snapDur = Mathf.Max(SnapTime, snapStart.magnitude); snapOff = snapStart;
                    model.position += keep;
                }
                seatFitOn = false; seatFit = 0f; seatFitInfo = ""; seatBase = Vector3.zero;
                // 立ったあと：座席の向きに寄せていた分を、すばやくなめらかに戻す
                if (special || jumped || model == null || (pose != BodyPose.Stand)) seatYaw = 0f;
                else if (seatYaw != 0f) { seatYaw = Mathf.Lerp(seatYaw, 0f, 1f - Mathf.Exp(-dt * 7f)); if (Mathf.Abs(seatYaw) < 0.2f) seatYaw = 0f; }
                if (seatYaw != 0f) model.rotation = Quaternion.AngleAxis(seatYaw, Vector3.up) * model.rotation;
                return;
            }

            // 体の向き：座席の向きから離れすぎた分だけ、見た目を戻す
            Seat s = sit ? sim.SeatForFit : null;
            if (!seatFitOn) seatFitTime = 0f;
            seatFitTime += dt;
            Seat ys = s ?? seatFitSeat;
            if (sit && ys != null && !ys.floorSeat)
            {
                Vector3 sf = new Vector3(ys.forward.x, 0f, ys.forward.z), tf = new Vector3(transform.forward.x, 0f, transform.forward.z);
                if (sf.sqrMagnitude > 0.01f && tf.sqrMagnitude > 0.01f)
                {
                    SeatShape h0; bool wide = seatShapes.TryGetValue(ys, out h0) && (!h0.hasBack || h0.front - h0.rear > 0.55f);
                    float lim = wide ? SeatYawWide : SeatYawChair, off = Vector3.SignedAngle(sf, tf, Vector3.up), to = Mathf.Clamp(off, -lim, lim) - off;
                    seatYaw = seatFitTime < 0.8f ? Mathf.LerpAngle(seatYaw, to, 1f - Mathf.Exp(-dt * 9f)) : to;
                }
            }
            if (Mathf.Abs(seatYaw) >= 0.05f) model.rotation = Quaternion.AngleAxis(seatYaw, Vector3.up) * model.rotation;
            if (sit)
            {
                Vector3 off = ys != null ? ys.position - transform.position : Vector3.zero; off.y = 0f;
                seatBase = off.sqrMagnitude < 0.0001f || off.sqrMagnitude > 0.16f ? Vector3.zero : off * Mathf.SmoothStep(0f, 1f, seatFitTime / 0.6f);
            }

            Vector3 fwd = BodyYaw * Vector3.forward;
            float hz = Vector3.Dot(hips.position - model.position, fwd);
            bool start = false;
            if (sit)
            {
                string cn = ChairNow(), key = LetterNow() + "/" + cn;
                start = !seatFitOn;
                if (start || (s != null && s != seatFitSeat) || (!seatFitOk && Time.time > seatFitRetry))
                {
                    seatFitRetry = Time.time + 1f;
                    seatFitSeat = s;
                    seatFitOk = SeatGoal(s, out seatFitGoal);
                    if (start)
                    {
                        float z0;
                        if (!seatHipZ.TryGetValue(key, out z0)) z0 = -0.15f * Mathf.Max(1f, height);
                        seatFit = seatFitOk ? Mathf.Clamp(seatFitGoal - z0, -SeatFitMax, SeatFitMax) : 0f;
                    }
                    seatFitOn = true;
                }
                if (lastPose == BodyPose.Sit && !chairDown && seatFitOk && AnyVisible())
                {
                    // 動きの切りかえ中（話す・聞くなど）は、動きごとの腰の位置のちがいをその場で打ち消す。あとはゆっくり行き先へ
                    if (seatFade < 1f && !start) seatFit += seatFitHip - hz;
                    float want = Mathf.Clamp(seatFitGoal - hz, -SeatFitMax, SeatFitMax);
                    seatFit = Mathf.Lerp(seatFit, want, 1f - Mathf.Exp(-dt / 0.8f));
                    if (fade >= 1f && curClip != null && curClip.name == cn) seatHipZ[key] = hz;
                }
                seatFitDir = fwd; seatRiseT = 0f; seatShiftKeep = groundShift;
            }
            else seatRiseT += dt;
            seatFitHip = hz; seatFade = fade;
            // 座り始めの1コマ目は、座る動きの始めの位置のつなぎ（SitStartSnap）が次のコマから効くので、送るのも次のコマから
            if (Mathf.Abs(seatFit) > 0.0005f && !(start && Clip(ChairNow() + "_Down") != null)) model.position += fwd * seatFit;
            if (seatBase != Vector3.zero) model.position += seatBase;
            seatFitInfo = "・前へ " + (seatFit * 100f).ToString("0") + "cm（向き " + seatYaw.ToString("0") + "度・腰 " + ((seatFit + hz) * 100f).ToString("0") + "・行き先 " + (seatFitOk ? (seatFitGoal * 100f).ToString("0") : "なし") + SeatShapeInfo(seatFitSeat) + "）";
        }

        static string SeatShapeInfo(Seat s)
        {
            SeatShape h;
            if (s == null || !seatShapes.TryGetValue(s, out h)) return "";
            return "・座面 " + (h.rear * 100f).ToString("0") + "〜" + (h.front * 100f).ToString("0") + (h.hasBack ? "・背もたれ " + (h.back * 100f).ToString("0") : "・背もたれなし");
        }

        /// <summary>座面の高さを見る所：腰の行き先の真上（座る途中に、背もたれの上や椅子の前を見て体が浮き沈みしないように）</summary>
        Vector3 SeatGroundPoint(float baseY)
        {
            Vector3 p = seatFitOn && seatFitOk ? transform.position + seatBase + seatFitDir * seatFitGoal : hips.position;
            return new Vector3(p.x, baseY, p.z);
        }

        /// <summary>足が床から浮いている高さ（低いほうの足。座る・立つ動きの記録は、立っている所で体が 10〜20cm 浮くことがある）</summary>
        float FootLift()
        {
            Transform l = B("LeftFoot"), r = B("RightFoot");
            if (l == null || r == null || ankleH < 0f) return 0f;
            return Mathf.Clamp(Mathf.Min(l.position.y, r.position.y) - transform.position.y - ankleH, 0f, 0.3f);
        }

        /// <summary>座る途中：はじめは足を床へ、腰が下りてきたら座面へ</summary>
        float SeatDownShift(float want)
        {
            if (!chairDown) return want;
            var c = Clip(ChairNow() + "_Down");
            if (c == null) return want;
            return Mathf.Lerp(-FootLift(), want, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.5f, 0.84f, chairT / Mathf.Max(0.1f, c.length))));
        }

        /// <summary>立つ途中：座っていたときの上げ下げから、足が床に着く高さへ</summary>
        float SeatRiseShift(float want)
        {
            return seatFitOn ? Mathf.Lerp(seatShiftKeep, want - FootLift(), Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.1f, 0.9f, seatRiseT))) : want;
        }

        /// <summary>腰の骨の行き先（席の点から前へ m）</summary>
        bool SeatGoal(Seat s, out float z)
        {
            z = 0f;
            if (s == null || s.floorSeat || s.kind != SeatKind.Sit) return false;
            if (!groundBuilt && sim.World != null && sim.World.seats.Count > 0) BuildGround(sim.World);
            SeatShape h;
            if (!seatShapes.TryGetValue(s, out h))
            {
                h = MeasureSeat(s);
                if (h == null) return false;
                seatShapes[s] = h;
            }
            Transform a = B("LeftUpLeg"), b = B("LeftLeg");
            float tall = Mathf.Max(1f, height);
            float thigh = a != null && b != null ? Vector3.Distance(a.position, b.position) : 0.245f * tall;
            z = h.front + SeatFitKnee - thigh;
            z = Mathf.Max(z, h.rear + 0.10f);
            if (h.hasBack) z = Mathf.Max(z, h.back + SeatFitBack * tall + WingGap);   // WingGap：翼のあるキャラは、翼の分だけ前に座る（ProtoBody.Wings.cs）
            z = Mathf.Min(z, h.front - 0.06f);
            return true;
        }

        /// <summary>席の点から見た、座面の前後のふちと背もたれの位置を測る（1つの席で1回）</summary>
        static SeatShape MeasureSeat(Seat s)
        {
            Vector3 f = new Vector3(s.forward.x, 0f, s.forward.z);
            if (f.sqrMagnitude < 0.01f) return null;
            f.Normalize();
            Vector3 r = Vector3.Cross(Vector3.up, f), p = s.position;
            float top, y;
            if (!SeatBelow(p + f * 0.02f, 0.72f, 0f, out top) || top < p.y + 0.12f) return null;
            var h = new SeatShape { front = 0.02f, rear = 0.02f, back = -9f };
            for (float z = 0.04f; z < 0.80f; z += 0.02f) { if (!SeatBelow(p + f * z, 0.72f, 0f, out y) || Mathf.Abs(y - top) > 0.08f) break; h.front = z; }
            for (float z = 0f; z > -0.70f; z -= 0.02f) { if (!SeatBelow(p + f * z, 0.72f, 0f, out y) || Mathf.Abs(y - top) > 0.08f) break; h.rear = z; }
            // 背もたれ：すき間のある背もたれもあるので、高さ3つ・左右5つの線で見て、いちばん手前を使う
            for (int i = 0; i < 3; i++)
                for (int k = -2; k <= 2; k++)
                {
                    Vector3 o = new Vector3(p.x, top + 0.16f + 0.12f * i, p.z) + r * (0.075f * k) + f * 0.05f;
                    RaycastHit hit;
                    if (!Physics.Raycast(o, -f, out hit, 0.75f, SeatMask, QueryTriggerInteraction.Ignore) || Vector3.Dot(hit.normal, f) < 0.3f) continue;
                    float z = 0.05f - hit.distance;
                    if (z > h.back) { h.back = z; h.hasBack = true; }
                }
            return h;
        }
    }

    public partial class SimCharacter
    {
        static readonly Dictionary<Poi, Seat[]> deskSeats = new Dictionary<Poi, Seat[]>();
        public static void ResetDeskSeats() { deskSeats.Clear(); }
        /// <summary>見た目を合わせる椅子（ProtoBody.SeatFit.cs）：座っている席（会話中も）か、机などの椅子。無ければ null</summary>
        public Seat SeatForFit
        {
            get
            {
                if (seat != null && (state == State.Sitting || state == State.Eating || state == State.Talking || state == State.Sleeping)) return seat;
                if (state != State.Activity || poi == null || !poi.seated || poiSlot < 0 || poiSlot >= poi.slots.Length) return null;
                Seat[] a;
                if (!deskSeats.TryGetValue(poi, out a) || a.Length != poi.slots.Length) { a = new Seat[poi.slots.Length]; deskSeats[poi] = a; }
                if (a[poiSlot] == null)
                {
                    Vector3 p = poi.slots[poiSlot], f = poi.lookAt - p; f.y = 0f;
                    a[poiSlot] = new Seat { kind = SeatKind.Sit, label = poi.label, position = p, forward = f.sqrMagnitude > 1e-4f ? f.normalized : Vector3.forward, approach = p };
                }
                return a[poiSlot];
            }
        }
    }
}

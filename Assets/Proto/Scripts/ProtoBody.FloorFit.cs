using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace LifeSimProto
{
    /// <summary>
    /// 床の席（座布団）に座る位置を、座布団に合わせる（2027-01-01 famuru「OK」。キャラW_ヘレナ）。
    /// 床に座る動き（SitFloor_〇〇）は、腰が体の基準の点より後ろにある。基準の点は座布団の真ん中に置かれるので、お尻が座布団の後ろへはみ出して、少し浮いていた。
    /// しくみ：席の座布団の大きさと高さを1回測り、見た目の体だけを動かして、腰の骨を「お尻の後ろが座布団の後ろのふちから FloorFitRear 内がわ」「お尻の底が座布団に FloorFitSink 沈む」所に置く。
    ///   ・座る動き（_Down）：足を前へ出す間に、少しずつ座布団へ合わせる（足がすべって見えない）。それまでは、足の裏を床へ（記録された動きは、立っている所で体が 10〜20cm 浮いている）
    ///   ・座ったまま：腰を同じ所に保つ（息をするたびに腰ごと 2cm ほど上下して、浮いて見えたのも止まる）。伸ばした足は、体ごと 2〜3度うしろへ傾けて床の高さにする
    ///   ・立つ動き（_Up）：足を引き寄せる間に、少しずつ本当の位置へ戻す。足の裏は平らに起こす（元の動きは、つま先が真下を向いて座布団に刺さる）
    ///   ・しゃがむ・立つ間、座布団の上にある足は、座布団の高さに乗せる
    ///   ・_Down の終わりは、ひざが逆に曲がって床へもぐるので、その前に座ったままの動きへ移る（downCut・downFade）
    ///   ・使うのは FloorFits に書いた座り方だけ（いまは SitFloor_Girl）。ほかの座り方を足すときは、動きの時刻と腰の位置を測って1行足す
    ///   ・座布団の無い床の席（たき火のそば など）では何もしない
    ///   ・足を伸ばして座っている間は、かかとを床につけて、足の裏を自然に立てる（2027-01-01 famuru「足の裏を床につけず自然に立てて」。FloorFeetUp。座布団の無い床の席でも）
    /// 確認用の部屋（testMode）では働かない。FloorFitEnabled = false か、命令 life ground off で今までどおり（見比べ用）。体の本当の位置（transform）は変えない。
    /// </summary>
    public partial class ProtoBody
    {
        public static bool FloorFitEnabled = true;
        public static float FloorFitRear = 0.05f;    // お尻の後ろを、座布団の後ろのふちから内がわへ入れる長さ（m）
        public static float FloorFitSink = 0.012f;   // 座布団に沈む深さ（m）
        public static float FloorFitHeel = 0.014f;   // 座っている間、かかとが床に沈んでよい深さ（m。脚を上げすぎると、太ももがスカートから出る）
        public static float FloorFitTilt = 6f;       // 体ごと後ろへ傾けてよい角度の上限（度）
        public static float FloorToeH = 0.022f;      // つま先の骨の、着いたときの高さ（m）
        // 足を立てる形：つま先の上がり（度）・外への開き（度）・足首どうしのすき間（脚の長さに対する割合。はだし／靴）・かかとまでの高さ（立った時の足首の高さに対する割合。はだし／靴）・すねへ分けるひねりの割合
        public static float FeetUpPitch = 70f, FeetUpSplay = 10f, FeetUpGapBare = 0.114f, FeetUpGapShoe = 0.133f, FeetUpHeelBare = 0.76f, FeetUpHeelShoe = 0.97f, FeetUpShin = 0.35f;
        const float FloorFitMax = 0.35f, FloorDropMax = 0.30f;

        sealed class FloorFitDef
        {
            public float back, butt;        // 腰の骨から、お尻の後ろまで・お尻の底まで（脚の長さ＝太もも＋すね に対する割合）
            public float down0, down1;      // 座る動きの中で、座布団へ合わせ始める秒・合わせ終わる秒
            public float downCut, downFade; // 座る動きをやめて座ったままへ移る秒・移るのにかける秒
            public float standZ;            // 座る動きの始めと立つ動きの終わりで、腰が基準の点よりどれだけ前にあるか（m）
            public float up0, up1;          // 立つ動きの中で、座布団からはなれ始める秒・はなれ終わる秒
        }
        static readonly Dictionary<string, FloorFitDef> FloorFits = new Dictionary<string, FloorFitDef>
        {
            { "SitFloor_Girl", new FloorFitDef { back = 0.160f, butt = 0.1635f, down0 = 1.05f, down1 = 1.72f, downCut = 1.80f, downFade = 0.55f, standZ = 0.075f, up0 = 1.35f, up1 = 1.95f } },
        };

        sealed class CushionShape { public float rear, front, top; }
        static readonly Dictionary<Seat, CushionShape> cushionShapes = new Dictionary<Seat, CushionShape>();
        static List<Renderer> cushionAll;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetFloorFit()
        {
            cushionShapes.Clear(); cushionAll = null;
            UnityEngine.SceneManagement.SceneManager.sceneUnloaded -= OnWorldGone; UnityEngine.SceneManagement.SceneManager.sceneUnloaded += OnWorldGone;
            UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnWorldNew; UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnWorldNew;
        }
        /// <summary>セーブを読みこんで場面を作り直した時：前の場面で測った物を捨てて、測り直す（座布団・椅子の座面・階段の当たり）。
        /// 前は捨てていなかったので、読みこんだあとは椅子の座面や階段の段に合わなくなっていた（2027-01-01 キャラW_ヘレナ）</summary>
        static void OnWorldGone(UnityEngine.SceneManagement.Scene s) { cushionShapes.Clear(); cushionAll = null; ResetGround(); ResetSeatFit(); }
        static void OnWorldNew(UnityEngine.SceneManagement.Scene s, UnityEngine.SceneManagement.LoadSceneMode m) { OnWorldGone(s); }

        bool floorFitOn, floorFitUp;
        float floorFitW, floorFoot;      // 座布団へ合わせる強さ（0〜1）・足の裏を床へ合わせる上げ下げ（m）
        float floorTilt, floorSeatT;     // 体ごと後ろへ傾けている角度（度）・座ってからの秒
        FloorFitDef floorFitDef; CushionShape floorCushion;
        Vector3 floorSeatPos, floorSeatFwd = Vector3.forward;   // 席の点と向き（立って席の横へ移ったあとも、座布団の場所が分かるように）
        string floorFitInfo = "";

        /// <summary>体の置き場所を決めたあと（UpdateSeatFit の次）に呼ぶ。jumped＝遠くへ移った（つながない）</summary>
        void UpdateFloorFit(float dt, BodyPose pose, bool special, bool jumped)
        {
            bool can = FloorFitEnabled && GroundEnabled && !testMode && !special && !jumped && sim != null && humanOk && hips != null && model != null;
            bool sit = can && pose == BodyPose.SitFloor;
            bool rise = can && !sit && floorFitOn && pose == BodyPose.Stand;    // 立つ途中と、立ち終わりのつなぎ
            FeetUpPhase(dt, can, pose);
            if (!sit && !rise) { if (can) FloorFeetUp(); floorFitOn = false; floorFitW = 0f; floorFoot = 0f; floorFitInfo = ""; return; }
            string cur = curClip != null ? curClip.name : "";
            if (sit)
            {
                FloorFitDef f; string fn = FloorNow(); Seat s = sim.SeatForFit; CushionShape c = null;
                if (fn != null && FloorFits.TryGetValue(fn, out f) && s != null && s.floorSeat && s.kind == SeatKind.Sit && (c = CushionOf(s)) != null)
                {
                    floorFitDef = f; floorCushion = c; floorSeatPos = s.position; floorSeatFwd = new Vector3(s.forward.x, 0f, s.forward.z).normalized;
                    if (!floorFitOn) { floorFitOn = true; floorFitUp = false; floorFitW = 0f; floorFoot = 0f; floorTilt = 0f; floorSeatT = 0f; FloorSnapSlow(1f); }
                }
                else if (!floorFitOn) { FloorFeetUp(); return; }
                float want = c == null ? 0f : floorPhase == FloorPhase.Down && lastPose == BodyPose.SitFloor && cur == fn + "_Down" ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(floorFitDef.down0, floorFitDef.down1, FloorClipTime()))
                           : lastPose != BodyPose.SitFloor ? 0f : 1f;
                floorFitW = Mathf.MoveTowards(floorFitW, want, dt * 3f);
            }
            else
            {
                bool up = sim.StandingUpNow;
                if (floorFitUp && !up) FloorSnapSlow(1.4f);   // 立ち終わって、席の横へ動き出す所
                floorFitUp = up;
                float want = !up ? 0f : cur.EndsWith("_Up") ? 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(floorFitDef.up0, floorFitDef.up1, FloorClipTime())) : floorFitW;
                floorFitW = Mathf.MoveTowards(floorFitW, want, dt * 3f);
                if (!up && fade >= 1f && !cur.StartsWith("SitFloor") && floorFitW <= 0f && Mathf.Abs(floorFoot) < 0.002f) { floorFitOn = false; floorFoot = 0f; floorFitInfo = ""; return; }
            }
            // 足の裏を床へ：低いほうの足が、着いたときの高さになるように（座る・立つ動きの間だけ）
            bool moving = cur.EndsWith("_Down") || cur.EndsWith("_Up") || (rise && fade < 1f);
            Transform l = B("LeftFoot"), r = B("RightFoot"), a = B("LeftUpLeg"), k = B("LeftLeg");
            if (rise)
            {
                float flat = Mathf.SmoothStep(0f, 1f, 1f - floorFitW) * (sim.StandingUpNow ? 1f : 1f - fade);
                FloorFlatFoot(l, 0, flat); FloorFlatFoot(r, 1, flat);
            }
            float footWant = moving && l != null && r != null && ankleH >= 0f ? Mathf.Clamp(Mathf.Max(AnkleRest("Left") + CushionUnder(l.position) - l.position.y, AnkleRest("Right") + CushionUnder(r.position) - r.position.y) + model.position.y, -0.30f, 0.20f) : 0f;
            floorFoot = Mathf.Lerp(floorFoot, footWant, 1f - Mathf.Exp(-dt * 14f));
            // 腰の骨の行き先（席の点から）
            float leg = a != null && k != null && l != null ? Vector3.Distance(a.position, k.position) + Vector3.Distance(k.position, l.position) : 0.774f;
            Vector3 fwd = transform.forward, p = hips.position - model.position;
            float z = floorCushion.rear + FloorFitRear + floorFitDef.back * leg, y = floorCushion.top - FloorFitSink + floorFitDef.butt * leg;
            // 座る動きの始め・立つ動きの終わりは、腰を基準の点の真上へ（前は、座り始めに体が 25cm うしろへ飛んでいた）
            float standZ = -floorFitDef.standZ * (cur.EndsWith("_Down") || cur.EndsWith("_Up") ? fade : rise ? 1f - fade : 0f);
            float dz = Mathf.Lerp(standZ, Mathf.Clamp(z - Vector3.Dot(p, fwd), -FloorFitMax, FloorFitMax), floorFitW);
            float dy = Mathf.Lerp(floorFoot, Mathf.Clamp(y - p.y, -FloorDropMax, FloorDropMax), floorFitW);
            model.position += fwd * dz + Vector3.up * dy;
            // お尻を座布団まで下げると、伸ばした足が床へもぐる。脚だけを上げると太ももがスカートから出るので、体ごとお尻を軸に少し後ろへ傾けて、足を床の高さへ上げる
            floorSeatT = floorPhase == FloorPhase.Seated ? floorSeatT + dt : 0f;
            float tilt = 0f;
            if (floorFitW > 0.99f && l != null && r != null && ankleH >= 0f)
            {
                Vector3 mid = (l.position + r.position) * 0.5f - hips.position; mid.y = 0f;
                float need = (AnkleRest("Left") + AnkleRest("Right")) * 0.5f - ((l.position.y + r.position.y) * 0.5f - transform.position.y);
                if (mid.magnitude > 0.5f) tilt = Mathf.Clamp(Mathf.Asin(Mathf.Clamp(need / mid.magnitude, 0f, 0.2f)) * Mathf.Rad2Deg, 0f, FloorFitTilt);
            }
            floorTilt = Mathf.Lerp(floorTilt, tilt, 1f - Mathf.Exp(-dt / (floorSeatT > 2f && sit ? 2f : 0.3f)));
            if (floorTilt > 0.02f) model.RotateAround(hips.position, Vector3.Cross(Vector3.up, fwd), -floorTilt);
            FloorFeetUp();
            floorFitInfo = "・座布団へ 前 " + (dz * 100f).ToString("0.0") + "cm・上下 " + (dy * 100f).ToString("0.0") + "cm（強さ " + floorFitW.ToString("0.00") + "・座布団 " + (floorCushion.rear * 100f).ToString("0") + "〜" + (floorCushion.front * 100f).ToString("0") + "・高さ " + (floorCushion.top * 100f).ToString("0.0") + "・傾き " + floorTilt.ToString("0.0") + "度・腰 " + (z * 100f).ToString("0.0") + "／" + (y * 100f).ToString("0.0") + "）";
        }

        float feetUp;                                                            // 足を立てる強さ（0〜1）
        bool FeetBare { get { string o = curOutfit ?? ""; return o.Contains("Sleep") || o.Contains("Swim") || o.Contains("Under") || o.Contains("Towel"); } }

        /// <summary>足を立てる強さ：座ったままの動きになったら立て、立つ動きで足を引き寄せる前に戻す</summary>
        void FeetUpPhase(float dt, bool can, BodyPose pose)
        {
            string cur = curClip != null ? curClip.name : ""; FloorFitDef f; float want = 0f;
            if (!can) { feetUp = 0f; return; }
            if (pose == BodyPose.SitFloor && floorPhase == FloorPhase.Seated && FloorFits.ContainsKey(cur)) want = 1f;
            else if (pose == BodyPose.Stand && sim.StandingUpNow && feetUp > 0f)
                want = cur.EndsWith("_Up") && FloorFits.TryGetValue(cur.Substring(0, cur.Length - 3), out f) ? 1f - Mathf.InverseLerp(f.up0 - 0.55f, f.up0 - 0.05f, FloorClipTime()) : 1f;
            feetUp = Mathf.MoveTowards(feetUp, want, dt * 2f);
        }

        /// <summary>足を伸ばして座っている間、かかとを床につけて、足の裏を自然に立てる。
        /// 元の動きは、脚が内へ80度ほどねじれて足首が伸びきり、足の裏が床を向いている。足を立てると足首だけがねじれるので、すねにも分ける。
        /// 足首どうしが 5cm ほどしか離れていないので、両足が重ならないように、脚を股から少しだけ開く</summary>
        void FloorFeetUp()
        {
            if (feetUp <= 0.001f || !floorFootOk) return;
            float k = Mathf.SmoothStep(0f, 1f, feetUp);
            Transform ul = B("LeftUpLeg"), ur = B("RightUpLeg"), sl = B("LeftLeg"), sr = B("RightLeg"), fl = B("LeftFoot"), fr = B("RightFoot");
            if (ul == null || ur == null || sl == null || sr == null || fl == null || fr == null) return;
            Quaternion keepL = fl.rotation, keepR = fr.rotation;
            Vector3 dir = fl.position + fr.position - ul.position - ur.position; dir.y = 0f;
            if (dir.sqrMagnitude < 0.04f) return;
            dir.Normalize();
            float leg = Vector3.Distance(ul.position, sl.position) + Vector3.Distance(sl.position, fl.position);
            float need = (FeetBare ? FeetUpGapBare : FeetUpGapShoe) * leg - Vector3.Dot(fr.position - fl.position, Vector3.Cross(Vector3.up, dir));
            if (need > 0f)
            {
                need = Mathf.Min(need, 0.10f) * k / leg * Mathf.Rad2Deg;
                ul.rotation = Quaternion.AngleAxis(-need * 0.6f, Vector3.up) * ul.rotation;
                ur.rotation = Quaternion.AngleAxis(need * 0.4f, Vector3.up) * ur.rotation;
            }
            FeetUpOne(sl, fl, 0, keepL, k); FeetUpOne(sr, fr, 1, keepR, k);
        }

        void FeetUpOne(Transform shin, Transform foot, int side, Quaternion keep, float k)
        {
            Vector3 d = (foot.position - shin.position).normalized, h = new Vector3(d.x, 0f, d.z);
            if (h.sqrMagnitude < 0.04f) return;
            h.Normalize();
            Quaternion aim = Quaternion.AngleAxis(side == 0 ? FeetUpSplay : -FeetUpSplay, h) * Quaternion.AngleAxis(-FeetUpPitch, Vector3.Cross(Vector3.up, h)) * Quaternion.LookRotation(h, Vector3.up) * floorFootRest[side];
            // すねから見て、立った時と同じ向きの足から、行き先までの、すねの軸まわりのひねり
            Quaternion q = aim * Quaternion.Inverse(shin.rotation * Quaternion.Inverse(floorShinRest[side]) * floorFootRest[side]);
            float tw = 2f * Mathf.Atan2(q.x * d.x + q.y * d.y + q.z * d.z, q.w) * Mathf.Rad2Deg;
            tw = Mathf.DeltaAngle(0f, tw);
            shin.rotation = Quaternion.AngleAxis(tw * FeetUpShin * k, d) * shin.rotation;
            foot.rotation = Quaternion.Slerp(keep, aim, k);
        }

        /// <summary>席の点と席の横（0.5m ほど）の間の移り変わりを、歩く速さくらいまでゆっくりにする</summary>
        void FloorSnapSlow(float perMeter) { snapDur = Mathf.Max(snapDur, snapStart.magnitude * perMeter); }

        /// <summary>座布団に座っている間の足の合わせ：ひざは曲げずに、脚ごと股の所で少し上げて、足を床へ乗せる。
        /// （伸ばした脚の足首を真上へ上げると、ひざが 15度ほど曲がって太ももが上がり、スカートから出る）</summary>
        bool FloorLeg(Transform a, Transform c, Vector3 goal)
        {
            if (!floorFitOn || floorFitW <= 0.01f) return false;
            Vector3 cur = c.position - a.position, to = goal - a.position, flat = new Vector3(cur.x, 0f, cur.z);
            float len = cur.magnitude, h2 = len * len - to.y * to.y;
            if (h2 <= 0.0001f || flat.sqrMagnitude < 0.0001f) return false;
            to = flat.normalized * Mathf.Sqrt(h2) + Vector3.up * to.y;
            a.rotation = Quaternion.FromToRotation(cur, to) * a.rotation;
            return true;
        }

        /// <summary>足の下の座布団の高さ（座布団の外は 0。ふちの 5cm でなめらかに）</summary>
        float CushionUnder(Vector3 p)
        {
            if (!floorFitOn || floorCushion == null) return 0f;
            Vector3 d = p - floorSeatPos; float mid = (floorCushion.front + floorCushion.rear) * 0.5f, half = (floorCushion.front - floorCushion.rear) * 0.5f;
            float z = Mathf.Abs(Vector3.Dot(d, floorSeatFwd) - mid), x = Mathf.Abs(Vector3.Dot(d, Vector3.Cross(Vector3.up, floorSeatFwd)));
            return Mathf.Max(0f, floorCushion.top - FloorFitSink) * Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(half, half + 0.05f, Mathf.Max(x, z)));
        }

        // 立った形の足の向き（体から見た。左・右）
        readonly Quaternion[] floorFootRest = new Quaternion[2], floorShinRest = new Quaternion[2]; bool floorFootOk;
        void FloorFootCapture()
        {
            Transform l = B("LeftFoot"), r = B("RightFoot"), sl = B("LeftLeg"), sr = B("RightLeg");
            floorFootOk = l != null && r != null && sl != null && sr != null && model != null;
            if (!floorFootOk) return;
            Quaternion inv = Quaternion.Inverse(transform.rotation);
            floorFootRest[0] = inv * l.rotation; floorFootRest[1] = inv * r.rotation;
            floorShinRest[0] = inv * sl.rotation; floorShinRest[1] = inv * sr.rotation;
        }

        /// <summary>立ち上がる動きの足は、つま先が真下近くまで伸びて横へねじれ、座布団に刺さるので、立った形の足の向き（少し外向き）へ起こす</summary>
        void FloorFlatFoot(Transform f, int side, float k)
        {
            if (f == null || !floorFootOk || k <= 0.01f) return;
            f.rotation = Quaternion.Slerp(f.rotation, Quaternion.AngleAxis(side == 0 ? -8f : 8f, Vector3.up) * transform.rotation * floorFootRest[side], k);
        }

        /// <summary>足首の、着いたときの高さ（つま先立ちの足は、つま先が床にもぐらない高さまで上げる）</summary>
        float AnkleRest(string side)
        {
            if (!floorFitOn) return ankleH;
            Transform f = B(side + "Foot"), t = B(side + "ToeBase");
            float toe = f != null && t != null ? Mathf.Clamp(f.position.y - t.position.y + FloorToeH, 0f, 0.18f) : 0f;
            return Mathf.Lerp(Mathf.Max(ankleH, toe) - FloorFitHeel * floorFitW, ankleH * (FeetBare ? FeetUpHeelBare : FeetUpHeelShoe), feetUp);   // 足を立てている間は、かかとまでの高さ
        }

        float FloorClipTime() { return graph.IsValid() && mixer.GetInput(0).IsValid() ? (float)mixer.GetInput(0).GetTime() : 0f; }

        /// <summary>座る動きをやめて、座ったままの動きへ移る秒（ProtoBody.cs の床に座る所から呼ぶ）</summary>
        float FloorDownEnd(float normal)
        {
            return floorFitOn && floorFitDef != null && floorFitDef.downCut > 0f ? Mathf.Min(normal, floorFitDef.downCut) : normal;
        }

        /// <summary>その席の座布団（席の点から見た後ろのふち・前のふち・上の高さ）。無ければ null</summary>
        static CushionShape CushionOf(Seat s)
        {
            CushionShape c;
            if (cushionShapes.TryGetValue(s, out c)) return c;
            if (cushionAll == null)
            {
                cushionAll = new List<Renderer>();
                foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                {
                    if (r == null) continue;
                    var b = r.bounds;
                    if (b.size.y > 0.25f || b.size.x > 1f || b.size.z > 1f || b.size.x < 0.3f || b.size.z < 0.3f) continue;
                    for (Transform t = r.transform; t != null; t = t.parent)
                        if (t.name.StartsWith("Furn_Cushion") || t.name == "Cushion") { cushionAll.Add(r); break; }
                }
            }
            Vector3 f = new Vector3(s.forward.x, 0f, s.forward.z);
            f = f.sqrMagnitude < 0.01f ? Vector3.forward : f.normalized;
            foreach (var r in cushionAll)
            {
                if (r == null) continue;
                var b = r.bounds; Vector3 d = b.center - s.position;
                if (d.x * d.x + d.z * d.z > 0.09f || Mathf.Abs(b.min.y - s.position.y) > 0.15f) continue;
                float half = Mathf.Min(Mathf.Abs(f.x) * b.extents.x + Mathf.Abs(f.z) * b.extents.z, Mathf.Max(b.extents.x, b.extents.z)), mid = Vector3.Dot(d, f);
                c = new CushionShape { rear = mid - half, front = mid + half, top = b.max.y - s.position.y };
                break;
            }
            cushionShapes[s] = c;
            return c;
        }
    }
}

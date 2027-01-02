using System.Collections.Generic;
using UnityEngine;

namespace LifeSimProto
{
    /// <summary>
    /// 足の裏を床・階段・坂に合わせる／座ったときにお尻を座面へ（IK の C。2026-11-09 famuru「C をすすめて」）。
    /// famuru の決定：座る（椅子・ソファ・ベンチ）・階段（足を段ごとに置く）・立っているときの床・外の坂と段差の全部。
    /// しくみ：
    ///   ・階段・座る家具・外の地面（Island_Ground など）に、見えない当たりの面（GroundLayer の層）を最初に1回作る
    ///   ・体の真下の地面の高さへ体を上げ下げ（階段の段・坂）。座っているときは、お尻が座面の高さに来るよう上げ下げ
    ///   ・それぞれの足の真下の地面の高さを調べ、床に着いている足（足首が低い所）は足の裏が地面に着くように、
    ///     ももとすねの曲げ方で届かせる。届かない（下の段）ときは腰を少し下げる。浮かせている足（歩くけり出し）は高さの差だけ足す
    ///   ・当たりの面が無い所は、今までどおり立っている床の高さ
    ///   ・足を床へ引き寄せるのは、立っているときだけ（2027-01-02 famuru「床に立つ場面以外では足の裏が床にくっつかないように」。本体）。座っているときは、床にめりこむ足を上げるだけ
    /// 画面に映っている子だけ計算する（揺れと同じ考え方）。GroundEnabled = false で今までどおり。
    /// </summary>
    public partial class ProtoBody
    {
        public static bool GroundEnabled = true;
        public const int GroundLayer = 30;           // 地面・階段の当たり
        public const int SeatLayer = 29;             // 座る家具の当たり（足は見ない）
        public static float GroundSmooth = 14f;     // 体の上げ下げの追いつく速さ
        public static float FootPlantBand = 0.06f;  // 足首がこの高さより低ければ「床に着いている」
        public static float FootFadeBand = 0.10f;   // そこから、この幅で浮いている足へ移る
        public static float SeatButt = 0.065f;      // 腰の骨から座面までの高さ（背の高さに対する割合）

        static bool groundBuilt;
        static int GroundMask { get { return 1 << GroundLayer; } }
        static int SeatMask { get { return 1 << SeatLayer; } }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetGround() { groundBuilt = false; }

        static readonly string[] GroundWords = { "Stair", "Step", "階段", "Island_Ground", "Ground", "Beach", "Shore", "Slope", "Ramp", "Terrace", "Bridge" };

        static bool NameHas(Transform t, string[] words)
        {
            for (int k = 0; t != null && k < 8; k++, t = t.parent)
                foreach (var w in words) if (t.name.IndexOf(w, System.StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        /// <summary>見えない当たりの面を作る（1回だけ）。座る所の家具は、その席の上にかかっている形を使う。</summary>
        static void BuildGround(LoungeWorld w)
        {
            groundBuilt = true;
            if (w == null) return;
            var seatPts = new List<Vector3>();
            foreach (var s in w.seats) if (s != null && s.kind == SeatKind.Sit && !s.floorSeat) seatPts.Add(s.position);
            foreach (var s in w.classSeats) if (s != null) seatPts.Add(s.position);
            foreach (var q in w.pois) if (q != null && q.seated && q.slots != null) seatPts.AddRange(q.slots);   // 机の椅子（2026-12-25）
            int nG = 0, nS = 0;
            var stairNames = new List<string>();
            foreach (var mf in Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None))
            {
                if (mf == null || mf.sharedMesh == null || !mf.gameObject.activeInHierarchy) continue;
                if (mf.GetComponentInParent<ProtoBody>() != null) continue;     // キャラの体は除く
                var r = mf.GetComponent<Renderer>();
                if (r == null) continue;
                bool ground = NameHas(mf.transform, GroundWords);
                bool seat = false;
                if (!ground)
                {
                    var b = r.bounds;
                    if (b.size.y < 2.5f && b.size.x < 4.5f && b.size.z < 4.5f)
                        foreach (var p in seatPts)
                            if (p.x > b.min.x - 0.05f && p.x < b.max.x + 0.05f && p.z > b.min.z - 0.05f && p.z < b.max.z + 0.05f && b.min.y < p.y + 0.35f && b.max.y > p.y + 0.2f) { seat = true; break; }
                }
                if (!ground && !seat) continue;
                var go = new GameObject("IK_Hit");
                go.layer = ground ? GroundLayer : SeatLayer;
                go.transform.SetParent(mf.transform, false);
                var mc = go.AddComponent<MeshCollider>();
                mc.sharedMesh = mf.sharedMesh;
                if (ground) { nG++; if (NameHas(mf.transform, StairWords) && stairNames.Count < 40) stairNames.Add(mf.transform.parent != null ? mf.transform.parent.name + "/" + mf.name : mf.name); } else nS++;
            }
            Debug.Log("足の合わせ：当たりの面 地面 " + nG + "・座る家具 " + nS + "・階段：" + string.Join("、", stairNames.ToArray()));
            GroundInfo = "地面 " + nG + "・座る家具 " + nS;
        }
        public static string GroundInfo = "まだ";

        /// <summary>試験用（life ground stairs）：階段ごとに、真ん中の真下に当たりの面があるか。</summary>
        public static string ProbeStairs(LoungeWorld w)
        {
            var sb = new System.Text.StringBuilder();
            int i = 0;
            foreach (var st in w.stairs)
            {
                Vector3 m = Vector3.Lerp(st.bottom, st.top, 0.5f);
                RaycastHit h; string g = "なし", any = "なし";
                if (Physics.Raycast(m + Vector3.up * 1.5f, Vector3.down, out h, 3f, GroundMask, QueryTriggerInteraction.Ignore)) g = h.collider.transform.parent.name + "(" + ((h.point.y - m.y) * 100f).ToString("0") + ")";
                if (Physics.Raycast(m + Vector3.up * 1.5f, Vector3.down, out h, 3f, ~0, QueryTriggerInteraction.Ignore)) any = h.collider.name + "(" + ((h.point.y - m.y) * 100f).ToString("0") + ")";
                // 近くの見える物の名前（当たりが無いとき、何でできているか）
                string near = "";
                if (g == "なし")
                    foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                        if (r.bounds.Contains(m) || r.bounds.SqrDistance(m) < 0.04f) { var tt = r.transform; near += tt.name + (tt.parent != null ? "<" + tt.parent.name + (tt.parent.parent != null ? "<" + tt.parent.parent.name : "") : "") + " "; if (near.Length > 200) break; }
                sb.Append("［" + i + " 階" + st.lowerFloor + " 中(" + m.x.ToString("0.0") + "," + m.y.ToString("0.0") + "," + m.z.ToString("0.0") + ") 当たり " + g + "・ほか " + any + (near.Length > 0 ? "・近く " + near : "") + "］");
                i++;
            }
            return sb.ToString();
        }

        /// <summary>p の真下（上 up m から down m まで）の当たりの面の高さ。無ければ false。</summary>
        static bool SeatBelow(Vector3 p, float up, float down, out float y)
        {
            RaycastHit h;
            if (Physics.Raycast(p + Vector3.up * up, Vector3.down, out h, up + down, SeatMask, QueryTriggerInteraction.Ignore)) { y = h.point.y; return true; }
            y = p.y; return false;
        }

        static bool GroundBelow(Vector3 p, float up, float down, out float y, out Vector3 n)
        {
            RaycastHit h;
            if (Physics.Raycast(p + Vector3.up * up, Vector3.down, out h, up + down, GroundMask, QueryTriggerInteraction.Ignore))
            {
                y = h.point.y; n = h.normal;
                // 床より下の当たり（建物の下の島の地面など）は、階段でなければ使わない（床の下へ沈まないように）
                if (y < p.y - 0.02f && !NameHas(h.collider.transform.parent, StairWords)) { y = p.y; n = Vector3.up; return false; }
                return true;
            }
            y = p.y; n = Vector3.up; return false;
        }
        static readonly string[] StairWords = { "Stair", "Step", "階段" };

        float ankleH = -1f;           // 足首の骨の高さ（立った形で床から）
        float groundShift, pelvisDrop;
        int stairFrames; float stairMaxShift, stairMaxFoot;
        public string GroundDebug { get; private set; }

        void CaptureAnkle()
        {
            FloorFootCapture();   // 立った形の足の向き（ProtoBody.FloorFit.cs）
            var f = B("LeftFoot");
            if (f != null && model != null) ankleH = Mathf.Clamp(f.position.y - model.position.y, 0.03f, 0.2f);
        }

        /// <summary>動きを流したあとに呼ぶ。</summary>
        void UpdateGround(float dt, BodyPose pose, bool on)
        {
            GroundDebug = null;
            if (!groundBuilt && sim != null && sim.World != null && sim.World.seats.Count > 0) BuildGround(sim.World);
            bool sit = pose == BodyPose.Sit;
            bool stand = pose == BodyPose.Stand;
            if (!on || !GroundEnabled || testMode || sim == null || !(sit || stand || pose == BodyPose.SitFloor) || hips == null)
            {
                groundShift = Mathf.Lerp(groundShift, 0f, 1f - Mathf.Exp(-dt * GroundSmooth)); pelvisDrop = 0f;
                if (Mathf.Abs(groundShift) > 0.002f && model != null) model.position += Vector3.up * groundShift;
                return;
            }
            if (!AnyVisible() || !BigOnScreen()) return;
            if (ankleH < 0f) ankleH = 0.08f * Mathf.Max(1f, height) / 1.6f;
            float baseY = transform.position.y;
            float k = 1f - Mathf.Exp(-dt * GroundSmooth);
            string why = "床";

            // (1) 体の上げ下げ：座っている＝お尻を座面へ、立っている＝体の真下の地面（階段の段・坂）へ
            float want = 0f;
            if (sit)
            {
                float top;
                Vector3 hp = SeatGroundPoint(baseY);   // 腰の行き先の真上（2026-12-25 ProtoBody.SeatFit.cs）
                if (SeatBelow(hp, 1.0f, 0.2f, out top) && top > baseY + 0.12f && top < baseY + 0.95f)
                {
                    float butt = hips.position.y - SeatButt * Mathf.Max(1f, height);
                    want = SeatDownShift(Mathf.Clamp(top - butt, -0.35f, 0.35f));
                    why = "座面 " + ((top - baseY) * 100f).ToString("0") + "cm";
                }
                else
                {
                    // 何も無い：ほかの層も含めて真下に何があるか（試験用）
                    RaycastHit h2; string under = "なし";
                    if (Physics.Raycast(hp + Vector3.up * 1.0f, Vector3.down, out h2, 1.2f, ~0, QueryTriggerInteraction.Ignore)) under = h2.collider.name + "(" + ((h2.point.y - baseY) * 100f).ToString("0") + "cm)";
                    why = "座面が見つからない（真下：" + under + "・席 " + (sim.SeatNow != null ? sim.SeatNow.label : "なし") + "）";
                }
                why += "・腰の骨 " + ((hips.position.y - baseY) * 100f).ToString("0") + "cm・背 " + (height * 100f).ToString("0") + "cm" + seatFitInfo;
            }
            else if (stand)
            {
                float gy; Vector3 nn;
                if (GroundBelow(new Vector3(transform.position.x, baseY, transform.position.z), 0.6f, 0.6f, out gy, out nn))
                {
                    want = Mathf.Clamp(gy - baseY, -0.5f, 0.5f); why = "地面 " + ((gy - baseY) * 100f).ToString("0") + "cm";
                    if (Mathf.Abs(gy - baseY) > 0.02f) { stairFrames++; stairMaxShift = Mathf.Max(stairMaxShift, Mathf.Abs(gy - baseY)); }
                }
            }
            if (floorFitOn) why += floorFitInfo;   // 座布団に合わせた分（ProtoBody.FloorFit.cs）
            if (stand) want = SeatRiseShift(want);
            groundShift = Mathf.Lerp(groundShift, want, k);
            if (Mathf.Abs(groundShift) > 0.001f) model.position += Vector3.up * groundShift;

            // (2) 足：床に着いている足は足の裏を地面へ。届かない分は腰を下げる
            float dropNeed = 0f;
            // 座布団で足を立てている間（FloorFeetUp）は、かかとを床に置くのでそのまま
            footPull = Mathf.MoveTowards(footPull, stand || !SeatFeetFree ? 1f : feetUp, dt / 0.5f);
            var tl = FootGoal("Left", baseY, out float wl, out string gl);
            var tr = FootGoal("Right", baseY, out float wr, out string gr2);
            Transform fl = B("LeftFoot"), fr = B("RightFoot");
            if (stand)
            {
                if (fl != null && wl > 0.5f) dropNeed = Mathf.Min(dropNeed, tl.y - fl.position.y);
                if (fr != null && wr > 0.5f) dropNeed = Mathf.Min(dropNeed, tr.y - fr.position.y);
                dropNeed = Mathf.Max(dropNeed, -0.25f);
            }
            pelvisDrop = Mathf.Lerp(pelvisDrop, dropNeed, k);
            if (pelvisDrop < -0.001f) { hips.position += Vector3.up * pelvisDrop; tl.y += 0f; }
            string dl = LegIK("Left", tl, wl), dr = LegIK("Right", tr, wr);
            if (stairFrames > 0) { float fm = Mathf.Max(Mathf.Abs(tl.y - (fl != null ? fl.position.y : tl.y)), Mathf.Abs(tr.y - (fr != null ? fr.position.y : tr.y))); stairMaxFoot = Mathf.Max(stairMaxFoot, fm); }
            GroundDebug = "【段・坂の上 " + stairFrames + "コマ・体の最大 " + (stairMaxShift * 100f).ToString("0") + "cm】" + why + "・体 " + (groundShift * 100f).ToString("0") + "cm・腰 " + (pelvisDrop * 100f).ToString("0") + "cm・左足 " + gl + dl + "・右足 " + gr2 + dr;
        }

        public static bool SeatFeetFree = true;       // 座っているときは足を床へ引き寄せない（false で前のやり方）
        float footPull = 1f;                          // 足を床へ引き寄せる強さ（立つ＝1、座る＝0。立ち座りの間はなめらかに）

        /// <summary>足首の行き先（w＝合わせる強さ。床に着いている足ほど 1）。</summary>
        Vector3 FootGoal(string side, float baseY, out float w, out string info)
        {
            w = 0f; info = "";
            Transform f = B(side + "Foot");
            if (f == null) return Vector3.zero;
            Vector3 p = f.position;
            float gy; Vector3 n;
            bool hit = GroundBelow(new Vector3(p.x, baseY + groundShift, p.z), 0.6f, 0.6f, out gy, out n);
            if (!hit) gy = baseY;
            gy += CushionUnder(p);                                    // 座布団の上に立っている・しゃがんでいる足（ProtoBody.FloorFit.cs）
            float ankleH = AnkleRest(side);                           // 座布団に座る・立つ間は、つま先の向きも見る（ProtoBody.FloorFit.cs）
            float above = p.y - gy - ankleH;                          // 足首が、着いたときの高さよりどれだけ上か
            float plant = (1f - Mathf.Clamp01((above - FootPlantBand) / FootFadeBand)) * footPull;
            Vector3 goal = p;
            if (above < 0f) { goal.y = gy + ankleH; w = 1f; }         // めりこんでいる：必ず上へ
            else if (plant > 0f) { goal.y = Mathf.Lerp(p.y, gy + ankleH, plant); w = plant; }
            info = hit ? "段/坂" : "床";
            return goal;
        }

        string LegIK(string side, Vector3 goal, float w)
        {
            if (w <= 0.001f) return "";
            Transform a = B(side + "UpLeg"), b = B(side + "Leg"), c = B(side + "Foot");
            if (a == null || b == null || c == null) return "";
            Quaternion keep = c.rotation;
            float before = goal.y - c.position.y;
            if (!FloorLeg(a, c, goal))   // 座布団に座って脚を前へ伸ばしている間（ProtoBody.FloorFit.cs）
            TwoBoneIK(a, b, c, goal, -(BodyYaw * Vector3.forward));
            c.rotation = keep;
            return "（" + (before * 100f).ToString("0") + "cm）";
        }
    }
}

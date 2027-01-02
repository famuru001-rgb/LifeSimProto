using System.Collections.Generic;
using UnityEngine;

namespace LifeSimProto
{
    /// <summary>
    /// 湯船の段に腰かけている間、ひざを曲げて、足の裏を湯船の底に着ける（2027-01-02 17:20 famuru「風呂で腰かけているときに床に足がつくので自然に立てて」。キャラG_ロッテ）。
    /// 湯につかる動き（Soak）は、足を前へまっすぐ伸ばしたまま浮いている。湯船の中には座る段（底から約28cm）があるので、足は底に届く。
    /// しくみ：席の段の高さ・前のふち・背中の壁・底の高さを1回測り、
    ///   ・お尻を段の上に乗せ、ひざの裏が段の前のふちから少し出る所へ、見た目の体を送る（背中が壁に入らない所まで）
    ///   ・すねは少し前へ倒し、左右の足は少しだけ前後にずらす。太ももが上がりすぎる背の高い子は、その分だけ足を前へ出す
    ///   ・足の向きは、立った形の足（少し外向き）。上半身と腕は、湯につかる動きのまま
    /// 2027-01-02 18:00 famuru「足が床にくっついてしまう。床に立つ場面以外では足の裏が床にくっつかないように」（本体）：
    ///   太ももの形はそのままに、すねを前へゆるく伸ばし、足先を上げて、足を湯の中に浮かせる（BathFeetFloat。足の裏は底に着けない）。前の形は BathFeetFloat = false
    /// 使うのは BathFitLetters に書いた子だけ（いまはロッテ）。BathFitAll = true で全員（命令 life bathfit all／on／off）。
    /// 二人きりの時間の動き・確認用の部屋（testMode）では働かない。体の本当の位置（transform）は変えない。
    /// </summary>
    public partial class ProtoBody
    {
        public static bool BathFitEnabled = true, BathFitAll = false;
        static readonly HashSet<string> BathFitLetters = new HashSet<string> { "G" };
        public static float BathKnee = 0.09f;        // ひざの関節を、段の前のふちから出す長さ（m）
        public static float BathShinNear = 10f, BathShinFar = 20f;   // すねを前へ倒す角度（度）：手前の足・前の足
        public static float BathThighUp = 26f;       // 太ももが水平より上がってよい角度の上限（度）
        public static bool BathFeetFloat = true;     // 足を底に着けず、湯に浮かせる
        public static float BathFloatNear = 46f, BathFloatFar = 58f;   // すねを前へ伸ばす角度（度。0＝真下、90＝水平）：手前の足・前の足
        public static float BathFloatToe = 14f;      // 力を抜いた足首の伸び（度）
        public static float BathFloatGap = 0.05f;    // かかとと底の間の、少なくともあける高さ（m）
        public static float BathFloatSway = 2.5f;    // 湯の中で脚がゆれる角度（度）
        public static float BathFootOut = 9f;        // つま先の外向き（度）

        sealed class TubShape { public float bench, front, back, floor; }
        static readonly Dictionary<Seat, TubShape> tubShapes = new Dictionary<Seat, TubShape>();
        static readonly List<Collider> tubHits = new List<Collider>();

        float bathW, bathUp, bathFwd, bathPhase; bool bathOn; string bathInfo;
        Seat bathSeat; TubShape bathShape;
        /// <summary>確認用：湯船の段に合わせた分</summary>
        public string BathDebug { get { return bathInfo ?? "湯船に合わせていない"; } }

        /// <summary>動きを流したあと、揺れ・ひざの形のキーの前に呼ぶ</summary>
        void UpdateBathFit(float dt, BodyPose pose, bool special)
        {
            string me = LetterNow() ?? "";
            bool use = BathFitEnabled && !special && !testMode && pose == BodyPose.Soak && sim != null && humanOk && hips != null && model != null && (BathFitAll || BathFitLetters.Contains(me));
            if (!use) { bathOn = false; bathW = 0f; bathInfo = null; return; }
            Seat s = sim.SeatForBath;
            if (!bathOn || s != bathSeat)
            {
                bathSeat = s; bathShape = s != null ? TubOf(s) : null; bathW = bathOn ? bathW : 0f;
            }
            if (bathShape == null) { bathOn = true; bathInfo = "湯船の段が測れない"; return; }

            Transform ul = B("LeftUpLeg"), ll = B("LeftLeg"), fl = B("LeftFoot"), ur = B("RightUpLeg"), lr = B("RightLeg"), fr = B("RightFoot");
            if (ul == null || ll == null || fl == null || ur == null || lr == null || fr == null) return;
            float tall = Mathf.Max(1f, height), thigh = Vector3.Distance(ul.position, ll.position), shin = Vector3.Distance(ll.position, fl.position);
            Vector3 f = new Vector3(s.forward.x, 0f, s.forward.z).normalized, tf = new Vector3(transform.forward.x, 0f, transform.forward.z).normalized;
            if (Vector3.Dot(f, tf) < 0.5f) f = tf;      // となりの子のほうを向いて話している時は、体の向きのまま
            Vector3 side = Vector3.Cross(Vector3.up, f), p = s.position;
            float ank = ankleH > 0f ? ankleH : 0.06f * tall;

            // (1) お尻を段の上へ、ひざの裏が段のふちから少し出る所へ
            float butt = hips.position.y - SeatButt * tall, hz = Vector3.Dot((ul.position + ur.position) * 0.5f - p, f), hzBone = Vector3.Dot(hips.position - p, f);
            float reach = Mathf.Sqrt(Mathf.Max(0.01f, thigh * thigh - 0.02f));
            float goalZ = bathShape.front + BathKnee - reach;
            goalZ = Mathf.Max(goalZ, bathShape.back + SeatFitBack * tall + 0.02f + (hz - hzBone));
            goalZ = Mathf.Min(goalZ, bathShape.front - 0.05f);
            float wantUp = Mathf.Clamp(bathShape.bench - butt, -0.3f, 0.3f), wantFwd = Mathf.Clamp(goalZ - hz, -0.35f, 0.35f);
            if (!bathOn) { bathUp = wantUp; bathFwd = wantFwd; }
            else { float k = 1f - Mathf.Exp(-dt / 0.6f); bathUp = Mathf.Lerp(bathUp, wantUp, k); bathFwd = Mathf.Lerp(bathFwd, wantFwd, k); }
            bathOn = true;
            bathW = Mathf.MoveTowards(bathW, 1f, dt / 0.5f);
            float w = bathW * bathW * (3f - 2f * bathW);
            model.position += (Vector3.up * bathUp + f * bathFwd) * w;

            // (2) 足：ひざを曲げて、足の裏を底へ（左右どちらを前へ出すかは、キャラごとに決まっている）
            bool leftFar = me.Length > 0 && me[0] % 2 == 0;
            bathPhase = me.Length > 0 ? me[0] * 0.7f : 0f;
            float a1 = BathLeg(ul, ll, fl, 0, -side, f, thigh, shin, ank, leftFar ? BathShinFar : BathShinNear, w);
            float a2 = BathLeg(ur, lr, fr, 1, side, f, thigh, shin, ank, leftFar ? BathShinNear : BathShinFar, w);
            bathInfo = "段 " + (bathShape.bench * 100f).ToString("0") + "・底 " + (bathShape.floor * 100f).ToString("0") + "・前のふち " + (bathShape.front * 100f).ToString("0") + "・壁 " + (bathShape.back * 100f).ToString("0") + "（cm）・体 上へ " + (bathUp * 100f).ToString("0.0") + "・前へ " + (bathFwd * 100f).ToString("0.0")
                + "cm・太ももの上がり 左" + a1.ToString("0") + " 右" + a2.ToString("0") + "度・足首の高さ 底から 左" + ((fl.position.y - bathShape.floor) * 100f).ToString("0.0") + " 右" + ((fr.position.y - bathShape.floor) * 100f).ToString("0.0") + "（立った時 " + (ank * 100f).ToString("0.0") + "）cm・背 " + (height * 100f).ToString("0") + "cm";
        }

        /// <summary>片方の脚。返す値＝太ももが水平から上がっている角度</summary>
        float BathLeg(Transform a, Transform b, Transform c, int i, Vector3 outward, Vector3 f, float thigh, float shin, float ank, float lean, float w)
        {
            Quaternion ra = a.rotation, rb = b.rotation, rc = c.rotation;
            float ankleY = bathShape.floor + ank, rise = a.position.y + thigh * Mathf.Sin(BathThighUp * Mathf.Deg2Rad) - ankleY;
            float ang = Mathf.Max(lean * Mathf.Deg2Rad, Mathf.Acos(Mathf.Clamp(rise / shin, 0f, 1f)));      // 太ももが上がりすぎる時は、すねをもっと前へ倒す
            float kneeY = ankleY + shin * Mathf.Cos(ang), dy = Mathf.Clamp(kneeY - a.position.y, -thigh * 0.98f, thigh * 0.98f);
            Vector3 dir = (f + outward * 0.07f).normalized;                                                     // ひざは腰の幅よりほんの少し外
            Vector3 knee = a.position + dir * Mathf.Sqrt(thigh * thigh - dy * dy) + Vector3.up * dy;
            Vector3 ankle = knee + f * (shin * Mathf.Sin(ang)) - Vector3.up * (kneeY - ankleY);
            float toeUp = 0f;
            if (BathFeetFloat)
            {
                float lo = (lean >= BathShinFar ? BathFloatFar : BathFloatNear) + Mathf.Sin(Time.time * 1.15f + i * 1.9f + bathPhase) * BathFloatSway;
                float least = Mathf.Acos(Mathf.Clamp((knee.y - ankleY - BathFloatGap) / shin, -1f, 1f)) * Mathf.Rad2Deg;   // これより下げると底に着く
                lo = Mathf.Clamp(Mathf.Max(lo, least), 0f, 88f);
                ankle = knee + f * (shin * Mathf.Sin(lo * Mathf.Deg2Rad)) - Vector3.up * (shin * Mathf.Cos(lo * Mathf.Deg2Rad));
                toeUp = Mathf.Max(0f, lo - BathFloatToe);
            }
            a.rotation = Quaternion.FromToRotation(b.position - a.position, knee - a.position) * ra;
            b.rotation = Quaternion.FromToRotation(c.position - b.position, ankle - b.position) * b.rotation;
            Quaternion fa = a.rotation, fb = b.rotation;
            Quaternion fc = floorFootOk ? Quaternion.AngleAxis(i == 0 ? -BathFootOut : BathFootOut, Vector3.up) * Quaternion.AngleAxis(-toeUp, Vector3.Cross(Vector3.up, f)) * Quaternion.LookRotation(f) * floorFootRest[i] : rc;
            if (w < 1f) { a.rotation = Quaternion.Slerp(ra, fa, w); b.rotation = a.rotation * Quaternion.Slerp(Quaternion.Inverse(ra) * rb, Quaternion.Inverse(fa) * fb, w); c.rotation = Quaternion.Slerp(rc, fc, w); }
            else c.rotation = fc;
            return Mathf.Atan2(dy, Mathf.Sqrt(thigh * thigh - dy * dy)) * Mathf.Rad2Deg;
        }

        /// <summary>その席の段・底・壁を測る（1つの席で1回。測る間だけ、湯船の形の当たりを置く）</summary>
        static TubShape TubOf(Seat s)
        {
            TubShape h;
            if (tubShapes.TryGetValue(s, out h)) return h;
            h = MeasureTub(s); tubShapes[s] = h;
            return h;
        }

        static TubShape MeasureTub(Seat s)
        {
            Vector3 p = s.position, f = new Vector3(s.forward.x, 0f, s.forward.z);
            if (f.sqrMagnitude < 0.01f) return null;
            f.Normalize();
            var made = new List<GameObject>(); tubHits.Clear();
            foreach (var mf in Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None))
            {
                if (mf == null || mf.sharedMesh == null || mf.name.Contains("Water")) continue;
                bool tub = false; for (Transform t = mf.transform; t != null && !tub; t = t.parent) tub = t.name.Contains("Bath_Tub") || t.name.Contains("Spa_RockTub");
                var r = mf.GetComponent<Renderer>();
                if (!tub || r == null || r.bounds.SqrDistance(p) > 0.25f) continue;
                var go = new GameObject("TubMeasure"); go.transform.SetParent(mf.transform, false);
                var mc = go.AddComponent<MeshCollider>(); mc.sharedMesh = mf.sharedMesh; made.Add(go); tubHits.Add(mc);
            }
            TubShape h = null; float top, y;
            Physics.SyncTransforms();
            if (TubBelow(p + f * 0.02f, 0.3f, out top))
            {
                h = new TubShape { bench = top, front = 0.02f, back = -0.6f };
                for (float z = 0.04f; z < 0.9f; z += 0.01f) { if (!TubBelow(p + f * z, 0.3f, out y) || Mathf.Abs(y - top) > 0.08f) break; h.front = z; }
                float low = top; for (float z = h.front + 0.12f; z <= h.front + 0.40f; z += 0.04f) if (TubBelow(p + f * z, 0.3f, out y)) low = Mathf.Min(low, y);
                h.floor = low;
                for (int i = 0; i < 4; i++)
                {
                    Vector3 o = new Vector3(p.x, top + 0.10f + 0.08f * i, p.z) + f * 0.05f;
                    foreach (var c in tubHits) { RaycastHit hit; if (c.Raycast(new Ray(o, -f), out hit, 0.65f)) h.back = Mathf.Max(h.back, 0.05f - hit.distance); }
                }
                if (h.bench - h.floor < 0.12f || h.front > 0.6f) h = null;     // 段が無い・広すぎる所は、今までの姿勢のまま
            }
            foreach (var g in made) Object.Destroy(g);
            tubHits.Clear();
            return h;
        }

        static bool TubBelow(Vector3 p, float up, out float y)
        {
            bool ok = false; y = p.y; float best = -99f;
            foreach (var c in tubHits) { RaycastHit hit; if (c.Raycast(new Ray(p + Vector3.up * up, Vector3.down), out hit, 1.2f) && hit.point.y > best) { best = hit.point.y; ok = true; } }
            if (ok) y = best;
            return ok;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetBathFit()
        {
            tubShapes.Clear();
            UnityEngine.SceneManagement.SceneManager.sceneUnloaded -= BathWorldGone; UnityEngine.SceneManagement.SceneManager.sceneUnloaded += BathWorldGone;
        }
        static void BathWorldGone(UnityEngine.SceneManagement.Scene s) { tubShapes.Clear(); }   // 場面を作り直した時は測り直す
    }

    public partial class SimCharacter
    {
        /// <summary>つかっている湯船の席（ProtoBody.BathFit.cs）</summary>
        public Seat SeatForBath { get { return state == State.Bathing && seat != null && seat.kind == SeatKind.Bath ? seat : null; } }
    }
}

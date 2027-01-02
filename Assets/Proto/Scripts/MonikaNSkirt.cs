using System.Collections.Generic;
using UnityEngine;

namespace LifeSimProto
{
    /// <summary>
    /// キャラN モニカの私服のスカートだけ（2027-01-02 キャラN_モニカ 試し16）：床に座りこむ途中の形のキー（N_Fall_0・L・R・S）と、床から立ち上がる途中の形のキー（N_Rise_0・L・R）を動かす。
    /// 床のキー（Corrective_Skirt_SitFloor）は、座りおわった姿勢（太ももの骨が腰から見て約75度ねじれる）に合わせてある。ねじれる前の途中では、右のすそが翼のように広がり、太ももも出ていた。
    /// 強さ ＝ 床のキーの今の強さ × 太ももの骨がねじれていない割合（ねじれ 18度まで 1 → 62度で 0）× 太ももの上がり（座りこむ 45〜90度・立つ 45〜110度）。
    /// 一度ねじれきった（座りおわった）あとにねじれがもどる時は「立ち上がる途中」とみなす。S は、座りおわりの手前で足を伸ばして上体を後ろへ倒している間の形。
    /// 式は 3D を作る道具（knee.fallw）と同じ。変える時は両方を変える。
    /// ・N_Fall_0 のキーがある服（モニカの私服）にだけ効く。ほかのキャラ・ほかの服・共通のプログラム・揺れには何もしない
    /// ・床のキーが 0 の時（立つ・歩く・椅子・しゃがむ）は何もしない。このファイルを外すと、試し15 と同じ動き（途中だけ広がる）に戻る
    /// </summary>
    [DefaultExecutionOrder(900)]
    public sealed class MonikaNSkirt : MonoBehaviour
    {
        public static bool On = true;
        static readonly string[] Keys = { "N_Fall_0", "N_Fall_L", "N_Fall_R", "N_Fall_S", "N_Rise_0", "N_Rise_L", "N_Rise_R" };
        readonly float[] w = new float[7];

        sealed class Item
        {
            public SkinnedMeshRenderer r;
            public int floor; public int[] k;
            public Transform hip, lu, ru, ll, rl;
            public Quaternion bh, bl, br;
            public Vector3 ul, ur, down, fwd;
            public bool zero;
            public float rise;
        }

        readonly List<Item> items = new List<Item>();
        readonly HashSet<ProtoBody> seen = new HashSet<ProtoBody>();
        float wait;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Make()
        {
            var g = new GameObject("MonikaNSkirt");
            DontDestroyOnLoad(g);
            g.AddComponent<MonikaNSkirt>();
        }

        void Scan()
        {
            seen.RemoveWhere(b => b == null);
            foreach (var body in FindObjectsByType<ProtoBody>(FindObjectsSortMode.None))
            {
                if (seen.Contains(body)) continue;
                var all = body.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                if (all.Length == 0) continue;      // まだ体ができていない
                seen.Add(body);
                foreach (var r in all)
                {
                    if (r.sharedMesh == null || r.sharedMesh.GetBlendShapeIndex("N_Fall_0") < 0) continue;
                    var t = Setup(r);
                    if (t != null) items.Add(t);
                }
            }
        }

        static Transform Child(Transform p, string end)
        {
            foreach (Transform c in p) if (c.name.EndsWith(end)) return c;
            return null;
        }

        static Vector3 Snap(Vector3 v)
        {
            float x = Mathf.Abs(v.x), y = Mathf.Abs(v.y), z = Mathf.Abs(v.z);
            if (x >= y && x >= z) return new Vector3(Mathf.Sign(v.x), 0f, 0f);
            return y >= z ? new Vector3(0f, Mathf.Sign(v.y), 0f) : new Vector3(0f, 0f, Mathf.Sign(v.z));
        }

        static Item Setup(SkinnedMeshRenderer r)
        {
            var m = r.sharedMesh;
            var t = new Item { r = r, floor = m.GetBlendShapeIndex("Corrective_Skirt_SitFloor"), k = new int[Keys.Length] };
            for (int i = 0; i < Keys.Length; i++) { t.k[i] = m.GetBlendShapeIndex(Keys[i]); if (t.k[i] < 0) return null; }
            if (t.floor < 0) return null;
            var bones = r.bones; var bp = m.bindposes; Vector3 pl = Vector3.zero, pr = Vector3.zero;
            for (int i = 0; i < bones.Length && i < bp.Length; i++)
            {
                if (bones[i] == null) continue;
                string n = bones[i].name;
                if (n.EndsWith("LeftUpLeg")) { t.lu = bones[i]; t.bl = bp[i].rotation; pl = bp[i].inverse.GetColumn(3); }
                else if (n.EndsWith("RightUpLeg")) { t.ru = bones[i]; t.br = bp[i].rotation; pr = bp[i].inverse.GetColumn(3); }
                else if (n.EndsWith("Hips")) { t.hip = bones[i]; t.bh = bp[i].rotation; }
            }
            if (t.hip == null || t.lu == null || t.ru == null) return null;
            t.ll = Child(t.lu, "LeftLeg"); t.rl = Child(t.ru, "RightLeg");
            if (t.ll == null || t.rl == null) return null;
            // 休みの姿勢の太ももの向き（メッシュの座標）
            t.ul = (Quaternion.Inverse(t.bl) * (Quaternion.Inverse(t.lu.rotation) * (t.ll.position - t.lu.position))).normalized;
            t.ur = (Quaternion.Inverse(t.br) * (Quaternion.Inverse(t.ru.rotation) * (t.rl.position - t.ru.position))).normalized;
            t.down = Snap(t.ul + t.ur);
            t.fwd = Vector3.Cross(t.down, Snap(pr - pl));
            if (t.fwd.sqrMagnitude < 0.5f) return null;
            return t;
        }

        static float Twist(Quaternion q, Vector3 axis)
        {
            return Mathf.Abs(Mathf.DeltaAngle(0f, 2f * Mathf.Atan2(q.x * axis.x + q.y * axis.y + q.z * axis.z, q.w) * Mathf.Rad2Deg));
        }

        /// <summary>太ももの上がり（度。まっすぐ下が 0、前へ水平が 90）</summary>
        static float Lift(Item t, Vector3 d)
        {
            return Mathf.Atan2(Mathf.Abs(Vector3.Dot(d, t.fwd)), Vector3.Dot(d, t.down)) * Mathf.Rad2Deg;
        }

        void LateUpdate()
        {
            wait -= Time.unscaledDeltaTime;
            if (wait <= 0f) { wait = 0.25f; Scan(); }
            for (int i = items.Count - 1; i >= 0; i--)
            {
                var t = items[i];
                if (t.r == null || t.hip == null) { items.RemoveAt(i); continue; }
                if (!t.r.gameObject.activeInHierarchy) continue;
                float c = On ? t.r.GetBlendShapeWeight(t.floor) * 0.01f : 0f;
                if (c <= 0.001f)
                {
                    t.rise = 0f;
                    if (!t.zero) { for (int n = 0; n < w.Length; n++) t.r.SetBlendShapeWeight(t.k[n], 0f); t.zero = true; }
                    continue;
                }
                Quaternion inv = Quaternion.Inverse(t.hip.rotation * t.bh);
                float tw = (Twist(inv * (t.lu.rotation * t.bl), t.ul) + Twist(inv * (t.ru.rotation * t.br), t.ur)) * 0.5f;
                float free = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(18f, 62f, tw));
                if (free < 0.02f) t.rise = Mathf.MoveTowards(t.rise, 1f, Time.deltaTime * 4f);
                float l = Lift(t, inv * (t.ll.position - t.lu.position)), r = Lift(t, inv * (t.rl.position - t.ru.position)), mean = (l + r) * 0.5f;
                float down = c * free * (1f - t.rise), up = c * free * t.rise, gate = Mathf.Clamp01(c / Mathf.Max((mean - 12f) / 52f, 0.001f));
                float fl = Mathf.Clamp01((l - 45f) / 45f), fr = Mathf.Clamp01((r - 45f) / 45f), ul = Mathf.Clamp01((l - 45f) / 65f), ur = Mathf.Clamp01((r - 45f) / 65f);
                w[0] = down * (1f - 0.5f * (fl + fr)); w[1] = down * fl; w[2] = down * fr; w[3] = gate * (1f - free) * Mathf.Clamp01((62f - mean) / 35f);
                w[4] = up * (1f - 0.5f * (ul + ur)); w[5] = up * ul; w[6] = up * ur;
                for (int n = 0; n < w.Length; n++) t.r.SetBlendShapeWeight(t.k[n], w[n] * 100f);
                t.zero = false;
            }
        }
    }
}

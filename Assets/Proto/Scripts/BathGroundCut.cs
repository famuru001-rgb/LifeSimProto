using System.Collections.Generic;
using UnityEngine;

namespace LifeSimProto
{
    /// <summary>
    /// 湯船と岩風呂の中に見えていた芝生（島の地面）を、湯船の形だけくりぬく（2027-01-02 キャラG_ロッテ）。
    /// 島の地面は床の 4cm 下に平らに続いていて、湯船の底（床の 18〜19cm 下）より高いので、湯船の底が芝生になり、底に着けた足がうまって見えた。
    /// しくみ：湯船の形へ真下に線を当て、「地面より低い所に湯船の底がある所」だけ地面の三角形を外す（ふちは 10cm ほどの細かさ。壁・段・岩の中にかくれる）。
    /// 場面を作り直した時も、もう一度行う。Enabled = false で今までどおり（次に場面を作った時から）。
    /// </summary>
    public class BathGroundCut : MonoBehaviour
    {
        public static bool Enabled = true;
        const int Fine = 12;                 // ふちの三角形の分け方
        static readonly string[] Tubs = { "Furn_Bath_Tub", "Furn_Spa_RockTub" };
        float next; GameObject doneFor;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var go = new GameObject("BathGroundCut"); DontDestroyOnLoad(go); go.hideFlags = HideFlags.HideInHierarchy; go.AddComponent<BathGroundCut>();
        }

        void Update()
        {
            if (!Enabled || Time.unscaledTime < next) return;
            next = Time.unscaledTime + 1.5f;
            if (doneFor != null) return;
            var g = GameObject.Find("Island_Ground");
            if (g == null || LoungeWorld.Instance == null) return;
            doneFor = g;
            Cut(g);
        }

        static void Cut(GameObject ground)
        {
            var mf = ground.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null || !mf.sharedMesh.isReadable) return;
            var made = new List<GameObject>(); var cols = new List<Collider>(); var boxes = new List<Bounds>();
            foreach (var t in Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None))
            {
                if (t == null || t.sharedMesh == null || t.name.Contains("Water")) continue;
                bool tub = false;
                for (Transform p = t.transform; p != null && !tub; p = p.parent) foreach (var n in Tubs) if (p.name.Contains(n)) tub = true;
                var r = t.GetComponent<Renderer>();
                if (!tub || r == null) continue;
                var go = new GameObject("TubCut"); go.transform.SetParent(t.transform, false);
                var mc = go.AddComponent<MeshCollider>(); mc.sharedMesh = t.sharedMesh; made.Add(go); cols.Add(mc); boxes.Add(r.bounds);
            }
            if (cols.Count == 0) return;
            Physics.SyncTransforms();

            var old = mf.sharedMesh; var M = mf.transform.localToWorldMatrix;
            var V = new List<Vector3>(); var N = new List<Vector3>(); var U = new List<Vector2>(); var T = new List<Vector4>();
            old.GetVertices(V); old.GetNormals(N); old.GetUVs(0, U); old.GetTangents(T);
            bool hn = N.Count == V.Count, hu = U.Count == V.Count, ht = T.Count == V.Count;
            var tri = old.triangles; var keep = new List<int>(tri.Length);
            int cut = 0;
            for (int i = 0; i < tri.Length; i += 3)
            {
                int a = tri[i], b = tri[i + 1], c = tri[i + 2];
                Vector3 A = M.MultiplyPoint3x4(V[a]), B = M.MultiplyPoint3x4(V[b]), C = M.MultiplyPoint3x4(V[c]);
                float x0 = Mathf.Min(A.x, Mathf.Min(B.x, C.x)), x1 = Mathf.Max(A.x, Mathf.Max(B.x, C.x)), z0 = Mathf.Min(A.z, Mathf.Min(B.z, C.z)), z1 = Mathf.Max(A.z, Mathf.Max(B.z, C.z));
                bool near = false; foreach (var q in boxes) if (x1 > q.min.x && x0 < q.max.x && z1 > q.min.z && z0 < q.max.z) near = true;
                if (!near) { keep.Add(a); keep.Add(b); keep.Add(c); continue; }
                // 細かく分けて、湯船の底の上にかかる所だけ外す
                var ok = new bool[(Fine + 1) * (Fine + 1)]; bool any = false;
                for (int u = 0; u <= Fine; u++) for (int v = 0; v <= Fine - u; v++) { bool z = OverTub(cols, A + (B - A) * (u / (float)Fine) + (C - A) * (v / (float)Fine)); ok[u * (Fine + 1) + v] = z; any |= z; }
                if (!any) { keep.Add(a); keep.Add(b); keep.Add(c); continue; }
                cut++;
                var id = new int[(Fine + 1) * (Fine + 1)]; for (int k = 0; k < id.Length; k++) id[k] = -1;
                System.Func<int, int, int> at = (u, v) =>
                {
                    int k = u * (Fine + 1) + v; if (id[k] >= 0) return id[k];
                    float fu = u / (float)Fine, fv = v / (float)Fine, fw = 1f - fu - fv;
                    V.Add(V[a] * fw + V[b] * fu + V[c] * fv);
                    if (hn) N.Add((N[a] * fw + N[b] * fu + N[c] * fv).normalized);
                    if (hu) U.Add(U[a] * fw + U[b] * fu + U[c] * fv);
                    if (ht) T.Add(T[a]);
                    return id[k] = V.Count - 1;
                };
                for (int u = 0; u < Fine; u++)
                    for (int v = 0; v < Fine - u; v++)
                    {
                        if (!ok[u * (Fine + 1) + v] && !ok[(u + 1) * (Fine + 1) + v] && !ok[u * (Fine + 1) + v + 1]) { keep.Add(at(u, v)); keep.Add(at(u + 1, v)); keep.Add(at(u, v + 1)); }
                        if (u + v < Fine - 1 && !ok[(u + 1) * (Fine + 1) + v] && !ok[(u + 1) * (Fine + 1) + v + 1] && !ok[u * (Fine + 1) + v + 1]) { keep.Add(at(u + 1, v)); keep.Add(at(u + 1, v + 1)); keep.Add(at(u, v + 1)); }
                    }
            }
            foreach (var g in made) Destroy(g);
            if (cut == 0) return;
            var m = new Mesh { name = old.name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            m.SetVertices(V); if (hn) m.SetNormals(N); if (hu) m.SetUVs(0, U); if (ht) m.SetTangents(T);
            m.SetTriangles(keep, 0); m.RecalculateBounds();
            mf.sharedMesh = m;
            foreach (var mc in ground.GetComponentsInChildren<MeshCollider>(true)) if (mc.sharedMesh == old) mc.sharedMesh = m;   // 足の合わせの当たり（ProtoBody.Ground.cs）も同じ形に
            Debug.Log("湯船の中の地面をくりぬいた：湯船 " + cols.Count + "・地面の三角形 " + cut + " 枚（" + tri.Length / 3 + " → " + keep.Count / 3 + "）");
        }

        /// <summary>地面のこの点の下に、湯船の底があるか</summary>
        static bool OverTub(List<Collider> cols, Vector3 p)
        {
            foreach (var c in cols) { RaycastHit h; if (c.Raycast(new Ray(p + Vector3.up * 0.02f, Vector3.down), out h, 0.4f) && h.normal.y > 0.5f) return true; }
            return false;
        }
    }
}

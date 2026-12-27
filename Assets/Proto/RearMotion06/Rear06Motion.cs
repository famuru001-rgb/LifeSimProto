using System;
using System.IO;
using System.IO.Compression;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LifeSimProto.Rear06
{
    // The same sampler is used by the editor, the optional component and the round-trip test.
    // Everything is built below a disposable parent. No lookups in the live scene or save data.
    public sealed class Rear06Motion : IDisposable
    {
        public enum Kind { Set, Male, Female, Flow, Pool, Prop }
        public enum View { Both, Female, Male, Fluid }
        public Rear06Take Take { get; }
        public GameObject Root { get; private set; }
        public Rig[] Rigs { get; } = new Rig[2];
        public Part[] Parts { get; private set; }
        public float TimeSeconds { get; private set; }
        public int ActiveLiquidCount { get; private set; }

        readonly int rate, samples, channels;
        readonly float[] tracks, mix;
        readonly bool transient;
        readonly Matrix4x4 axis = Matrix4x4.Rotate(Quaternion.Euler(-90f, 0, 0));
        View mode = View.Both;
        bool hair = true, liquid = true, showSet = true, darkPad;
        Material projected;
        static readonly int OffsetId = Shader.PropertyToID("_AtlasOffset");
        static readonly int DarkPadId = Shader.PropertyToID("_DarkPad");
        static readonly int ShadowAId = Shader.PropertyToID("_ContactA");
        static readonly int ShadowBId = Shader.PropertyToID("_ContactB");

        GameObject NewNode(string name, Transform parent)
        {
            var go = new GameObject(name) { hideFlags = transient ? HideFlags.HideAndDontSave : HideFlags.DontSave };
            go.layer = parent.gameObject.layer;
            go.transform.SetParent(parent, false);
            return go;
        }

        public Rear06Motion(Rear06Take take, Transform parent, bool editorPreview = false)
        {
            if (!take || !take.Male || !take.Female || !parent) throw new ArgumentException("反応06 のデータが不足しています");
            Take = take;
            transient = editorPreview;
            Root = NewNode(take.name, parent);
            try
            {
                using var stream = new GZipStream(new MemoryStream(take.Surfaces, false), CompressionMode.Decompress);
                using var r = new Rear06Reader(stream);
                r.Check("S06A");
                rate = take.Fps * 2;
                samples = r.Count(10000, 2);
                if (samples != 2 * take.Frames + 1) throw new InvalidDataException("反応06 のコマ数が合いません");
                channels = r.Count(1024, 1);
                tracks = r.Floats(samples * channels);
                mix = new float[channels];
                Rigs[0] = new Rig(this, r, take.Male);
                Rigs[1] = new Rig(this, r, take.Female);
                projected = new Material(take.Materials[0]) { name = "Rear06 · マットの影", hideFlags = HideFlags.HideAndDontSave, renderQueue = 3000 };
                projected.SetFloat("_Kind",7);
                projected.SetFloat("_Depth",0);
                projected.SetFloat("_Cull",2);
                Parts = new Part[r.Count(256, 1)];
                for (int i = 0; i < Parts.Length; i++)
                {
                    Parts[i] = new Part();
                    Parts[i].Initialize(this, r);
                }
                r.Check("DONE");
                if (r.BaseStream.ReadByte() != -1) throw new InvalidDataException("反応06 末尾に余分なデータがあります");
                Sample(0);
            }
            catch { Dispose(); throw; }
        }

        public sealed class Rig
        {
            public readonly Transform[] Bones;
            public readonly Vector3[] Heads;
            public readonly Transform Head, Hips;
            public Matrix4x4 HeadDelta => Skin[headIndex];
            readonly int headIndex;
            public readonly GameObject Actor;
            public readonly AnimationClip Clip;
            readonly Matrix4x4[] bind, pose;
            readonly int[] parents;
            internal readonly Matrix4x4[] Skin;
            readonly Matrix4x4 axis;
            internal Rig(Rear06Motion owner, Rear06Reader r, AnimationClip clip)
            {
                Clip = clip;
                axis = owner.axis;
                Actor = owner.NewNode(clip.name, owner.Root.transform);
                var pivot = owner.NewNode(r.Label(), Actor.transform).transform;
                pivot.localRotation = Quaternion.Euler(-90f, 0, 0);
                int n = r.Count(512, 1);
                Bones = new Transform[n];
                Heads = new Vector3[n];
                bind = new Matrix4x4[n];
                pose = new Matrix4x4[n];
                Skin = new Matrix4x4[n];
                parents = new int[n];
                for (int i = 0; i < n; i++)
                {
                    string name = r.Label();
                    int p = parents[i] = r.Count(i - 1, -1);
                    Bones[i] = owner.NewNode(name, p < 0 ? pivot : Bones[p]).transform;
                    if (name == "Head" || name.EndsWith(":Head", StringComparison.Ordinal)) { Head = Bones[i]; headIndex = i; }
                    if (name == "Hips" || name.EndsWith(":Hips", StringComparison.Ordinal)) Hips = Bones[i];
                    bind[i] = r.Basis();
                }
                if (!Head || !Hips) throw new InvalidDataException("反応06 の頭または腰の骨がありません");
            }
            internal void Sample(float time)
            {
                Clip.SampleAnimation(Actor, time);
                for (int i = 0; i < Bones.Length; i++)
                {
                    Bones[i].GetLocalPositionAndRotation(out var p, out var q);
                    var m = Matrix4x4.TRS(p, q, Vector3.one);
                    pose[i] = (parents[i] < 0 ? axis : pose[parents[i]]) * m;
                    Heads[i] = pose[i].GetColumn(3);
                    Skin[i] = pose[i] * bind[i];
                }
            }
        }

        struct Weight { internal int vertex, bone; internal float value; }
        struct Shape { internal int channel; internal int[] index; internal Vector3[] delta; }
        public sealed class Part
        {
            public string Name { get; private set; }
            public Kind Role { get; private set; }
            public bool IsHair { get; private set; }
            public bool IsFluid => Role == Kind.Flow || Role == Kind.Pool;
            public bool Active { get; private set; }
            public Vector3[] Points { get; private set; }
            public Mesh Geometry { get; private set; }
            public MeshRenderer Display { get; private set; }
            public int[] VertexMap { get; private set; }
            public int[] UVChannels { get; private set; }
            public Vector2[] Offsets { get; private set; }
            public int[] Faces { get; private set; }
            public int FirstTick { get; private set; }
            public int StopTick { get; private set; }

            Vector3[] basis, shaped, mapped, normal, splitNormal, cache;
            Matrix4x4[] prop;
            Weight[] weights;
            Shape[] shapes;
            float[] ground;
            Rig rig;
            MaterialPropertyBlock properties;
            MeshRenderer shadow;
            bool hasUV, pad;

            internal void Initialize(Rear06Motion owner, Rear06Reader r)
            {
                Name = r.Label();
                Role = (Kind)r.Count(5);
                IsHair = r.Count(1) != 0;
                int vertices = r.Count(200000, 1);
                basis = r.Points(vertices);
                Points = new Vector3[vertices];
                normal = new Vector3[vertices];
                int count = r.Count(400000, 1);
                VertexMap = r.Indices(count, vertices);
                mapped = new Vector3[count];
                splitNormal = new Vector3[count];
                var uv = new Vector2[count];
                for (int i = 0; i < count; i++) uv[i] = new Vector2(r.ReadSingle(), r.ReadSingle());
                int groups = r.Count(64, 1);
                var palette = owner.Take.Materials;
                var mats = new Material[groups];
                var triangles = new int[groups][];
                UVChannels = new int[groups];
                Offsets = new Vector2[groups];
                int total = 0;
                for (int i = 0; i < groups; i++)
                {
                    mats[i] = palette[r.Count(palette.Length - 1)];
                    if (!mats[i]) throw new InvalidDataException("反応06 の材質がありません");
                    UVChannels[i] = r.Count(owner.channels - 2, -1);
                    hasUV |= UVChannels[i] >= 0;
                    int len = r.Count(3000000, 3);
                    if (len % 3 != 0) throw new InvalidDataException("面の数が違います");
                    triangles[i] = r.Indices(len, count);
                    total += len;
                }
                Faces = new int[total];
                int dst = 0;
                foreach (var tri in triangles)
                    foreach (int vi in tri) Faces[dst++] = VertexMap[vi];
                if (Role == Kind.Male || Role == Kind.Female)
                {
                    shaped = new Vector3[vertices];
                    rig = owner.Rigs[Role == Kind.Male ? 0 : 1];
                    ground = r.Floats(r.Count(3));
                    if (ground.Length != 0 && ground.Length != 3) throw new InvalidDataException("接地データが違います");
                    weights = new Weight[r.Count(3000000, 1)];
                    for (int i = 0; i < weights.Length; i++)
                    {
                        weights[i] = new Weight { vertex = r.Count(vertices - 1), bone = r.Count(rig.Bones.Length - 1, -1), value = r.ReadSingle() };
                    }
                    shapes = new Shape[r.Count(1024)];
                    for (int i = 0; i < shapes.Length; i++)
                    {
                        int ch = r.Count(owner.channels - 1);
                        int n = r.Count(vertices, 1);
                        shapes[i] = new Shape { channel = ch, index = r.Indices(n, vertices), delta = r.Points(n) };
                    }
                }
                else if (Role == Kind.Prop)
                {
                    prop = new Matrix4x4[owner.samples];
                    for (int i = 0; i < prop.Length; i++) prop[i] = r.Basis();
                }
                else if (IsFluid)
                {
                    FirstTick = r.Count(owner.samples - 1);
                    StopTick = r.Count(owner.samples, FirstTick + 1);
                    int n = checked(vertices * (StopTick - FirstTick));
                    if (n > 16000000) throw new InvalidDataException("液体データが大きすぎます");
                    cache = r.Points(n);
                }
                var obj = owner.NewNode(Name, owner.Root.transform);
                Geometry = new Mesh { name = Name, hideFlags = HideFlags.HideAndDontSave };
                if (count > 65535) Geometry.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                if (Role != Kind.Set) Geometry.MarkDynamic();
                Geometry.vertices = mapped;
                Geometry.uv = uv;
                Geometry.subMeshCount = groups;
                for (int i = 0; i < groups; i++) Geometry.SetTriangles(triangles[i], i, false);
                obj.AddComponent<MeshFilter>().sharedMesh = Geometry;
                Display = obj.AddComponent<MeshRenderer>();
                Display.sharedMaterials = mats;
                Display.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                Display.receiveShadows = false;
                Display.enabled = false;
                if (IsFluid)
                {
                    var projection = owner.NewNode("マットに投影",obj.transform);
                    projection.AddComponent<MeshFilter>().sharedMesh = Geometry;
                    shadow = projection.AddComponent<MeshRenderer>();
                    shadow.sharedMaterial = owner.projected;
                    shadow.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    shadow.receiveShadows = false;
                    shadow.enabled = false;
                }
                pad = Name == "Pad";
                if (hasUV || pad) properties = new MaterialPropertyBlock();
                if (Role == Kind.Set)
                {
                    Active = true;
                    Array.Copy(basis, Points, vertices);
                    Upload();
                }
            }

            void Skin(float[] values)
            {
                Array.Copy(basis, shaped, basis.Length);
                foreach (var s in shapes)
                {
                    float amount = values[s.channel];
                    if (amount == 0f) continue;
                    for (int i = 0; i < s.index.Length; i++)
                        shaped[s.index[i]] += s.delta[i] * amount;
                }
                Array.Clear(Points, 0, Points.Length);
                var matrices = rig.Skin;
                for (int i = 0; i < weights.Length; i++)
                {
                    var w = weights[i];
                    Vector3 point = shaped[w.vertex];
                    if (w.bone >= 0) point = matrices[w.bone].MultiplyPoint3x4(point);
                    Points[w.vertex] += point * w.value;
                }
                // Source geometry nodes compress the very last millimetres above the pad.
                if (ground.Length != 0)
                {
                    float floor = ground[0], offset = ground[1], scale = ground[2];
                    for (int i = 0; i < Points.Length; i++)
                    {
                        float y = Points[i].y;
                        Points[i].y = Mathf.Max(floor, Mathf.Min(y, (y - offset) * scale));
                    }
                }
            }
            internal void Sample(int a, int b, float t, float[] values, float[] tracks, int slot)
            {
                if (Role == Kind.Set) return;
                Active = !IsFluid || (a >= FirstTick && a < StopTick);
                if (!Active) return;
                if (IsFluid)
                {
                    int start = (a - FirstTick) * Points.Length;
                    int next = (Mathf.Min(b, StopTick - 1) - FirstTick) * Points.Length;
                    for (int i = 0; i < Points.Length; i++)
                        Points[i] = Vector3.LerpUnclamped(cache[start + i], cache[next + i], t);
                }
                else if (Role == Kind.Prop)
                {
                    Matrix4x4 m = prop[a];
                    if (t > 0)
                        for (int i = 0; i < 12; i++) m[i % 3,i / 3] = Mathf.LerpUnclamped(m[i % 3,i / 3], prop[b][i % 3,i / 3], t);
                    for (int i = 0; i < Points.Length; i++) Points[i] = m.MultiplyPoint3x4(basis[i]);
                }
                else Skin(values);
                // Face atlas switches are discrete. Interpolating UV offsets would reveal adjacent expressions.
                if (hasUV)
                    for (int i = 0; i < UVChannels.Length; i++)
                    {
                        int ch = UVChannels[i];
                        if (ch < 0) continue;
                        var uv = new Vector2(tracks[slot + ch], tracks[slot + ch + 1]);
                        Offsets[i] = uv;
                        properties.SetVector(OffsetId, new Vector4(uv.x, uv.y, 0f, 0f));
                        Display.SetPropertyBlock(properties, i);
                    }
                Upload();
            }

            // Accumulate on unsplit vertices so a texture seam does not create a lighting seam.
            void Upload()
            {
                Array.Clear(normal, 0, normal.Length);
                var v = Points;
                for (int f = 0; f < Faces.Length; f += 3)
                {
                    int a = Faces[f], b = Faces[f + 1], c = Faces[f + 2];
                    var n = Vector3.Cross(v[b] - v[a], v[c] - v[a]);
                    normal[a] += n;
                    normal[b] += n;
                    normal[c] += n;
                }
                // Very small menisci fall below Vector3.normalized's default tolerance.
                for (int i = 0; i < normal.Length; i++)
                {
                    float d = normal[i].sqrMagnitude;
                    normal[i] = d > 1e-28f ? normal[i] * (1f / Mathf.Sqrt(d)) : Vector3.up;
                }
                for (int i = 0; i < mapped.Length; i++)
                {
                    int j = VertexMap[i];
                    mapped[i] = v[j];
                    splitNormal[i] = normal[j];
                }
                Geometry.SetVertices(mapped);
                Geometry.SetNormals(splitNormal);
                Geometry.RecalculateBounds();
            }
            internal void SetVisible(Rear06Motion owner)
            {
                var mode = owner.mode;
                bool visible = Role == Kind.Set ? owner.showSet && (mode == View.Both || mode == View.Fluid)
                    : IsFluid ? owner.liquid && (mode == View.Both || mode == View.Fluid)
                    : mode == View.Both || (Role == Kind.Female ? mode == View.Female : mode == View.Male);
                Display.enabled = Active && visible && (owner.hair || !IsHair);
                if (shadow) shadow.enabled = Display.enabled && owner.showSet;
                if (pad)
                {
                    properties.SetFloat(DarkPadId, mode == View.Fluid ? (owner.darkPad ? 1f : -1f) : 0f);
                    properties.SetVector(ShadowAId, owner.Rigs[0].Hips.localToWorldMatrix.GetColumn(3));
                    properties.SetVector(ShadowBId, owner.Rigs[1].Hips.localToWorldMatrix.GetColumn(3));
                    Display.SetPropertyBlock(properties);
                }
            }
        }

        public void SetView(View view = View.Both, bool includeHair = true, bool includeLiquid = true, bool includeSet = true, bool dark = false)
        {
            mode = view;
            hair = includeHair;
            liquid = includeLiquid;
            showSet = includeSet;
            darkPad = dark;
            foreach (var p in Parts) p.SetVisible(this);
        }

        // Public time is in seconds, with t=0 corresponding to Blender frame 1.
        public void Sample(float seconds)
        {
            if (!Root) throw new ObjectDisposedException(nameof(Rear06Motion));
            if (float.IsNaN(seconds) || float.IsInfinity(seconds)) throw new ArgumentOutOfRangeException(nameof(seconds));
            TimeSeconds = Mathf.Clamp(seconds, 0, Take.Duration);
            float tick = TimeSeconds * rate;
            float nearest = Mathf.Round(tick);
            if (Mathf.Abs(nearest - tick) < .0005f) tick = nearest;
            int a = Mathf.Clamp((int)tick, 0, samples - 1);
            int b = Mathf.Min(a + 1, samples - 1);
            float t = tick - a;
            int slot = a * channels;
            int next = b * channels;
            for (int i = 0; i < channels; i++)
                mix[i] = Mathf.LerpUnclamped(tracks[slot + i], tracks[next + i], t);
            foreach (var rig in Rigs) rig.Sample(TimeSeconds);
            ActiveLiquidCount = 0;
            foreach (var p in Parts)
            {
                p.Sample(a, b, t, mix, tracks, slot);
                p.SetVisible(this);
                if (p.IsFluid && p.Active) ActiveLiquidCount++;
            }
        }
        static void Release(Object obj)
        {
            if (!obj) return;
            if (Application.isPlaying) Object.Destroy(obj);
            else Object.DestroyImmediate(obj);
        }
        public void Dispose()
        {
            if (Root) Root.SetActive(false);
            if (Parts != null)
            {
                foreach (var p in Parts) if (p != null) Release(p.Geometry);
                Parts = null;
            }
            Release(projected);
            projected = null;
            Release(Root);
            Root = null;
        }
    }
}

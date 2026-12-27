using System;
using System.IO;
using System.Text;
using UnityEngine;

namespace LifeSimProto.Rear06
{
    // A pair is one timeline. The two generic clips can also drive the respective Char*.fbx roots.
    [PreferBinarySerialization]
    public sealed class Rear06Take : ScriptableObject
    {
        [SerializeField] string actorId;
        [SerializeField] int frames, fps, releaseFrame;
        [SerializeField] float amountMl;
        [SerializeField] AnimationClip male, female;
        [SerializeField, HideInInspector] Material[] materials;
        [SerializeField, HideInInspector] byte[] surfaces;

        public string ActorId => actorId;
        public int Frames => frames;
        public int Fps => fps;
        public int ReleaseFrame => releaseFrame;
        public float AmountMl => amountMl;
        public float Duration => (float)frames / fps;
        public AnimationClip Male => male;
        public AnimationClip Female => female;
        internal Material[] Materials => materials;
        internal byte[] Surfaces => surfaces;

#if UNITY_EDITOR
        public void Configure(string id, int frameCount, int rate, int release, float ml,
            AnimationClip first, AnimationClip second, Material[] palette, byte[] data)
        {
            actorId = id;
            frames = frameCount;
            fps = rate;
            releaseFrame = release;
            amountMl = ml;
            male = first;
            female = second;
            materials = palette;
            surfaces = data;
        }
#endif
    }

    // All counts are bounded before allocating native objects or arrays.
    public sealed class Rear06Reader : BinaryReader
    {
        public Rear06Reader(Stream stream) : base(stream, Encoding.UTF8) { }
        public int Count(int max, int min = 0)
        {
            int n = ReadInt32();
            if (n < min || n > max) throw new InvalidDataException($"反応06 の範囲外の値 {n} ({min}–{max})");
            return n;
        }
        public void Check(string code)
        {
            if (Encoding.ASCII.GetString(ReadBytes(code.Length)) != code)
                throw new InvalidDataException("反応06 の形式が違います " + code);
        }
        public byte[] Block(int limit)
        {
            int n = Count(limit);
            byte[] a = ReadBytes(n);
            if (a.Length != n) throw new EndOfStreamException();
            return a;
        }
        public string Label() => Encoding.UTF8.GetString(Block(4096));
        public Vector3 V3() => new Vector3(ReadSingle(), ReadSingle(), ReadSingle());
        public int[] Indices(int n, int size)
        {
            var a = new int[n];
            for (int i = 0; i < n; i++) a[i] = Count(size - 1);
            return a;
        }
        public float[] Floats(int n)
        {
            var values = new float[n];
            int bytes = checked(n * sizeof(float));
            byte[] data = ReadBytes(bytes);
            if (data.Length != bytes) throw new EndOfStreamException();
            Buffer.BlockCopy(data, 0, values, 0, bytes);
            return values;
        }
        public Vector3[] Points(int n)
        {
            var points = new Vector3[n];
            var f = Floats(checked(n * 3));
            for (int i = 0, k = 0; i < n; i++, k += 3)
                points[i] = new Vector3(f[k], f[k + 1], f[k + 2]);
            return points;
        }
        public Matrix4x4 Basis()
        {
            var b = Matrix4x4.identity;
            for (int i = 0; i < 3; i++)
                for (int j = 0; j < 4; j++) b[i,j] = ReadSingle();
            return b;
        }
    }
}

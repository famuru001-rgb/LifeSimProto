using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using LifeSimProto.Rear06;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;

namespace LifeSimProto.EditorTools
{
    [ScriptedImporter(1, "rear06")]
    public sealed class Rear06Importer : ScriptedImporter
    {
        const string ShaderPath = "Assets/Proto/RearMotion06/Rear06Surface.shader";

        static Material[] Palette(Rear06Reader r, AssetImportContext ctx)
        {
            ctx.DependsOnArtifact(ShaderPath);
            Shader shader = AssetDatabase.LoadAssetAtPath<Shader>(ShaderPath);
            if (!shader) throw new InvalidDataException("反応06 のシェーダーがありません " + ShaderPath);
            var palette = new Material[r.Count(128, 1)];
            for (int i = 0; i < palette.Length; i++)
            {
                string name = r.Label();
                Vector3 tint = r.V3();
                int mode = r.Count(6);
                byte[] image = r.Block(32 * 1024 * 1024);
                var mat = palette[i] = new Material(shader) { name = name };
                mat.SetVector("_Tint", new Vector4(tint.x,tint.y,tint.z,1));
                mat.SetFloat("_Kind", mode);
                if (image.Length > 0)
                {
                    var tex = new Texture2D(2, 2, TextureFormat.RGBA32, true, false)
                    {
                        name = name + "_Base", wrapMode = TextureWrapMode.Repeat,
                        filterMode = FilterMode.Trilinear, anisoLevel = 4
                    };
                    if (!tex.LoadImage(image, true)) throw new InvalidDataException("画像を読めません " + name);
                    ctx.AddObjectToAsset("texture-" + name, tex);
                    mat.mainTexture = tex;
                }
                ctx.AddObjectToAsset("material-" + name, mat);
            }
            return palette;
        }

        static void Track(Rear06Reader r, int samples, int rate, string path, bool rotation,
                          List<EditorCurveBinding> bindings, List<AnimationCurve> curves)
        {
            int n = r.Count(samples, 1), dim = rotation ? 4 : 3;
            if (n != 1 && n != samples) throw new InvalidDataException("反応06 の骨のコマ数が違います");
            var values = r.Floats(n * dim);
            for (int i = 0; i < dim; i++)
            {
                string field = (rotation ? "m_LocalRotation." : "m_LocalPosition.") + "xyzw"[i];
                bindings.Add(EditorCurveBinding.FloatCurve(path, typeof(Transform), field));
                var keys = new Keyframe[n];
                for (int j = 0, k = i; j < n; j++, k += dim)
                {
                    float value = values[k];
                    if (float.IsNaN(value) || float.IsInfinity(value)) throw new InvalidDataException("骨の値が無効です");
                    keys[j] = new Keyframe((float)j / rate, value,
                        j == 0 ? 0 : (value - values[k-dim]) * rate,
                        j == n-1 ? 0 : (values[k+dim] - value) * rate);
                }
                curves.Add(new AnimationCurve(keys));
            }
        }

        static AnimationClip ReadClip(Rear06Reader r, int frames, int fps, string name)
        {
            string rig = r.Label();
            int bones = r.Count(512, 1);
            var clip = new AnimationClip { name = name, frameRate = fps, wrapMode = WrapMode.ClampForever };
            var bindings = new List<EditorCurveBinding>();
            var curves = new List<AnimationCurve>();
            for (int i = 0; i < bones; i++)
            {
                string path = r.Label();
                if (!path.StartsWith(rig + "/", StringComparison.Ordinal)) throw new InvalidDataException("別の骨格が含まれています");
                Track(r, 2*frames + 1, 2*fps, path, false, bindings, curves);
                Track(r, 2*frames + 1, 2*fps, path, true, bindings, curves);
            }
            AnimationUtility.SetEditorCurves(clip, bindings.ToArray(), curves.ToArray());
            clip.EnsureQuaternionContinuity();
            var settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = false;
            AnimationUtility.SetAnimationClipSettings(clip, settings);
            return clip;
        }

        public override void OnImportAsset(AssetImportContext ctx)
        {
            using var stream = new GZipStream(File.OpenRead(ctx.assetPath), CompressionMode.Decompress);
            using var r = new Rear06Reader(stream);
            r.Check("R06A");
            int fps = r.Count(40, 40);
            int frames = r.Count(1370, 1370);
            int release = r.Count(frames, 1);
            string actor = r.Label();
            float ml = r.ReadSingle();
            var materials = Palette(r, ctx);
            string stem = Path.GetFileNameWithoutExtension(ctx.assetPath);
            var male = ReadClip(r, frames, fps, stem + "_F");
            var female = ReadClip(r, frames, fps, stem + "_" + actor);
            byte[] data = r.Block(128 * 1024 * 1024);
            r.Check("DONE");
            if (r.BaseStream.ReadByte() != -1) throw new InvalidDataException("反応06 ファイル末尾が違います");
            ctx.AddObjectToAsset("male", male);
            ctx.AddObjectToAsset("female", female);
            var main = ScriptableObject.CreateInstance<Rear06Take>();
            main.name = stem;
            main.Configure(actor, frames, fps, release, ml, male, female, materials, data);
            ctx.AddObjectToAsset("take", main);
            ctx.SetMainObject(main);
        }
    }
}

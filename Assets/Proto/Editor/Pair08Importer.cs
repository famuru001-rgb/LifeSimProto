using System;
using System.IO;
using System.Text;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;

namespace LifeSimProto.EditorTools
{
    // リアと篤 M01〜M04・姿勢移行07。各モデルのルートからの相対パスを使い、30 fps の姿勢を保持する。
    [ScriptedImporter(1, "pair08")]
    public sealed class Pair08Importer : ScriptedImporter
    {
        static string ReadName(BinaryReader input)
        {
            int n = input.ReadInt32();
            if (n < 1 || n > 4096) throw new InvalidDataException("Invalid name length");
            return Encoding.UTF8.GetString(input.ReadBytes(n));
        }

        static void Track(BinaryReader input, int frames, string path, bool rotation,
                          List<EditorCurveBinding> bindings, List<AnimationCurve> curves)
        {
            int n = input.ReadInt32(), dim = rotation ? 4 : 3;
            if (n != 1 && n != frames) throw new InvalidDataException("Invalid sample count");
            float[,] values = new float[n,dim];
            for (int k = 0; k < n; k++)
                for (int i = 0; i < dim; i++)
                {
                    float value = input.ReadSingle();
                    if (float.IsNaN(value) || float.IsInfinity(value)) throw new InvalidDataException("Non-finite sample");
                    values[k,i] = value;
                }
            for (int i = 0; i < dim; i++)
            {
                string field = (rotation ? "m_LocalRotation." : "m_LocalPosition.") + "xyzw"[i];
                bindings.Add(EditorCurveBinding.FloatCurve(path, typeof(Transform), field));
                Keyframe[] keys = new Keyframe[n];
                for (int k = 0; k < n; k++)
                {
                    float v = values[k,i];
                    keys[k] = new Keyframe(k / 30f, v,
                        k == 0 ? 0f : (v - values[k-1,i]) * 30f,
                        k == n-1 ? 0f : (values[k+1,i] - v) * 30f);
                }
                curves.Add(new AnimationCurve(keys));
            }
        }

        public override void OnImportAsset(AssetImportContext ctx)
        {
            string stem = Path.GetFileNameWithoutExtension(ctx.assetPath);
            using var input = new BinaryReader(File.OpenRead(ctx.assetPath));
            if (Encoding.ASCII.GetString(input.ReadBytes(4)) != "PM08" || input.ReadInt32() != 30)
                throw new InvalidDataException("Expected PM08 at 30 fps");
            int count = input.ReadInt32();
            if (count != 2) throw new InvalidDataException("Invalid clip count");
            var index = new StringBuilder("リアと篤 M01〜M04・姿勢移行07　30 fps\nLifeSim → 正常位 → リアと篤 M01〜M04・姿勢移行07 を再生\n\n");
            for (int i = 0; i < count; i++)
            {
                string name = ReadName(input);
                int frames = input.ReadInt32(), boneCount = input.ReadInt32();
                if ((frames != 121 && frames != 505) || boneCount < 1 || boneCount > 150)
                    throw new InvalidDataException("Invalid rig or duration");
                var clip = new AnimationClip { name = stem + "_" + name, frameRate = 30 };
                var bindings = new List<EditorCurveBinding>();
                var curves = new List<AnimationCurve>();
                for (int j = 0; j < boneCount; j++)
                {
                    string path = ReadName(input);
                    Track(input, frames, path, false, bindings, curves);
                    Track(input, frames, path, true, bindings, curves);
                }
                AnimationUtility.SetEditorCurves(clip, bindings.ToArray(), curves.ToArray());
                clip.EnsureQuaternionContinuity();
                var settings = AnimationUtility.GetAnimationClipSettings(clip);
                settings.loopTime = true;
                AnimationUtility.SetAnimationClipSettings(clip, settings);
                ctx.AddObjectToAsset(name, clip);
                index.AppendLine(clip.name);
            }
            if (input.BaseStream.Position != input.BaseStream.Length) throw new InvalidDataException("Unexpected trailing data");
            var main = new TextAsset(index.ToString()) { name = stem };
            ctx.AddObjectToAsset("index", main);
            ctx.SetMainObject(main);
        }
    }
}

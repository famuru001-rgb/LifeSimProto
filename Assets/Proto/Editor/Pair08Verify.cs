using System;
using System.Linq;
using System.IO;
using System.Text;
using System.Globalization;
using UnityEngine;
using UnityEditor;
using Object = UnityEngine.Object;

namespace LifeSimProto.EditorTools
{
    // 取り込み時だけ実行。固有の作業札と照合用データが必要。
    internal static class Pair08Verify
    {
        static string Home => Path.GetFullPath(Path.Combine(Application.dataPath,
            "../../../連携/受け渡し/モーション/正常位_Unity08"));
        static bool Allowed()
        {
            var flag=Path.Combine(Application.dataPath,"../Logs/作業中.txt");
            return !EditorApplication.isPlayingOrWillChangePlaymode && !EditorApplication.isCompiling
                && File.Exists(flag) && File.ReadAllText(flag).Contains("作業：リアと篤 M01〜M04・姿勢移行07 Unity取り込み08");
        }
        [InitializeOnLoadMethod]
        static void Init() => EditorApplication.update+=WhenReady;
        static void WhenReady()
        {
            if(EditorApplication.isUpdating || EditorApplication.isCompiling) return;
            EditorApplication.update-=WhenReady;
            Start();
        }

        [MenuItem("LifeSim/正常位/検査/リアと篤 取込照合",true)]
        static bool Ready() => Allowed() && File.Exists(Path.Combine(Home,"work/expected.tsv"));
        [MenuItem("LifeSim/正常位/検査/リアと篤 取込照合")]
        static void Start()
        {
            if(!Ready())return;
            Debug.Log("Pair08 verification started");
            var dir=Path.Combine(Home,"Unity確認");
            if(Directory.Exists(dir))return;
            Directory.CreateDirectory(dir);
            var result=new StringBuilder();
            try
            {
                using(var p=new Pair08Player())
                {
                    var truth=File.ReadLines(Path.Combine(Home,"work/expected.tsv")).Select(x=>x.Split('\t')).ToLookup(x=>x[0]);
                    string[] labels={"Hips","Head","LeftHand","RightHand","LeftFoot","RightFoot"};
                    int samples=0,points=0,missing=0;
                    float joint=0,surface=0;
                    for(int i=0;i<5;i++)
                    {
                        string stem=Pair08Player.Key(i);
                        int length=Pair08Player.Length(i);
                        var stage=p.Sample(i,0);
                        foreach(var clip in new[]{p.man[i],p.woman[i]})
                        {
                            var root=(clip==p.man[i]?stage.man:stage.woman).transform;
                            if(!clip.isLooping||clip.frameRate!=30||Math.Abs(clip.length-length/30f)>.0001f)
                                throw new InvalidDataException(clip.name);
                            var paths=AnimationUtility.GetCurveBindings(clip).Select(b=>b.path).Distinct().ToArray();
                            missing+=paths.Count(x=>!root.Find(x));
                            var bones=labels.Select(x=>root.GetComponentsInChildren<Transform>(true).First(b=>b.name=="mixamorig:"+x)).ToArray();
                            if(truth[clip.name].Count()!=length+1)throw new InvalidDataException(clip.name);
                            foreach(var row in truth[clip.name])
                            {
                                clip.SampleAnimation(root.gameObject,int.Parse(row[1])/30f);
                                for(int j=0;j<6;j++)
                                {
                                    float Read(int a)=>float.Parse(row[j*3+2+a],CultureInfo.InvariantCulture);
                                    var expected=new Vector3(Read(0),Read(1),Read(2));
                                    var got=root.InverseTransformPoint(bones[j].position);
                                    float d=Vector3.Distance(got,expected)*1000;
                                    if(float.IsNaN(d))throw new InvalidDataException(clip.name);
                                    joint=Mathf.Max(joint,d);
                                }
                                samples++;
                            }
                            result.AppendLine($"{clip.name} paths={paths.Length} length={clip.length}");
                        }
                        using var r=Pair07Surface.Open(Path.Combine(Home,"work/fit",stem+".ref"));
                        float worst=0;string where="";int tick=0;
                        for(int k=0;k<=length;k++)
                        {
                            stage=p.Sample(i,k);
                            float mm=0;string part="";
                            stage.surface.Compare(r,ref points,ref mm,ref part);
                            if(mm>worst){ worst=mm;where=part;tick=k; }
                        }
                        if(r.BaseStream.ReadByte()!=-1)throw new InvalidDataException(stem);
                        surface=Mathf.Max(worst,surface);
                        result.AppendLine($"FIT {stem} frames={length+1} maximumMM={worst} at={tick+1} {where}");
                    }
                    result.AppendLine($"RESULT samples={samples} missing={missing} points={points} jointMM={joint} surfaceMM={surface}");
                    if(missing!=0 || joint>.1f || surface>.1f)throw new Exception("Check fit");
                }
                File.WriteAllText(Path.Combine(dir,"verify.txt"),result.ToString());
                Film(dir);
            }
            catch(Exception e) {File.WriteAllText(Path.Combine(dir,"error.txt"),result.ToString()+e);}
        }
        static void Film(string dir)
        {
            string path=Path.Combine(dir,"film");
            Directory.CreateDirectory(path);
            var p=new Pair08Player();
            int k=0;
            void Stop()
            {
                EditorApplication.update-=Next;
                AssemblyReloadEvents.beforeAssemblyReload-=Stop;
                p.Dispose();
            }
            void Next()
            {
                try
                {
                    if(!Allowed()){Stop();return;}
                    var s=p.Sample(5,k);
                    Pair08Player.Aim(s,114.5f,26.5f,1,1.6f);
                    s.preview.BeginStaticPreview(new Rect(0,0,960,600));
                    s.preview.Render(true);
                    var shot=s.preview.EndStaticPreview();
                    try {File.WriteAllBytes(Path.Combine(path,$"{k:D4}.png"),shot.EncodeToPNG());}
                    finally {Object.DestroyImmediate(shot);}
                    if(++k==984){Stop();CheckWindow(dir);}
                }
                catch(Exception e){Stop();File.WriteAllText(Path.Combine(dir,"error.txt"),e.ToString());}
            }
            AssemblyReloadEvents.beforeAssemblyReload+=Stop;
            EditorApplication.update+=Next;
        }
        static void CheckWindow(string dir)
        {
            double t=EditorApplication.timeSinceStartup;
            int shots=0;
            void Done(){Pair08Window.Rendered-=Capture;EditorApplication.update-=Timeout;}
            void Timeout(){if(!Allowed() || EditorApplication.timeSinceStartup-t>20)Done();}
            void Capture(Texture image,float frame)
            {
                if(!Allowed()){Done();return;}
                if(shots>0 && EditorApplication.timeSinceStartup-t<1.1)return;
                if(!(image is RenderTexture target))return;
                var prev=RenderTexture.active;
                var tex=new Texture2D(target.width,target.height,TextureFormat.RGB24,false);
                try
                {
                    RenderTexture.active=target;
                    tex.ReadPixels(new Rect(0,0,target.width,target.height),0,0);
                    tex.Apply();
                    File.WriteAllBytes(Path.Combine(dir,$"window_{shots}_{(int)frame}.png"),tex.EncodeToPNG());
                    t=EditorApplication.timeSinceStartup;
                    if(++shots==2)Done();
                }
                finally {RenderTexture.active=prev;Object.DestroyImmediate(tex);}
            }
            Pair08Window.Rendered+=Capture;
            EditorApplication.update+=Timeout;
            EditorApplication.ExecuteMenuItem(Pair08Window.Menu);
        }
    }
}

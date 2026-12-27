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
    internal static class Pair09Verify
    {
        static string Home => Path.GetFullPath(Path.Combine(Application.dataPath,
            "../../../連携/受け渡し/モーション/正常位_Unity09"));
        static bool Allowed()
        {
            var flag=Path.Combine(Application.dataPath,"../Logs/作業中.txt");
            return !EditorApplication.isPlayingOrWillChangePlaymode && !EditorApplication.isCompiling
                && File.Exists(flag) && File.ReadAllText(flag).Contains("作業：体型対応09 M01〜M04・姿勢移行07");
        }
        [InitializeOnLoadMethod]
        static void Init() => EditorApplication.update+=WhenReady;
        static void WhenReady()
        {
            if(EditorApplication.isUpdating || EditorApplication.isCompiling) return;
            EditorApplication.update-=WhenReady;
            Start();
        }

        [MenuItem("LifeSim/正常位/検査/体型別 取込照合",true)]
        static bool Ready() => Allowed() && File.Exists(Path.Combine(Home,"work/expected.tsv"));
        [MenuItem("LifeSim/正常位/検査/体型別 取込照合")]
        static void Start()
        {
            if(!Ready())return;
            Debug.Log("Pair09 verification started");
            var dir=Path.Combine(Home,"Unity確認");
            if(Directory.Exists(dir))
            {
                if(!File.Exists(Path.Combine(dir,"verify.txt")))return;
                for(int i=1;i<=3;i++)
                {
                    string folder=Path.Combine(dir,"film"+Pair07Stage.Ids[i]);
                    if(!Directory.Exists(folder)){Film(dir,i);return;}
                }
                if(Directory.GetFiles(dir,"window*.png").Length==0)CheckWindow(dir);
                return;
            }
            Directory.CreateDirectory(dir);
            var result=new StringBuilder();
            try
            {
                for(int who=1;who<=3;who++)
                using(var p=new Pair09Player(who))
                {
                    var truth=File.ReadLines(Path.Combine(Home,"work/expected.tsv")).Select(x=>x.Split('\t')).ToLookup(x=>x[0]);
                    string[] labels={"Hips","Head","LeftHand","RightHand","LeftFoot","RightFoot"};
                    int samples=0,points=0,missing=0;
                    float joint=0,surface=0;
                    for(int i=0;i<5;i++)
                    {
                        string stem=p.Key(i);
                        int length=Pair09Player.Length(i);
                        var stage=p.Sample(i,0);
                        if(i>0)
                        {
                            char id=Pair07Stage.Ids[who];
                            var old=Pair07Stage.Load(id,i);
                            string key=Pair07Stage.Stem(id,i);
                            int leg=i==3?0:1;
                            using var prior=new Pair07Stage(id);
                            prior.Sample(old[key+"_M_"+leg],old[key+"_F_"+leg+"_1_2"],86/30f);
                            p.Aim(prior,114.5f,26.5f,1,1.6f);
                            prior.preview.BeginStaticPreview(new Rect(0,0,960,600));
                            prior.preview.Render(true);
                            var img=prior.preview.EndStaticPreview();
                            File.WriteAllBytes(Path.Combine(dir,"old"+id+i+".png"),img.EncodeToPNG());
                            Object.DestroyImmediate(img);
                        }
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
                Film(dir,1);
            }
            catch(Exception e) {File.WriteAllText(Path.Combine(dir,"error.txt"),result.ToString()+e);}
        }
        static void Film(string dir,int who)
        {
            string path=Path.Combine(dir,"film"+Pair07Stage.Ids[who]);
            Directory.CreateDirectory(path);
            var p=new Pair09Player(who);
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
                    p.Aim(s,114.5f,26.5f,1,1.6f);
                    s.preview.BeginStaticPreview(new Rect(0,0,960,600));
                    s.preview.Render(true);
                    var shot=s.preview.EndStaticPreview();
                    try {File.WriteAllBytes(Path.Combine(path,$"{k:D4}.png"),shot.EncodeToPNG());}
                    finally {Object.DestroyImmediate(shot);}
                    if(++k==984)
                    {
                        Stop();
                        if(who==3)CheckWindow(dir);
                        else if(Allowed()) Film(dir,who+1);
                    }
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
            var sequence=new[]{1,2,3,0,1};
            Pair09Window window=null;
            void Done(){Pair09Window.Rendered-=Capture;EditorApplication.update-=Timeout;}
            void Timeout(){if(!Allowed() || EditorApplication.timeSinceStartup-t>20)Done();}
            void Capture(Texture image,float frame)
            {
                if(!Allowed()){Done();return;}
                if(!window)return;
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
                    if(++shots==sequence.Length)Done();
                    else window.SelectPerson(sequence[shots]);
                }
                finally {RenderTexture.active=prev;Object.DestroyImmediate(tex);}
            }
            Pair09Window.Rendered+=Capture;
            EditorApplication.update+=Timeout;
            EditorApplication.ExecuteMenuItem(Pair09Window.Menu);
            window=EditorWindow.GetWindow<Pair09Window>();
            window.SelectPerson(sequence[0]);
        }
    }
}

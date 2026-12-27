using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;
namespace LifeSimProto.EditorTools
{
    internal static class Pair10Verify
    {
        static string home=>Path.GetFullPath(Path.Combine(Application.dataPath,"../../../連携/受け渡し/モーション/正常位_Unity10"));
        static bool Allow()
        {
            string f=Path.Combine(Application.dataPath,"../Logs/作業中.txt");
            return File.Exists(f)&&File.ReadAllText(f).Contains("作業：体型自動調整10 M01〜M04・姿勢移行07")&&!EditorApplication.isPlayingOrWillChangePlaymode;
        }
        [InitializeOnLoadMethod]
        static void Init()=>EditorApplication.update+=Start;
        static void Window(string dir)
        {
            if(!EditorApplication.ExecuteMenuItem(Pair10Window.Menu))return;
            var w=EditorWindow.GetWindow<Pair10Window>();
            var ids=new[]{"AE","C","I","I","AE"};int index=0;
            double t=EditorApplication.timeSinceStartup;
            void Set()
            {
                t=EditorApplication.timeSinceStartup;
                if(index==2)w.SelectModel(Pair10Fit.Asset("I"),107,109,112);
                else w.SelectModel(Pair10Fit.Asset(ids[index]));
            }
            void End(){EditorApplication.update-=Tick;Pair10Window.Rendered-=Record;}
            void Tick(){if(!Allow()||!w||EditorApplication.timeSinceStartup-t>20)End();}
            void Record(Texture texture,float f)
            {
                if(EditorApplication.timeSinceStartup-t<1.3||!(texture is RenderTexture rt))return;
                var prev=RenderTexture.active;
                var img=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);
                try
                {
                    RenderTexture.active=rt;img.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);img.Apply();
                    File.WriteAllBytes(Path.Combine(dir,$"view{index}_{ids[index]}_{(int)f}.png"),img.EncodeToPNG());
                }
                finally{RenderTexture.active=prev;Object.DestroyImmediate(img);}
                if(++index==ids.Length)End();else Set();
            }
            Pair10Window.Rendered+=Record;EditorApplication.update+=Tick;Set();
        }
        static void Start()
        {
            if(EditorApplication.isUpdating||EditorApplication.isCompiling)return;
            EditorApplication.update-=Start;
            if(!Allow())return;
            string request=Path.Combine(home,"work/request.txt");
            if(!File.Exists(request))return;
            string[] cfg=File.ReadAllLines(request);
            if(!int.TryParse(cfg[0],out int rev))return;
            string dir=Path.Combine(home,"test"+rev);
            if(Directory.Exists(dir))return;
            Directory.CreateDirectory(dir);
            var info=new StringBuilder();
            foreach(var id in new[]{"I","Q","L","M","C","AE","H","R","K","J"})
            {
                try
                {
                    var a=new Pair10Fit.Profile(Pair10Fit.Asset(id));
                    info.AppendLine($"{id} {a.height:F3} {a.leg:F3} {a.thigh:F3} {a.width:F3} {a.back:F3} {a.body.name}");
                }
                catch(Exception e){info.AppendLine(id+e.Message);}
            }
            File.WriteAllText(Path.Combine(dir,"profiles.txt"),info.ToString());
            int who=1,k=0;
            Pair10Player p=null;
            BinaryWriter log=null;
            StreamWriter metrics=null;
            int[] frames=null;
            string path=null;
            bool solve=true,film=false;
            void Close()
            {
                p?.Dispose();p=null;log?.Dispose();log=null;metrics?.Dispose();metrics=null;
            }
            void End(){EditorApplication.update-=Tick;AssemblyReloadEvents.beforeAssemblyReload-=End;Close();}
            void Tick()
            {
                try
                {
                    if(!Allow()){End();return;}
                    if(who>=cfg.Length)
                    {
                        End();
                        File.WriteAllText(Path.Combine(dir,"done.txt"),"OK");
                        if(cfg.Any(line=>line.Contains("film")||line.Contains("grip")))Window(dir);
                        return;
                    }
                    if(p==null)
                    {
                        var item=cfg[who].Split(' ');
                        path=Path.Combine(dir,item[0]);Directory.CreateDirectory(path);
                        float Param(int i)=>float.Parse(item[i],System.Globalization.CultureInfo.InvariantCulture);
                        p=new Pair10Player(Pair10Fit.Asset(item[1]),Param(2),Param(3),Param(4));
                        solve=item[5]!="off";film=item[5]=="film";
                        int step=int.Parse(item[6]);
                        frames=step==0?new[]{0,86,142,205,320,385,458,524,565,593,633,698,771,880,960}:
                            Enumerable.Range(0,984).Where(j=>j%step==0).ToArray();
                        if(item[5]=="grip")frames=Enumerable.Range(340,186).Where(j=>j%step==0).ToArray();
                        k=0;
                        metrics=new StreamWriter(Path.Combine(path,"measure.csv"));
                        metrics.AutoFlush=true;
                        if(!p.exact){p.Sample(5,0);File.WriteAllText(Path.Combine(path,"matched.txt"),p.current.Matched.ToString());}
                        metrics.WriteLine("frame,footL,footR,hip,reach,push,thigh,shin,anchor");
                        if(!p.exact)
                        {
                            p.Sample(5,0);
                            log=new BinaryWriter(File.Create(Path.Combine(path,"mesh.bin")));
                            var f=p.current;
                            int[] tri=f.man.triangles;
                            log.Write(f.men.Count);log.Write(f.Output.vertexCount);
                            foreach(var a in new[]{tri,f.Output.triangles,f.Output==f.body.mesh?f.body.region:new int[f.Output.vertexCount]})
                            {log.Write(a.Length);foreach(int n in a)log.Write(n);}
                        }
                    }
                    int frame=frames[k];
                    var stage=p.Sample(5,frame,true,true,solve);
                    if(!p.exact)
                    {
                        var f=p.current;
                        Vector3 Pos(string name)=>f.rig[name].pos;
                        float Len(string a,string b)=>Vector3.Distance(Pos(a),Pos(b));
                        metrics.WriteLine($"{frame},{f.body.Low(1):F6},{f.body.Low(2):F6},{f.body.Low(3):F6},{f.reach:F6},{f.correction:F6},{Len("LeftUpLeg","LeftLeg"):F6},{Len("LeftLeg","LeftFoot"):F6},{p.anchor}");
                        if(log!=null)
                        {
                            if(k==0)
                            {
                                var refMesh=stage.woman.GetComponentsInChildren<MeshFilter>(true).First(x=>x.name.StartsWith("07 Body_")&&!x.name.Contains("Head")&&!x.name.Contains("Join")).sharedMesh;
                                using var snap=new BinaryWriter(File.Create(Path.Combine(path,"raw.bin")));
                                foreach(var a in new[]{refMesh.vertices,f.body.rest,f.body.v})
                                {
                                    snap.Write(a.Length);
                                    foreach(var x in a){snap.Write(x.x);snap.Write(x.y);snap.Write(x.z);}
                                }
                            }
                            log.Write(frame);
                            foreach(var x in f.men){log.Write(x.x);log.Write(x.y);log.Write(x.z);}
                            foreach(var x in f.Output.vertices){log.Write(x.x);log.Write(x.y);log.Write(x.z);}
                        }
                    }
                    if(film||frames.Length<=16||k%25==0)
                    {
                        p.Aim(stage,114.5f,26.5f,1,1.6f);
                        stage.preview.BeginStaticPreview(new Rect(0,0,800,500));
                        stage.preview.Render(true);
                        var img=stage.preview.EndStaticPreview();
                        try{File.WriteAllBytes(Path.Combine(path,$"{frame:D4}.png"),img.EncodeToPNG());}
                        finally{Object.DestroyImmediate(img);}
                    }
                    if(++k>=frames.Length){Close();who++;}
                }
                catch(Exception e){File.AppendAllText(Path.Combine(dir,"error.txt"),cfg[who]+"\n"+e+"\n");Close();who++;}
            }
            EditorApplication.update+=Tick;AssemblyReloadEvents.beforeAssemblyReload+=End;
        }
    }
}

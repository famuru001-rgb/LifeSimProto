using System;
using System.Linq;
using System.IO;
using System.Text;
using System.Globalization;
using UnityEditor;
using UnityEngine;

namespace LifeSimProto.EditorTools
{
    // 編集モードのプレビュー専用。検査データと作業札が揃った時だけ、一度だけ動かす。
    internal static class Pair07Verify
    {
        const string Stamp = "Pair07_check";
        static string Logs => Path.GetFullPath(Path.Combine(Application.dataPath, "../Logs"));
        [InitializeOnLoadMethod]
        static void Init() { EditorApplication.update += Run; }
        // 確認用の合図がある場合だけウィンドウの描画結果を2回記録する。
        static void TestWindow(string dir,string flag)
        {
            double start=EditorApplication.timeSinceStartup;
            int shots=0;
            void Finish()
            {
                Pair07Window.Rendered-=Record;
                EditorApplication.update-=Timeout;
            }
            void Timeout(){if(EditorApplication.timeSinceStartup-start>20)Finish();}
            void Record(Texture image,string clip,float t)
            {
                if(shots==1&&EditorApplication.timeSinceStartup-start<.85)return;
                if(!File.Exists(flag)||!File.ReadAllText(flag).Contains("作業：組み合わせ07")){Finish();return;}
                var target=image as RenderTexture;
                if(!target)return;
                var old=RenderTexture.active;
                var tex=new Texture2D(target.width,target.height,TextureFormat.RGB24,false);
                try
                {
                    RenderTexture.active=target;
                    tex.ReadPixels(new Rect(0,0,target.width,target.height),0,0);
                    tex.Apply();
                    string key=$"Window{shots}_{clip}_{Mathf.RoundToInt(t*30)}";
                    File.WriteAllBytes(Path.Combine(dir,key+".png"),tex.EncodeToPNG());
                    start=EditorApplication.timeSinceStartup;
                    if(++shots==2)Finish();
                }
                catch{Finish();throw;}
                finally{RenderTexture.active=old;UnityEngine.Object.DestroyImmediate(tex);}
            }
            Pair07Window.Rendered+=Record;
            EditorApplication.update+=Timeout;
            EditorApplication.ExecuteMenuItem("LifeSim/正常位/組み合わせ07 を再生");
        }
        static void Run()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            EditorApplication.update -= Run;
            if (!Directory.Exists(Logs)) return;
            string src=Directory.GetFiles(Logs, Stamp+"*.tsv").OrderByDescending(x=>x).FirstOrDefault();
            if (src==null) return;
            string dir=Path.ChangeExtension(src,null);
            string flag=Path.Combine(Logs,"作業中.txt");
            if (!File.Exists(src) || Directory.Exists(dir) || !File.Exists(flag) ||
                !File.ReadAllText(flag).Contains("作業：組み合わせ07") || EditorApplication.isPlayingOrWillChangePlaymode) return;

            Directory.CreateDirectory(dir);
            if(File.Exists(src+".window")){TestWindow(dir,flag);return;}
            var sb=new StringBuilder();
            try
            {
                var truth=File.ReadAllLines(src).Select(x=>x.Split('\t')).ToLookup(a=>a[0]);
                var labels=new[]{"Hips","Head","LeftHand","RightHand","LeftFoot","RightFoot"};
                int checkedClips=0,samples=0,missing=0,wrong=0;
                float worst=0; string where="";
                string refFolder=Path.Combine(Logs,"Pair07FitRef");
                foreach (char id in Pair07Stage.Ids)
                {
                    for (int p=0;p<=4;p++)
                    using (var stage=new Pair07Stage(id))
                    {
                        var set=Pair07Stage.Load(id,p);
                        string key=Pair07Stage.Stem(id,p);
                        sb.AppendLine(key+" clips="+set.Count);
                        if (set.Count < 2) throw new InvalidDataException(key+" is not imported");
                        foreach (var pair in set)
                        {
                            var clip=pair.Value;
                            var go=pair.Key.StartsWith(key+"_M_")?stage.man:stage.woman;
                            if (Mathf.Abs(clip.length-(p==0?12.4f:4f))>.0001f || clip.frameRate!=30 || !clip.isLooping || !truth.Contains(pair.Key))
                            {sb.AppendLine("BAD "+pair.Key+" "+clip.length+" "+clip.frameRate+" loop="+clip.isLooping);wrong++;}
                            var paths=AnimationUtility.GetCurveBindings(clip).Select(b=>b.path).Distinct().ToList();
                            foreach (var path in paths)
                                if (!go.transform.Find(path))
                                {if(missing<6)sb.AppendLine("MISSING "+pair.Key+" "+path);missing++;}
                            var joints=labels.Select(label=>go.GetComponentsInChildren<Transform>(true).First(b=>b.name=="mixamorig:"+label)).ToArray();
                            foreach(var a in truth[pair.Key])
                            {
                                int k=int.Parse(a[1]);
                                clip.SampleAnimation(go,k/30f);
                                for (int j=0;j<joints.Length;j++)
                                {
                                    float Read(int i)=>float.Parse(a[2+3*j+i],CultureInfo.InvariantCulture);
                                    var expected=new Vector3(Read(0),Read(1),Read(2));
                                    var pos=go.transform.InverseTransformPoint(joints[j].position);
                                    float diff=Vector3.Distance(pos,expected)*1000;
                                    if(float.IsNaN(diff))throw new Exception("invalid "+pair.Key);
                                    if(diff>worst){worst=diff;where=pair.Key+" k="+k+" "+labels[j]+" "+pos.ToString("F5")+" vs "+expected.ToString("F5");}
                                }
                                samples++;
                            }
                            checkedClips++;
                        }
                        string pathRef=Path.Combine(refFolder,key+".ref");
                        if(File.Exists(pathRef))
                        {
                            using var r=Pair07Surface.Open(pathRef);
                            int n=0,points=0;float largest=0;string location="";
                            int total=p==0?12:set.Keys.Count(x=>x.Contains("_F_"))+4*(p==3?1:3);
                            for(int j=0;j<total;j++)
                            {
                                int leg=r.ReadInt32(),arm=r.ReadInt32(),arch=r.ReadInt32(),tick=r.ReadInt32();
                                stage.Sample(set[key+"_M_"+leg],set[$"{key}_F_{leg}_{arm}_{arch}"],tick/30f);
                                float mm=0;string part="";
                                stage.surface.Compare(r,ref points,ref mm,ref part);
                                if(mm>largest){largest=mm;location=$"{part} {leg} {arm} {arch} k={tick}";}
                                n++;
                            }
                            if(r.BaseStream.ReadByte()!=-1)throw new InvalidDataException(key);
                            sb.AppendLine($"FIT {key} samples={n} points={points} worstMM={largest} {location}");
                        }
                        int l=p==3||p==0?0:p==2?3:1;
                        string female=p==0?"_F_0_0_0":"_F_"+l+"_1_2";
                        stage.Sample(set[key+"_M_"+l],set[key+female],p==0?114/30f:86/30f,true,false);
                        var old=stage.Capture();
                        File.WriteAllBytes(Path.Combine(dir,key+"_old.png"),old.EncodeToPNG());
                        UnityEngine.Object.DestroyImmediate(old);
                        stage.Sample(set[key+"_M_"+l],set[key+female],p==0?114/30f:86/30f);
                        var shot=stage.Capture();
                        File.WriteAllBytes(Path.Combine(dir,key+".png"),shot.EncodeToPNG());
                        UnityEngine.Object.DestroyImmediate(shot);
                    }
                }
                sb.AppendLine($"RESULT clips={checkedClips} samples={samples} missing={missing} wrong={wrong} worstMM={worst} {where}");
            }
            catch(Exception e){sb.AppendLine("ERROR "+e);}
            File.WriteAllText(Path.Combine(dir,"verify.txt"),sb.ToString());
            if (!sb.ToString().Contains("RESULT")) return;
            bool loops=File.Exists(src+".loops");
            var setI = Pair07Stage.Load('I',loops?1:0);
            var tilt = loops?Pair07Stage.Load('I',4):null;
            var player = new Pair07Stage('I');
            int kFilm=0;
            string movie=Path.Combine(dir,"film");
            Directory.CreateDirectory(movie);
            void Stop()
            {
                EditorApplication.update -= Next;
                AssemblyReloadEvents.beforeAssemblyReload -= Stop;
                player.Dispose();
            }
            void Next()
            {
                try
                {
                    if (!File.Exists(flag) || !File.ReadAllText(flag).Contains("作業：組み合わせ07") ||
                        EditorApplication.isCompiling || EditorApplication.isPlayingOrWillChangePlaymode) {Stop();return;}
                    if(loops)
                    {
                        var clips=kFilm<120?setI:tilt;
                        string pose=kFilm<120?"I_M01":"I_M04";
                        player.Sample(clips[pose+"_M_1"],clips[pose+"_F_1_1_2"],(kFilm%120)/30f);
                    }
                    else player.Sample(setI["I_Transition_M_0"],setI["I_Transition_F_0_0_0"],kFilm/30f);
                    var frame=player.Capture();
                    File.WriteAllBytes(Path.Combine(movie,$"{kFilm:D3}.png"),frame.EncodeToPNG());
                    UnityEngine.Object.DestroyImmediate(frame);
                    kFilm+=loops?1:2;
                    if(kFilm>=(loops?240:372))
                    {
                        Stop();
                        if(loops&&File.Exists(src+".show"))EditorApplication.ExecuteMenuItem("LifeSim/正常位/組み合わせ07 を再生");
                    }
                }
                catch(Exception ex){Stop();Debug.LogException(ex);}
            }
            AssemblyReloadEvents.beforeAssemblyReload += Stop;
            EditorApplication.update += Next;
        }
    }
}

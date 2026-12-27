using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using LifeSimProto.Rear06;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LifeSimProto.EditorTools
{

    // Explicit batch verification only. No background callbacks, scene saves or changes to settings.
    public static class Rear07Verify
    {
        static string Home => Path.GetFullPath(Path.Combine(Application.dataPath,
            "../../../連携/受け渡し/モーション/後背位_Unity07/work/checks"));
        static string dir;
        static void Log(string s) => File.AppendAllText(Path.Combine(dir,"run.log"),s+"\n",new UTF8Encoding(false));
        static void Need(bool ok,string what) { if(!ok) throw new InvalidDataException(what); }

        public static void Run()
        {
            Need(Application.isBatchMode && !EditorApplication.isPlayingOrWillChangePlaymode, "編集モードでの一括検査専用");
            var flag = Path.Combine(Application.dataPath,"../Logs/作業中.txt");
            var stamp = Path.Combine(Home,"../ownership.txt");
            Need(File.Exists(flag) && File.Exists(stamp) && File.ReadAllText(stamp).Replace("\r\n","\n") == File.ReadAllText(flag).Replace("\r\n","\n") &&
                File.ReadAllText(flag).Contains("作業：後背位 反応07 のUnity取り込みと確認"),"別の作業中です");
            var args = Environment.GetCommandLineArgs();
            int arg = Array.IndexOf(args,"-rear07Checks");
            Need(arg>0 && arg+1<args.Length && args[arg+1].Length>0 && args[arg+1].Length<=24 && args[arg+1].All(char.IsLetterOrDigit),"検査名");
            dir = Path.Combine(Home,args[arg+1]);
            Need(Directory.Exists(dir) && !File.Exists(Path.Combine(dir,"run.log")),"検査フォルダーは新規にしてください");
            bool asyncBefore=ShaderUtil.allowAsyncCompilation;
            var scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            bool dirty=scene.isDirty;
            try
            {
                Log("UNITY "+Application.unityVersion+" / "+QualitySettings.names[QualitySettings.GetQualityLevel()]+" / "+QualitySettings.activeColorSpace+" / "+QualitySettings.renderPipeline);
                ShaderUtil.allowAsyncCompilation=false;
                string path=Rear07Window.TakePath;
                var take=AssetDatabase.LoadAssetAtPath<Rear06Take>(path);
                Need(take && take.ActorId=="Q" && take.Male && take.Female && take.ReleaseFrame==1266,"Tina D31");
                Need(AssetImporter.GetAtPath(path) is Rear06Importer && AssetDatabase.LoadMainAssetAtPath(path)==take,"インポーター");
                var objects=AssetDatabase.LoadAllAssetsAtPath(path);
                Need(objects.OfType<AnimationClip>().Count()==2,"クリップ数");
                var mats=objects.OfType<Material>().ToArray();
                Need(mats.Length==18 && mats.All(m=>m.shader && m.shader.isSupported && !ShaderUtil.ShaderHasError(m.shader)),"材質とシェーダー");
                Log($"TAKE {take.name} {take.ActorId} {take.AmountMl} mL release={take.ReleaseFrame} mats={mats.Length} textures={objects.OfType<Texture2D>().Count()} guid={AssetDatabase.AssetPathToGUID(path)}");
                foreach(var clip in new[]{take.Male,take.Female})
                {
                    string actor = clip==take.Male ? "F" : "Q";
                    var src=AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Proto/Resources/Chars/{actor}/Char{actor}.fbx");
                    var bones=AnimationUtility.GetCurveBindings(clip).Select(b=>b.path).Distinct().ToArray();
                    Need(src && bones.Length==(actor=="F"?61:90) && bones.All(p=>src.transform.Find(p)),"骨の参照先 "+actor);
                    Need(clip.name=="D31_Q_"+actor && clip.frameRate==40 && Math.Abs(clip.length-34.25f)<.0001f && !clip.isLooping,"時刻と名前");
                    Log($"CLIP {clip.name} {clip.frameRate} fps {clip.length} s bones={bones.Length} missing=0");
                }
                for(int i=0;i<Rear06Stage.Ids.Length;i++)
                {
                    var prior=Rear06Stage.Load(i);
                    Need(prior && prior.Male && prior.Female && prior.ActorId==Rear06Stage.Ids[i].ToString() && prior!=take,"反応06");
                    Log("PRIOR "+prior.name+" "+prior.Male.name+" "+prior.Female.name);
                }
                TestWindow(take);
                using(var stage=new Rear06Stage(take))
                {
                    foreach(var i in Compare(stage,true)){}
                    TestReset(stage);
                    foreach(int f in new[]{145,311,586,721,1021,1273}) Capture(stage,f,Rear06Stage.Shot.Side,"Q_"+f,1152,720);
                    Capture(stage,311,Rear06Stage.Shot.Angle,"Q_angle");
                }
                foreach(var name in new[]{"Q_145","Q_311","Q_586","Q_721","Q_1021","Q_1273","Q_angle","old_311","old_721"})
                {
                    var test=new Texture2D(2,2);
                    try
                    {
                        Need(test.LoadImage(File.ReadAllBytes(Path.Combine(dir,name+".png"))),"画像");
                        var colors=test.GetPixels32();
                        int pink=colors.Count(c=>c.r>c.g+40 && c.r>c.b+12);
                        int blue=colors.Count(c=>c.b>c.r+45 && c.g>c.r+20);
                        Log($"{name} visible pink={pink} blue={blue}");
                        Need(pink>1500 && blue>1500,"表示を確認してください "+name);
                    }
                    finally { Object.DestroyImmediate(test); }
                }
                Need(UnityEngine.SceneManagement.SceneManager.GetActiveScene()==scene && scene.isDirty==dirty,"シーンが変わりました");
                Log($"PASS scene={scene.name} dirty={dirty} playing={EditorApplication.isPlaying}");
            }
            catch(Exception ex) { Log("FAIL "+ex); throw; }
            finally { ShaderUtil.allowAsyncCompilation=asyncBefore; }
        }

        static float Knee(Rear06Stage stage, string side)
        {
            Transform[] bones=stage.Motion.Rigs[1].Bones;
            Vector3 Point(string end) => bones.First(b=>b.name=="mixamorig:"+side+end).position;
            Vector3 k=Point("Leg"), a=Point("UpLeg")-k, c=Point("Foot")-k;
            a.x=c.x=0;
            return Vector3.Angle(a,c);
        }

        // Optional, explicitly requested same-camera sequence. Playback timing is shared by the two panes.
        static void Film(Rear07Window window)
        {
            var left = Directory.CreateDirectory(Path.Combine(dir,"06"));
            var right = Directory.CreateDirectory(Path.Combine(dir,"07"));
            var take = window.Main.Take;
            for (int f=1; f<=take.Frames; f++)
            {
                if (f%100==1)
                {
                    string flag = File.ReadAllText(Path.Combine(Application.dataPath,"../Logs/作業中.txt")).Replace("\r\n","\n");
                    Need(flag==File.ReadAllText(Path.Combine(Home,"../ownership.txt")).Replace("\r\n","\n"),"作業中の札が変わりました");
                    Log("RENDER "+f+" / "+take.Frames);
                }
                window.Seek(f);
                string name = f.ToString("0000")+".png";
                void Render(Rear06Stage stage,string folder)
                {
                    stage.Preview.BeginStaticPreview(new Rect(0,0,1152,720));
                    Texture2D image;
                    try { window.Pose(stage,1.6f); stage.Preview.Render(true); }
                    finally { image = stage.Preview.EndStaticPreview(); }
                    try { File.WriteAllBytes(Path.Combine(folder,name),image.EncodeToPNG()); }
                    finally { Object.DestroyImmediate(image); }
                }
                Render(window.Left,left.FullName);
                Render(window.Main,right.FullName);
                Need(window.Left.Motion.TimeSeconds==window.Main.Motion.TimeSeconds,"同時刻の照合");
            }
            Log("FILM OK "+take.Frames);
        }

        static void TestWindow(Rear06Take take)
        {
            Need(!EditorWindow.HasOpenInstances<Rear07Window>(),"編集中の画面があります");
            Need(EditorApplication.ExecuteMenuItem(Rear07Window.Menu),"反応07のメニュー");
            var window=Resources.FindObjectsOfTypeAll<Rear07Window>().Single();
            try
            {
                window.Prepare();
                Need(window.Main.Take==take && window.Running && window.Seconds==0,"初期状態");
                window.Advance(7.75);
                window.Select(Rear07Window.Mode.Both);
                window.Prepare();
                var a=window.Left;
                var b=window.Main;
                Need(a.Take==Rear06Stage.Load(1) && b.Take==take,"新旧の割り当て");
                foreach(var stage in new[]{a,b})
                {
                    window.Pose(stage,1.6f);
                    float left=Knee(stage,"Left"),right=Knee(stage,"Right"),y=stage.Motion.Rigs[1].Hips.position.y*1000;
                    Log(FormattableString.Invariant($"WINDOW {stage.Take.name} t={stage.Motion.TimeSeconds:F4} L={left:F5} R={right:F5} Hip_mm={y:F5} release={stage.Take.ReleaseFrame}"));
                    float expected=stage==a ? 69.7705f : 89.9809f;
                    Need(stage.Motion.TimeSeconds==7.75f && Math.Abs(left-expected)<.01f && Math.Abs(right-expected)<.01f,"膝の角度");
                    Need(Math.Abs(y-(stage==a ? 362.284f : 387.447f))<.02f,"腰の高さ");
                }
                Need(a.Preview.camera.worldToCameraMatrix==b.Preview.camera.worldToCameraMatrix && a.Preview.camera.projectionMatrix==b.Preview.camera.projectionMatrix,"同じカメラ");
                foreach(int f in new[]{145,311,586,721,1021,1273}) Capture(a,f,Rear06Stage.Shot.Side,"old_"+f,1152,720);
                window.Seek(586.5f);
                foreach(var mode in new[]{Rear07Window.Mode.Previous,Rear07Window.Mode.Current,Rear07Window.Mode.Both})
                {
                    window.Select(mode);
                    window.Prepare();
                    window.Pose(window.Main,1.6f);
                    Need(!window.Running && Math.Abs(window.Main.Motion.TimeSeconds-585.5/40)<.00001,"半コマと切替");
                    Need(window.Main==(mode==Rear07Window.Mode.Previous?a:b),"表示の切替");
                }
                window.Toggle(); window.Advance(35);
                Need(!window.Running && window.Seconds==34.25,"終了");
                window.Toggle(); Need(window.Running && window.Seconds==0,"先頭に戻る");
                Log("MENU split, camera, seek, A/B, end, restart OK");
                if (Environment.GetCommandLineArgs().Contains("-rear07Film")) Film(window);

            }
            finally { window.Close(); }
        }
        static void Capture(Rear06Stage stage, float frame, Rear06Stage.Shot shot, string file, int width = 960, int height = 600, bool dark = false)
        {
            stage.Pose((frame-1)/stage.Take.Fps,shot,true,true,true,dark);
            stage.Preview.BeginStaticPreview(new Rect(0,0,width,height));
            Texture2D tex;
            try
            {
                stage.Aim(shot,(float)width/height);
                stage.Preview.Render(true);
            }
            finally { tex = stage.Preview.EndStaticPreview(); }
            try { File.WriteAllBytes(Path.Combine(dir,file+".png"),tex.EncodeToPNG()); }
            finally { Object.DestroyImmediate(tex); }
        }

        sealed class Metric
        {
            internal long Count;
            internal double Sum, Max;
            internal int At, Index;
            internal string Mesh;
            internal void Add(float d2,int tick,string name,int index)
            {
                Count++;
                Sum += d2;
                if (d2 > Max) { Max=d2; At=tick; Index=index; Mesh=name; }
            }
            internal void Write(string name)
            {
                Need(Count>0 && !double.IsNaN(Sum) && !double.IsInfinity(Sum),"照合対象がありません " + name);
                Log(FormattableString.Invariant($"{name} n={Count} max_mm={Math.Sqrt(Max)*1000:0.0000000} rms_mm={Math.Sqrt(Sum/Count)*1000:0.0000000} at={At*.5f+1} object={Mesh} index={Index}"));
            }
        }
        static Transform[] Attach(Rear06Stage s, int index)
        {
            string id = index == 0 ? "F" : s.Take.ActorId;
            var source = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Proto/Resources/Chars/{id}/Char{id}.fbx");
            var obj = s.Preview.InstantiatePrefabInScene(source);
            foreach (var r in obj.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
            foreach (var animator in obj.GetComponentsInChildren<Animator>(true)) { animator.enabled = false; animator.avatar = null; }
            var nodes = new List<Transform> { obj.transform };
            foreach (var bone in s.Motion.Rigs[index].Bones)
            {
                string path = AnimationUtility.CalculateTransformPath(bone, s.Motion.Rigs[index].Actor.transform);
                Transform target = obj.transform.Find(path);
                Need(target,"Unity FBX : " + path);
                nodes.Add(target);
            }
            return nodes.ToArray();
        }
        static IEnumerable<int> Compare(Rear06Stage stage, bool full)
        {
            var motion = stage.Motion;
            var take = stage.Take;
            string id = take.ActorId;
            using var reference = new BinaryReader(new FileStream(Path.Combine(Home,id+".input.tmp"),FileMode.Open,FileAccess.Read,FileShare.Read,1024*1024,FileOptions.SequentialScan));
            Need(reference.ReadInt32() == 602,"照合ファイルの形式");
            int ticks = reference.ReadInt32();
            Need(ticks == 2741 && reference.ReadInt32() == motion.Parts.Length,"照合ファイルのコマ数");
            reference.ReadInt32();
            var fbx = new [] { Attach(stage,0), Attach(stage,1) };
            var bones = new Metric();
            var original = new Metric();
            var skin = new Metric();
            var hair = new Metric();
            var prop = new Metric();
            var liquid = new Metric();
            var floor = new Metric();
            var uv = new Metric();
            var ground = new Metric();
            var uploaded = new Metric();
            float minBody = 10f, minWet = 10f;
            int tested=0, events=0, first=-1, endActive=0, peak=0, switches=0;
            var oldUV = new Dictionary<string,Vector2>();
            var data = new byte[1024*1024];
            var floats = new float[data.Length/4];
            var meshVertices = new List<Vector3>(30000);
            var sw = Stopwatch.StartNew();
            var budget = Stopwatch.StartNew();
            var timeline = new StringBuilder("frame,visible,flow,pools,minLiquidY,lowerAnchorY,peakY,maxReferenceErrorMM\n");
            var shots = new HashSet<int>{0,1,102,159,244,452,545,632,901,1021,1259,1502,1766,1899,1967,2018,2099,2147,2148,2156,2221,2501,2530,2540,2599,2654,2688,2737,2738,2739,2740};
            for (int k=0; k<ticks; k++)
            {
                bool test = full || shots.Contains(k);
                float at = k / 80f;
                if (test)
                {
                    tested++;
                    motion.Sample(at);
                    for(int rig=0;rig<2;rig++)
                    {
                        var current = motion.Rigs[rig];
                        current.Clip.SampleAnimation(fbx[rig][0].gameObject,at);
                        for(int j=0;j<current.Bones.Length;j++)
                        {
                            var v = new Vector3(reference.ReadSingle(),reference.ReadSingle(),reference.ReadSingle());
                            var delta = current.Bones[j].position-v;
                            bones.Add(delta.sqrMagnitude,k,current.Bones[j].name,j);
                            original.Add((fbx[rig][j+1].position-v).sqrMagnitude,k,current.Bones[j].name,j);
                        }
                    }
                }
                else reference.BaseStream.Position += (fbx[0].Length+fbx[1].Length-2)*12;
                int visible=0, streams=0, pools=0;
                float low=100, high=-100, lowBody=100, max=0;
                foreach (var p in motion.Parts)
                {
                    if (p.Role == Rear06Motion.Kind.Set) continue;
                    if (p.IsFluid)
                    {
                        bool expect = reference.ReadBoolean();
                        if (test && (p.Active != expect || p.Display.enabled != expect))
                            throw new InvalidDataException($"表示のずれ {p.Name} at {k}");
                        if (!expect) continue;
                        visible++;
                        if (p.Role == Rear06Motion.Kind.Flow) streams++; else pools++;
                    }
                    int bytes = p.Points.Length*12;
                    if (!test)
                    {
                        reference.BaseStream.Position += bytes + 8*p.UVChannels.Count(n=>n>=0);
                        continue;
                    }
                    int received=0;
                    while (received<bytes)
                    {
                        int n = reference.Read(data, received, bytes - received);
                        if(n<=0)throw new EndOfStreamException();
                        received+=n;
                    }
                    Buffer.BlockCopy(data,0,floats,0,bytes);
                    Metric channel = p.IsFluid ? (p.Role==Rear06Motion.Kind.Pool ? floor : liquid) :
                        p.IsHair ? hair : p.Role==Rear06Motion.Kind.Prop ? prop : skin;
                    for(int j=0,l=0;j<p.Points.Length;j++,l+=3)
                    {
                        var a=p.Points[j];
                        float dx=a.x-floats[l],dy=a.y-floats[l+1],dz=a.z-floats[l+2];
                        float d=dx*dx+dy*dy+dz*dz;
                        channel.Add(d,k,p.Name,j);
                        if(d>max)max=d;
                        if(p.IsFluid)
                        {
                            if(a.y<low)low=a.y;
                            if(a.y>high)high=a.y;
                        }
                        else if(!p.IsHair && p.Role!=Rear06Motion.Kind.Prop)
                        {
                            if(a.y<lowBody)lowBody=a.y;
                            if(floats[l+1]<.0013f)ground.Add(d,k,p.Name,j);
                        }
                    }
                    if (shots.Contains(k) || (p.IsFluid && k%2==0))
                    {
                        p.Geometry.GetVertices(meshVertices);
                        Need(meshVertices.Count==p.VertexMap.Length,p.Name);
                        for (int j=0;j<meshVertices.Count;j++)
                            uploaded.Add((meshVertices[j]-p.Points[p.VertexMap[j]]).sqrMagnitude,k,p.Name,j);
                    }
                    for(int j=0;j<p.UVChannels.Length;j++)
                    {
                        if(p.UVChannels[j]<0) continue;
                        var expect = new Vector2(reference.ReadSingle(),reference.ReadSingle());
                        string key=p.Name+j;
                        if(oldUV.TryGetValue(key,out var before) && Vector2.Distance(before,expect)>.001f) switches++;
                        oldUV[key]=expect;
                        uv.Add((p.Offsets[j]-expect).sqrMagnitude,k,p.Name,j);
                    }
                }
                if(test)
                {
                    Need(visible==motion.ActiveLiquidCount,"液体の表示数");
                    if(visible>0) { if(first<0) first=k; events++; }
                    peak=Mathf.Max(peak,visible);
                    endActive=visible;
                    minBody=Mathf.Min(minBody,lowBody);
                    minWet=Mathf.Min(minWet,low);
                    timeline.AppendLine(FormattableString.Invariant($"{k*.5f+1},{visible},{streams},{pools},{(visible>0?low:0):F8},{lowBody:F8},{(visible>0?high:0):F8},{Math.Sqrt(max)*1000:F7}"));
                }
                if (k%600==0 && full) Log($"TICK {id} {k} / {ticks} elapsed={sw.ElapsedMilliseconds}");
                if(budget.ElapsedMilliseconds>32) { yield return k; budget.Restart(); }
            }
            Need(Encoding.ASCII.GetString(reference.ReadBytes(4))=="DONE" && reference.BaseStream.Position==reference.BaseStream.Length,"照合ファイルの末尾");
            Log($"QA {id} samples={tested} first={first*.5+1} wetSamples={events} maxActive={peak} final={endActive} uvSwitches={switches} minBody_mm={minBody*1000} minWet_mm={minWet*1000} elapsedMs={sw.ElapsedMilliseconds}");
            bones.Write("BONE"); original.Write("FBX"); skin.Write("BODY"); hair.Write("HAIR"); prop.Write("PROP");
            ground.Write("GROUND"); liquid.Write("LIQUID"); floor.Write("POOL"); uploaded.Write("MESH");
            Log($"UV {uv.Count} maxUv={Math.Sqrt(uv.Max)}");
            File.WriteAllText(Path.Combine(dir,id+"_samples.csv"),timeline.ToString());
            Need(tested==2741 && first==2148 && endActive==1 && switches>0,"表示区間または表情");
            Need(new[]{bones,original,skin,hair,prop,ground}.All(m=>m.Max<1e-10),"座標差が0.01mm以上");
            Need(minBody>=0 && minWet>=0 && liquid.Max<1e-14 && floor.Max<1e-14 && uploaded.Max<1e-14 && uv.Max<1e-12,"接地、液体、メッシュ、表情");
        }
        static void TestReset(Rear06Stage stage)
        {
            var motion=stage.Motion;
            float a=(stage.Take.ReleaseFrame+9.5f)/40;
            void Go(float t, bool everything)
            {
                stage.Pose(t, Rear06Stage.Shot.Side, everything, everything, everything);
                foreach (var p in motion.Parts)
                {
                    bool visible=p.Active && (everything || !(p.IsFluid || p.IsHair || p.Role==Rear06Motion.Kind.Set));
                    Need(p.Display.enabled==visible,"表示切替 "+p.Name);
                }
            }
            Go(a,true);
            var before=motion.Parts.Select(p=>p.Active?(Vector3[])p.Points.Clone():null).ToArray();
            Go(0,false); Need(motion.ActiveLiquidCount==0,"巻き戻し");
            Go(stage.Take.Duration,true); Need(motion.ActiveLiquidCount==1,"終了時");
            Go(8.15f,true); Need(motion.ActiveLiquidCount==0,"前半");
            Go(a,false); Go(a,true);
            var reset=new Metric();
            for(int i=0;i<motion.Parts.Length;i++)
            {
                var p=motion.Parts[i];
                Need((before[i]!=null)==p.Active,"リセット後の表示");
                if(p.Active)
                    for(int j=0;j<p.Points.Length;j++)reset.Add((p.Points[j]-before[i][j]).sqrMagnitude,0,p.Name,j);
            }
            reset.Write("RESET");
            Need(reset.Max < 1e-14,"巻き戻しで変化しました");
            var go=new GameObject("Rear06 component QA"){hideFlags=HideFlags.HideAndDontSave};
            go.transform.SetParent(stage.Pivot.transform,false);
            go.transform.localPosition=new Vector3(.19f,.4f,.2f);
            go.transform.localRotation=Quaternion.Euler(0,52,0);
            var player=go.AddComponent<Rear06Player>();
            try
            {
                player.Load(stage.Take,false);
                Need(player.Motion!=null && !player.Playing,"再生部品の初期化");
                player.Seek(a);
                Need(player.Motion.ActiveLiquidCount==motion.ActiveLiquidCount,"再生部品");
                var delta=new Metric();
                for(int i=0;i<motion.Parts.Length;i++)
                {
                    var p=player.Motion.Parts[i];
                    if(p.Active)
                        for(int j=0;j<p.Points.Length;j++)delta.Add((p.Points[j]-before[i][j]).sqrMagnitude,0,p.Name,j);
                }
                delta.Write("COMPONENT");
                Need(delta.Max<1e-14,"再生部品の原点");
                player.Play();
                player.Pause();
                player.Seek(999);
                Need(!player.Playing && player.Seconds==stage.Take.Duration && player.Motion.ActiveLiquidCount==1,"停止");
                player.Play();
                Need(player.Playing && player.Seconds==0 && player.Motion.ActiveLiquidCount==0,"再開");
                player.Load(Rear06Stage.Load(1),false);
                player.Seek(a);
                player.Load(stage.Take);
                player.Seek(a);
                Need(player.Motion.ActiveLiquidCount==motion.ActiveLiquidCount,"入れ替え");
                var timer = Stopwatch.StartNew();
                int count=120;
                for(int i=0;i<count;i++)player.Seek((1246+i)/40f);
                Log(FormattableString.Invariant($"BENCH {stage.Take.ActorId} samples={count} CPU_mean_ms={(double)timer.ElapsedTicks*1000/Stopwatch.Frequency/count:0.0000}"));
            }
            finally { player.Load(null); Object.DestroyImmediate(go); }
        }


    }
}

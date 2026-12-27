using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using LifeSimProto.Rear06;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LifeSimProto.EditorTools
{
    // No live game changes. The verifier requires both the named project lock and a fresh request.
    internal static class Rear06Verify
    {
        static string Home => Path.GetFullPath(Path.Combine(Application.dataPath,
            "../../../連携/受け渡し/モーション/後背位_Unity06/work"));
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        static string dir, job;
        static double next;
        static IEnumerator<int> steps;
        static bool HasLock()
        {
            var flag = Path.Combine(Application.dataPath, "../Logs/作業中.txt");
            return File.Exists(flag) && File.ReadAllText(flag).Contains("作業：後背位 反応06 のUnity取り込みと確認");
        }
        [InitializeOnLoadMethod]
        static void Init()
        {
            if (HasLock() && Directory.Exists(Home)) EditorApplication.update += Check;
        }
        static void Check()
        {
            if (EditorApplication.timeSinceStartup < next || EditorApplication.isUpdating || EditorApplication.isCompiling) return;
            try
            {
                if (!HasLock() || EditorApplication.isPlayingOrWillChangePlaymode)
                {
                    EditorApplication.update -= Check;
                    steps?.Dispose();
                    steps = null;
                    return;
                }
                if (steps != null)
                {
                    if (!steps.MoveNext())
                    {
                        steps.Dispose();
                        steps = null;
                        File.WriteAllText(Path.Combine(dir,"done.txt"),"OK");
                    }
                    return;
                }
                next = EditorApplication.timeSinceStartup + .6;
                string request = Path.Combine(Home,"request.txt");
                if (!File.Exists(request)) return;
                var lines = File.ReadAllLines(request);
                if (lines.Length != 2 || lines[0].Length < 1 || lines[0].Length > 32 || !lines[0].All(char.IsLetterOrDigit)) return;
                dir = Path.Combine(Home,"checks",lines[0]);
                if (!Directory.Exists(dir) || File.Exists(Path.Combine(dir,"run.log"))) return;
                job = lines[1];
                Log("START " + job + " " + Application.unityVersion + " " + DateTime.Now.ToString("s"));
                steps = Run().GetEnumerator();
                next = 0;
            }
            catch (Exception e)
            {
                steps?.Dispose();
                steps = null;
                if (dir != null && Directory.Exists(dir)) File.WriteAllText(Path.Combine(dir,"error.txt"),e.ToString());
                next = EditorApplication.timeSinceStartup + .8;
            }
        }
        static void Log(string s) => File.AppendAllText(Path.Combine(dir, "run.log"), s + "\n", new UTF8Encoding(false));
        static void Need(bool ok, string reason) { if (!ok) throw new InvalidDataException(reason); }
        static IEnumerable<int> Run()
        {
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            bool dirty = scene.isDirty;
            Log($"Scene {scene.name} dirty={dirty} playing={EditorApplication.isPlaying}");
            for (int i = 0; i < Rear06Stage.Ids.Length; i++)
            {
                var path = Rear06Stage.PathFor(i);
                if (job == "reopen" || !Rear06Stage.Load(i))
                    AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);
                var take = Rear06Stage.Load(i);
                var importer = AssetImporter.GetAtPath(path);
                Log($"ASSET {path} {importer?.GetType().Name} {take?.ActorId} {take?.AmountMl} {take?.ReleaseFrame}");
                Need(take && take.ActorId == Rear06Stage.Ids[i].ToString(), "データ未読み込み " + path);
                var all = AssetDatabase.LoadAllAssetsAtPath(path);
                Need(all.OfType<AnimationClip>().Count()==2,"クリップ数");
                foreach (var clip in new[]{ take.Male, take.Female })
                {
                    string actor = clip == take.Male ? "F" : take.ActorId;
                    var fbx = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Proto/Resources/Chars/{actor}/Char{actor}.fbx");
                    Need(fbx,"モデルがありません " + actor);
                    var paths = AnimationUtility.GetCurveBindings(clip).Select(b=>b.path).Distinct().ToArray();
                    var missing = paths.Where(p=>!fbx.transform.Find(p)).ToArray();
                    Log($"CLIP {clip.name} rate={clip.frameRate} length={clip.length} bones={paths.Length} missing={missing.Length} " + string.Join(",",missing.Take(3)));
                    Need(Math.Abs(clip.length - 34.25f)<.0001f && clip.frameRate == 40 && !clip.isLooping,"再生時間");
                    Need(missing.Length==0,"FBXの骨パスと不一致");
                }
                var mats = all.OfType<Material>().ToArray();
                Need(mats.Length>0 && mats.All(m=>m.shader && m.shader.isSupported), "材質が無効です");
                var messages = ShaderUtil.GetShaderMessages(mats[0].shader);
                foreach (var m in messages) Log("SHADER " + m.severity + " " + m.message);
                Need(!ShaderUtil.ShaderHasError(mats[0].shader),"シェーダーエラー");
                using (var stage = new Rear06Stage(take))
                {
                    var motion = stage.Motion;
                    stage.Pose((take.ReleaseFrame+4f)/40, Rear06Stage.Shot.Side, true,true,true);
                    Log($"SAMPLE {take.name} parts={motion.Parts.Length} textures={all.OfType<Texture2D>().Count()} mats={mats.Length} active={motion.ActiveLiquidCount} heads={motion.Rigs[0].Head.position} {motion.Rigs[1].Head.position}");
                    Need(motion.ActiveLiquidCount > 0,"液体がありません");
                    foreach (var step in Work(stage,i)) yield return step;
                }
                yield return 0;
            }
            Need(scene == UnityEngine.SceneManagement.SceneManager.GetActiveScene() && scene.isDirty == dirty,"シーンの状態が変わりました");
            Log("DONE " + job + " " + DateTime.Now.ToString("s"));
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

        static IEnumerable<int> Stills(Rear06Stage s)
        {
            string id = s.Take.ActorId;
            var shots = new [] { Rear06Stage.Shot.Side,Rear06Stage.Shot.Angle,Rear06Stage.Shot.Above,Rear06Stage.Shot.Face,
                Rear06Stage.Shot.Man,Rear06Stage.Shot.Detail,Rear06Stage.Shot.Liquid,Rear06Stage.Shot.Only };
            int[] frames = { 1,780,1030,1007,1011,198,s.Take.ReleaseFrame+7,s.Take.ReleaseFrame+11 };
            for (int i = 0; i < shots.Length; i++)
            {
                Capture(s,frames[i],shots[i],id+"_"+shots[i]);
                yield return i;
            }
            Capture(s,s.Take.ReleaseFrame+11,Rear06Stage.Shot.Only,id+"_dark",720,720,true);
            Capture(s,1092,Rear06Stage.Shot.Liquid,id+"_first");
            Capture(s,1270,Rear06Stage.Shot.Face,id+"_endface");
            if (id == "I")
                foreach (var f in new[]{ 223,400,650,751,899,979,1078,1090,1222,1268,1327,1328,1370 })
                {
                    Capture(s,f,Rear06Stage.Shot.Side,id+"_"+f);
                    if(f>=1078) Capture(s,f,Rear06Stage.Shot.Only,id+"_only"+f);
                    yield return f;
                }
        }
        static IEnumerable<int> Work(Rear06Stage stage,int actor)
        {
            if (job == "shots" || job == "reopen")
                foreach (var i in Stills(stage)) yield return i;
            if (job == "verify" || job == "checks")
                foreach (var i in Compare(stage,job == "verify")) yield return i;
            if (job == "video")
                foreach (var i in Film(stage)) yield return i;
            if (job == "preview" && actor == 0)
                foreach (var i in WindowTest()) yield return i;
            if (job == "performance" || job == "reset") TestReset(stage);
            yield return 0;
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
            using var reference = new BinaryReader(new FileStream(Path.Combine(Home,id+".ref"),FileMode.Open,FileAccess.Read,FileShare.Read,1024*1024,FileOptions.SequentialScan));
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
            Need(first==2148 && endActive==1 && switches>0,"表示区間または表情");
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
                player.Load(Rear06Stage.Load((Rear06Stage.Ids.IndexOf(stage.Take.ActorId,StringComparison.Ordinal)+1)%4),false);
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

        static IEnumerable<int> Film(Rear06Stage stage)
        {
            string id=stage.Take.ActorId;
            string path=Path.Combine(dir,id);
            Directory.CreateDirectory(path);
            var clock=Stopwatch.StartNew();
            for(int frame=1;frame<=stage.Take.Frames;frame++)
            {
                Capture(stage,frame,Rear06Stage.Shot.Side,id+"/"+frame.ToString("D4"),id=="I"?1280:896,id=="I"?800:560);
                if(frame%200==0)Log($"VIDEO {id} {frame}");
                if (clock.ElapsedMilliseconds >= 35) { yield return frame; clock.Restart(); }
            }
            if(id=="I")
            {
                Directory.CreateDirectory(Path.Combine(dir,"Liquid"));
                for(int k=0;k<600;k++)
                {
                    Capture(stage,1071+k*.5f,Rear06Stage.Shot.Only,"Liquid/"+(k+1).ToString("D4"),720,720);
                    if (clock.ElapsedMilliseconds >= 35) { yield return k; clock.Restart(); }
                }
            }
        }
        static IEnumerable<int> WindowTest()
        {
            if (EditorWindow.HasOpenInstances<Rear06Window>()) { Log("SKIP open window in use"); yield break; }
            var prior = EditorWindow.focusedWindow;
            Rear06Window window = null;
            int written = 0;
            bool want = false;
            void Captured(Rear06Window w,Texture image)
            {
                if (!want || w!=window || !(image is RenderTexture rt)) return;
                var old = RenderTexture.active;
                var cpu = new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);
                try
                {
                    RenderTexture.active = rt;
                    cpu.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);
                    cpu.Apply();
                    File.WriteAllBytes(Path.Combine(dir,$"window{written}.png"),cpu.EncodeToPNG());
                    Log($"WINDOW {w.Stage.Take.ActorId} time={w.Seconds:F4} {rt.width}x{rt.height}");
                    written++;
                    want = false;
                }
                finally { RenderTexture.active = old; Object.DestroyImmediate(cpu); }
            }
            Rear06Window.Rendered += Captured;
            try
            {
                Need(EditorApplication.ExecuteMenuItem(Rear06Window.Menu),"メニューが開けません");
                window = EditorWindow.GetWindow<Rear06Window>();
                var sw = Stopwatch.StartNew();
                for (int i=0; i<6; i++)
                {
                    if (i>0) Rear06Window.ShowTake(i==5 ? 0 : i%4,i==5 ? 31.9f : 19.3f,
                        i==5?Rear06Stage.Shot.Only:Rear06Stage.Shot.Angle,false);
                    want = true;
                    sw.Restart();
                    while (want && window && sw.ElapsedMilliseconds < 10000)
                    {
                        window.Repaint();
                        yield return i;
                    }
                    Need(!want,"ウィンドウを描画できませんでした");
                    yield return i;
                }
            }
            finally
            {
                Rear06Window.Rendered -= Captured;
                if (window) window.Close();
                if (prior) prior.Focus();
            }
        }
    }
}

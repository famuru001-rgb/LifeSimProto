using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LifeSimProto.EditorTools
{
    internal sealed class Pair07Stage : IDisposable
    {
        internal const string Ids = "IQLM";
        internal static readonly string[] Labels = { "リア", "ティナ", "オルテンシア", "エルヴィラ" };
        internal static string Stem(char id, int pose) => id + (pose == 0 ? "_Transition" : "_M0" + pose);
        internal static string PathFor(char id, int pose) =>
            $"Assets/Proto/PairMotion07/{id}/{Stem(id, pose)}.pair07";
        internal static Dictionary<string, AnimationClip> Load(char id, int pose) =>
            AssetDatabase.LoadAllAssetsAtPath(PathFor(id, pose)).OfType<AnimationClip>().ToDictionary(c => c.name);

        internal readonly PreviewRenderUtility preview = new PreviewRenderUtility();
        internal GameObject man, woman;
        readonly List<Material> materials = new List<Material>();
        // 編集中の連続描画でも、同じフレームの古いスキニング結果を再利用しない。
        readonly List<(SkinnedMeshRenderer skin, Mesh mesh)> bodies = new List<(SkinnedMeshRenderer, Mesh)>();
        readonly List<Renderer> hairParts = new List<Renderer>();
        internal Pair07Surface surface;
        readonly bool tall;
        bool support;
        Mesh matMesh;
        Renderer matDisplay;
        readonly List<Renderer> original = new List<Renderer>();
        void MakeMat()
        {
            var mat=new GameObject("07 Mat"){hideFlags=HideFlags.HideAndDontSave};
            mat.transform.SetParent(man.transform,false);
            matMesh=new Mesh{hideFlags=HideFlags.HideAndDontSave};
            var vertices=new List<Vector3>();var triangles=new[]{new List<int>(),new List<int>()};
            for(int i=-5;i<5;i++)for(int j=-6;j<4;j++)
            {
                int n=vertices.Count;
                float x=i*.2f,z=j*.2f;
                vertices.Add(new Vector3(x,0,z));vertices.Add(new Vector3(x,0,z+.2f));
                vertices.Add(new Vector3(x+.2f,0,z+.2f));vertices.Add(new Vector3(x+.2f,0,z));
                triangles[(i+j)&1].AddRange(new[]{n,n+1,n+2,n,n+2,n+3});
            }
            matMesh.SetVertices(vertices);matMesh.subMeshCount=2;
            var mats=new Material[2];
            for(int j=0;j<2;j++)
            {
                matMesh.SetTriangles(triangles[j],j);
                mats[j]=new Material(materials[0]){color=new Color(.65f+j*.04f,.70f+j*.04f,.75f+j*.04f),hideFlags=HideFlags.HideAndDontSave};
                materials.Add(mats[j]);
            }
            matMesh.RecalculateNormals();
            mat.AddComponent<MeshFilter>().sharedMesh=matMesh;
            matDisplay=mat.AddComponent<MeshRenderer>();matDisplay.sharedMaterials=mats;
        }
        internal Pair07Stage(char id)
        {
            try
            {
                man = Create('F', new Color(.13f, .51f, .68f));
                woman = Create(id, new Color(.92f, .41f, .50f));
                tall=id=='L'||id=='M';
                MakeMat();
                var cam = preview.camera;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(.19f, .24f, .29f);
                cam.orthographic = true;
                cam.nearClipPlane = .02f;
                cam.farClipPlane = 15;
                preview.lights[0].intensity = 1.25f;
                preview.lights[0].transform.rotation = Quaternion.Euler(45, -30, 0);
                preview.lights[1].intensity = .7f;
                preview.lights[1].transform.rotation = Quaternion.Euler(20, 140, 0);
                preview.ambientColor = new Color(.56f, .56f, .56f);
            }
            catch { Dispose(); throw; }
        }

        GameObject Create(char id, Color color)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Proto/Resources/Chars/{id}/Char{id}.fbx");
            if (!asset) throw new InvalidOperationException("モデルが見つかりません　" + id);
            var go = preview.InstantiatePrefabInScene(asset);
            foreach (var anim in go.GetComponentsInChildren<Animator>(true)) { anim.enabled = false; anim.avatar = null; }
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            foreach (var rend in go.GetComponentsInChildren<Renderer>(true))
            {
                bool hair = rend.name.StartsWith("Hair_");
                bool head = rend.name.StartsWith("Face_") || rend.name.EndsWith("Head");
                bool visible = hair || head || (rend.name.StartsWith("Body_") && rend.name != "Body_Genital") ||
                               rend.name.StartsWith("Acc_Hair");
                rend.enabled = visible;
                if (!visible) continue;

                var mat = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
                mat.color = hair ? new Color(.14f, .105f, .1f) : head ? new Color(.95f, .76f, .65f) : color;
                if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", .22f);
                materials.Add(mat);
                Renderer display = rend;
                if (rend is SkinnedMeshRenderer skin)
                {
                    skin.enabled = false;
                    var proxy = new GameObject("PreviewSurface") { hideFlags = HideFlags.HideAndDontSave };
                    proxy.transform.SetParent(skin.transform, false);
                    var mesh = new Mesh { hideFlags = HideFlags.HideAndDontSave };
                    mesh.MarkDynamic();
                    bodies.Add((skin, mesh));
                    proxy.AddComponent<MeshFilter>().sharedMesh = mesh;
                    display = proxy.AddComponent<MeshRenderer>();
                }
                original.Add(display);
                display.sharedMaterials = Enumerable.Repeat(mat, rend.sharedMaterials.Length).ToArray();
                if (hair || rend.name.StartsWith("Acc_Hair")) hairParts.Add(display);
            }
            return go;
        }

        internal void Aim(float yaw, float pitch, float zoom, float aspect)
        {
            var cam = preview.camera;
            cam.orthographicSize = Mathf.Max(tall ? .782f:.685f, (tall?1.275f:1.115f) / aspect) / zoom;
            var pivot = new Vector3(0, tall ? .37f:.325f, support?-.18f:-.115f);
            cam.transform.rotation = Quaternion.Euler(pitch, yaw, 0);
            cam.transform.position = pivot - cam.transform.forward * 4f;
        }

        internal void Sample(AnimationClip a, AnimationClip b, float t, bool hair = true, bool fit = true, bool mat = true)
        {
            a.SampleAnimation(man, t);
            b.SampleAnimation(woman, t);
            string key=b.name.Substring(0,b.name.IndexOf("_F_",StringComparison.Ordinal));
            support=key.EndsWith("_M03");
            matDisplay.enabled=mat;
            if(surface!=null&&(!fit||key!=surface.stem)) {surface.Dispose();surface=null;}
            foreach(var part in original)part.enabled=!fit;
            if(fit)
            {
                surface??=new Pair07Surface(this,key);
                surface.Apply(b.name,t,hair);
                return;
            }
            foreach (var part in hairParts) part.enabled = hair;
            foreach (var (skin, mesh) in bodies) skin.BakeMesh(mesh, false);
        }

        internal Texture2D Capture()
        {
            Aim(114.5f, 26.5f, 1f, 1.6f);
            preview.BeginStaticPreview(new Rect(0, 0, 960, 600));
            preview.Render(true);
            return preview.EndStaticPreview();
        }

        public void Dispose()
        {
            surface?.Dispose();
            if(matMesh)Object.DestroyImmediate(matMesh);
            preview.Cleanup();
            foreach (var m in materials) if (m) Object.DestroyImmediate(m);
            materials.Clear();
            foreach (var (_, mesh) in bodies) if (mesh) Object.DestroyImmediate(mesh);
            bodies.Clear();
        }
    }

    public sealed class Pair07Window : EditorWindow
    {
        static readonly string[] Poses = { "姿勢移行", "M01 覆いかぶさる", "M02 腰に手", "M03 膝裏を支える", "M04 前傾" };
        static readonly string[] Legs = { "足裏を床に", "浮かせる", "膝を浅く曲げる" };
        static readonly string[] Arch = { "なし", "弱", "標準" };
        int person, pose = 1, leg = 0, arm, arch = 2;
        bool playing = true, showHair = true, fit=true, showMat=true;
        float time, yaw = 114.5f, pitch = 26.5f, zoom = 1, speed = 1;
        double lastTime;
        Pair07Stage stage;
        Dictionary<string, AnimationClip> clips;
        AnimationClip male, female;
        int Frames => pose == 0 ? 372 : 120;

        [MenuItem("LifeSim/正常位/組み合わせ07 を再生")]
        public static void ShowPreview()
        {
            var window = GetWindow<Pair07Window>("組み合わせ07");
            window.minSize = new Vector2(560, 435);
            window.Show();
        }

        internal static event Action<Texture,string,float> Rendered;
        void OnEnable() { lastTime = EditorApplication.timeSinceStartup; EditorApplication.update += Tick; }
        void OnDisable() { EditorApplication.update -= Tick; stage?.Dispose(); stage = null; clips = null; }
        void Tick()
        {
            double now = EditorApplication.timeSinceStartup;
            if (playing && stage != null && now-lastTime < 1.0/60.0) return;
            if (playing && stage != null && now-lastTime < .35)
            {
                time = Mathf.Repeat(time + (float)(now - lastTime) * speed, Frames / 30f);
                Repaint();
            }
            else if (playing && stage != null) Repaint();
            lastTime = now;
        }
        void OnGUI()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                int next = EditorGUILayout.Popup(person, Pair07Stage.Labels, GUILayout.Width(138));
                int mode = EditorGUILayout.Popup(pose, Poses);
                if (next != person || mode != pose)
                {
                    if (next != person) { stage?.Dispose(); stage = null; }
                    clips = null; person = next; pose = mode; arm = 0; time = 0;
                }
            }
            char id = Pair07Stage.Ids[person];
            if (pose != 0)
            {
                string[] arms = pose == 1 ? new[] { "床","首","背中","手を重ねる","肩","顔の横" }
                    : pose != 4 ? new[] { "床","顔の横" }
                    : person < 2 ? new[] { "床","手を重ねる","肩","顔の横" }
                    : new[] { "床","首","手を重ねる","肩","顔の横" };
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Label("腕", GUILayout.Width(20)); arm = EditorGUILayout.Popup(arm, arms);
                    GUILayout.Label("脚", GUILayout.Width(20));
                    if (pose == 3) GUILayout.Label("固定"); else leg = EditorGUILayout.Popup(leg, Legs);
                    GUILayout.Label("反り", GUILayout.Width(35)); arch = EditorGUILayout.Popup(arch, Arch);
                }
            }
            else EditorGUILayout.HelpBox("初期設定の4姿勢を12.4秒で往復します。", MessageType.Info);
            int l = pose == 0 || pose == 3 ? 0 : leg + 1;
            string prefix = Pair07Stage.Stem(id,pose);
            clips ??= Pair07Stage.Load(id, pose);
            if (!clips.TryGetValue(prefix + "_M_" + l, out male) ||
                !clips.TryGetValue(prefix + (pose == 0 ? "_F_0_0_0" : $"_F_{l}_{arm+1}_{arch}"), out female) || !male || !female)
            {
                EditorGUILayout.HelpBox("読み込み中　" + prefix, MessageType.Info);
                clips = null;
                if (GUILayout.Button("再読み込み")) Repaint();
                return;
            }
            var rect = GUILayoutUtility.GetRect(100, 10000, 220, 10000, GUILayout.ExpandHeight(true));
            if (Event.current.type == EventType.Repaint && rect.width>0 && rect.height>0)
            {
                stage ??= new Pair07Stage(id);
                stage.Sample(male, female, time, showHair, fit, showMat);
                stage.Aim(yaw, pitch, zoom, rect.width / rect.height);
                stage.preview.BeginPreview(rect, GUIStyle.none);
                Texture result;
                try { stage.preview.Render(true); }
                finally { result = stage.preview.EndPreview(); }
                GUI.DrawTexture(rect, result, ScaleMode.StretchToFill, false);
                Rendered?.Invoke(result, female.name, time);
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(playing ? "停止" : "再生", GUILayout.Width(60))) playing = !playing;
                if (GUILayout.Button("−1", GUILayout.Width(38))) { playing=false; time=Mathf.Repeat(Mathf.Round(time*30)-1,Frames)/30; }
                if (GUILayout.Button("+1", GUILayout.Width(38))) { playing=false; time=Mathf.Repeat(Mathf.Round(time*30)+1,Frames)/30; }
                EditorGUI.BeginChangeCheck();
                int k=EditorGUILayout.IntSlider(Mathf.Clamp((int)(time*30)+1,1,Frames),1,Frames);
                if (EditorGUI.EndChangeCheck()) { playing=false; time=(k-1)/30f; }
                speed = EditorGUILayout.Slider(speed, .1f, 2f, GUILayout.Width(135));
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                showHair=GUILayout.Toggle(showHair,"髪", GUILayout.Width(45));
                GUILayout.Label("横", GUILayout.Width(17)); yaw=GUILayout.HorizontalSlider(yaw, -180, 180);
                GUILayout.Label("高さ", GUILayout.Width(32)); pitch=GUILayout.HorizontalSlider(pitch, 0, 89);
                GUILayout.Label("倍率", GUILayout.Width(32)); zoom=GUILayout.HorizontalSlider(zoom,.6f,2.6f);
                if (GUILayout.Button("視点を戻す", GUILayout.Width(90))) { yaw=114.5f; pitch=26.5f; zoom=1; }
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                fit=GUILayout.Toggle(fit,"接触・接地補正",GUILayout.Width(120));
                showMat=GUILayout.Toggle(showMat,"床",GUILayout.Width(45));
                if (GUILayout.Button("真横")) {yaw=90;pitch=3;zoom=1;}
                if (GUILayout.Button("上から")) {yaw=90;pitch=89;zoom=.78f;}
                if (GUILayout.Button("斜め前")) {yaw=65;pitch=29;zoom=.88f;}
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("男性　"+male.name)) Selection.activeObject=male;
                if (GUILayout.Button("女性　"+female.name)) Selection.activeObject=female;
            }
            GUILayout.Label((fit?"補正あり　／　":"旧表示・補正なし　／　")+"再生速度 " + speed.ToString("0.00") + " 倍", EditorStyles.miniLabel);
        }
    }
}

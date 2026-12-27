using System;
using LifeSimProto.Rear06;
using UnityEditor;
using UnityEngine;

namespace LifeSimProto.EditorTools
{
    internal sealed class Rear06Stage : IDisposable
    {
        internal const string Ids = "IQLM";
        internal static readonly string[] People = { "リア", "ティナ", "オルテンシア", "エルヴィラ" };
        internal static string PathFor(int index) => $"Assets/Proto/RearMotion06/Takes/D30_{Ids[index]}.rear06";
        internal static Rear06Take Load(int index) => AssetDatabase.LoadAssetAtPath<Rear06Take>(PathFor(index));
        internal enum Shot { Side, Angle, Above, Face, Man, Detail, Liquid, Only }
        internal static readonly string[] Shots = { "真横", "斜め", "上から", "女性の表情", "篤の表情", "手元", "液体", "液体だけ" };
        internal readonly PreviewRenderUtility Preview = new PreviewRenderUtility();
        internal Rear06Motion Motion { get; private set; }
        internal Rear06Take Take => Motion.Take;
        internal GameObject Pivot { get; private set; }
        internal Rear06Stage(Rear06Take take)
        {
            try
            {
                if (!take) throw new InvalidOperationException("反応06 の読み込みを確認してください。");
                Pivot = new GameObject("Rear06 Preview") { hideFlags = HideFlags.HideAndDontSave };
                Preview.AddSingleGO(Pivot);
                Motion = new Rear06Motion(take, Pivot.transform, true);
                var cam = Preview.camera;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(.44f,.51f,.585f);
                cam.orthographic = true;
                cam.nearClipPlane = .01f;
                cam.farClipPlane = 20f;
                cam.allowHDR = false;
                cam.allowMSAA = true;
            }
            catch { Dispose(); throw; }
        }
        internal void Pose(float time, Shot shot, bool hair, bool fluid, bool pad, bool dark = false)
        {
            if (Motion.TimeSeconds != time) Motion.Sample(time);
            var view = shot == Shot.Only ? Rear06Motion.View.Fluid : shot == Shot.Man ? Rear06Motion.View.Male :
                       shot == Shot.Face ? Rear06Motion.View.Female : Rear06Motion.View.Both;
            Motion.SetView(view, hair, fluid || shot == Shot.Only, pad, dark);
        }
        internal void Aim(Shot shot, float aspect, float yaw = 0, float tilt = 0, float zoom = 1, Vector2 pan = default)
        {
            var cam = Preview.camera;
            var focus = new Vector3(0, .555f, .017f);
            var offset = Vector3.left;
            float height = 1.2875f, width = 2.06f;
            switch (shot)
            {
                case Shot.Angle:
                    offset = new Vector3(-3, .65f, 1.36f);
                    break;
                case Shot.Above:
                    offset = new Vector3(-.015f, 1, 0);
                    focus.y = .36f;
                    height = 1.23f;
                    break;
                case Shot.Face:
                case Shot.Man:
                    bool man = shot == Shot.Man;
                    var rig = Motion.Rigs[man ? 0 : 1];
                    string id = Take.ActorId;
                    float h = man ? .085f : id == "Q" ? .048f : id == "L" ? .09f : id == "M" ? .072f : .070f;
                    var front = rig.HeadDelta.MultiplyVector(Vector3.forward);
                    focus = rig.Head.position + rig.HeadDelta.MultiplyVector(new Vector3(0, h, .063f));
                    float low = Mathf.Clamp01((.335f - rig.Head.position.y) / .075f);
                    float a = Mathf.Atan2(-front.y, front.z) - (4 + (man ? 0 : 10 * low)) * Mathf.Deg2Rad;
                    offset = new Vector3(man ? .24f : -.235f * (1 - low), -Mathf.Sin(a), Mathf.Cos(a));
                    width = height = man ? .36f : id == "Q" ? .337f : .397f;
                    break;
                case Shot.Detail:
                    focus = (Motion.Rigs[1].Hips.position + Motion.Rigs[0].Hips.position) * .5f + Vector3.up * .03f;
                    offset = new Vector3(-1,.18f,.17f);
                    height = .68f;
                    width = .89f;
                    break;
                case Shot.Liquid:
                    bool late = Motion.TimeSeconds >= 1245f/40;
                    focus = late ? new Vector3(0,.252f,-.057f) : new Vector3(0,.218f,-.06f);
                    offset = late ? new Vector3(-2,.324f,-.635f) : new Vector3(-.08f,.405f,-2);
                    height = late ? .515f : .60f;
                    width = late ? .821f : .956f;
                    break;
                case Shot.Only:
                    focus = new Vector3(0, .183f, -.06f);
                    offset = new Vector3(-2f,1.45f,-.53f);
                    height = .57f;
                    width = .57f;
                    break;
            }
            var baseRotation = Quaternion.LookRotation(-offset.normalized, Vector3.up);
            var rotation = Quaternion.AngleAxis(yaw, Vector3.up) * baseRotation * Quaternion.AngleAxis(tilt, Vector3.right);
            float vertical = Mathf.Max(height, width / Mathf.Max(.1f,aspect)) / zoom;
            focus += rotation * new Vector3(pan.x * vertical, pan.y * vertical, 0);
            cam.transform.SetPositionAndRotation(focus - rotation * Vector3.forward * 3, rotation);
            cam.orthographicSize = vertical * .5f;
            cam.aspect = aspect;
        }
        public void Dispose()
        {
            Motion?.Dispose();
            Motion = null;
            Preview.Cleanup();
        }
    }

    public sealed class Rear06Window : EditorWindow
    {
        internal const string Menu = "LifeSim/後背位/反応06 を再生";
        static readonly string[] Chapters = { "準備", "位置合わせ", "動き始め", "基本", "前傾", "加速", "絶頂", "しずく", "離れる前後" };
        static readonly int[] Starts = { 1,121,311,471,631,791,951,1071,1246 };
        static readonly float[] Rates = { .25f,.5f,1,1.5f,2 };
        static readonly string[] SpeedLabels = { "0.25 倍", "0.5 倍", "等速", "1.5 倍", "2 倍" };
        static readonly string[] Pulses = { "1回目", "2回目", "3回目", "4回目", "5回目" };
        static readonly int[] Offsets = { 0,25,48,64,80 };
        [SerializeField] int person, rate = 2;
        [SerializeField] bool hair = true, fluid = true, pad = true, loop, dark;
        [SerializeField] Rear06Stage.Shot shot;
        [SerializeField] double time;
        [SerializeField] float yaw, tilt, zoom = 1;
        [SerializeField] Vector2 pan;
        bool playing = true;
        double last;
        Rear06Stage stage;
        string error;
        internal static event Action<Rear06Window, Texture> Rendered;
        internal Rear06Stage Stage => stage;
        internal double Seconds => time;

        [MenuItem(Menu)]
        public static void Open() => ShowTake(0, 0, Rear06Stage.Shot.Side, true);
        internal static Rear06Window ShowTake(int index, float at, Rear06Stage.Shot preset, bool run)
        {
            var w = GetWindow<Rear06Window>("後背位　反応06");
            w.minSize = new Vector2(675, 440);
            w.Choose(index);
            w.time = at;
            w.playing = run;
            w.shot = preset;
            w.ResetCamera();
            w.last = EditorApplication.timeSinceStartup;
            w.Repaint();
            return w;
        }

        [UnityEditor.Callbacks.OnOpenAsset]
        static bool OpenAsset(EntityId id, int line)
        {
            var take = EditorUtility.EntityIdToObject(id) as Rear06Take;
            if (!take) return false;
            int k = Rear06Stage.Ids.IndexOf(take.ActorId, StringComparison.Ordinal);
            if (k < 0 || AssetDatabase.GetAssetPath(take) != Rear06Stage.PathFor(k)) return false;
            ShowTake(k, 0, Rear06Stage.Shot.Side, true);
            return true;
        }
        void Choose(int index)
        {
            if (person == index && stage != null && stage.Take) return;
            stage?.Dispose();
            stage = null;
            person = index;
            error = null;
            last = EditorApplication.timeSinceStartup;
        }
        void OnEnable() => last = EditorApplication.timeSinceStartup;
        void OnDisable()
        {
            stage?.Dispose();
            stage = null;
        }
        void Update()
        {
            double now = EditorApplication.timeSinceStartup;
            if (playing && stage != null && stage.Take)
            {
                time += (now - last) * Rates[rate];
                if (time >= stage.Take.Duration)
                {
                    if (loop) time %= stage.Take.Duration;
                    else { time = stage.Take.Duration; playing = false; }
                }
                Repaint();
            }
            last = now;
        }
        void Seek(float frame)
        {
            playing = false;
            time = Mathf.Clamp((frame - 1) / stage.Take.Fps, 0, stage.Take.Duration);
            Repaint();
        }
        void Toggle()
        {
            if (time >= stage.Take.Duration) time = 0;
            last = EditorApplication.timeSinceStartup;
            playing = !playing;
            Repaint();
        }
        void ResetCamera()
        {
            yaw = tilt = 0;
            zoom = 1;
            pan = Vector2.zero;
        }
        void Interact(Rect rect, float frame)
        {
            Event e = Event.current;
            if (e.type == EventType.KeyDown && !EditorGUIUtility.editingTextField)
            {
                if (e.keyCode == KeyCode.Space) Toggle();
                else if (e.keyCode == KeyCode.LeftArrow) Seek(Mathf.Round(frame * 2) / 2 - (e.shift ? .5f : 1));
                else if (e.keyCode == KeyCode.RightArrow) Seek(Mathf.Round(frame * 2) / 2 + (e.shift ? .5f : 1));
                else return;
                e.Use();
            }
            if (!rect.Contains(e.mousePosition)) return;
            if (e.type == EventType.ScrollWheel)
            {
                zoom = Mathf.Clamp(zoom * Mathf.Exp(-.088f * e.delta.y),.5f,6);
                e.Use(); Repaint();
            }
            else if (e.type == EventType.MouseDrag)
            {
                if (e.button == 0 && !e.shift)
                {
                    yaw = Mathf.Repeat(yaw + e.delta.x*.42f + 180,360)-180;
                    tilt = Mathf.Clamp(tilt - e.delta.y*.36f,-85,85);
                }
                else pan += new Vector2(-e.delta.x,e.delta.y) / rect.height;
                e.Use(); Repaint();
            }
            else if (e.type == EventType.MouseDown && e.clickCount == 2)
            {
                ResetCamera(); e.Use(); Repaint();
            }
        }
        void OnGUI()
        {
            int next = GUILayout.Toolbar(person, Rear06Stage.People);
            if (next != person) { Choose(next); Repaint(); GUIUtility.ExitGUI(); }
            if (stage == null && error == null)
            {
                try
                {
                    stage = new Rear06Stage(Rear06Stage.Load(person));
                    last = EditorApplication.timeSinceStartup;
                }
                catch (Exception e) { error = e.Message; Debug.LogException(e); }
            }
            if (stage == null)
            {
                EditorGUILayout.HelpBox(error, MessageType.Error);
                if (GUILayout.Button("読み込み直す")) { error = null; Repaint(); }
                return;
            }
            var take = stage.Take;
            float f = Mathf.Min(take.Frames, (float)time * take.Fps + 1);
            int chapter = 0;
            while (chapter + 1 < Starts.Length && f >= Starts[chapter + 1]) chapter++;
            int selected = GUILayout.Toolbar(chapter, Chapters);
            if (selected != chapter)
            {
                bool keep = playing;
                Seek(Starts[selected]);
                playing = keep;
            }
            var view = (Rear06Stage.Shot)GUILayout.Toolbar((int)shot, Rear06Stage.Shots);
            if (view != shot)
            {
                shot = view;
                ResetCamera();
                if (shot >= Rear06Stage.Shot.Liquid)
                {
                    fluid = pad = true;
                    if (f < 1075) { Seek(take.ReleaseFrame + 6); rate = 1; }
                }
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label($"篤 × {Rear06Stage.People[person]}　　{Chapters[chapter]}",EditorStyles.boldLabel);
                GUILayout.FlexibleSpace();
                GUILayout.Label($"{time:0.00} / {take.Duration:0.00} 秒　　{f:0.0} / {take.Frames} コマ　　{take.Fps} fps");
            }
            var rect = GUILayoutUtility.GetRect(100,10000,145,10000,GUILayout.ExpandHeight(true));
            Interact(rect,f);
            if (Event.current.type == EventType.Repaint && rect.width > 0 && rect.height > 0)
            {
                stage.Pose((float)time,shot,hair,fluid,pad,dark);
                stage.Preview.BeginPreview(rect, GUIStyle.none);
                Texture result;
                try
                {
                    stage.Aim(shot,rect.width / rect.height,yaw,tilt,zoom,pan);
                    stage.Preview.Render(true);
                }
                finally { result = stage.Preview.EndPreview(); }
                GUI.DrawTexture(rect,result,ScaleMode.StretchToFill,false);
                Rendered?.Invoke(this,result);
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(playing ? "一時停止" : "再生",GUILayout.Width(74))) Toggle();
                if (GUILayout.Button("先頭",GUILayout.Width(48))) Seek(1);
                if (GUILayout.Button("−1",GUILayout.Width(33))) Seek(Mathf.Round(f)-1);
                if (GUILayout.Button("−½",GUILayout.Width(33))) Seek(Mathf.Round(f*2)*.5f-.5f);
                if (GUILayout.Button("+½",GUILayout.Width(33))) Seek(Mathf.Round(f*2)*.5f+.5f);
                if (GUILayout.Button("+1",GUILayout.Width(33))) Seek(Mathf.Round(f)+1);
                EditorGUI.BeginChangeCheck();
                float position = GUILayout.HorizontalSlider(f,1,take.Frames);
                if (EditorGUI.EndChangeCheck()) Seek(Mathf.Round(position*2)*.5f);
                rate = EditorGUILayout.Popup(rate,SpeedLabels,GUILayout.Width(73));
                loop = GUILayout.Toggle(loop,"繰り返し",GUILayout.Width(82));
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("最初のしずく")) Seek(1075);
                if (GUILayout.Button("離れる直前")) Seek(take.ReleaseFrame-2);
                for (int i = 0; i < Pulses.Length; i++)
                    if (GUILayout.Button(Pulses[i])) Seek(take.ReleaseFrame + Offsets[i]);
                if (GUILayout.Button("床に広がる")) Seek(1352);
                if (GUILayout.Button("最後")) Seek(take.Frames);
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                hair = GUILayout.Toggle(hair,"髪",GUILayout.Width(44));
                pad = GUILayout.Toggle(pad,"マット",GUILayout.Width(67));
                using (new EditorGUI.DisabledScope(shot == Rear06Stage.Shot.Only))
                    fluid = GUILayout.Toggle(fluid,"液体",GUILayout.Width(55));
                if (shot == Rear06Stage.Shot.Only)
                    dark = GUILayout.Toggle(dark,"濃い背景",GUILayout.Width(80));
                GUILayout.Label("拡大",GUILayout.Width(38));
                zoom = GUILayout.HorizontalSlider(zoom,.5f,6,GUILayout.MinWidth(52));
                if (GUILayout.Button("視点を戻す")) ResetCamera();
                if (GUILayout.Button("篤のクリップ")) Selection.activeObject = take.Male;
                if (GUILayout.Button("女性のクリップ")) Selection.activeObject = take.Female;
                if (GUILayout.Button("再生データ")) EditorGUIUtility.PingObject(take);
            }
            GUILayout.Label("ドラッグで回転　　Shift＋ドラッグで移動　　ホイールで拡大　　スペースで再生・一時停止", EditorStyles.centeredGreyMiniLabel);
        }
    }
}

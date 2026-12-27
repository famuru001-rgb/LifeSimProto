using System;
using LifeSimProto.Rear06;
using UnityEditor;
using UnityEngine;
using Shot = LifeSimProto.EditorTools.Rear06Stage.Shot;

namespace LifeSimProto.EditorTools
{
    // Both versions use the existing paired player. Only the requested previews are instantiated.
    public sealed class Rear07Window : EditorWindow
    {
        internal const string Menu = "LifeSim/後背位/反応07 を再生";
        internal const string TakePath = "Assets/Proto/RearMotion06/Takes/D31_Q.rear06";
        internal enum Mode { Current, Previous, Both }
        static readonly string[] Modes = { "反応07", "反応06", "左 06　｜　右 07" };
        static readonly string[] Chapters = { "先頭", "位置合わせ", "基本姿勢", "肘で支える", "前傾", "加速", "絶頂", "しずく", "離れる直前", "最後" };
        static readonly int[] Starts = { 1,145,311,586,721,791,1021,1075 };
        static readonly float[] Rates = { .25f, .5f, 1, 1.5f, 2 };
        static readonly string[] Speeds = { "0.25 倍", "0.5 倍", "等速", "1.5 倍", "2 倍" };

        [SerializeField] Mode mode;
        [SerializeField] Shot shot;
        [SerializeField] double time;
        [SerializeField] int rate = 2;
        [SerializeField] bool playing, loop, hair = true, fluid = true, pad = true, dark;
        [SerializeField] float yaw, tilt, zoom = 1;
        [SerializeField] Vector2 pan;
        double last;
        Rear06Stage current, previous;
        string error;
        internal Rear06Stage Main => mode == Mode.Previous ? previous : current;
        internal Rear06Stage Left => mode == Mode.Both ? previous : Main;
        internal double Seconds => time;
        internal bool Running => playing;

        [MenuItem(Menu)]
        public static void Open()
        {
            var w = GetWindow<Rear07Window>("後背位　反応07");
            w.minSize = new Vector2(760, 440);
            w.Begin();
            w.Show();
        }

        [UnityEditor.Callbacks.OnOpenAsset]
        static bool OpenAsset(EntityId id, int line)
        {
            var take = EditorUtility.EntityIdToObject(id) as Rear06Take;
            if (!take || AssetDatabase.GetAssetPath(take) != TakePath) return false;
            Open();
            return true;
        }

        internal void Begin()
        {
            time = 0;
            playing = true;
            rate = 2;
            shot = Shot.Side;
            hair = fluid = pad = true;
            ResetCamera();
            Select(Mode.Current);
        }
        internal void Select(Mode value)
        {
            mode = value;
            error = null;
            last = EditorApplication.timeSinceStartup;
            Repaint();
        }
        internal void Prepare()
        {
            if (mode != Mode.Previous) Load(ref current, TakePath);
            if (mode != Mode.Current) Load(ref previous, Rear06Stage.PathFor(Rear06Stage.Ids.IndexOf('Q')));
            if (mode == Mode.Both && (current.Take.Frames != previous.Take.Frames || current.Take.Fps != previous.Take.Fps))
                throw new InvalidOperationException("反応06 と 07 の再生時間が一致しません。");
        }
        void Load(ref Rear06Stage stage, string path)
        {
            if (stage != null && stage.Take) return;
            stage?.Dispose();
            stage = null;
            var take = AssetDatabase.LoadAssetAtPath<Rear06Take>(path);
            if (!take || take.ActorId != "Q" || !take.Male || !take.Female)
                throw new InvalidOperationException("篤とティナのデータを確認してください。 " + path);
            stage = new Rear06Stage(take);
            last = EditorApplication.timeSinceStartup;
        }
        void OnEnable() => last = EditorApplication.timeSinceStartup;
        void OnDisable()
        {
            current?.Dispose();
            previous?.Dispose();
            current = previous = null;
        }
        void Update()
        {
            double now = EditorApplication.timeSinceStartup;
            if (playing && error == null && Main != null && Main.Take)
            {
                Advance(now - last);
                Repaint();
            }
            last = now;
        }
        internal void Advance(double delta)
        {
            if (!playing) return;
            time += Math.Max(0, delta) * Rates[rate];
            if (time < Main.Take.Duration) return;
            if (loop) time %= Main.Take.Duration;
            else { time = Main.Take.Duration; playing = false; }
        }
        internal void Seek(float frame)
        {
            playing = false;
            time = Math.Max(0, Math.Min((frame - 1d) / Main.Take.Fps, Main.Take.Duration));
            Repaint();
        }
        internal void Toggle()
        {
            if (time >= Main.Take.Duration) time = 0;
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
            var e = Event.current;
            if (e.type == EventType.KeyDown && !EditorGUIUtility.editingTextField)
            {
                if (e.keyCode == KeyCode.Space) Toggle();
                else if (e.keyCode == KeyCode.LeftArrow) Seek(Mathf.Round(frame*2)*.5f - (e.shift ? .5f : 1));
                else if (e.keyCode == KeyCode.RightArrow) Seek(Mathf.Round(frame*2)*.5f + (e.shift ? .5f : 1));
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
        internal void Pose(Rear06Stage stage, float aspect)
        {
            stage.Pose((float)time,shot,hair,fluid,pad,dark);
            stage.Aim(shot,aspect,yaw,tilt,zoom,pan);
        }
        void Draw(Rear06Stage stage, Rect area)
        {
            stage.Preview.BeginPreview(area, GUIStyle.none);
            Texture result;
            try
            {
                Pose(stage,area.width / area.height);
                stage.Preview.Render(true);
            }
            finally { result = stage.Preview.EndPreview(); }
            GUI.DrawTexture(area,result,ScaleMode.StretchToFill,false);
            var tag = new Rect(area.x+8,area.y+8,66,21);
            EditorGUI.DrawRect(tag,new Color(.05f,.08f,.12f,.82f));
            GUI.Label(new Rect(tag.x+8,tag.y+1,53,19),stage == current ? "反応07" : "反応06",EditorStyles.whiteBoldLabel);
        }
        void OnGUI()
        {
            var next = (Mode)GUILayout.Toolbar((int)mode,Modes);
            if (next != mode) { Select(next); GUIUtility.ExitGUI(); }
            if (error == null)
            {
                try { Prepare(); }
                catch (Exception ex) { error = ex.Message; Debug.LogException(ex); }
            }
            if (error != null)
            {
                EditorGUILayout.HelpBox(error, MessageType.Error);
                if (GUILayout.Button("読み込み直す")) Select(mode);
                return;
            }
            var take = Main.Take;
            using (new EditorGUILayout.HorizontalScope())
            {
                for (int i=0; i<Chapters.Length; i++)
                    if (GUILayout.Button(Chapters[i],EditorStyles.miniButton))
                        Seek(i < Starts.Length ? Starts[i] : i == Starts.Length ? take.ReleaseFrame-2 : take.Frames);
            }
            var view = (Shot)GUILayout.Toolbar((int)shot,Rear06Stage.Shots);
            if (view != shot)
            {
                shot = view;
                ResetCamera();
                if (shot >= Shot.Liquid)
                {
                    fluid = pad = true;
                    if (time < 1074d / take.Fps) Seek(take.ReleaseFrame + 6);
                }
            }
            float frame = Mathf.Min(take.Frames,(float)time * take.Fps + 1);
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("篤 × ティナ　　" + Modes[(int)mode],EditorStyles.boldLabel);
                GUILayout.FlexibleSpace();
                GUILayout.Label($"{time:0.00} / {take.Duration:0.00} 秒　　 {frame:0.0} / {take.Frames} コマ　　 {take.Fps} fps");
            }
            var rect = GUILayoutUtility.GetRect(100,10000,140,10000,GUILayout.ExpandHeight(true));
            Interact(rect,frame);
            if (Event.current.type == EventType.Repaint && rect.width > 6 && rect.height > 0)
            {
                if (mode == Mode.Both)
                {
                    float width = Mathf.Floor((rect.width-2)/2);
                    Draw(previous,new Rect(rect.x,rect.y,width,rect.height));
                    Draw(current,new Rect(rect.xMax-width,rect.y,width,rect.height));
                }
                else Draw(Main,rect);
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(playing ? "一時停止" : "再生",GUILayout.Width(76))) Toggle();
                if (GUILayout.Button("−1",GUILayout.Width(34))) Seek(Mathf.Round(frame)-1);
                if (GUILayout.Button("−½",GUILayout.Width(34))) Seek(Mathf.Round(frame*2)*.5f-.5f);
                if (GUILayout.Button("+½",GUILayout.Width(34))) Seek(Mathf.Round(frame*2)*.5f+.5f);
                if (GUILayout.Button("+1",GUILayout.Width(34))) Seek(Mathf.Round(frame)+1);
                EditorGUI.BeginChangeCheck();
                float value = GUILayout.HorizontalSlider(frame,1,take.Frames);
                if (EditorGUI.EndChangeCheck()) Seek(Mathf.Round(value*2)*.5f);
                rate = EditorGUILayout.Popup(rate,Speeds,GUILayout.Width(82));
                loop = GUILayout.Toggle(loop,"繰り返し",GUILayout.Width(82));
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                hair = GUILayout.Toggle(hair,"髪",GUILayout.Width(42));
                pad = GUILayout.Toggle(pad,"マット",GUILayout.Width(65));
                using (new EditorGUI.DisabledScope(shot == Shot.Only))
                    fluid = GUILayout.Toggle(fluid,"液体",GUILayout.Width(55));
                if (shot == Shot.Only) dark = GUILayout.Toggle(dark,"濃い背景",GUILayout.Width(84));
                GUILayout.Label("拡大",GUILayout.Width(38));
                zoom = GUILayout.HorizontalSlider(zoom,.5f,6,GUILayout.MinWidth(48));
                if (GUILayout.Button("視点を戻す")) ResetCamera();
                if (GUILayout.Button("篤のクリップ")) Selection.activeObject = take.Male;
                if (GUILayout.Button("ティナのクリップ")) Selection.activeObject = take.Female;
                if (GUILayout.Button("再生データ")) EditorGUIUtility.PingObject(take);
            }
            GUILayout.Label("スペースで再生・一時停止　　左右キーでコマ送り　　ドラッグで回転　　Shift＋ドラッグで移動　　ホイールで拡大",EditorStyles.centeredGreyMiniLabel);
        }
    }
}

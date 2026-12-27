using System;
using LifeSimProto.Rear06;
using UnityEditor;
using UnityEngine;
using Shot = LifeSimProto.EditorTools.Rear06Stage.Shot;

namespace LifeSimProto.EditorTools
{
    // Both versions use the existing paired player. Only the requested previews are instantiated.
    public sealed class Rear07BodiesWindow : EditorWindow
    {
        internal const string Menu = "LifeSim/後背位/反応07 体型別に再生";
        internal static string PathFor(int i) => $"Assets/Proto/RearMotion06/Takes/D31_{Rear06Stage.Ids[i]}.rear06";
        internal enum Mode { Current, Previous, Both, Grid }
        static readonly string[] Modes = { "反応07", "反応06", "左 06　｜　右 07", "4人の反応07" };
        static readonly string[] Chapters = { "先頭", "位置合わせ", "基本姿勢", "肘で支える", "前傾", "加速", "絶頂", "しずく", "離れる直前", "最後" };
        static readonly int[] Starts = { 1,145,311,586,721,791,1021,1075 };
        static readonly float[] Rates = { .25f, .5f, 1, 1.5f, 2 };
        static readonly string[] Speeds = { "0.25 倍", "0.5 倍", "等速", "1.5 倍", "2 倍" };

        [SerializeField] Mode mode;
        [SerializeField] int person;
        [SerializeField] Shot shot;
        [SerializeField] double time;
        [SerializeField] int rate = 2;
        [SerializeField] bool playing, loop, hair = true, fluid = true, pad = true, dark;
        [SerializeField] float yaw, tilt, zoom = 1;
        [SerializeField] Vector2 pan;
        double last;
        // A grid uses four 07 takes. Keep only the requested pair outside the grid.
        readonly Rear06Stage[] stages = new Rear06Stage[4];
        Rear06Stage current => stages[person];
        Rear06Stage previous;
        internal Rear06Stage At(int i) => stages[i];
        internal int Person => person;
        string Actor => Rear06Stage.People[person];
        string error;
        internal Rear06Stage Main => mode == Mode.Previous ? previous : current;
        internal Rear06Stage Left => mode == Mode.Both ? previous : Main;
        internal double Seconds => time;
        internal bool Running => playing;

        [MenuItem(Menu)]
        public static void Open() => ShowPerson(0);

        static void ShowPerson(int index)
        {
            var w = GetWindow<Rear07BodiesWindow>("反応07　体型別");
            w.minSize = new Vector2(800, 500);
            w.Pick(index);
            w.Begin();
            w.Show();
        }

        [UnityEditor.Callbacks.OnOpenAsset]
        static bool OpenAsset(EntityId id, int line)
        {
            var take = EditorUtility.EntityIdToObject(id) as Rear06Take;
            if (!take || string.IsNullOrEmpty(take.ActorId)) return false;
            int i = Rear06Stage.Ids.IndexOf(take.ActorId,StringComparison.Ordinal);
            // The original 07 window retains the approved Tina double-click shortcut.
            if (i < 0 || take.ActorId == "Q" || AssetDatabase.GetAssetPath(take) != PathFor(i)) return false;
            ShowPerson(i);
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
        internal void Pick(int i)
        {
            if (i < 0 || i >= stages.Length) throw new ArgumentOutOfRangeException(nameof(i));
            if (i != person)
            {
                Release(ref previous);
                person = i;
            }
            // A name click in the four-person view opens that 07 take at the same clock time.
            Select(mode == Mode.Grid ? Mode.Current : mode);
        }
        internal void Prepare()
        {
            for (int i=0; i<stages.Length; i++)
            {
                if (i != person && mode != Mode.Grid) Release(ref stages[i]);
                else if (mode != Mode.Previous) Load(ref stages[i],PathFor(i),i);
            }
            if (mode == Mode.Previous || mode == Mode.Both)
                Load(ref previous,Rear06Stage.PathFor(person),person);
            else if (mode == Mode.Grid) Release(ref previous);
        }
        void Load(ref Rear06Stage stage, string path, int i)
        {
            if (stage != null && stage.Take) return;
            Release(ref stage);
            var take = AssetDatabase.LoadAssetAtPath<Rear06Take>(path);
            if (!take || take.ActorId != Rear06Stage.Ids[i].ToString() || !take.Male || !take.Female ||
                take.Fps != 40 || take.Frames != 1370)
                throw new InvalidOperationException(Rear06Stage.People[i]+"の再生データを確認してください。 " + path);
            stage = new Rear06Stage(take);
            last = EditorApplication.timeSinceStartup;
        }
        static void Release(ref Rear06Stage stage)
        {
            stage?.Dispose();
            stage = null;
        }
        void OnEnable()
        {
            person = Mathf.Clamp(person,0,stages.Length-1);
            last = EditorApplication.timeSinceStartup;
        }
        void OnDisable()
        {
            for (int i=0; i<stages.Length; i++) Release(ref stages[i]);
            Release(ref previous);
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
            string name = Rear06Stage.People[Rear06Stage.Ids.IndexOf(stage.Take.ActorId,StringComparison.Ordinal)];
            string caption = (stage == previous ? "06　" : "07　")+name;
            var tag = new Rect(area.x+8,area.y+8,EditorStyles.whiteBoldLabel.CalcSize(new GUIContent(caption)).x+18,22);
            EditorGUI.DrawRect(tag,new Color(.05f,.08f,.12f,.82f));
            GUI.Label(new Rect(tag.x+8,tag.y+1,tag.width-10,19),caption,EditorStyles.whiteBoldLabel);
        }
        int FirstRelease()
        {
            int f=Main.Take.ReleaseFrame;
            foreach (var stage in stages) if (stage != null) f=Mathf.Min(f,stage.Take.ReleaseFrame);
            return f;
        }
        void OnGUI()
        {
            int nextPerson = GUILayout.Toolbar(mode == Mode.Grid ? -1 : person, Rear06Stage.People);
            if (nextPerson >= 0 && (mode == Mode.Grid || nextPerson != person))
            {
                Pick(nextPerson);
                GUIUtility.ExitGUI();
            }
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
                        Seek(i < Starts.Length ? Starts[i] : i == Starts.Length ? (mode == Mode.Grid ? FirstRelease() : take.ReleaseFrame)-2 : take.Frames);
            }
            var view = (Shot)GUILayout.Toolbar((int)shot,Rear06Stage.Shots);
            if (view != shot)
            {
                shot = view;
                ResetCamera();
                if (shot >= Shot.Liquid)
                {
                    fluid = pad = true;
                    if (time < 1074d / take.Fps) Seek(mode == Mode.Grid ? 1273 : take.ReleaseFrame + 6);
                }
            }
            float frame = Mathf.Min(take.Frames,(float)time * take.Fps + 1);
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(mode == Mode.Grid ? "篤 × 4人　　反応07　同時刻" : "篤 × " + Actor + "　　" + Modes[(int)mode],EditorStyles.boldLabel);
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
                else if (mode == Mode.Grid)
                {
                    float width = Mathf.Floor((rect.width-2)/2);
                    float height = Mathf.Floor((rect.height-2)/2);
                    for (int i=0; i<stages.Length; i++)
                        Draw(stages[i],new Rect(rect.x+(i%2)*(width+2),rect.y+(i/2)*(height+2),width,height));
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
                if (mode == Mode.Grid)
                    GUILayout.Label("名前を押すと同じ時刻で1人を表示",EditorStyles.centeredGreyMiniLabel);
                else
                {
                    if (GUILayout.Button("篤のクリップ")) Selection.activeObject = take.Male;
                    if (GUILayout.Button(Actor+"のクリップ")) Selection.activeObject = take.Female;
                    if (GUILayout.Button("再生データ")) EditorGUIUtility.PingObject(take);
                }
            }
            GUILayout.Label("スペースで再生・一時停止　　左右キーでコマ送り　　ドラッグで回転　　Shift＋ドラッグで移動　　ホイールで拡大",EditorStyles.centeredGreyMiniLabel);
        }
    }
}

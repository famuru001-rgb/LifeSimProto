using System;
using System.Linq;
using System.IO;
using UnityEngine;
using UnityEditor;

namespace LifeSimProto.EditorTools
{
    // 通し再生は公開済みの32.8秒と同じ順序。区切りの重複コマを再生しない。
    internal sealed class Pair09Player : IDisposable
    {
        internal static readonly int[] Starts = {0,120,168,288,372,492,612,732,852,936,984};
        static readonly int[] Order = {1,0,4,0,2,0,3,0,0,0};
        static readonly int[] Offset = {0,0,0,48,0,132,0,252,372,456};
        internal static int Length(int mode) => mode == 5 ? 984 : mode == 0 ? 504 : 120;
        internal static readonly string[] People={"Lia","Tina","Ortensia","Elvira"};
        internal readonly int person;
        internal string Key(int i) => People[person]+(person==0?"08_":"09_") + (i==0 ? "Transition07" : "M0"+i);
        internal readonly AnimationClip[] man = new AnimationClip[5], woman = new AnimationClip[5];
        readonly Pair07Stage[] stages = new Pair07Stage[5];

        internal Pair09Player(int person)
        {
            this.person=person;
            try
            {
                for (int i=0;i<5;i++)
                {
                    string stem = Key(i);
                    var set = AssetDatabase.LoadAllAssetsAtPath("Assets/Proto/PairMotion"+(person==0?"08/":"09/")+stem+(person==0?".pair08":".pair09"))
                        .OfType<AnimationClip>().ToDictionary(c=>c.name);
                    man[i] = set[stem+"_M_Atsushi"];
                    woman[i] = set[stem+"_F_"+People[person]];
                    // 補正データの展開を切り替え前に済ませる。
                    stages[i] = new Pair07Stage(Pair07Stage.Ids[person]);
                    stages[i].Sample(man[i],woman[i],0);
                }
            }
            catch { Dispose(); throw; }
        }
        internal static int Resolve(int mode, float frame, out float local)
        {
            local=frame;
            if (mode!=5) return mode;
            int j=0;
            while(j<Order.Length-1 && frame>=Starts[j+1]) j++;
            local=Offset[j]+(frame-Starts[j]);
            return Order[j];
        }
        internal Pair07Stage Sample(int mode, float frame, bool hair=true, bool floor=true)
        {
            int i=Resolve(mode,frame,out float local);
            var s=stages[i];
            s.Sample(man[i],woman[i],local/30f,hair,true,floor);
            return s;
        }
        internal void Aim(Pair07Stage s,float yaw,float pitch,float zoom,float aspect)
        {
            var cam=s.preview.camera;
            bool tall=person>=2;
            cam.orthographicSize=Mathf.Max(tall ? .84f:.74f,(tall?1.32f:1.18f)/aspect)/zoom;
            cam.transform.rotation=Quaternion.Euler(pitch,yaw,0);
            cam.transform.position=new Vector3(0,tall ? .39f:.34f,-.135f)-cam.transform.forward*4f;
        }
        public void Dispose() { foreach(var s in stages) s?.Dispose(); }
    }

    public sealed class Pair09Window : EditorWindow
    {
        internal const string Menu="LifeSim/正常位/体型別 M01〜M04・姿勢移行07 を再生";
        static readonly string[] Names={"姿勢移行07","M01 覆いかぶさる","M02 腰に手","M03 膝裏を支える","M04 前傾","通し再生"};
        static readonly int[] Choices={5,1,4,2,3,0};
        static readonly string[] Tabs={"通し","M01","M04","M02","M03","移行07"};
        static readonly string[] Rates={"0.25倍","0.5倍","等速","1.5倍"};
        static readonly float[] Speeds={.25f,.5f,1,1.5f};
        int tab, rate=2, person=1;
        bool playing=true,hair=true,floor=true;
        float frame,yaw=114.5f,pitch=26.5f,zoom=1;
        double last;
        Pair09Player player;
        string error;
        internal void SelectPerson(int value) { person=value; Repaint(); }
        internal static event Action<Texture,float> Rendered;
        [MenuItem(Menu)]
        public static void ShowPreview()
        {
            var w=GetWindow<Pair09Window>("4人の体型別モーション");
            w.minSize=new Vector2(560,420);
            w.Show();
        }
        void OnEnable() { last=EditorApplication.timeSinceStartup; EditorApplication.update+=Tick; }
        void OnDisable() { EditorApplication.update-=Tick; player?.Dispose(); player=null; }
        void Tick()
        {
            double now=EditorApplication.timeSinceStartup, dt=now-last;
            if(dt<1.0/65) return;
            last=now;
            if(!playing || player==null) return;
            if(dt<.35) frame=Mathf.Repeat(frame+(float)dt*30*Speeds[rate],Pair09Player.Length(Choices[tab]));
            Repaint();
        }
        void Seek(int k,int n) { frame=Mathf.Repeat(k,n);playing=false;Repaint(); }
        void OnGUI()
        {
            if(player!=null && player.person!=person){player.Dispose();player=null;}
            if(player==null && error==null)
            {
                try { player=new Pair09Player(person); last=EditorApplication.timeSinceStartup; }
                catch(Exception e) { error=e.Message; }
            }
            if(player==null)
            {
                EditorGUILayout.HelpBox("読み込みを確認してください　"+error,MessageType.Warning);
                if(GUILayout.Button("再読み込み")) error=null;
                return;
            }
            int nextPerson=GUILayout.Toolbar(person,Pair07Stage.Labels);
            if(nextPerson!=person)
            {
                player.Dispose(); player=null; person=nextPerson;
                Repaint(); GUIUtility.ExitGUI();
            }
            int next=GUILayout.Toolbar(tab,Tabs);
            if(next!=tab) {tab=next;frame=0;last=EditorApplication.timeSinceStartup;}
            int mode=Choices[tab], n=Pair09Player.Length(mode);
            int pose=Pair09Player.Resolve(mode,frame,out float local);
            using(new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(Pair07Stage.Labels[person]+" × 篤　　"+Names[pose],EditorStyles.boldLabel);
                GUILayout.FlexibleSpace();
                GUILayout.Label($"{frame/30:0.00} / {n/30f:0.0} 秒　　接触・接地補正あり");
            }
            var rect=GUILayoutUtility.GetRect(100,10000,215,10000,GUILayout.ExpandHeight(true));
            if(Event.current.type==EventType.Repaint && rect.width>0 && rect.height>0)
            {
                var s=player.Sample(mode,frame,hair,floor);
                player.Aim(s,yaw,pitch,zoom,rect.width/rect.height);
                s.preview.BeginPreview(rect,GUIStyle.none);
                Texture image;
                try {s.preview.Render(true);} finally {image=s.preview.EndPreview();}
                GUI.DrawTexture(rect,image,ScaleMode.StretchToFill,false);
                Rendered?.Invoke(image,frame);
            }
            using(new EditorGUILayout.HorizontalScope())
            {
                if(GUILayout.Button(playing?"停止":"再生",GUILayout.Width(55))) playing=!playing;
                if(GUILayout.Button("先頭",GUILayout.Width(48))) Seek(0,n);
                if(GUILayout.Button("−1",GUILayout.Width(36))) Seek((int)frame-1,n);
                if(GUILayout.Button("+1",GUILayout.Width(36))) Seek((int)frame+1,n);
                EditorGUI.BeginChangeCheck();
                int k=EditorGUILayout.IntSlider((int)frame+1,1,n);
                if(EditorGUI.EndChangeCheck()) Seek(k-1,n);
                rate=EditorGUILayout.Popup(rate,Rates,GUILayout.Width(75));
            }
            using(new EditorGUILayout.HorizontalScope())
            {
                hair=GUILayout.Toggle(hair,"髪",GUILayout.Width(44));
                floor=GUILayout.Toggle(floor,"床",GUILayout.Width(44));
                if(GUILayout.Button("斜め")) {yaw=114.5f;pitch=26.5f;zoom=1;}
                if(GUILayout.Button("真横")) {yaw=90;pitch=3;zoom=1;}
                if(GUILayout.Button("上から")) {yaw=90;pitch=89;zoom=.78f;}
                if(GUILayout.Button("篤のクリップ")) Selection.activeObject=player.man[pose];
                if(GUILayout.Button(Pair07Stage.Labels[person]+"のクリップ")) Selection.activeObject=player.woman[pose];
            }
            using(new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("横");yaw=GUILayout.HorizontalSlider(yaw,-180,180);
                GUILayout.Label("高さ");pitch=GUILayout.HorizontalSlider(pitch,0,89);
                GUILayout.Label("倍率");zoom=GUILayout.HorizontalSlider(zoom,.6f,2.6f);
            }
        }
    }
}

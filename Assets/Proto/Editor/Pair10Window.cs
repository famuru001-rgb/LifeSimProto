using System;
using System.Linq;
using System.IO;
using UnityEngine;
using UnityEditor;

namespace LifeSimProto.EditorTools
{
    public sealed class Pair10Window : EditorWindow
    {
        internal const string Menu="LifeSim/正常位/体型自動調整 M01〜M04・姿勢移行07 を再生";
        static readonly string[] Names={"姿勢移行07","M01 覆いかぶさる","M02 腰に手","M03 膝裏を支える","M04 前傾","通し再生"};
        static readonly int[] Choices={5,1,4,2,3,0};
        static readonly string[] Tabs={"通し","M01","M04","M02","M03","移行07"};
        static readonly string[] Rates={"0.25倍","0.5倍","等速","1.5倍"};
        static readonly float[] Speeds={.25f,.5f,1,1.5f};
        int tab,rate=2;
        static readonly string[] Ids={"AE","C","H","R","Q","I","L","M"};
        static readonly string[] Labels={"メリッサ","ルピナ","ニナ","ティア","ティナ","リア","オルテンシア","エルヴィラ"};
        [SerializeField] GameObject model;
        [SerializeField] float size=100,leg=100,width=100;
        bool dirty=true,solve=true;
        double changed;
        string ModelName
        {
            get
            {
                if(!model)return "モデル未選択";
                int index=Array.IndexOf(Ids,model.name.StartsWith("Char")?model.name.Substring(4):"");
                return index<0?model.name:Labels[index];
            }
        }
        internal void SelectModel(GameObject obj,float h=100,float l=100,float b=100)
        {
            model=obj;size=h;leg=l;width=b;dirty=true;changed=0;Repaint();
        }
        bool playing=true,hair=true,floor=true;
        float frame,yaw=114.5f,pitch=26.5f,zoom=1;
        double last;
        Pair10Player player;
        string error;
        
        internal static event Action<Texture,float> Rendered;
        [MenuItem(Menu)]
        public static void ShowPreview()
        {
            var w=GetWindow<Pair10Window>("体型自動調整 10");
            w.minSize=new Vector2(650,560);
            w.Show();
        }
        void OnEnable() { if(!model)model=Pair10Fit.Asset("AE");dirty=true; last=EditorApplication.timeSinceStartup; EditorApplication.update+=Tick; }
        void OnDisable() { EditorApplication.update-=Tick; player?.Dispose(); player=null; }
        void Tick()
        {
            double now=EditorApplication.timeSinceStartup, dt=now-last;
            if(dt<1.0/65) return;
            last=now;
            if(dirty){Repaint();return;}
            if(!playing || player==null) return;
            if(dt<.35) frame=Mathf.Repeat(frame+(float)dt*30*Speeds[rate],Pair09Player.Length(Choices[tab]));
            Repaint();
        }
        void Seek(int k,int n) { frame=Mathf.Repeat(k,n);playing=false;Repaint(); }
        void OnGUI()
        {
            using(new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("対象 FBX",GUILayout.Width(65));
                var pick=(GameObject)EditorGUILayout.ObjectField(model,typeof(GameObject),false);
                if(pick!=model)SelectModel(pick);
                if(GUILayout.Button("元の体型に戻す",GUILayout.Width(120)))SelectModel(model);
            }
            using(new EditorGUILayout.HorizontalScope())
                for(int i=0;i<Ids.Length;i++)
                    if(GUILayout.Toggle(model && model.name=="Char"+Ids[i],Labels[i],EditorStyles.miniButton)&&(!model||model.name!="Char"+Ids[i]))SelectModel(Pair10Fit.Asset(Ids[i]));
            using(new EditorGUILayout.HorizontalScope())
            {
                EditorGUI.BeginChangeCheck();
                float Slider(string label,float value,float lo,float hi)
                {
                    GUILayout.Label(label,GUILayout.Width(40));
                    return Mathf.Round(EditorGUILayout.Slider(value,lo,hi));
                }
                size=Slider("身長%",size,90,110);
                leg=Slider("脚長%",leg,90,110);
                width=Slider("腰幅%",width,85,115);
                if(EditorGUI.EndChangeCheck()){dirty=true;changed=EditorApplication.timeSinceStartup;}
            }
            if(dirty && EditorApplication.timeSinceStartup-changed>.18 && Event.current.type==EventType.Layout)
            {
                player?.Dispose();player=null;dirty=false;error=null;
                try { player=new Pair10Player(model,size/100f,leg/100f,width/100f); }
                catch(Exception ex) {error=ex.Message;}
                last=EditorApplication.timeSinceStartup;
            }
            if(player==null)
            {
                EditorGUILayout.HelpBox(error??"体型を計測しています",error==null?MessageType.Info:MessageType.Warning);
                return;
            }
            var a=player.target;
            using(new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label($"全高 {a.height*100:F1} cm　脚 {a.leg*100:F1} cm　腰幅 {a.width*200:F1} cm　基準 {Pair07Stage.Labels[player.anchor]}");
                using(new EditorGUI.DisabledScope(player.exact))
                  solve=GUILayout.Toggle(solve,"自動補正",GUILayout.Width(92));
            }
            if(!player.exact && solve && player.current!=null && (player.current.reach>.002f||player.current.correction>.035f||player.current.remaining>0))
                GUILayout.Label("接触、可動域または表面補正に注意が必要です。真横と上からも確認してください。",EditorStyles.miniLabel);
            else GUILayout.Label("共通素体用の確認表示。体型の数値は選択したモデルを100%とした比率です。",EditorStyles.miniLabel);
            int next=GUILayout.Toolbar(tab,Tabs);
            if(next!=tab) {tab=next;frame=0;last=EditorApplication.timeSinceStartup;}
            int mode=Choices[tab], n=Pair09Player.Length(mode);
            int pose=Pair09Player.Resolve(mode,frame,out float local);
            using(new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(ModelName+" × 篤　　"+Names[pose],EditorStyles.boldLabel);
                GUILayout.FlexibleSpace();
                GUILayout.Label($"{frame/30:0.00} / {n/30f:0.0} 秒　　{(dirty?"再計算中":player.exact?"採用設定":solve?"自動調整":"補正前")}");
            }
            var rect=GUILayoutUtility.GetRect(100,10000,215,10000,GUILayout.ExpandHeight(true));
            if(Event.current.type==EventType.Repaint && rect.width>0 && rect.height>0)
            {
                var s=player.Sample(mode,frame,hair,floor,solve);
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
                if(GUILayout.Button("視点を戻す")){yaw=114.5f;pitch=26.5f;zoom=1;}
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

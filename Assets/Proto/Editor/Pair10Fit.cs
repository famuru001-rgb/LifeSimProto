using System;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using Object=UnityEngine.Object;

namespace LifeSimProto.EditorTools
{
    // 評価専用。FBXの共有メッシュ、アバター、アニメーションは変更しない。
    internal sealed class Pair10Fit : IDisposable
    {
        internal static string Name(Transform t) => t.name.Substring(t.name.LastIndexOf(':')+1);
        internal static GameObject Asset(string id) => AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Proto/Resources/Chars/{id}/Char{id}.fbx");
        internal static readonly string[] Side={"Left","Right"};
        internal static float Ease(float x,float a,float b)=>Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,x));
        internal static Dictionary<string,Transform> Map(GameObject go) =>
            go.GetComponentsInChildren<Transform>(true).GroupBy(Name).ToDictionary(g=>g.Key,g=>g.First());
        static bool Main(SkinnedMeshRenderer m)=>m.name.StartsWith("Body_") && !m.name.EndsWith("Head") &&
            !m.name.Contains("Uniform") && !m.name.Contains("Underwear") && !m.name.Contains("Join") && !m.name.Contains("Genital");
        internal sealed class Profile
        {
            internal readonly GameObject asset;
            internal readonly Dictionary<string,Transform> rig;
            internal readonly SkinnedMeshRenderer body;
            internal readonly float height,leg,thigh,width,back;
            internal readonly float scale,legs,hips;
            internal Vector3 Rest(Vector3 v)
            {
                float y=rig["Hips"].position.y;
                float w=1+(hips-1)*Ease(v.y,y*.38f,y*.94f)*(1-Ease(v.y,y*1.02f,y*1.4f));
                v.x*=w;
                v.y+=(legs-1)*Mathf.Clamp(v.y-.075f,0,y-.075f)*(1-Ease(v.y,y,height/scale));
                return v*scale;
            }
            internal Profile(GameObject obj,float factor=1,float legFactor=1,float breadth=1)
            {
                asset=obj;
                if(!asset || !AssetDatabase.GetAssetPath(asset).EndsWith(".fbx",StringComparison.OrdinalIgnoreCase))
                    throw new ArgumentException("Project から共通素体の FBX を選択してください。");
                rig=Map(asset);
                foreach(var n in new[]{"Hips","Spine","Spine1","Spine2","Neck","Head","LeftUpLeg","RightUpLeg","LeftLeg","RightLeg","LeftFoot","RightFoot","LeftHand","RightHand","LeftArm","RightArm","LeftForeArm","RightForeArm"})
                    if(!rig.ContainsKey(n))throw new ArgumentException("必要な骨がありません　"+n);
                var meshes=asset.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                body=meshes.Where(Main).OrderByDescending(o=>o.sharedMesh.vertexCount).FirstOrDefault();
                if(!body)throw new ArgumentException("Body_ の全身メッシュが必要です。");
                scale=factor;legs=legFactor;hips=breadth;
                float top=0,bottom=10;
                var hp=rig["Hips"].position;
                foreach(var m in meshes.Where(x=>x==body||(x.name.EndsWith("Head")||x.name=="Face_Main")))
                {
                    var mat=m.transform.localToWorldMatrix;
                    foreach(var v in m.sharedMesh.vertices)
                    {
                        var p=mat.MultiplyPoint3x4(v);
                        top=Mathf.Max(top,p.y);bottom=Mathf.Min(bottom,p.y);
                        if(m==body && Mathf.Abs(p.y-hp.y)<.05f)
                        {
                            width=Mathf.Max(width,Mathf.Abs(p.x-hp.x)*breadth*factor);
                            back=Mathf.Max(back,(hp.z-p.z)*factor);
                        }
                    }
                }
                height=(top-bottom)*factor;
                thigh=(Rest(rig["LeftLeg"].position)-Rest(rig["LeftUpLeg"].position)).magnitude;
                leg=thigh+(Rest(rig["LeftLeg"].position)-Rest(rig["LeftFoot"].position)).magnitude;
                if(height<1.15f||height>2.25f||leg<.48f||leg>1.23f||width<.08f||width>.38f||bottom>.14f)
                    throw new ArgumentException("寸法か軸が共通素体の範囲外です。立ち姿・メートル単位の FBX を確認してください。");
            }
            internal float Score(Profile q)
            {
                float Sq(float x)=>x*x;
                return Sq(height-q.height)*.4f+Sq(leg-q.leg)*3+Sq(thigh-q.thigh)*2+Sq(width-q.width)*7+Sq(back-q.back)*3;
            }
        }
        internal sealed class Bone
        {
            internal string name;
            internal Vector3 rest,pos;
            internal Quaternion delta=Quaternion.identity;
            internal Bone parent;
            internal Transform src,baseBone;
            internal bool driven;
            internal Matrix4x4 matrix;
            internal void Eval()
            {
                delta=driven ? src.rotation*Quaternion.Inverse(baseBone.rotation) : parent.delta;
                pos=parent.pos+parent.delta*(rest-parent.rest);
            }
            internal void Matrix() {matrix=Matrix4x4.Rotate(delta);matrix.SetColumn(3,(Vector4)(pos-delta*rest)+new Vector4(0,0,0,1));}
        }
        internal sealed class Skin
        {
            internal Mesh mesh;
            internal Renderer renderer;
            internal Vector3[] v,rest;
            internal Bone[] bones;
            internal BoneWeight[] weights;
            internal bool hair;
            internal int[] region;
            internal int[] triangles;
            internal Skin(Pair10Fit owner,SkinnedMeshRenderer skin,bool isHair,Material mat)
            {
                var original=skin.sharedMesh;
                rest=original.vertices;v=new Vector3[rest.Length];region=new int[v.Length];
                var space=skin.transform.localToWorldMatrix;
                hair=isHair;weights=original.boneWeights;
                if(weights.Length!=v.Length)throw new ArgumentException(skin.name+" の骨の重みがありません");
                bones=skin.bones.Select(t=>t && owner.byTransform.TryGetValue(t,out var b)?b:owner.hip).ToArray();
                for(int i=0;i<v.Length;i++)
                {
                    rest[i]=owner.target.Rest(space.MultiplyPoint3x4(rest[i]));
                    var n=bones[weights[i].boneIndex0].name;
                    int side=n.StartsWith("Left")?1:2;
                    region[i]=n.Contains("Foot")||n.Contains("Toe")?side:n=="Hips"?3:
                        n.Contains("Hand")?side+3:n.EndsWith("UpLeg")?side+5:n.EndsWith("Leg")?side+7:0;
                }
                var obj=new GameObject("Fit10 "+skin.name){hideFlags=HideFlags.HideAndDontSave};
                obj.transform.SetParent(owner.stage.woman.transform,false);
                mesh=new Mesh{name=obj.name,hideFlags=HideFlags.HideAndDontSave,indexFormat=original.indexFormat};
                mesh.MarkDynamic();mesh.vertices=rest;triangles=original.triangles;mesh.triangles=triangles;
                obj.AddComponent<MeshFilter>().sharedMesh=mesh;
                renderer=obj.AddComponent<MeshRenderer>();renderer.sharedMaterial=mat;
                if(!isHair && skin==owner.target.body)
                {
                    var a=new List<int>();var b=new List<int>();
                    for(int k=0;k<triangles.Length;k+=3)
                    {
                        int j=triangles[k];
                        var n=bones[weights[j].boneIndex0].name;
                        var dest=n=="Head"||n=="Neck"||n.Contains("Hand") ? b:a;
                        dest.Add(j);dest.Add(triangles[k+1]);dest.Add(triangles[k+2]);
                    }
                    mesh.subMeshCount=2;mesh.SetTriangles(a,0);mesh.SetTriangles(b,1);
                    renderer.sharedMaterials=new[]{mat,owner.mats[1]};
                }
            }
            internal void Bake()
            {
                for(int i=0;i<v.Length;i++)
                {
                    var w=weights[i];var a=rest[i];
                    var p=bones[w.boneIndex0].matrix.MultiplyPoint3x4(a)*w.weight0;
                    if(w.weight1>0)p+=bones[w.boneIndex1].matrix.MultiplyPoint3x4(a)*w.weight1;
                    if(w.weight2>0)p+=bones[w.boneIndex2].matrix.MultiplyPoint3x4(a)*w.weight2;
                    if(w.weight3>0)p+=bones[w.boneIndex3].matrix.MultiplyPoint3x4(a)*w.weight3;
                    v[i]=p;
                }
            }
            internal float Low(int id)
            {
                float min=10;
                for(int i=0;i<v.Length;i++)if(id==3 ? Mathf.Abs(v[i].z)<.08f&&Mathf.Abs(v[i].x)<.125f : region[i]==id)min=Mathf.Min(min,v[i].y);
                return min;
            }
            internal void Show()
            {
                for(int i=0;i<v.Length;i++)if(v[i].y<.001f)v[i].y=.001f;
                mesh.vertices=v;mesh.RecalculateBounds();mesh.RecalculateNormals();
            }
        }
        internal readonly Pair07Stage stage;
        internal readonly Profile target,source;
        internal readonly Dictionary<string,Bone> rig=new Dictionary<string,Bone>();
        readonly Dictionary<Transform,Bone> byTransform=new Dictionary<Transform,Bone>();
        readonly List<Bone> order=new List<Bone>();
        readonly List<Skin> parts=new List<Skin>();
        readonly List<Material> mats=new List<Material>();
        readonly Dictionary<string,Transform> female,male;
        internal readonly Skin body;
        internal readonly Bone hip;
        internal Mesh Output=>wrap.Shared?wrap.Reference:body.mesh;
        internal readonly Mesh man;
        readonly MeshRenderer[] old;
        internal readonly List<Vector3> men=new List<Vector3>();
        readonly Pair10Contact contact;
        readonly Pair10Wrap wrap;
        internal float reach,correction;
        internal int remaining;
        internal bool Matched=>wrap.Matched;
        internal Vector3[] beltOffset=new Vector3[2];
        internal void MeasureGrip(Vector3[] offsets,float weight)
        {
            var list=new List<int>();
            for(int k=0;k<body.v.Length;k++)
            {
                var v=body.v[k];
                if(v.y<.285f && Mathf.Abs(v.x)<.26f && v.z>-.33f && v.z<.02f)list.Add(k);
            }
            for(int j=0;j<2;j++)
            {
                float best=.055f*.055f; Vector3 shift=Vector3.zero;
                foreach(int id in wrap.fingers[j])
                {
                    var h=men[id];
                    foreach(int k in list)
                    {
                        var diff=body.v[k]-h;
                        if(diff.sqrMagnitude<best){best=diff.sqrMagnitude;shift=diff;}
                    }
                }
                float d=shift.magnitude;
                if(d>.007f)offsets[j]+=weight*Vector3.ClampMagnitude(shift*(1-.004f/d),.032f);
            }
        }
        internal float[] gap=new float[2];
        Material Make(Color color)
        {
            var m=new Material(Shader.Find("Universal Render Pipeline/Lit")??Shader.Find("Standard")){color=color,hideFlags=HideFlags.HideAndDontSave};
            if(m.HasProperty("_Smoothness"))m.SetFloat("_Smoothness",.16f);
            if(m.HasProperty("_Cull"))m.SetFloat("_Cull",0);
            mats.Add(m);return m;
        }
        internal Pair10Fit(Pair07Stage stage,Profile source,Profile target,ref Pair10Wrap.Transfer shared)
        {
            this.stage=stage;this.target=target;this.source=source;
            female=Map(stage.woman);male=Map(stage.man);
            old=stage.woman.GetComponentsInChildren<MeshRenderer>(true);
            man=stage.man.GetComponentsInChildren<MeshFilter>(true).First(x=>x.name=="07 Body_Atsushi").sharedMesh;
            contact=new Pair10Contact(man);
            foreach(var t in target.rig["Hips"].GetComponentsInChildren<Transform>(true))
            {
                string n=Name(t);
                byTransform.TryGetValue(t.parent,out var parent);
                var b=new Bone{name=n,parent=parent,rest=target.Rest(t.position)};
                b.driven=(n.StartsWith("Spring_Chest")||t.name.StartsWith("mixamorig:")||!n.StartsWith("Spring_")) &&
                    source.rig.TryGetValue(n,out b.baseBone)&&female.TryGetValue(n,out b.src);
                rig[n]=b;order.Add(b);byTransform[t]=b;
            }
            hip=rig["Hips"];
            var suit=Make(new Color(.87f,.38f,.50f));var head=Make(new Color(.98f,.80f,.70f));var hair=Make(new Color(.44f,.27f,.18f));
            foreach(var sk in target.asset.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                bool isHair=sk.name.StartsWith("Hair_")||sk.name.StartsWith("Acc_Hair");
                if(sk!=target.body&&!isHair&&sk.name!="Face_Main"&&!sk.name.EndsWith("Head")&&!sk.name.Contains("NeckJoin"))continue;
                if(sk.bones.Length==0)continue;
                var p=new Skin(this,sk,isHair,isHair?hair:sk==target.body?suit:head);
                parts.Add(p);if(sk==target.body)body=p;
            }
            if(body==null)throw new ArgumentException("全身メッシュのウェイトを確認してください。");
            var mesh=stage.woman.GetComponentsInChildren<MeshFilter>(true).First(x=>x.name.StartsWith("07 Body_")&&!x.name.Contains("Head")&&!x.name.Contains("Join")).sharedMesh;
            wrap=new Pair10Wrap(this,mesh,female,ref shared);
        }
        static Vector3 Bend(Vector3 root,Vector3 elbow,ref Vector3 end,float upper,float lower,out float error)
        {
            var axis=(end-root).normalized;
            float dist=(end-root).magnitude;
            float d=Mathf.Clamp(dist,Mathf.Abs(upper-lower)+.0005f,upper+lower-.0005f);
            error=Mathf.Abs(d-dist);end=root+d*axis;
            float x=(d*d+upper*upper-lower*lower)/(2*d);
            return root+x*axis+Vector3.ProjectOnPlane(elbow-root,axis).normalized*Mathf.Sqrt(Mathf.Max(0,upper*upper-x*x));
        }
        void Limb(string a,string b,string c,Vector3 goal)
        {
            var up=rig[a];var mid=rig[b];var end=rig[c];
            var old=mid.pos;
            var joint=Bend(up.pos,old,ref goal,(up.rest-mid.rest).magnitude,(mid.rest-end.rest).magnitude,out float err);
            reach=Mathf.Max(reach,err);
            up.delta=Quaternion.FromToRotation(old-up.pos,joint-up.pos)*up.delta;
            mid.delta=Quaternion.FromToRotation(end.pos-old,goal-joint)*mid.delta;
            var offset=goal-end.pos;
            mid.pos=joint;end.pos=goal;
            foreach(var n in order)if(n.name.StartsWith(c)&&n!=end || c.EndsWith("Foot")&&n.name.StartsWith(c.Replace("Foot","Toe")))n.pos+=offset;
        }
        void Arm(string side,Vector3 shift)
        {
            var up=male[side+"Arm"];var mid=male[side+"ForeArm"];var hand=male[side+"Hand"];
            var goal=hand.position+shift;
            var pole=mid.position+shift*.73f;
            var joint=Bend(up.position,pole,ref goal,(mid.position-up.position).magnitude,(hand.position-mid.position).magnitude,out float err);
            reach=Mathf.Max(reach,err);
            var q=hand.rotation;
            up.rotation=Quaternion.FromToRotation(mid.position-up.position,joint-up.position)*up.rotation;
            mid.rotation=Quaternion.FromToRotation(hand.position-mid.position,goal-mid.position)*mid.rotation;
            hand.rotation=q;
        }
        void Bake(){foreach(var b in order)b.Matrix();body.Bake();}
        internal void Apply(int pose,float frame,bool hair,string clip,bool solve)
        {
            float t=pose==0?Mathf.Min(frame,504-frame):pose==3?252:pose==2?132:0;
            float lift=Ease(t,196,246),support=Ease(t,160,208),waist=Ease(t,85,130)*(1-Ease(t,132,169));
            remaining=0;reach=correction=0;
            hip.pos=hip.src.position;hip.delta=hip.src.rotation*Quaternion.Inverse(hip.baseBone.rotation);
            for(int j=1;j<order.Count;j++)
            {
                var n=order[j];n.Eval();
                if(n.driven&&n.name.StartsWith("Spring_Chest"))
                    n.pos+=n.src.parent.rotation*(n.src.localPosition-n.baseBone.localPosition)*target.scale;
                if(n.driven && n.parent.driven && (n.name.EndsWith("Leg")||n.name.EndsWith("Foot")||n.name.EndsWith("Hand")||n.name.EndsWith("ForeArm")))
                {
                    var r=n.pos-n.parent.pos;
                    var goal=(n.src.position-n.parent.src.position).normalized*r.magnitude;
                    if(!n.name.EndsWith("UpLeg"))n.parent.delta=Quaternion.FromToRotation(r,goal)*n.parent.delta;
                    n.pos=n.parent.pos+goal;
                }
            }
            Bake();
            if(solve)
            {
                float dh=Matched?0:Mathf.Clamp(.0004f-body.Low(3),-.011f,.011f);
                foreach(var n in order)n.pos+=Vector3.up*dh;
                for(int j=0;j<2;j++)
                {
                    var sd=Side[j];
                    var foot=rig[sd+"Foot"];
                    Vector3 goal=foot.pos;
                    goal.y+=(.001f-body.Low(j+1)-dh)*(1-lift);
                    Limb(sd+"UpLeg",sd+"Leg",sd+"Foot",goal);
                    var hand=rig[sd+"Hand"];
                    var handGoal=hand.pos;
                    var shoulder=rig[sd+"Arm"].pos;
                    handGoal=shoulder+Quaternion.AngleAxis((j==0?-1:1)*8.5f*Ease(target.height,1.53f,1.7f),Vector3.up)*(handGoal-shoulder);
                    handGoal.y+=Mathf.Clamp(.002f-body.Low(j+4)-dh,-.075f,.075f);
                    Limb(sd+"Arm",sd+"ForeArm",sd+"Hand",handGoal);
                }
                Bake();
                for(int j=0;j<2;j++)
                {
                    string sd=Side[j],other=Side[1-j];
                    var knee=rig[other+"Leg"];
                    var shift=knee.pos-knee.src.position;
                    Vector3 offset=Vector3.right*(j==0?1:-1)*(target.width-source.width);
                    Vector3 belt=offset+Vector3.up*dh+beltOffset[j];
                    if(!Matched)Arm(sd,waist*belt+support*Vector3.ClampMagnitude(shift,.115f));
                }
                stage.surface.Apply(clip,frame/30f,hair);
            }
            foreach(var mr in old)mr.enabled=solve&&wrap.Shared&&mr.GetComponent<MeshFilter>()?.sharedMesh==wrap.Reference;
            man.GetVertices(men);
            if(solve){wrap.Apply(body.v);
                float spread=.020f*Ease(target.leg-source.leg,.03f,.115f);
                if(spread>0)for(int i=0;i<body.v.Length;i++)
                {
                    var a=body.v[i];
                    body.v[i].x+=Mathf.Sign(a.x)*spread*Ease(Mathf.Abs(a.x),.025f,.078f)*(1-Ease(Mathf.Abs(a.x),.13f,.25f))*
                        Ease(a.y,.155f,.23f)*(1-Ease(a.y,.29f,.40f))*(1-Ease(Mathf.Abs(a.z),.035f,.135f));
                }
                contact.Update(men);}
            foreach(var p in parts)
            {
                p.renderer.enabled=!(solve&&wrap.Shared&&p==body)&&(!p.hair||hair);
                if(!p.renderer.enabled)continue;
                if(p!=body)p.Bake();
                if(p.hair)
                {
                    float z=rig["Head"].pos.z;
                    for(int i=0;i<p.v.Length;i++)if(p.v[i].z>z+.12f)
                    {
                        float u=p.v[i].z-z-.12f;
                        p.v[i].y=Mathf.Lerp(p.v[i].y,.005f,Ease(u,.02f,.145f));
                        p.v[i].z-=u*Ease(u,.02f,.18f)*1.21f;
                    }
                }
                if(solve && !(Matched && p==body))
                {
                    if(p==body)
                    {
                        float low=1;
                        for(int i=0;i<p.v.Length;i++)
                        {
                            var v=p.v[i];
                            if(Mathf.Abs(v.z)<.08f&&Mathf.Abs(v.x)<.125f)low=Mathf.Min(low,v.y);
                        }
                        float drop=Mathf.Clamp(low-.001f,0,.025f);
                        for(int i=0;i<p.v.Length;i++)
                        {
                            var v=p.v[i];
                            p.v[i].y-=drop*(1-Ease(Mathf.Abs(v.z),.08f,.20f))*(1-Ease(v.y,.022f,.12f))*(1-Ease(Mathf.Abs(v.x),.125f,.22f));
                        }
                    }
                    correction=Mathf.Max(correction,contact.Fit(p.v,p==body?p.triangles:null));
                    if(p==body)
                    {
                        if(correction>.002f)contact.Fit(p.v,p.triangles);
                        contact.Finish(p.v);
                        remaining=contact.Resolve(p.v,p.triangles);
                    }
                }
                p.Show();
            }
            if(solve)for(int i=0;i<2;i++)gap[i]=contact.Gap(body,i,support>.5f);
        }
        public void Dispose()
        {
            foreach(var p in parts){if(p.renderer)Object.DestroyImmediate(p.renderer.gameObject);if(p.mesh)Object.DestroyImmediate(p.mesh);}
            foreach(var m in mats)if(m)Object.DestroyImmediate(m);
        }
    }
}

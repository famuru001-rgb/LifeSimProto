using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
namespace LifeSimProto.EditorTools
{
    // 補正前後の差分を共通の立ち姿で対応付け、接触に近いほど補正済みの表面を優先する。
    internal sealed class Pair10Wrap
    {
        struct Link { public int v, b;public float w; }
        readonly Vector3[] rest,plain;
        readonly Link[] weights;
        readonly Transform[] bones;
        readonly Matrix4x4[] inverse,pose;
        readonly Mesh mesh;
        readonly List<Vector3> fit=new List<Vector3>();
        internal sealed class Transfer
        {
            internal readonly int[] ids;
            internal readonly float[] blend;
            internal readonly float[] region;
            internal const int K=6;
            internal readonly int[] same;
            internal readonly bool useReference;
            static int Hash(int x,int y,int z)=>x+256*y+65536*z;
            internal Transfer(Pair10Fit owner,Vector3[] rest)
            {
                var s=owner.source;var t=owner.target;
                var dst=owner.body.rest;
                ids=new int[dst.Length*K];blend=new float[ids.Length];region=new float[dst.Length];
                if(t.Score(s)<1e-9f && t.legs==1 && t.hips==1 && t.scale==1 && t.body.name==s.body.name)
                {
                    // 同じ素体であればFBXのUV分割を戻し、補正済みの座標に直接対応付ける。
                    Vector3Int Key(Vector3 p)=>Vector3Int.RoundToInt(p*10000f);
                    var lookup=new Dictionary<Vector3Int,int>();
                    for(int j=0;j<rest.Length;j++)lookup[Key(rest[j])]=j;
                    int[] index=new int[dst.Length];
                    bool ok=true;
                    for(int i=0;i<dst.Length;i++)
                    {
                        if(!lookup.TryGetValue(Key(dst[i]),out int j))
                        {
                            float d=.0003f*.0003f;j=-1;
                            for(int k=0;k<rest.Length;k++)
                            {
                                float e=(rest[k]-dst[i]).sqrMagnitude;
                                if(e<d){j=k;d=e;}
                            }
                        }
                        if(j<0){ok=false;break;}
                        index[i]=j;
                    }
                    if(ok){same=index;return;}
                    // 制作時の膝補正などで立ち姿が異なる場合は、FBX同士の形状と面の構成を直接照合する。
                    var src=s.body.sharedMesh.vertices;
                    var raw=t.body.sharedMesh.vertices;
                    if(src.Length==raw.Length)
                    {
                        var points=new HashSet<Vector3Int>();
                        foreach(var v in src)points.Add(Key(s.body.transform.TransformPoint(v)));
                        int count=0;
                        foreach(var v in raw)if(points.Contains(Key(t.body.transform.TransformPoint(v))))count++;
                        if(count>=raw.Length*.999f)useReference=true;
                    }
                }
                var buckets=new Dictionary<int,List<int>>();
                const float cell=.066f;
                int H(float v)=>Mathf.FloorToInt(v/cell);
                for(int j=0;j<rest.Length;j++)
                {
                    var v=rest[j];int k=Hash(H(v.x),H(v.y),H(v.z));
                    if(!buckets.TryGetValue(k,out var bucket))buckets[k]=bucket=new List<int>();
                    bucket.Add(j);
                }
                float[] dd=new float[K];
                var hs=s.rig["Hips"].position;var ht=owner.hip.rest;
                float shin=t.leg-t.thigh,shins=s.leg-s.thigh;
                for(int i=0;i<dst.Length;i++)
                {
                    var v=dst[i];float dy=v.y-ht.y;
                    float amount=Pair10Fit.Ease(dy,-t.thigh-.12f,-t.thigh+.06f)*(1-Pair10Fit.Ease(dy,.30f,.47f))*(1-Pair10Fit.Ease(Mathf.Abs(v.x),.205f,.37f));
                    region[i]=amount;
                    if(amount<.0001f)continue;
                    v.x*=s.width/t.width;
                    v.y=hs.y+(dy>=0?dy*(s.height-hs.y)/(t.height-ht.y):dy>=-t.thigh?dy*s.thigh/t.thigh:-s.thigh+(dy+t.thigh)*shins/shin);
                    v.z=hs.z+(v.z-ht.z)*Mathf.Clamp(s.back/t.back,.75f,1.25f);
                    int key=Hash(H(v.x),H(v.y),H(v.z));
                    for(int l=0;l<K;l++)dd[l]=1;
                    int start=i*K;
                    for(int a=-1;a<=1;a++)for(int b=-1;b<=1;b++)for(int c=-1;c<=1;c++)
                    {
                        if(!buckets.TryGetValue(key+Hash(a,b,c),out var bucket))continue;
                        foreach(int j in bucket)
                        {
                            float d=(rest[j]-v).sqrMagnitude;
                            if(d>=dd[K-1])continue;
                            int l=K-1;
                            while(l>0&&d<dd[l-1]){dd[l]=dd[l-1];ids[start+l]=ids[start+l-1];l--;}
                            dd[l]=d;ids[start+l]=j;
                        }
                    }
                    if(dd[0]>.0081f){region[i]=0;continue;}
                    float sum=0;
                    for(int l=0;l<K;l++)
                    {
                        float d=dd[l]+.000009f;
                        sum+=blend[start+l]=dd[l]<.01f?1/(d*d):0;
                    }
                    for(int l=0;l<K;l++)blend[start+l]/=sum;
                }
            }
        }
        readonly Transfer map;
        internal readonly List<int>[] fingers={new List<int>(),new List<int>()};
        internal Pair10Wrap(Pair10Fit owner,Mesh m,Dictionary<string,Transform> rig,ref Transfer shared)
        {
            mesh=m;
            using var r=Pair07Surface.Open("Assets/Proto/Editor/Pair07Fit/"+owner.stage.surface.stem+".bytes");
            int Read()=>r.ReadInt32();
            string Str()=>Encoding.UTF8.GetString(r.ReadBytes(Read()));
            void Skip(int bytes)=>r.ReadBytes(bytes);
            if(Read()!=7002||Read()<2)throw new InvalidDataException("fit");
            for(int part=0;part<2;part++)
            {
                Str();Skip(8);int count=Read();
                if(part==1)
                {
                    rest=new Vector3[count];plain=new Vector3[count];
                    for(int i=0;i<count;i++)rest[i]=new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
                }
                else Skip(count*12);
                int slots=Read();
                for(int i=0;i<slots;i++){Skip(4);Skip(Read()*4);}
                int n=Read();
                if(part==1)
                {
                    bones=new Transform[n];inverse=new Matrix4x4[n];pose=new Matrix4x4[n];
                    for(int i=0;i<n;i++)
                    {
                        string name=Str();bones[i]=rig[name.Substring(name.LastIndexOf(':')+1)];
                        var mat=Matrix4x4.identity;
                        for(int j=0;j<3;j++)for(int k=0;k<4;k++)mat[j,k]=r.ReadSingle();
                        inverse[i]=mat;
                    }
                    weights=new Link[Read()];
                    for(int i=0;i<weights.Length;i++)weights[i]=new Link{v=Read(),b=Read(),w=r.ReadSingle()};
                    break;
                }
                var labels=new string[n];
                for(int i=0;i<n;i++){labels[i]=Str();Skip(48);}
                int links=Read();
                for(int i=0;i<links;i++)
                {
                    int j=Read(); string name=labels[Read()];float weight=r.ReadSingle();
                    if(weight>.5f&&name.Contains("Hand"))fingers[name.Contains("Left")?0:1].Add(j);
                }
                int type;
                while((type=Read())!=0)if(type!=2)Skip(Read()*(type==3?20:16));
            }
            if(rest.Length!=m.vertexCount)throw new InvalidDataException(m.name);
            map=shared??=new Transfer(owner,rest);
        }
        internal bool Matched=>map.same!=null||map.useReference;
        internal bool Shared=>map.useReference;
        internal Mesh Reference=>mesh;
        internal void Apply(Vector3[] p)
        {
            mesh.GetVertices(fit);
            if(Shared)return;
            if(Matched)
            {
                for(int i=0;i<p.Length;i++)p[i]=fit[map.same[i]];
                return;
            }
            Array.Clear(plain,0,plain.Length);
            for(int j=0;j<bones.Length;j++)pose[j]=bones[j].localToWorldMatrix*inverse[j];
            foreach(var w in weights)plain[w.v]+=pose[w.b].MultiplyPoint3x4(rest[w.v])*w.w;
            for(int i=0;i<p.Length;i++)
            {
                float u=map.region[i];if(u==0)continue;
                var target=Vector3.zero;var original=Vector3.zero;
                for(int k=i*Transfer.K;k<(i+1)*Transfer.K;k++)
                {
                    int j=map.ids[k];float w=map.blend[k];
                    target+=fit[j]*w;original+=plain[j]*w;
                }
                var shift=target-original;
                float central=(1-Pair10Fit.Ease(Mathf.Abs(target.x),.115f,.224f))*(1-Pair10Fit.Ease(Mathf.Abs(target.z),.115f,.255f));
                float amount=Mathf.Max(central,Pair10Fit.Ease(shift.magnitude,.007f,.029f));
                p[i]=Vector3.Lerp(p[i],Vector3.Lerp(p[i]+shift,target,amount),u);
            }
        }
    }
}

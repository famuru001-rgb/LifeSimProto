using System;
using System.Collections.Generic;
using UnityEngine;
namespace LifeSimProto.EditorTools
{
    // 篤の表面を空間分割し、最寄り頂点と接続面に対して接触を求める。
    internal sealed class Pair10Contact
    {
        const float Cell=.065f;
        readonly int[] first=new int[64*32*64],next,tri;
        readonly Vector3[] normal;
        readonly List<int>[] links;
        List<Vector3> v;
        const float Fine=40f;
        readonly List<int>[] cells=new List<int>[96*96*64];
        readonly List<int> touched=new List<int>();
        static int X(float a)=>Mathf.Clamp(Mathf.FloorToInt(a*Fine)+48,0,95);
        static int Y(float a)=>Mathf.Clamp(Mathf.FloorToInt(a*Fine)+4,0,63);
        static int Grid(Vector3 a)=>X(a.x)+96*(Y(a.y)+64*X(a.z));
        Vector3 min,max;
        static int Bin(float u,int n)=>Mathf.Clamp(Mathf.FloorToInt(u/Cell)+n/2,1,n-2);
        static int CellId(Vector3 p)=>Bin(p.x,64)+64*(Bin(p.y,32)+32*Bin(p.z,64));
        internal Pair10Contact(Mesh mesh)
        {
            int n=mesh.vertexCount;
            tri=mesh.triangles;next=new int[n];normal=new Vector3[n];links=new List<int>[n];
            for(int i=0;i<n;i++)links[i]=new List<int>();
            for(int i=0;i<tri.Length;i++)links[tri[i]].Add(i-i%3);
        }
        internal void Update(List<Vector3> points)
        {
            foreach(int k in touched)cells[k].Clear();
            touched.Clear();
            v=points;min=max=v[0];Array.Clear(first,0,first.Length);
            for(int i=0;i<v.Count;i++)
            {
                var p=v[i];min=Vector3.Min(min,p);max=Vector3.Max(max,p);
                int key=CellId(p);next[i]=first[key];first[key]=i+1;normal[i]=Vector3.zero;
            }
            for(int i=0;i<tri.Length;i+=3)
            {
                int a=tri[i],b=tri[i+1],c=tri[i+2];
                var n=Vector3.Cross(v[b]-v[a],v[c]-v[a]);
                normal[a]+=n;normal[b]+=n;normal[c]+=n;
                Vector3 lo=Vector3.Min(v[a],Vector3.Min(v[b],v[c]))-.009f*Vector3.one;
                Vector3 hi=Vector3.Max(v[a],Vector3.Max(v[b],v[c]))+.009f*Vector3.one;
                int x0=X(lo.x),x1=X(hi.x),y0=Y(lo.y),y1=Y(hi.y),z0=X(lo.z),z1=X(hi.z);
                for(int z=z0;z<=z1;z++)for(int y=y0;y<=y1;y++)for(int x=x0;x<=x1;x++)
                {
                    int key=x+96*(y+64*z);
                    var list=cells[key]??=new List<int>();
                    if(list.Count==0)touched.Add(key);
                    list.Add(i);
                }
            }
            for(int i=0;i<v.Count;i++)normal[i]=normal[i].normalized;
            min-=.01f*Vector3.one;max+=.01f*Vector3.one;
        }
        static Vector3 Nearest(Vector3 p,Vector3 a,Vector3 b,Vector3 c)
        {
            var ab=b-a;var ac=c-a;var ap=p-a;
            float d1=Vector3.Dot(ab,ap),d2=Vector3.Dot(ac,ap);
            if(d1<=0&&d2<=0)return a;
            var bp=p-b;
            float d3=Vector3.Dot(ab,bp),d4=Vector3.Dot(ac,bp);
            if(d3>=0&&d4<=d3)return b;
            float vc=d1*d4-d3*d2;
            if(vc<=0&&d1>=0&&d3<=0)return a+ab*(d1/Mathf.Max(1e-15f,d1-d3));
            var cp=p-c;
            float d5=Vector3.Dot(ab,cp),d6=Vector3.Dot(ac,cp);
            if(d6>=0&&d5<=d6)return c;
            float vb=d5*d2-d1*d6;
            if(vb<=0&&d2>=0&&d6<=0)return a+ac*(d2/Mathf.Max(1e-15f,d2-d6));
            float va=d3*d6-d5*d4;
            if(va<=0&&d4>=d3&&d5>=d6)return b+(c-b)*((d4-d3)/Mathf.Max(1e-15f,d4-d3+d5-d6));
            return a+(ab*vb+ac*vc)/Mathf.Max(1e-18f,va+vb+vc);
        }
        float Distance(Vector3 p,out Vector3 n,bool narrow=false)
        {
            var bucket=cells[Grid(p)];
            n=Vector3.zero;
            if(bucket!=null&&bucket.Count>0)
            {
                float best=.009f*.009f;
                var hit=p;
                foreach(int t in bucket)
                {
                    int a=tri[t],b=tri[t+1],c=tri[t+2];
                    var q=Nearest(p,v[a],v[b],v[c]);
                    float d=(q-p).sqrMagnitude;
                    if(d>=best)continue;
                    best=d;hit=q;
                    n=(1000f*Vector3.Cross(v[b]-v[a],v[c]-v[a])).normalized;
                }
                if(best<.009f*.009f)
                {
                    float s=Vector3.Dot(p-hit,n)>=0?1:-1;
                    if(best>1e-10f)n=(p-hit).normalized*s;
                    return Mathf.Sqrt(best)*s;
                }
            }
            return narrow?1:Coarse(p,out n);
        }
        float Coarse(Vector3 p,out Vector3 n)
        {
            n=Vector3.zero;
            int cell=CellId(p),at=-1;
            float best=Cell*Cell;
            for(int z=-2048;z<=2048;z+=2048)
            for(int y=-64;y<=64;y+=64)
            for(int x=-1;x<=1;x++)
            for(int i=first[cell+z+y+x]-1;i>=0;i=next[i]-1)
            {
                float d=(v[i]-p).sqrMagnitude;
                if(d<best){best=d;at=i;}
            }
            if(at<0)return 1;
            var hit=v[at]; n=normal[at];
            foreach(int t in links[at])
            {
                int a=tri[t],b=tri[t+1],c=tri[t+2];
                Vector3 q=Nearest(p,v[a],v[b],v[c]);
                float d=(q-p).sqrMagnitude;
                if(d<best)
                {
                    best=d;hit=q;
                    n=(normal[a]+normal[b]+normal[c]).normalized;
                }
            }
            float dot=Vector3.Dot(n,p-hit);
            if(Mathf.Abs(dot)<.48f*Mathf.Sqrt(best) || (dot<0 && best>.034f*.034f))return Mathf.Sqrt(best);
            if(best>1e-9f)n=Vector3.Lerp(n,(p-hit).normalized*Mathf.Sign(dot),.65f).normalized;
            return Mathf.Sqrt(best)*Mathf.Sign(dot);
        }
        float[] dist;
        Vector3[] push;
        void Edge(Vector3[] pts,int a,int b)
        {
            float length=(pts[a]-pts[b]).sqrMagnitude;
            if(length<.0001f || (length<.0012f&&Mathf.Min(dist[a],dist[b])>.019f))return;
            int steps=Mathf.Clamp(Mathf.CeilToInt(Mathf.Sqrt(length)/.012f),2,12);
            for(int i=1;i<steps;i++)
            {
                var mid=Vector3.Lerp(pts[a],pts[b],(float)i/steps);
                var d=Distance(mid,out var n,true);
                if(d>=.0045f)continue;
                var delta=n*Mathf.Min(.016f,.005f-d);
                if(push[a].sqrMagnitude<delta.sqrMagnitude)push[a]=delta;
                if(push[b].sqrMagnitude<delta.sqrMagnitude)push[b]=delta;
            }
        }
        internal float Fit(Vector3[] pts,int[] triangles=null)
        {
            float maxPush=0;
            if(triangles!=null)
            {
                if(dist==null){dist=new float[pts.Length];push=new Vector3[pts.Length];}
                Array.Clear(push,0,pts.Length);
            }
            for(int j=0;j<pts.Length;j++)
            {
                var p=pts[j]; if(triangles!=null)dist[j]=1;
                if(p.x<min.x||p.x>max.x||p.y<min.y||p.y>max.y||p.z<min.z||p.z>max.z)continue;
                float d=Distance(p,out var normal);
                if(triangles!=null)dist[j]=d;
                if(d>=.007f)continue;
                float push=Mathf.Min(.048f,.007f-d);
                pts[j]+=normal*push; maxPush=Mathf.Max(maxPush,push);
            }
            if(triangles!=null)
            {
                for(int i=0;i<triangles.Length;i+=3)
                {
                    int a=triangles[i],b=triangles[i+1],c=triangles[i+2];
                    if(Mathf.Min(dist[a],Mathf.Min(dist[b],dist[c]))>.026f && (pts[a]-pts[b]).sqrMagnitude<.0016f && (pts[b]-pts[c]).sqrMagnitude<.0016f && (pts[c]-pts[a]).sqrMagnitude<.0016f)continue;
                    Edge(pts,a,b);Edge(pts,b,c);Edge(pts,c,a);
                }
                for(int i=0;i<pts.Length;i++)pts[i]+=push[i];
            }
            return maxPush;
        }
        static bool Cut(Vector3 a,Vector3 b,Vector3 x,Vector3 y,Vector3 z)
        {
            Vector3 ab=b-a,xy=y-x,xz=z-x,h=Vector3.Cross(ab,xz);
            float det=Vector3.Dot(xy,h);
            if(Mathf.Abs(det)<1e-13f)return false;
            Vector3 ax=a-x;
            float u=Vector3.Dot(ax,h)/det;
            if(u<0||u>1)return false;
            Vector3 q=Vector3.Cross(ax,xy);
            float v=Vector3.Dot(ab,q)/det;
            if(v<0||v+u>1)return false;
            float t=Vector3.Dot(xz,q)/det;
            return t>=0&&t<=1;
        }
        int[] tags;
        int serial;
        internal int Resolve(Vector3[] pts,int[] faces)
        {
            tags??=new int[tri.Length];
            int count=0;
            for(int pass=0;pass<9;pass++)
            {
                count=0;
                Array.Clear(push,0,pts.Length);
                for(int i=0;i<faces.Length;i+=3)
                {
                    int ia=faces[i],ib=faces[i+1],ic=faces[i+2];
                    Vector3 a=pts[ia],b=pts[ib],c=pts[ic];
                    if(dist[ia]>.027f&&dist[ib]>.027f&&dist[ic]>.027f&&(a-b).sqrMagnitude<.001f&&(b-c).sqrMagnitude<.001f&&(a-c).sqrMagnitude<.001f)continue;
                    var lo=Vector3.Min(a,Vector3.Min(b,c));var hi=Vector3.Max(a,Vector3.Max(b,c));
                    if(lo.x>max.x||hi.x<min.x||lo.y>max.y||hi.y<min.y||lo.z>max.z||hi.z<min.z)continue;
                    int x0=X(lo.x),x1=X(hi.x),y0=Y(lo.y),y1=Y(hi.y),z0=X(lo.z),z1=X(hi.z);
                    serial++;
                    for(int z=z0;z<=z1;z++)for(int y=y0;y<=y1;y++)for(int x=x0;x<=x1;x++)
                    {
                        var bucket=cells[x+96*(y+64*z)];
                        if(bucket==null)continue;
                        foreach(int t in bucket)
                        {
                            if(tags[t]==serial)continue;
                            tags[t]=serial;
                            var u=v[tri[t]];var w=v[tri[t+1]];var q=v[tri[t+2]];
                            if(Mathf.Min(u.x,Mathf.Min(w.x,q.x))>hi.x||Mathf.Max(u.x,Mathf.Max(w.x,q.x))<lo.x||
                               Mathf.Min(u.y,Mathf.Min(w.y,q.y))>hi.y||Mathf.Max(u.y,Mathf.Max(w.y,q.y))<lo.y||
                               Mathf.Min(u.z,Mathf.Min(w.z,q.z))>hi.z||Mathf.Max(u.z,Mathf.Max(w.z,q.z))<lo.z)continue;
                            if(!Cut(a,b,u,w,q)&&!Cut(b,c,u,w,q)&&!Cut(c,a,u,w,q)&&!Cut(u,w,a,b,c)&&!Cut(w,q,a,b,c)&&!Cut(q,u,a,b,c))continue;
                            count++;
                            var n=(10000*Vector3.Cross(w-u,q-u)).normalized;
                            for(int l=0;l<3;l++)
                            {
                                int j=faces[i+l];
                                float depth=.0025f-Vector3.Dot(pts[j]-u,n);
                                if(depth<=0)continue;
                                Vector3 delta=n*Mathf.Min(.008f,depth);
                                if(delta.sqrMagnitude>push[j].sqrMagnitude)push[j]=delta;
                            }
                        }
                    }
                }
                if(count==0)break;
                for(int j=0;j<pts.Length;j++)pts[j]+=push[j];
            }
            return count;
        }

        internal void Finish(Vector3[] pts)
        {
            for(int j=0;j<pts.Length;j++)
            {
                if(dist[j]>.021f&&push[j].sqrMagnitude==0)continue;
                for(int k=0;k<3;k++)
                {
                    float d=Distance(pts[j],out var n,true);
                    if(d>=.0025f)break;
                    pts[j]+=n*(.0035f-d);
                }
            }
        }
        internal float Gap(Pair10Fit.Skin body,int side,bool knee)
        {
            float d=1;
            for(int i=0;i<body.v.Length;i++)
            {
                int r=body.region[i];
                if(knee?(r!=6+side&&r!=8+side):r!=3)continue;
                var p=body.v[i];if((p.x>0)!=(side==0))continue;
                d=Mathf.Min(d,Mathf.Abs(Distance(p,out _)));
            }
            return d;
        }
    }
}

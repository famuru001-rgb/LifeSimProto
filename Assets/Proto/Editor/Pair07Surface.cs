using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;
namespace LifeSimProto.EditorTools
{
    // 07の確認用。実モデルの骨を共有し、Blenderの形のキー、全ウェイト、接地補正を順に適用する。
    internal sealed class Pair07Surface : IDisposable
    {
        const string Root = "Assets/Proto/Editor/Pair07Fit/";
        internal readonly string stem;
        readonly List<Material> materials = new List<Material>();
        readonly List<Part> parts = new List<Part>();
        readonly Dictionary<string,float[]> curves = new Dictionary<string,float[]>();
        readonly float[] values;
        readonly int count;
        internal static BinaryReader Open(string path) =>
            new BinaryReader(new GZipStream(File.OpenRead(path), CompressionMode.Decompress));
        static string Str(BinaryReader r) => Encoding.UTF8.GetString(r.ReadBytes(r.ReadInt32()));
        static Vector3 V(BinaryReader r) => new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
        static Vector3[] Vectors(BinaryReader r,int n)
        {
            var v=new Vector3[n];
            for(int i=0;i<n;i++)v[i]=V(r);
            return v;
        }
        static int[] Indices(BinaryReader r)
        {
            int n=r.ReadInt32();
            int[] result=new int[n];
            for(int i=0;i<n;i++)result[i]=r.ReadInt32();
            return result;
        }
        sealed class Change
        {
            public int type,channel;
            public int[] index;
            public Vector3[] delta;
            public float[] weights;
            public void Apply(Vector3[] p,float[] values)
            {
                if(type==2)
                {
                    for(int i=0;i<p.Length;i++) if(p[i].y<.001f)p[i].y=.001f;
                    return;
                }
                float amount=values[channel];
                if(amount==0)return;
                for(int j=0;j<index.Length;j++)
                {
                    int i=index[j];
                    if(type==3) p[i]=Vector3.LerpUnclamped(p[i],delta[j],amount*weights[j]);
                    else p[i]+=delta[j]*amount;
                }
            }
        }
        struct Link { public int point,bone; public float weight; }
        sealed class Part
        {
            public GameObject obj;
            public Mesh mesh;
            public bool hair;
            public Renderer display;
            public Vector3[] source,local,final;
            public Transform[] bones;
            public Matrix4x4[] inverse,pose;
            public Link[] weights;
            public readonly List<Change> before=new List<Change>(),after=new List<Change>();
            public void Read(BinaryReader r,Pair07Stage stage,List<Material> palette,ref int channel)
            {
                string name=Str(r);
                var root=(r.ReadInt32()==1?stage.man:stage.woman).transform;
                hair=r.ReadInt32()==1;
                source=Vectors(r,r.ReadInt32());
                local=new Vector3[source.Length];final=new Vector3[source.Length];
                obj=new GameObject("07 "+name){hideFlags=HideFlags.HideAndDontSave};
                obj.transform.SetParent(root,false);
                mesh=new Mesh{name="07 "+name,hideFlags=HideFlags.HideAndDontSave};
                mesh.MarkDynamic();
                obj.AddComponent<MeshFilter>().sharedMesh=mesh;
                display=obj.AddComponent<MeshRenderer>();
                mesh.vertices=source;
                mesh.subMeshCount=r.ReadInt32();
                var mats=new Material[mesh.subMeshCount];
                for(int j=0;j<mats.Length;j++)
                {
                    mats[j]=palette[r.ReadInt32()];
                    mesh.SetTriangles(Indices(r),j,false);
                }
                display.sharedMaterials=mats;
                int n=r.ReadInt32();
                var byName=new Dictionary<string,Transform>();
                foreach(var tr in root.GetComponentsInChildren<Transform>(true))byName[tr.name]=tr;
                bones=new Transform[n];inverse=new Matrix4x4[n];pose=new Matrix4x4[n];
                for(int j=0;j<n;j++)
                {
                    bones[j]=byName[Str(r)];
                    var m=Matrix4x4.identity;
                    for(int row=0;row<3;row++)for(int col=0;col<4;col++)m[row,col]=r.ReadSingle();
                    inverse[j]=m;
                }
                weights=new Link[r.ReadInt32()];
                for(int j=0;j<weights.Length;j++)weights[j]=new Link{point=r.ReadInt32(),bone=r.ReadInt32(),weight=r.ReadSingle()};
                int kind;
                while((kind=r.ReadInt32())!=0)
                {
                    var op=new Change{type=kind};
                    if(kind!=2)
                    {
                        op.channel=channel++;
                        op.index=Indices(r);
                        op.delta=Vectors(r,op.index.Length);
                        if(kind==3)
                        {
                            op.weights=new float[op.index.Length];
                            for(int j=0;j<op.index.Length;j++)op.weights[j]=r.ReadSingle();
                        }
                    }
                    (kind==1?before:after).Add(op);
                }
            }
            public void Apply(float[] values,bool showHair)
            {
                display.enabled=!hair||showHair;
                if(!display.enabled)return;
                Array.Copy(source,local,source.Length);
                foreach(var c in before)c.Apply(local,values);
                var space=obj.transform.worldToLocalMatrix;
                for(int j=0;j<bones.Length;j++)pose[j]=space*bones[j].localToWorldMatrix*inverse[j];
                Array.Clear(final,0,final.Length);
                foreach(var w in weights)final[w.point]+=pose[w.bone].MultiplyPoint3x4(local[w.point])*w.weight;
                foreach(var c in after)c.Apply(final,values);
                mesh.vertices=final;
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
            }
        }
        internal Pair07Surface(Pair07Stage stage,string key)
        {
            stem=key;
            try
            {
                using var r=Open(Root+stem+".bytes");
                if(r.ReadInt32()!=7002)throw new InvalidDataException(stem);
                var shader=Shader.Find("Universal Render Pipeline/Lit")??Shader.Find("Standard");
                foreach(var color in new[]{new Color(.16f,.50f,.67f),new Color(.87f,.38f,.50f),
                           new Color(.98f,.80f,.70f),new Color(.15f,.14f,.15f),new Color(.44f,.27f,.18f)})
                {
                    var m=new Material(shader){hideFlags=HideFlags.HideAndDontSave,color=color};
                    if(m.HasProperty("_Smoothness"))m.SetFloat("_Smoothness",.16f);
                    if(m.HasProperty("_Cull"))m.SetFloat("_Cull",0f);
                    materials.Add(m);
                }
                int n=r.ReadInt32(),channels=0;
                for(int i=0;i<n;i++)
                {
                    var part=new Part();parts.Add(part);
                    part.Read(r,stage,materials,ref channels);
                }
                int variants=r.ReadInt32();count=r.ReadInt32();
                if(r.ReadInt32()!=channels)throw new InvalidDataException(stem);
                values=new float[channels];
                for(int i=0;i<variants;i++)
                {
                    string name=Str(r);
                    var v=new float[channels*count];
                    Buffer.BlockCopy(r.ReadBytes(v.Length*4),0,v,0,v.Length*4);
                    curves.Add(name,v);
                }
            }
            catch{Dispose();throw;}
        }
        internal void Apply(string name,float time,bool hair)
        {
            var v=curves[name];
            float t=Mathf.Clamp(time*30,0,count-1);
            int k=(int)t,n=values.Length;
            for(int i=0;i<n;i++)values[i]=Mathf.LerpUnclamped(v[k*n+i],v[Math.Min(count-1,k+1)*n+i],t-k);
            foreach(var p in parts)p.Apply(values,hair);
        }
        internal void Compare(BinaryReader r,ref int points,ref float worst,ref string name)
        {
            foreach(var p in parts)
            {
                int i=0;
                foreach(var pos in p.final)
                {
                    float d=Vector3.Distance(V(r),pos)*1000;
                    if(float.IsNaN(d))throw new InvalidDataException(p.obj.name);
                    if(d>worst){worst=d;name=p.obj.name+" "+i;}
                    i++;points++;
                }
            }
        }
        public void Dispose()
        {
            foreach(var p in parts)
            {
                if(p.obj)Object.DestroyImmediate(p.obj);
                if(p.mesh)Object.DestroyImmediate(p.mesh);
            }
            foreach(var m in materials)if(m)Object.DestroyImmediate(m);
            parts.Clear();materials.Clear();
        }
    }
}

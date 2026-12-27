using System;
using UnityEngine;
namespace LifeSimProto.EditorTools
{
    internal sealed class Pair10Player:IDisposable
    {
        internal readonly Pair10Fit.Profile target,source;
        internal readonly int anchor;
        internal readonly bool exact;
        readonly Pair09Player player;
        readonly Pair10Fit[] fits=new Pair10Fit[5];
        internal Pair10Fit current;
        internal Pair10Player(GameObject model,float scale=1,float leg=1,float width=1)
        {
            target=new Pair10Fit.Profile(model,scale,leg,width);
            float score=float.MaxValue;
            for(int i=0;i<4;i++)
            {
                var a=new Pair10Fit.Profile(Pair10Fit.Asset(Pair07Stage.Ids[i].ToString()));
                float d=a.asset==model ? -1 : target.Score(a);
                if(d<score){score=d;anchor=i;source=a;}
            }
            exact=target.asset==source.asset&&scale==1&&leg==1&&width==1;
            player=new Pair09Player(anchor);
            try
            {
                Pair10Wrap.Transfer shared=null;
                if(!exact)for(int i=0;i<5;i++)fits[i]=new Pair10Fit(player.Sample(i,0),source,target,ref shared);
                if(!exact)
                {
                    var offsets=new Vector3[2];
                    foreach(int k in new[]{0,20,45,75,100})
                    {
                        Sample(2,k,false);
                        current.MeasureGrip(offsets,.2f);
                    }
                    // もともと掌が密着する場合は、指先が回り込む余地を確保する。
                    for(int j=0;j<2;j++)
                    {
                        float room=1-Pair10Fit.Ease(offsets[j].magnitude,.002f,.005f);
                        offsets[j]=Vector3.Lerp(offsets[j],Vector3.right*(j==0 ? .0065f:-.0065f),room);
                    }
                    foreach(var fit in fits)fit.beltOffset=offsets;
                }
            }
            catch{Dispose();throw;}
        }
        internal Pair07Stage Sample(int mode,float frame,bool hair=true,bool floor=true,bool solve=true)
        {
            int i=Pair09Player.Resolve(mode,frame,out float local);
            var s=player.Sample(mode,frame,hair,floor);
            current=fits[i];
            current?.Apply(i,local,hair,player.woman[i].name,solve);
            return s;
        }
        internal void Aim(Pair07Stage stage,float yaw,float pitch,float zoom,float aspect)
        {
            float size=Mathf.Max(1,target.height/1.54f);
            var cam=stage.preview.camera;
            cam.orthographicSize=Mathf.Max(.755f,1.205f/aspect)*size/zoom;
            cam.transform.rotation=Quaternion.Euler(pitch,yaw,0);
            cam.transform.position=new Vector3(0,.35f*size,-.135f)-cam.transform.forward*4;
        }
        public void Dispose(){foreach(var f in fits)f?.Dispose();player?.Dispose();}
    }
}

#if UNITY_EDITOR
using System.IO;
using System.Text;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
namespace LifeSimProto
{
    public sealed class MelissaAEShots : MonoBehaviour
    {
        [UnityEditor.InitializeOnLoadMethod]
        static void Register()
        {
            UnityEditor.EditorApplication.update -= Request;
            UnityEditor.EditorApplication.update += Request;
        }
        static double next;
        static void Request()
        {
            if (!Application.isPlaying || UnityEditor.EditorApplication.timeSinceStartup < next) return;
            next=UnityEditor.EditorApplication.timeSinceStartup+1;
            string file=Path.Combine(Application.dataPath,"../Logs/AE_sway.txt");
            if (!File.Exists(file)) return;
            string id=File.ReadAllText(file).Trim();
            if (!int.TryParse(id,out int n) || n<=0 || File.Exists(file+".done"+n)) return;
            File.Move(file,file+".done"+n);
            var obj=new GameObject("MelissaOnlyTest");
            obj.AddComponent<MelissaAEShots>().tagId=n;
        }
        int tagId;
        float previous;
        void OnDisable() {Time.captureDeltaTime=previous;}
        IEnumerator Start()
        {
            previous=Time.captureDeltaTime;
            if (tagId>=90) {
                Time.captureDeltaTime=1f/30;
                string folder=Path.Combine(ProtoPhotoBooth.OutDir,"AE13_general"+tagId);
                Directory.CreateDirectory(folder);
                foreach(bool chair in new[]{true,false}){
                    var actor=new GameObject("AEPose");
                    actor.transform.position=new Vector3(60,0,260);
                    var preview=ProtoBody.Create(actor,CharLook.Get("AE",false,Color.gray),"AE");
                    preview.testMode=true;preview.testLetter="AE";preview.testOutfit="Uniform";preview.testFace="";
                    preview.testPose=chair?BodyPose.Sit:BodyPose.SitFloor;
                    for (int i=0;i<150;i++) yield return null;
                    typeof(UniformSitShots).GetMethod("DumpPose",System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic)
                        .Invoke(null,new object[]{Path.Combine(folder,chair?"chair.json":"floor.json"),actor,preview.DebugClipNow()});
                    Destroy(actor);
                }
                Destroy(gameObject);yield break;
            }
            string dir=Path.Combine(ProtoPhotoBooth.OutDir,"AE13_sway"+tagId);
            Directory.CreateDirectory(dir);
            var cam=new GameObject("AE_camera").AddComponent<Camera>();
            cam.enabled=false;cam.fieldOfView=30;cam.cullingMask=1<<31;cam.clearFlags=CameraClearFlags.SolidColor;cam.backgroundColor=Color.gray;
            var rt=new RenderTexture(500,650,24);cam.targetTexture=rt;
            var lamp=new GameObject("AE_lamp").AddComponent<Light>();lamp.range=10;lamp.intensity=4;
            var go=new GameObject("AE_only");go.transform.position=new Vector3(60,0,120);
            var pb=ProtoBody.Create(go,CharLook.Get("AE",false,Color.gray),"AE");
            pb.testMode=true;pb.testLetter="AE";pb.testPose=BodyPose.Stand;pb.testOutfit="Uniform";pb.testFace="";
            foreach(var r in go.GetComponentsInChildren<Renderer>(true))r.gameObject.layer=31;
            var csv=new StringBuilder("frame,angle,stretch,hair\n");
            Time.captureDeltaTime=1f/30;
            for(int i=0;i<312;i++)
            {
                float t=i/30f;
                pb.testSpeed=t>=.6f&&t<3.6f?1.4f:0;
                go.transform.position+=go.transform.forward*pb.testSpeed/30;
                go.transform.rotation=Quaternion.Euler(0,90*Mathf.InverseLerp(5.6f,6,t),0);
                pb.testBow=45f*(Mathf.SmoothStep(0,1,Mathf.InverseLerp(7.4f,8,t))-Mathf.SmoothStep(0,1,Mathf.InverseLerp(8.8f,9.4f,t)));
                yield return null;
                csv.AppendLine(i+","+pb.SpringDebug);
                if(i%3!=0)continue;
                var c=go.transform.position+Vector3.up*1.09f;
                for(int a=0;a<2;a++) SwayShots.Shot(cam,rt,lamp,c+(a==0?go.transform.forward:go.transform.right)*1.62f,c,Path.Combine(dir,a+"_"+i+".jpg"));
            }
            File.WriteAllText(Path.Combine(dir,"results.csv"),csv.ToString());
            Destroy(go);Destroy(cam.gameObject);Destroy(lamp.gameObject);rt.Release();Destroy(gameObject);
        }
    }
}
#endif

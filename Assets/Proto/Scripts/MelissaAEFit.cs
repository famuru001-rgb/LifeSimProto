using UnityEngine;
namespace LifeSimProto
{
    // Attached by MelissaAEImport exclusively to CharAE. ProtoBody resets the model position each update.
    [DefaultExecutionOrder(850)]
    public sealed class MelissaAEFit : MonoBehaviour
    {
        ProtoBody body;
        SimCharacter sim;
        Transform hip;
        SkinnedMeshRenderer skirt, tie;
        int chair, floor, knot, narrow, kneel;
        float lift, slide;
        readonly Transform[] pleats = new Transform[24];
        // Parent-relative rotations measured on AE in Sit_Open and SitFloor_Yoko.
        static readonly Quaternion[] chairFold = {
            new Quaternion(0.0961734f,-0.0342463f,0.9891773f,-0.1053162f).normalized,
            new Quaternion(-0.0291658f,0.0703579f,-0.0647732f,0.9949843f).normalized,
            new Quaternion(0.0289870f,-0.0015958f,0.0091775f,0.9995303f).normalized,
            new Quaternion(0.1990854f,0.0666541f,0.9531144f,-0.2179259f).normalized,
            new Quaternion(-0.0953998f,0.1411635f,-0.1211836f,0.9778970f).normalized,
            new Quaternion(0.0180811f,-0.0033575f,0.0270887f,0.9994578f).normalized,
            new Quaternion(0.1785515f,0.1549624f,0.9492188f,-0.2075605f).normalized,
            new Quaternion(-0.1316826f,0.1310923f,-0.0548511f,0.9810590f).normalized,
            new Quaternion(0.0536482f,-0.0000124f,0.1005769f,0.9934847f).normalized,
            new Quaternion(0.0733079f,0.2063335f,0.9710122f,-0.0958060f).normalized,
            new Quaternion(-0.0968239f,0.0558375f,0.0053757f,0.9937207f).normalized,
            new Quaternion(0.0795464f,0.0003463f,0.0370242f,0.9961498f).normalized,
            new Quaternion(-0.0687538f,0.2076640f,0.9732511f,0.0701532f).normalized,
            new Quaternion(-0.0831733f,-0.0413042f,0.0760178f,0.9927753f).normalized,
            new Quaternion(0.0854392f,0.0000136f,-0.0287874f,0.9959354f).normalized,
            new Quaternion(-0.1742626f,0.1640836f,0.9526891f,0.1873093f).normalized,
            new Quaternion(-0.0910721f,-0.1161457f,0.1208341f,0.9816353f).normalized,
            new Quaternion(0.0573265f,0.0017741f,-0.0465463f,0.9972605f).normalized,
            new Quaternion(-0.1963636f,0.0773109f,0.9552284f,0.2073623f).normalized,
            new Quaternion(-0.0731712f,-0.1360608f,0.1409969f,0.9778815f).normalized,
            new Quaternion(0.0291523f,0.0028712f,-0.0426407f,0.9986631f).normalized,
            new Quaternion(-0.0961805f,-0.0341826f,0.9891813f,0.1053387f).normalized,
            new Quaternion(-0.0217417f,-0.0696732f,0.0694403f,0.9949170f).normalized,
            new Quaternion(0.0461736f,0.0018491f,0.0095158f,0.9988908f).normalized,
        };
static readonly Quaternion[] floorFold = {
            new Quaternion(0.0941322f,-0.1718737f,0.9101695f,-0.3649526f).normalized,
            new Quaternion(-0.1160792f,0.0835155f,0.1387874f,0.9799487f).normalized,
            new Quaternion(-0.0204164f,-0.0013538f,0.0290513f,0.9993745f).normalized,
            new Quaternion(0.1962875f,0.0798254f,0.9492164f,-0.2325893f).normalized,
            new Quaternion(-0.0772512f,0.1506377f,-0.0267083f,0.9852141f).normalized,
            new Quaternion(0.0345297f,-0.0039663f,-0.0036094f,0.9994002f).normalized,
            new Quaternion(0.1799644f,0.1437867f,0.9529856f,-0.1968528f).normalized,
            new Quaternion(-0.1391946f,0.1216161f,-0.1157703f,0.9759224f).normalized,
            new Quaternion(-0.0194795f,-0.0037521f,0.0100297f,0.9997524f).normalized,
            new Quaternion(0.0736662f,0.1754903f,0.9784130f,-0.0805368f).normalized,
            new Quaternion(-0.1534152f,0.0487445f,-0.0490098f,0.9857469f).normalized,
            new Quaternion(-0.1419230f,-0.0186504f,-0.4029931f,0.9039500f).normalized,
            new Quaternion(-0.0736875f,0.1754277f,0.9784167f,0.0806620f).normalized,
            new Quaternion(-0.1520714f,-0.0492595f,0.0456680f,0.9860923f).normalized,
            new Quaternion(-0.2906774f,-0.0013310f,-0.1007455f,0.9515055f).normalized,
            new Quaternion(-0.1799499f,0.1438475f,0.9529813f,0.1968654f).normalized,
            new Quaternion(-0.1378307f,-0.1223972f,0.1103793f,0.9766492f).normalized,
            new Quaternion(-0.0173780f,0.0032659f,-0.0239444f,0.9995585f).normalized,
            new Quaternion(-0.1951150f,0.0868887f,0.9389596f,0.2696867f).normalized,
            new Quaternion(-0.0598567f,-0.1561132f,-0.0416003f,0.9850441f).normalized,
            new Quaternion(0.0160859f,0.0045752f,0.0235128f,0.9995876f).normalized,
            new Quaternion(-0.0948555f,-0.1767944f,0.9103144f,0.3620435f).normalized,
            new Quaternion(-0.1248174f,-0.0847427f,-0.1621478f,0.9751669f).normalized,
            new Quaternion(0.0000869f,0.0018311f,0.0001823f,0.9999980f).normalized,
        };
        void Start()
        {
            body = GetComponentInParent<ProtoBody>();
            if (!body) { enabled = false; return; }
            sim = body.GetComponent<SimCharacter>();
            hip = body.Bone("Hips");
            foreach (var r in GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (r.name == "Outfit_Uniform_Skirt") skirt = r;
                if (r.name == "Outfit_Uniform_Tie") tie = r;
            }
            if (!skirt || !hip) { enabled = false; return; }
            for(int i=0;i<24;i++) pleats[i]=body.Bone("Spring_Skirt"+(i/3+1)+"_"+(i%3+1));
            chair = skirt.sharedMesh.GetBlendShapeIndex("Corrective_Skirt_Sit");
            floor = skirt.sharedMesh.GetBlendShapeIndex("Corrective_Skirt_SitFloor");
            narrow = skirt.sharedMesh.GetBlendShapeIndex("AE_ChairNarrow");
            kneel = skirt.sharedMesh.GetBlendShapeIndex("AE_Kneel");
            knot = tie ? tie.sharedMesh.GetBlendShapeIndex("Corrective_Tie_Down") : -1;
        }
        void LateUpdate()
        {
            if (!body || !body.isActiveAndEnabled || (!body.testMode && !sim) || Time.deltaTime <= 0f) return;
            BodyPose pose = body.testMode ? body.testPose : sim.BodyPoseNow;
            float h = hip.position.y - body.transform.position.y;
            float target = 0, ahead=0, surface = .48f;
            
            
            float cw = chair<0 ? 0 : skirt.GetBlendShapeWeight(chair)*.01f;
            float fw = floor<0 ? 0 : skirt.GetBlendShapeWeight(floor)*.01f;
            if (cw <= 0 && narrow>=0) skirt.SetBlendShapeWeight(narrow,0);
            if (fw <= 0 && kneel>=0) skirt.SetBlendShapeWeight(kneel,0);
            if (cw > 0 || fw > 0)
            {
                float spread = Vector3.Distance(body.Bone("LeftLeg").position,body.Bone("RightLeg").position);
                float foot = Vector3.Dot(body.Bone("RightFoot").position-body.Bone("LeftFoot").position,body.transform.right);
                float narrowW = Mathf.SmoothStep(0,1,Mathf.InverseLerp(.37f,.286f,spread));
                float kneelW = Mathf.SmoothStep(0,1,Mathf.InverseLerp(-.12f,.125f,foot));
                // Only use the full seated folds once the hips have descended.
                float c = cw*Mathf.SmoothStep(0,1,Mathf.InverseLerp(.82f,.69f,h));
                float f = fw*Mathf.SmoothStep(0,1,Mathf.InverseLerp(.6f,.28f,h));
                if(narrow>=0 && chair>=0) {
                    skirt.SetBlendShapeWeight(chair,100f*c*(1-narrowW));
                    skirt.SetBlendShapeWeight(narrow,100f*c*narrowW);
                }
                if(kneel>=0 && floor>=0) {
                    skirt.SetBlendShapeWeight(floor,100f*f*(1-kneelW));
                    skirt.SetBlendShapeWeight(kneel,100f*f*kneelW);
                }
                bool seated = c >= f;
                float w = Mathf.SmoothStep(0,1, seated?c:f);var q=seated? chairFold:floorFold;
                for(int i=0;i<pleats.Length;i++) if (pleats[i]) pleats[i].localRotation=Quaternion.Slerp(pleats[i].localRotation,q[i],w);
            }
            if (pose == BodyPose.Sit && h > .26f && h < .72f)
            {
                // Test booth skips ground alignment. In play use only the thickness missing above SeatButt.
                float seat = .48f;
                if (!body.testMode)
                {
                    RaycastHit hit;
                    var p = hip.position; p.y = body.transform.position.y + .72f;
                    if (Physics.Raycast(p,Vector3.down,out hit,.45f,1 << ProtoBody.SeatLayer,QueryTriggerInteraction.Ignore)
                        && !hit.transform.IsChildOf(body.transform)) seat = hit.point.y - body.transform.position.y;
                    else seat = h - ProtoBody.SeatButt * 1.70f;
                }
                surface = seat; target = Mathf.Clamp(seat + .144f - h, 0, .19f);
                ahead = Mathf.Clamp(-body.transform.InverseTransformPoint(hip.position).z-.018f,0,.112f);
            }
            if (pose == BodyPose.SitFloor && h > .12f && h < .19f && fw>.95f) target = Mathf.Clamp(.130f-h, -.018f, 0);
            lift = Mathf.MoveTowards(lift, target, Time.deltaTime * .82f);
            slide=Mathf.MoveTowards(slide,ahead,Time.deltaTime * .5f);
            transform.position += Vector3.up * lift + body.transform.forward*slide;
            if (pose==BodyPose.Sit && cw>.95f && h<.72f) { ClearPost("Left",-1); ClearPost("Right",1); Support("Left",body.transform.position.y+surface); Support("Right",body.transform.position.y+surface); }
            if (pose == BodyPose.SitFloor && h < .22f && fw>.8f)
            {
                float y = body.transform.position.y;
                Support("Left", y); Support("Right", y);
            }
            if (knot >= 0 && tie && tie.gameObject.activeInHierarchy)
            {
                var head = body.Bone("Head");
                var chest = body.Bone("Spine2");
                if (head && chest)
                {
                    var forward = Vector3.ProjectOnPlane(head.forward, chest.right).normalized;
                    float bend = Vector3.SignedAngle(chest.forward,forward,chest.right);
                    tie.SetBlendShapeWeight(knot,100f * Mathf.InverseLerp(8f,20f,bend));
                }
            }
        }
        void ClearPost(string side, float sign)
        {
            Transform arm = body.Bone(side+"Arm"), tip = body.Bone(side+"HandMiddle3");
            if (!arm || !tip) return;
            var v = body.transform.InverseTransformPoint(tip.position);
            float w = Mathf.SmoothStep(0,1,Mathf.InverseLerp(-.115f,-.19f,v.z));
            if(w<.001f)return;
            Vector3 from = tip.position-arm.position;
            Vector3 to = from + body.transform.right*sign* Mathf.Clamp(.283f-sign*v.x,0,.17f);
            var change = Quaternion.FromToRotation(from,to);
            arm.rotation = Quaternion.Slerp(Quaternion.identity,change,w)*arm.rotation;
        }
        void Support(string side, float ground)
        {
            Transform hand = body.Bone(side+"Hand"), tip = body.Bone(side+"HandMiddle3");
            if (!hand || !tip || hand.position.y > ground+.11f || tip.position.y > ground+.036f) return;
            Vector3 v = tip.position - hand.position;
            Vector3 dir = Vector3.ProjectOnPlane(v, Vector3.up);
            if (dir.sqrMagnitude < .000025f) dir = body.transform.right * (side=="Left" ? -1 : 1);
            Vector3 aim = dir.normalized*v.magnitude;
            aim.y = ground + .050f - hand.position.y;
            var q = Quaternion.FromToRotation(v,aim);
            hand.rotation = Quaternion.RotateTowards(Quaternion.identity,q,80f)*hand.rotation;
        }
    }
}

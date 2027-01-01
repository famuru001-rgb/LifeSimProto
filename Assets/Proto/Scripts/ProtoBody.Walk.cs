using System;
using System.Collections.Generic;
using UnityEngine;

namespace LifeSimProto
{
    // 歩行だけを、移動距離と実際の靴底に合わせる。経路、判定、速度、クリップの選択は変えない。
    // 試作01と同じ一巡32拍。0 左かかと、4 荷重、8 通過、13 かかとを上げる、19 離地。右は16拍後。
    public partial class ProtoBody
    {
        public static bool StrideEnabled = true;
        [NonSerialized] public bool UseOriginalWalk;
        public float StridePhase { get; private set; }
        public float StrideWeight { get; private set; }

        sealed class WalkSole
        {
            public readonly float length, ankle;
            public readonly short[] left, right;
            public WalkSole(float length, float ankle, short[] left, short[] right)
            {
                this.length = length; this.ankle = ankle;
                this.left = left; this.right = right;
            }
        }

        // すね・足・指の重みを含める。三つのベクトルを回して足首に足すと、靴底の同じ点を追える。
        struct ContactPoint
        {
            public Vector3 shoe, tip, calf;
            public ContactPoint(short[] d, int i, float scale, Vector3 toToe)
            {
                Vector3 v = new Vector3(d[i], d[i + 1], d[i + 2]) * (.0001f * scale);
                tip = (v - toToe) * (.001f * d[i + 3]);
                calf = v * (.001f * d[i + 4]);
                shoe = v - tip - calf;
            }
            public Vector3 Offset(Quaternion foot, Quaternion toe, Quaternion shin)
            {
                return foot * shoe + toe * tip + shin * calf;
            }
        }

        sealed class WalkJoint
        {
            public Transform bone;
            public Vector3 rest, local, fromLocal;
            public Quaternion bind, localRot, fromRot, previous, joinFrom;
            public WalkJoint(Transform bone, Quaternion inv, Vector3 origin)
            {
                this.bone = bone;
                rest = inv * (bone.position - origin);
                bind = inv * bone.rotation;
                local = bone.localPosition; localRot = bone.localRotation;
            }
            public void Remember() { fromLocal = bone.localPosition; fromRot = bone.localRotation; }
            public void Blend(float w)
            {
                bone.localPosition = Vector3.Lerp(fromLocal, bone.localPosition, w);
                bone.localRotation = Quaternion.Slerp(fromRot, bone.localRotation, w);
            }
            public void ChangeGrip(bool changed, float weight)
            {
                if (changed) joinFrom = previous;
                Quaternion q = bone.localRotation;
                if (weight < 1f) { q = Quaternion.Slerp(joinFrom, q, weight); bone.localRotation = q; }
                previous = q;
            }
            public void Turn(Quaternion delta)
            {
                bone.localPosition = local;
                bone.rotation = delta * bind;
            }
        }

        sealed class WalkSide
        {
            public RestFinger[] fingers;
            public Transform thumb;
            public Quaternion thumbRest;
            public WalkJoint thigh, leg, foot, toe, shoulder, arm, elbow, hand;
            public int sign;
            public float a, b, length, restYaw, maxRoll, phase, level, lift, pitch;
            public Vector3 upOffset, upper, lower, toToe, alongArm, alongForearm, palm;
            public ContactPoint[] shoes, bare, sole;
            public float flat, pushScale, heelScale, front, back, lastLevel, contactLevel, landingLevel;
            public Vector3 contactNormal = Vector3.up;
            public Quaternion footRot, toeRot, shinRot, thighRot;
            public Vector3 hip, goal, normal;
            public bool locked, keepPoint;
            public Vector3 intended;
            public Quaternion lastFoot, lastToe, lastShin;
            public Vector3 planted, swingStart, brakeFrom;
            public float plantCurve;
            // 靴の最も低い点がつま先から踵へ替わる間の、足首の高さと傾き。
            public float heelY, tipY, heelSlope, tipSlope;
            public float clearance;
            public float heading;
            public void Prepare(WalkJoint pelvis)
            {
                upOffset = thigh.rest - pelvis.rest;
                upper = leg.rest - thigh.rest; lower = foot.rest - leg.rest;
                a = upper.magnitude; b = lower.magnitude; length = a + b;
                toToe = toe.rest - foot.rest;
                restYaw = Mathf.Atan2(toToe.x, toToe.z) * Mathf.Rad2Deg;
                maxRoll = Mathf.Clamp(83f + Mathf.Atan2(toToe.y, new Vector2(toToe.x, toToe.z).magnitude) * Mathf.Rad2Deg, 20f, 49f);
                alongArm = elbow.rest - arm.rest; alongForearm = hand.rest - elbow.rest;
            }
            public ContactPoint[] Read(WalkSole data, float ratio)
            {
                short[] d = sign < 0 ? data.left : data.right;
                var result = new ContactPoint[d.Length / 5];
                for (int i = 0; i < result.Length; ++i) result[i] = new ContactPoint(d, i * 5, ratio, toToe);
                return result;
            }
            public void Wear(bool other)
            {
                var next = other ? bare : shoes;
                if (next == sole) return;
                sole = next; locked = false; flat = front = back = 0;
                foreach (var p in sole)
                {
                    float z = p.shoe.z + p.tip.z + p.calf.z;
                    front = Mathf.Max(front, z); back = Mathf.Max(back, -z);
                }
                foreach (var p in sole) flat = Mathf.Max(flat, -(p.shoe.y + p.tip.y + p.calf.y));
                float Height(float deg, float tip)
                {
                    var q = Quaternion.AngleAxis(deg, Vector3.right);
                    var t = Quaternion.AngleAxis(tip, Vector3.right);
                    float h = 0;
                    foreach (var p in sole) h = Mathf.Max(h, -p.Offset(q, t, q).y);
                    return h;
                }
                pushScale = Mathf.Clamp(.107f * length / Mathf.Max(.02f, Height(40, 26) - flat), .55f, 1.1f);
                heelScale = Height(-14, -14) < flat - .014f ? .15f : 1f;
                heelY = Height(-10, -10); tipY = Height(16, 12.64f);
                heelSlope = 26f * (Height(-9, -9) - heelY);
                tipSlope = 26f * (tipY - Height(15, 11.85f));
            }
        }

        WalkJoint walkPelvis, walkSpine, walkMiddle, walkChest, walkNeck, walkHead;
        WalkJoint[] walkJoints;
        Vector3 walkGrip, walkHook;
        WalkSide walkLeft, walkRight;
        float walkLength, walkStep, walkIntensity, walkYaw, walkPhrase, walkBrake;
        Vector3 walkOrigin, walkLast;
        bool walkTracking, walkReady;
        WalkStyle walkStyle;
        AnimationClip walkClip;
        Quaternion walkRoot;
        Vector3 walkForward, walkAcross;
        float corner, startWeight, strideTime, curvature, clothTurn, hipAboveGround, strandYaw;
        float hairSpeed, sleeveInterval, firstPoseAge, looseStrandTime;
        bool arrivedMoving;
        // ばねが1回に進む時間の短期平均。重くなった1コマだけで腕が開かないようにする。
        const float StrideSample = 1f / 60f;
        float SleeveMargin => Mathf.Clamp((sleeveInterval - StrideSample) * 1.89f, 0f, .048f);
        // 曲がる速さを首・肩へ伝える。角度の差は ±180°をまたぐときにも連続に測る。
        // 経路側の速度と向きは変えず、体の向きに対して視線を先へ送る。
        void ReadCorner(float dt, float ds, float before)
        {
            if (!walkReady)
            {
                corner = clothTurn = 0;
                strideTime = hairSpeed = 0;
            }
            float yaw = Mathf.DeltaAngle(before,walkYaw);
            strandYaw = walkReady && ds > .0001f && Mathf.Abs(yaw) < 24f ? yaw : 0f;
            float rate = walkReady && ds > .00001f && dt > .0001f ? Mathf.Clamp(yaw / (dt * 174f), -1f, 1f) : 0;
            corner = Mathf.Lerp(corner,rate,1f - Mathf.Exp(-dt * (Mathf.Abs(rate) > Mathf.Abs(corner) ? 24f : 12f)));
            float bend = ds > .002f && walkReady ? Mathf.Clamp(yaw * Mathf.Deg2Rad / ds,-3.5f,3.5f) : 0f;
            curvature = Mathf.Lerp(walkReady ? curvature : 0f, bend, 1f - Mathf.Exp(-dt * 19f));
            // 裾と毛先は曲がり終わった後もしばらく流れる。
            clothTurn = Mathf.Lerp(clothTurn, corner, 1f - Mathf.Exp(-dt * (Mathf.Abs(corner) > Mathf.Abs(clothTurn) ? 26f : 5.2f)));
            strideTime += dt;
            // 動き始めは片足へ乗り込む。一歩目だけ腕・肩を小さくし、次の一歩までになじませる。
            startWeight = !testMode && !walkTerrain && stairFade <= 0 && !walkStyle.paired
                ? (1f - Ease(strideTime / .43f)) * (1f - walkBrake) : 0;
        }

        // T姿勢で指をまっすぐ伸ばしたモデル用。歩いているときの空いた手だけを柔らかくする。
        // 第1・第2・第3関節を別々に曲げる。元の握り、手振り、つないだ手は優先する。
        struct RestFinger
        {
            public Transform joint;
            public Quaternion bind;
            public Vector3 axis;
            public float degrees;

            public void Curl(float w, float ease)
            {
                Quaternion q = joint.localRotation;
                float amount = w * (1f - Ease((Quaternion.Angle(q, bind) - 18f) / 20f));
                if (ease >= 1.80f) amount = w;
                if (amount <= 0) return;
                Quaternion goal = bind * Quaternion.AngleAxis(degrees * ease, axis);
                joint.localRotation = Quaternion.Slerp(q, goal, amount);
            }
        }
        RestFinger[] MeasureFingers(string side)
        {
            var group = new List<RestFinger>(12);
            void Add(string name, float strength)
            {
                string key = side + "Hand" + name;
                Transform a = B(key + "1"), b = B(key + "2"), c = B(key + "3");
                if (!a || !b || !c) return;
                Vector3 axis = Vector3.Cross(b.position - a.position, -transform.up);
                if (axis.sqrMagnitude < .000001f) return;
                axis.Normalize();
                void Joint(Transform t, float degrees)
                {
                    group.Add(new RestFinger { joint = t, bind = t.localRotation,
                        axis = t.InverseTransformDirection(axis), degrees = degrees * strength });
                }
                Joint(a, 11); Joint(b, 21); Joint(c, 10);
            }
            Add("Index", .74f); Add("Middle", .96f); Add("Ring", 1.09f); Add("Pinky", 1.19f);
            return group.ToArray();
        }

        void CaptureStride(string letter)
        {
            if (!humanOk) return;
            string key = mobModel ? "Mob" : !real ? (look.male ? "ProtoMale" : "ProtoFemale") : letter == "R" ? "Q" : letter;
            WalkSole data = MeasuredSole(key, false), alt = MeasuredSole(key, true);
            if (data == null) return;  // 足形の分からない新モデルは従来の足合わせ
            var list = new List<WalkJoint>(22);
            Quaternion inv = Quaternion.Inverse(transform.rotation);
            WalkJoint Joint(string n)
            {
                Transform t = B(n);
                if (t == null) return null;
                var j = new WalkJoint(t, inv, model.position);
                list.Add(j);
                return j;
            }
            WalkSide Side(string s, int sign)
            {
                return new WalkSide {
                    sign = sign, thigh = Joint(s + "UpLeg"), leg = Joint(s + "Leg"),
                    foot = Joint(s + "Foot"), toe = Joint(s + "ToeBase"), shoulder = Joint(s + "Shoulder"),
                    arm = Joint(s + "Arm"), elbow = Joint(s + "ForeArm"), hand = Joint(s + "Hand")
                };
            }
            walkPelvis = Joint("Hips"); walkSpine = Joint("Spine"); walkMiddle = Joint("Spine1");
            walkChest = Joint("Spine2"); walkNeck = Joint("Neck"); walkHead = Joint("Head");
            walkLeft = Side("Left", -1); walkRight = Side("Right", 1);
            if (list.Count != 22) return;
            walkLeft.Prepare(walkPelvis); walkRight.Prepare(walkPelvis);
            walkLength = .5f * (walkLeft.length + walkRight.length);
            float ratio = walkLength / data.length;
            if (ratio < .7f || ratio > 1.32f || Mathf.Abs(walkLeft.foot.rest.y - data.ankle * ratio) > .009f) return;
            foreach (var side in new[] { walkLeft, walkRight })
            {
                side.shoes = side.Read(data, ratio);
                side.bare = data == alt ? side.shoes : side.Read(alt, ratio);
                side.Wear(false);
            }
            walkJoints = list.ToArray();
            Vector3 angle = HookAngle(key);
            hookTurn = angle.sqrMagnitude > 0 ? Quaternion.AngleAxis(angle.magnitude, angle.normalized) : Quaternion.identity;
            pairRoom = PairRoom(key);
            pairMinimum = TogetherMinimum(key);
            // モデルごとに手の軸が違う。示指・小指・中指の付け根の面をT姿勢で採寸する。
            Vector3 Palm(string side, int sign, Transform hand)
            {
                Transform i = B(side + "HandIndex1"), p = B(side + "HandPinky1"), m = B(side + "HandMiddle1");
                if (!i || !p || !m) return Vector3.zero;
                Vector3 n = Vector3.Cross(i.position - p.position, m.position - hand.position);
                if (n.sqrMagnitude < 1e-9f) return Vector3.zero;
                return (inv * n.normalized) * -sign;
            }
            walkLeft.palm = Palm("Left", -1, walkLeft.hand.bone);
            walkRight.palm = Palm("Right", 1, walkRight.hand.bone);
            // 腕組みの左手。開いた親指を人差し指の横へ軽く添える。
            // 指の長さと曲げる軸は T 姿勢で求める。歩き以外の仕草には使わない。
            Transform baseThumb = B("LeftHandThumb1"), tipThumb = B("LeftHandThumb3");
            Transform indexBase = B("LeftHandIndex1"), midBase = B("LeftHandMiddle1");
            if (baseThumb && tipThumb && indexBase && midBase)
            {
                Vector3 towardsIndex = indexBase.position - baseThumb.position;
                Vector3 fingerGap = indexBase.position - midBase.position;
                Vector3 toPalm = -transform.up * (fingerGap.magnitude * 1.65f);
                Vector3 a = baseThumb.InverseTransformDirection(tipThumb.position - baseThumb.position);
                Vector3 b = baseThumb.InverseTransformDirection(towardsIndex + toPalm + fingerGap * .84f);
                if (a.sqrMagnitude > .0001f && b.sqrMagnitude > .0001f)
                {
                    walkLeft.thumb = baseThumb;
                    Quaternion delta = Quaternion.RotateTowards(Quaternion.identity,Quaternion.FromToRotation(a,b),42f);
                    walkLeft.thumbRest = baseThumb.localRotation * delta;
                }
            }
            walkLeft.fingers = MeasureFingers("Left");
            walkRight.fingers = MeasureFingers("Right");
            walkStrands = null;
            walkRoom = WalkingRoom(key) * (.001f * ratio);
            walkGrip = GripOffset(key, false) * .001f;
            walkHook = GripOffset(key, true) * .001f;
        }

        // 歩き方が変わっても、距離で進む足の位相と床の支点は維持する。
        // 足運び、上体のバランス、腕振りを別々に混ぜ、途中で別の気分になっても引き継ぐ。
        // 元の一人歩き22本を同じ人で各121点計測。左足が最も前に来る位相でそろえ、
        // 背中・肩の向きと左右の肘の、平均姿勢からの揺れだけを3次までに整理（度）。
        // 再生秒数を揃えず、実際の足の周期で読む。移動・接地・手をつなぐ目標には加えない。
        struct Harmonics
        {
            Vector3 cosine, sine;
            public Harmonics(float a, float b, float c, float d, float e, float f)
            { cosine = new Vector3(a, c, e); sine = new Vector3(b, d, f); }
            public float At(Vector3 c, Vector3 s) => Vector3.Dot(cosine, c) + Vector3.Dot(sine, s);
            public void Approach(Harmonics other, float t)
            { cosine = Vector3.Lerp(cosine, other.cosine, t); sine = Vector3.Lerp(sine, other.sine, t); }
        }
        struct Performance
        {
            public Harmonics back, yaw, bank, left, right;
            Performance(Harmonics back, Harmonics yaw, Harmonics bank, Harmonics left, Harmonics right)
            { this.back = back; this.yaw = yaw; this.bank = bank; this.left = left; this.right = right; }
            public void Approach(Performance p, float t)
            {
                back.Approach(p.back, t); yaw.Approach(p.yaw, t); bank.Approach(p.bank, t);
                left.Approach(p.left, t); right.Approach(p.right, t);
            }
            public static Performance ForClip(string clip)
            {
                switch (clip)
                {
                    case "BN_walk_active": return new Performance(
                        new Harmonics(0.493f, 0.027f, 1.025f, -0.49f, -0.014f, 0.032f),
                        new Harmonics(-1f, 0.63f, 0.069f, -0.065f, -0.041f, -0.144f),
                        new Harmonics(1.125f, 0.797f, -0.036f, -0.114f, -0.118f, 0.193f),
                        new Harmonics(-2.931f, -0.762f, 0.903f, -0.814f, -0.375f, -0.614f),
                        new Harmonics(1.019f, 0.697f, 2.275f, -1.084f, 0.552f, -0.119f));
                    case "BN_walk_angry": return new Performance(
                        new Harmonics(-0.314f, -0.274f, 0.468f, -0.667f, 0.011f, -0.033f),
                        new Harmonics(-1.147f, 0.431f, -0.102f, -0.033f, 0.146f, -0.062f),
                        new Harmonics(-0.209f, 0.004f, -0.041f, 0.055f, -0.036f, 0.052f),
                        new Harmonics(-1.518f, 1.172f, 0.301f, -1.823f, 0.254f, 0.207f),
                        new Harmonics(1.002f, -0.445f, -0.198f, -0.802f, 0.165f, -0.242f));
                    case "BN_walk_childish": return new Performance(
                        new Harmonics(-0.113f, 0.193f, 0.745f, -0.969f, 0.004f, 0.047f),
                        new Harmonics(-0.927f, 1.137f, -0.045f, -0.089f, 0.102f, -0.101f),
                        new Harmonics(1.381f, 0.416f, -0.063f, -0.06f, 0.093f, 0.171f),
                        new Harmonics(-1.051f, 1.072f, -0.968f, -2.961f, -0.803f, 0.469f),
                        new Harmonics(0.908f, -0.78f, -1.76f, -2.624f, 1.061f, -0.018f));
                    case "BN_walk_chimpira": return new Performance(
                        new Harmonics(-0.714f, -0.087f, 0.694f, -0.273f, 0.025f, 0.033f),
                        new Harmonics(0.789f, 1.153f, 0.069f, -0.16f, -0.079f, 0.012f),
                        new Harmonics(1.318f, 0.61f, 0.104f, -0.232f, -0.122f, 0.051f),
                        new Harmonics(-1.82f, -0.804f, 0.173f, 1.198f, 1.046f, -0.648f),
                        new Harmonics(3.38f, 1.264f, 0.318f, 0.363f, -0.491f, 0.204f));
                    case "BN_walk_feminine": return new Performance(
                        new Harmonics(0.173f, 0.228f, 0.607f, -0.883f, -0.02f, -0.03f),
                        new Harmonics(-1.514f, -0.469f, -0.014f, -0.01f, 0.045f, -0.087f),
                        new Harmonics(-0.403f, 1.692f, -0.003f, -0.044f, -0.182f, 0.185f),
                        new Harmonics(-1.076f, 2.465f, 0.883f, -0.095f, -0.53f, 0.171f),
                        new Harmonics(-1.024f, -0.237f, 1.043f, -0.985f, 0.381f, -0.197f));
                    case "BN_walk_giant": return new Performance(
                        new Harmonics(-0.5f, 0.002f, 1.01f, -0.376f, 0.068f, 0.115f),
                        new Harmonics(-1.348f, 0.981f, 0.084f, 0.017f, 0.006f, -0.035f),
                        new Harmonics(1.47f, 0.567f, -0.045f, -0.027f, -0.026f, 0.117f),
                        new Harmonics(-1.033f, -0.009f, 0.442f, -3.06f, -0.204f, -0.711f),
                        new Harmonics(0.698f, -0.615f, 0.523f, -1.38f, 0.467f, 0.312f));
                    case "BN_walk_happy": return new Performance(
                        new Harmonics(-0.134f, 0.216f, 0.443f, -0.841f, -0.053f, 0.099f),
                        new Harmonics(-0.578f, 0.31f, -0.025f, 0.091f, -0.064f, -0.004f),
                        new Harmonics(0.256f, -0.055f, -0.014f, 0.054f, -0.163f, 0.058f),
                        new Harmonics(-1.607f, 0.565f, 1.647f, -2.117f, 0.163f, -0.07f),
                        new Harmonics(2.817f, -1.397f, 1.146f, -1.695f, -0.217f, 1.648f));
                    case "BN_walk_masculinity": return new Performance(
                        new Harmonics(-0.233f, -0.346f, 0.845f, -0.42f, 0.042f, 0.026f),
                        new Harmonics(-0.183f, 0.451f, -0.011f, -0.085f, -0.046f, -0.044f),
                        new Harmonics(0.156f, 0.229f, 0.119f, -0.059f, -0.044f, 0.161f),
                        new Harmonics(-1.712f, -0.41f, 0.591f, -0.738f, -0.432f, -0.405f),
                        new Harmonics(0.75f, -0.298f, 0.399f, -0.176f, -0.292f, 0.153f));
                    case "BN_walk_musical": return new Performance(
                        new Harmonics(-0.238f, 0.599f, 0.431f, -0.589f, -0.096f, 0.029f),
                        new Harmonics(0.113f, 0.361f, 0.114f, 0.067f, 0.045f, -0.171f),
                        new Harmonics(0.064f, -0.169f, -0.099f, 0.063f, -0.126f, 0.18f),
                        new Harmonics(-0.506f, 0.398f, 0.069f, 0.393f, -0.454f, 0.308f),
                        new Harmonics(0.24f, 0.369f, 0.231f, 0.379f, 0.089f, 0.253f));
                    case "BN_walk_normal": return new Performance(
                        new Harmonics(0.268f, -0.076f, 0.626f, -0.788f, -0.015f, -0.005f),
                        new Harmonics(-0.442f, 0.236f, -0.027f, 0.065f, 0.112f, -0.231f),
                        new Harmonics(0.354f, -0.15f, 0.019f, 0.068f, -0.1f, 0.004f),
                        new Harmonics(-2.239f, -0.151f, 1.744f, -0.268f, -0.286f, -0.242f),
                        new Harmonics(1.902f, -0.307f, 1.153f, -0.496f, -0.756f, 0.128f));
                    case "BN_walk_notconfident": return new Performance(
                        new Harmonics(-0.272f, -0.155f, -0.301f, -0.586f, -0.101f, 0.066f),
                        new Harmonics(-0.618f, 0.011f, 0.057f, 0, 0.056f, 0.04f),
                        new Harmonics(-0.018f, 0.109f, 0.019f, 0, -0.019f, 0.064f),
                        new Harmonics(0.067f, -0.176f, -0.222f, -0.095f, -0.006f, -0.011f),
                        new Harmonics(-0.246f, -0.085f, -0.275f, -0.273f, 0.127f, -0.135f));
                    case "BN_walk_old": return new Performance(
                        new Harmonics(-0.483f, -0.163f, 0.516f, -0.58f, -0.033f, -0.091f),
                        new Harmonics(-0.358f, 0.545f, -0.111f, -0.068f, 0.12f, -0.001f),
                        new Harmonics(0.968f, 1.291f, -0.12f, -0.107f, 0.152f, 0.085f),
                        new Harmonics(0.086f, 0.268f, 0.12f, -0.014f, 0.048f, 0.211f),
                        new Harmonics(-0.081f, -0.125f, 0.129f, 0.083f, 0.011f, -0.101f));
                    case "BN_walk_proud": return new Performance(
                        new Harmonics(-0.05f, -0.395f, 0.43f, -1.142f, -0.045f, -0.04f),
                        new Harmonics(-1.659f, 0.648f, -0.004f, 0.039f, 0.049f, -0.154f),
                        new Harmonics(0.7f, -0.254f, -0.068f, 0.04f, -0.067f, 0.147f),
                        new Harmonics(-1.599f, 0.889f, 1.548f, -1.164f, -0.433f, 0.327f),
                        new Harmonics(2.627f, -0.315f, 0.534f, 0.564f, 0.407f, 0.008f));
                    case "BN_walk_sad": return new Performance(
                        new Harmonics(-0.16f, -0.136f, 0.437f, -0.549f, 0.026f, 0.029f),
                        new Harmonics(0.506f, 0.733f, -0.005f, -0.063f, 0.162f, -0.079f),
                        new Harmonics(0.122f, 0.191f, -0.097f, -0.006f, -0.06f, 0.059f),
                        new Harmonics(-0.017f, -0.001f, -0.889f, -2.427f, -0.819f, 0.379f),
                        new Harmonics(-0.003f, 0.18f, -1.357f, -3.073f, 0.689f, -0.673f));
                    case "BN_walk_tired": return new Performance(
                        new Harmonics(0.616f, -0.441f, 0.837f, -0.067f, 0.078f, -0.037f),
                        new Harmonics(-0.273f, 1.161f, 0.062f, -0.11f, 0.074f, 0.043f),
                        new Harmonics(0.959f, 0.775f, 0.101f, -0.042f, 0.129f, 0.122f),
                        new Harmonics(-1.252f, 0.937f, 0.618f, -1.415f, -0.546f, 0.097f),
                        new Harmonics(1.171f, -0.092f, -0.406f, -2.047f, -0.41f, 0.07f));
                    case "M_CatwalkWalk": return new Performance(
                        new Harmonics(-0.468f, -0.368f, -0.293f, -0.268f, -0.042f, -0.022f),
                        new Harmonics(-1.21f, -0.32f, 0.137f, 0.117f, -0.015f, -0.249f),
                        new Harmonics(1.138f, -0.27f, 0.449f, 0.038f, -0.021f, -0.276f),
                        new Harmonics(-0.334f, 0.357f, 0.128f, 0.274f, -0.034f, 0.01f),
                        new Harmonics(0.203f, -0.567f, 0.451f, 0.635f, 0.025f, 0.17f));
                    case "M_CatwalkWalking": return new Performance(
                        new Harmonics(-0.179f, 0.551f, 0.372f, -1.11f, 0.04f, -0.109f),
                        new Harmonics(-1.437f, 0.644f, -0.086f, 0.092f, 0.024f, -0.046f),
                        new Harmonics(-0.582f, -0.08f, 0.013f, -0.201f, 0.031f, 0.002f),
                        new Harmonics(-1.27f, -1.536f, 1.766f, -0.3f, -0.178f, -0.099f),
                        new Harmonics(2.164f, 1.062f, 1.985f, -0.346f, -0.229f, -0.833f));
                    case "M_FemaleWalk": return new Performance(
                        new Harmonics(0.023f, 0.062f, -0.465f, -0.022f, -0.041f, -0.08f),
                        new Harmonics(-1.49f, 0.453f, -0.049f, 0.253f, 0.165f, -0.141f),
                        new Harmonics(-0.725f, 0.381f, -0.008f, 0.026f, -0.006f, 0.293f),
                        new Harmonics(-0.827f, 0.887f, 0.915f, -2.289f, -1.027f, 0.527f),
                        new Harmonics(1.172f, -0.762f, 0.104f, -2.59f, 0.942f, -0.444f));
                    case "M_SadWalk": return new Performance(
                        new Harmonics(-0.399f, 0.922f, 0.285f, -0.544f, -0.055f, 0.134f),
                        new Harmonics(-0.924f, 0.845f, -0.016f, 0.39f, 0.078f, -0.08f),
                        new Harmonics(0.508f, 1.45f, -0.166f, 0.177f, 0.038f, 0.213f),
                        new Harmonics(0.275f, -0.772f, 1.398f, -0.923f, -0.616f, -0.288f),
                        new Harmonics(0.419f, -0.024f, -0.749f, -0.951f, 0.429f, -0.568f));
                    case "M_Walking": return new Performance(
                        new Harmonics(0.005f, -0.276f, 0.943f, -0.681f, 0.1f, 0.041f),
                        new Harmonics(-1.522f, 0.238f, -0.075f, 0.048f, 0.001f, -0.276f),
                        new Harmonics(1.026f, 0.802f, -0.292f, -0.21f, 0.036f, 0.096f),
                        new Harmonics(-1.292f, -0.798f, 0.977f, 1.96f, 0.121f, -0.53f),
                        new Harmonics(1.394f, 1.176f, 0.085f, 2.14f, -0.523f, -0.184f));
                    case "M_Walking_1": return new Performance(
                        new Harmonics(0.171f, 0.379f, -0.292f, -0.61f, -0.02f, -0.073f),
                        new Harmonics(-1.423f, 0.357f, 0.126f, -0.078f, 0.018f, 0.061f),
                        new Harmonics(1.016f, 0.247f, -0.035f, 0.052f, -0.106f, -0.22f),
                        new Harmonics(-1.736f, -0.467f, 1.681f, 1.096f, -0.305f, -0.326f),
                        new Harmonics(0.988f, 1.082f, -0.01f, 0.731f, -0.702f, 0.282f));
                    case "Walk": return new Performance(
                        new Harmonics(0.008f, -0.186f, -0.182f, -0.249f, -0.084f, 0.009f),
                        new Harmonics(-0.597f, 0.146f, 0.055f, 0.188f, 0.067f, -0.104f),
                        new Harmonics(0.535f, 0.542f, -0.279f, 0.156f, 0.081f, -0.009f),
                        new Harmonics(-2.439f, -0.236f, 2.114f, 0.547f, 0.496f, -0.108f),
                        new Harmonics(1.831f, 0.452f, 1.344f, 1.291f, -0.016f, 0.568f));
                    default: return default;
                }
            }
        }

        // 女の子の歩きの足幅の倍率と入り切り（入り切りは確認用）。
        public static bool NeatWalk = true;
        public static float NeatWidth = .75f;
        struct WalkStyle
        {
            public float step, arm, bend, lean, sway, width, bounce, chin, spread, flourish;
            public bool paired, carry;
            public Performance performance;

            // heel=かかと着きの強さ、knee=遊脚の曲げ、lead=運び足を早く出す量、arc=足を外に回す量
            public float heel, knee, lead, arc;
            // hips, chest=水平回転の角度、bank=肩の傾き、nod=顔の上下、tilt=四歩に一度の首の傾き
            public float hips, chest, bank, nod, tilt;
            // lag=脚に対する腕の遅れ（ラジアン）、back=上腕を後ろに引く角度、fan=腕の横の振れ、curl=肘の追従
            public float lag, back, fan, curl;

            WalkStyle(float step, float arm, float bend, float lean, float sway, float width, float bounce, float chin,
                      float spread = 14, float flourish = 0, bool paired = false, bool carry = false) : this()
            {
                this.step = step; this.arm = arm; this.bend = bend; this.lean = lean;
                this.sway = sway; this.width = width; this.bounce = bounce; this.chin = chin;
                this.paired = paired; this.carry = carry; this.spread = spread; this.flourish = flourish;
                heel = knee = arc = 1; lead = 0;
                hips = 5.2f; chest = 4.4f; bank = .95f; nod = .72f; tilt = 0;
                lag = .22f; back = .27f * bend; fan = 2; curl = .49f;
            }

            WalkStyle Feet(float heel, float knee, float lead, float arc = 1)
            {
                this.heel = heel; this.knee = knee; this.lead = lead; this.arc = arc;
                return this;
            }
            WalkStyle Torso(float hips, float chest, float bank, float nod, float tilt = 0)
            {
                this.hips = hips; this.chest = chest; this.bank = bank; this.nod = nod; this.tilt = tilt;
                return this;
            }
            WalkStyle Arms(float lag, float back, float fan, float curl)
            {
                this.lag = lag; this.back = back; this.fan = fan; this.curl = curl;
                return this;
            }
            // 04：かかと着き、体重を受ける膝、すれ違い、蹴り出しを別々に作る。
            // 運ぶ足は低くなぞる・膝を先に出す・伸ばして置く、の3つの軌道を標準に混ぜる。
            public float brush, skip, reach, rise, load, toes, push, hang, grasp, turnIn;
            public float passBend, backBend, wristIn;
            // 05：荷重後に顔を起こす幅、背中の上だけを丸める量、腕の振りに伴う胸の開き。
            // いずれも角度。ほかの歩行へ移る間も切り替えず、元の角度まで混ぜて戻す。
            public float lookAhead, roundBack, openChest;
            // 靴を返すまでの間（32分割した周期）、肘を後ろに引く余裕（m）。
            public float footDelay, armRoom;
            // 後ろ脚が伸びきる直前に残す膝の曲がり。0が従来どおり、1で最大。
            public float softenKnee;
            // 06：蹴った後のすねの遅れ、着地の沈み、四歩での首振り（度）、手の返し。
            public float follow, cushion, checkSide, handEase;
            // 女の子の歩き：1 で膝をまっすぐ前へ向ける（0 は元のまま外へ少し開く）。
            public float neat;
            // 足幅を狭め、つま先と膝の外開きをなくす（famuru 2026-12-26「がに股に見える・おしとやかに」）。
            // 二人歩きは手の届く位置に合わせてあるので、足幅は変えない。
            public void Neaten()
            {
                neat = 1f;
                if (!paired) width = Mathf.Min(width, Mathf.Clamp(width * NeatWidth, .044f, .060f));
                toes = Mathf.Min(toes, 1.8f - 64f * width - .5f);
            }
            // 前へ出た肘が返る大きさと、片腕に残る曲げ。符号で左右を選ぶ。
            public float elbowDrive, oneArm;
            void ShapeStride(string n, string actor)
            {
                // 姿勢の違いは歩行中だけ加え、前後の歩き方へはほかの係数と同時に戻す。
                switch (n)
                {
                    case "BN_walk_active":
                        // 腕を腰の後ろまで振り、脚より少し遅れて軽く返す。
                        follow=.87f; cushion=.48f; softenKnee=.78f; footDelay=.51f;
                        armRoom=.034f; arm=24; back=9; lag=.19f; curl=.58f; elbowDrive=10;
                        lean=6.5f; chin=2; openChest=1.8f; flourish=.24f; handEase=1; break;
                    case "BN_walk_angry":
                        // 踵から強く着き、上体が先に前へ入る。肘を伸ばしきらずに引く。
                        follow=.80f; cushion=.37f; softenKnee=.66f; footDelay=.64f;
                        armRoom=.041f; back=16.5f; lag=.105f; curl=.56f; chin=8; bend=34; elbowDrive=14; handEase=.66f; break;
                    case "BN_walk_notconfident":
                        // ためらいは足幅と上背に残す。四歩の間に一度だけ顔を横へ向ける。
                        follow=.88f; cushion=.24f; softenKnee=.91f; footDelay=.63f;
                        arm=7.6f; lag=.57f; back=7.8f; armRoom=.016f; bend=35; oneArm=20;
                        checkSide=13.8f; lookAhead=7.4f; roundBack=3.4f; tilt=2.9f; bank=1.4f;
                        passBend=3.1f; handEase=.65f; break;
                    case "BN_walk_old":
                        // 腰を低く保ち、後ろ足を長く残す。肩、前腕の順に小さく返す。
                        follow=.93f; cushion=.26f; softenKnee=.76f; footDelay=.69f;
                        armRoom=.014f; arm=8.6f; bend=29; back=18; lag=.59f; curl=.52f;
                        oneArm=-6; bank=3.1f; nod=1.25f; roundBack=5.2f; lookAhead=4.8f; handEase=.80f; break;
                    case "BN_walk_proud":
                        // 胸を起こし、手をゆっくり後方へ送り、肩から順に前へ返す。
                        follow=.85f; cushion=1f; softenKnee=.99f; footDelay=.61f;
                        armRoom=.035f; arm=20; lean=-2.8f; chin=-7; openChest=2.15f; lag=.28f;
                        width=.079f; bend=19; chest=7.3f; back=7; bank=1.25f; handEase=.76f; break;
                    case "BN_walk_childish":
                        // ニナは肘を片方ずつ弾ませる。首は足が着いた後から傾ける。
                        follow=.94f; cushion=.47f; softenKnee=.64f; footDelay=.43f;
                        armRoom=.028f; back=9.4f; bend=42; lag=.18f; curl=.67f;
                        checkSide=8.1f; oneArm=-8; elbowDrive=8; tilt=4.4f; bank=3.25f; nod=1.47f; openChest=1.45f; passBend=6.5f;
                        flourish=actor=="H"?.77f:.63f; handEase=.6f; break;
                    case "BN_walk_masculinity":
                        // 篤は肩を落としたまま、重さを受ける膝と腰を先行。肘を少し伸ばす。
                        follow=.78f; cushion=.96f; softenKnee=.91f; footDelay=.41f;
                        arm=19; bend=22; lag=.29f; elbowDrive=3; curl=.48f; chest=5.3f;
                        openChest=1.1f; back=6.8f; lean=4; chin=.6f; handEase=.79f; break;
                    case "BN_walk_chimpira":
                        // 片肩を先に出し、後から反対側の手がついてくる。
                        follow=1f; cushion=.49f; softenKnee=.85f; footDelay=.48f;
                        back=4; armRoom=.026f; lag=.45f; tilt=4.2f; bank=5.25f;
                        oneArm=23; checkSide=-9.4f; arm=20; nod=.68f; passBend=4.5f; handEase=.62f; break;
                    case "BN_walk_giant":
                        // 膝を緩め、足が地面を捉えた後の沈みに時間を使う。
                        follow=1; cushion=.23f; softenKnee=.91f; footDelay=.62f;
                        lag=.55f; armRoom=.027f; back=13; chin=6.4f; arm=21;
                        width=.145f; bank=4.8f; nod=1.45f; backBend=4; handEase=.47f; break;
                    case "BN_walk_musical":
                        // 高さを足先の巻き上げから胸と手の弧へ分ける。
                        follow=.95f; cushion=.47f; softenKnee=.78f; footDelay=.35f;
                        armRoom=.03f; openChest=3.7f; arm=32; fan=12f; flourish=1.95f; elbowDrive=12; oneArm=8;
                        lag=.30f; back=5.6f; tilt=4.85f; chin=-3; passBend=4.2f; handEase=.67f; break;
                    case "M_CatwalkWalk":
                        // Aは腰と肩を逆に返し、指先が最後に腰を通り過ぎる。
                        follow=.95f; cushion=1f; softenKnee=1; footDelay=.66f;
                        step=.831f; armRoom=.036f; arm=23; bend=24; back=8; lag=.37f; curl=.48f;
                        chin=-1; openChest=1.7f; bank=3.2f; hips=10.6f; sway=1.44f; handEase=.91f; break;
                    case "M_CatwalkWalking":
                        // Bは頭を水平に保ち、肩は静かに、軸足の真上へ腰を移す。
                        follow=.96f; cushion=.93f; softenKnee=.96f; footDelay=.54f;
                        armRoom=.020f; arm=12; bend=20; lag=.50f; back=11; curl=.42f;
                        openChest=1.15f; chin=-1.5f; bank=1.3f; tilt=1.36f; nod=.33f; handEase=.90f; break;
                    default:
                        if (paired)
                        {
                            bool linked = n=="L_ArmWalk_Walk_M" || n=="L_ArmWalk_Walk_F";
                            follow=.77f; cushion=.86f; softenKnee=.76f; footDelay=linked?.38f:.32f;
                            lag+=linked?.16f:.09f; arm*=linked?.90f:.96f; handEase=.7f;
                        }
                        else if (carry)
                        {
                            follow=.84f; cushion=.50f; softenKnee=.90f; footDelay=.59f;
                            // 荷を支えている間は、腕の位置関係を保って着地を膝で受ける。
                            bounce=n=="L_CarryBox_Walk_F"?.65f:.66f;
                            hips*=.87f; sway*=.89f;
                        }
                        break;
                }
            }
            void SetBeats(float brush, float skip, float reach, float rise, float load,
                          float toes, float push, float hang, float grasp, float turnIn)
            {
                this.brush = brush; this.skip = skip; this.reach = reach; this.rise = rise; this.load = load;
                this.toes = toes; this.push = push; this.hang = hang; this.grasp = grasp; this.turnIn = turnIn;
            }
            public void Beats(string n, string actor)
            {
                performance = Performance.ForClip(n);
                ShapeStride(n, actor);
                // 左から、すり足・弾み・伸びの重み、腰の高さ補正（脚長の千分率）、
                // 荷重の深さ、足先の開き角、蹴りの強さ、遅れ、握り、手の内向き。
                // 足をそろえた瞬間の片肘、後ろに引いたときの肘、手首の小さな左右差。
                switch (n)
                {
                    case "BN_walk_happy": passBend = actor == "K" ? 6.4f : 1.3f; break;
                    case "BN_walk_feminine": passBend = actor == "L" ? 4.2f : 1.1f; break;
                    case "BN_walk_old": passBend = 3.6f; break;
                    case "BN_walk_angry": backBend = 4.6f; break;
                    case "M_Walking": backBend = 3.9f; break;
                    case "M_CatwalkWalking": backBend = 2.8f; break;
                    case "BN_walk_notconfident": wristIn = 5.5f; break;
                    case "M_Walking_1": wristIn = 3.2f; break;
                }
                switch (n)
                {
                    // 標準の踏み替えと、手が腰を越えてから返る間を普段の歩きにも少しずつ分ける。
                    case "M_FemaleWalk":
                        footDelay=.43f; softenKnee=1; armRoom=.025f; arm=14; lag=.39f; back=-.8f; nod=.38f;
                        SetBeats(0,0,.62f,9,.84f,-1,1,.14f,.88f,3); break;
                    case "BN_walk_feminine":
                        footDelay=.35f; softenKnee=1; armRoom=.021f; arm+=1.5f; lag+=.045f;
                        SetBeats(0,0,.82f,12,.85f,-2,1.03f,.08f,.86f,5); break;
                    case "BN_walk_proud": SetBeats(0,0,.92f,14,.76f,3,1.09f,.04f,1.1f,6); break;
                    case "BN_walk_masculinity": SetBeats(0,0,.34f,6,1.03f,6,1.05f,.05f,1.33f,1); break;
                    case "BN_walk_sad":
                        // 足運びは静かなまま膝を少し伸ばし、肩を落としてうつむく。手は脚を追って返す。
                        step=.854f; heel=.55f; knee=.78f; lean=12; chin=21.5f; bounce=.50f;
                        roundBack=3.3f; softenKnee=1; armRoom=.022f; arm=10.6f; back=6.1f; lag=.42f;
                        SetBeats(.95f,0,0,-9,.79f,-1,.70f,.86f,.77f,9); break;
                    case "M_SadWalk":
                        step=.863f; heel=.55f; knee=.80f; lean=16.5f; chin=23; bounce=.64f;
                        roundBack=2.5f; softenKnee=.85f; arm=11; armRoom=.012f;
                        SetBeats(.86f,0,0,-13,.88f,-2,.76f,.73f,.92f,10); break;
                    case "BN_walk_tired":
                        // 脚が重いときも行き先を見る。沈みを受ける膝と、遅れて返る腕を残す。
                        step=.872f; heel=.5f; knee=.79f; chin=8; lean=11.5f; bounce=.75f;
                        tilt=2.4f; bank=4.25f; lookAhead=5.6f; nod=1.05f;
                        armRoom=.023f; arm=17; back=4.8f; lag=.52f;
                        SetBeats(.86f,0,0,-20,1.15f,4,.79f,1.1f,.77f,3); break;
                    case "BN_walk_old":
                        step=.810f; heel=.36f; knee=.74f; lean=21; chin=10.8f; bounce=.61f;
                        SetBeats(.95f,0,0,-32,.85f,7,.70f,.69f,1.25f,7); break;
                    case "BN_walk_notconfident":
                        step=.833f; heel=.52f; chin=19.4f; lean=11.8f;
                        SetBeats(.64f,0,0,-12,.91f,-3,.79f,.67f,1.17f,14); break;
                    case "BN_walk_childish":
                        bounce=1.43f; knee=1.09f;
                        SetBeats(0,.63f,0,4,1.31f,-2,1.04f,.11f,.72f,6); break;
                    case "BN_walk_happy":
                        if (actor=="K") { bend=24; arm=15; flourish=.32f; }
                        if (actor!="J") bounce+=.18f;
                        armRoom = actor=="K" ? .040f : .021f;
                        openChest = actor=="K" ? .9f : actor=="C" ? 1.1f : actor=="J" ? 1.3f : 2.8f;
                        if (actor!="J" && actor!="C" && actor!="K")
                        {
                            // 胸を開いて前へ運ぶ。膝の巻き上げはわずかに抑え、弾みを腰に残す。
                            arm=29; back=6; lean=.3f; lag=.22f; bend=20; knee=1.01f;
                        }
                        SetBeats(0,actor=="J"?.29f:actor=="K"?.34f:actor=="C"?.64f:.48f,0,5,actor=="J"?1.09f:1.22f,0,1.04f,.1f,.94f,5); break;
                    case "BN_walk_angry":
                        heel=1.16f; knee=1.03f; lean=12.5f;
                        SetBeats(0,.26f,.27f,7,1.27f,4,.99f,0,1.91f,8); break;
                    case "BN_walk_active": SetBeats(0,.34f,.14f,6,1.15f,1,1.04f,0,1.02f,6); break;
                    case "BN_walk_musical":
                        knee=1.10f; bounce=1.50f;
                        SetBeats(0,.81f,0,5,1.44f,4,1.04f,.08f,.69f,1); break;
                    case "BN_walk_giant":
                        knee=1.04f; lean=10.8f; bounce=1.23f;
                        SetBeats(.11f,.22f,0,-9,1.56f,9,1.03f,.98f,1.38f,3); break;
                    case "BN_walk_chimpira": SetBeats(0,.17f,0,-6,1.12f,10,1,.37f,1.21f,7); break;
                    case "M_CatwalkWalk": SetBeats(0,.12f,.88f,13,.86f,0,1.07f,.14f,.92f,4); break;
                    case "M_CatwalkWalking":
                        sway=1.53f;
                        SetBeats(0,0,1,15,.79f,-2,1.04f,.33f,.95f,10); break;
                    case "M_Walking_1":
                        footDelay=.25f; softenKnee=.64f; armRoom=.018f; lag=.17f;
                        SetBeats(0,.26f,.26f,8,1.1f,2,1.08f,0,1.2f,4); break;
                    case "M_Walking":
                        footDelay=.40f; softenKnee=.76f; armRoom=.024f; lag=.32f; nod=.58f;
                        SetBeats(.18f,0,.25f,6,.96f,2,.96f,.3f,1.05f,3); break;
                    case "BN_walk_normal":
                        footDelay=.75f; softenKnee=1; armRoom=.045f; arm=23; back=6.5f; lag=.23f; lean=1.5f; nod=.59f;
                        SetBeats(0,0,.24f,7,.91f,1,.96f,.13f,1,4); break;
                    case "Walk":
                        footDelay=.52f; softenKnee=.86f; armRoom=.029f; arm=20; lag=.24f; nod=.68f;
                        SetBeats(.06f,.07f,.09f,4,1,1,1,.12f,1,5); break;
                    default:
                        if (paired) SetBeats(.12f,0,.18f,5,.97f,1,.92f,.15f,1.16f,6);
                        else if (carry) SetBeats(.26f,0,0,-14,1.12f,3,.82f,.61f,1,0);
                        break;
                }
            }
            void BlendBeats(in WalkStyle s, float t)
            {
                neat += (s.neat - neat) * t;
                lookAhead += (s.lookAhead - lookAhead) * t;
                roundBack += (s.roundBack - roundBack) * t;
                footDelay += (s.footDelay - footDelay) * t;
                softenKnee += (s.softenKnee - softenKnee) * t;
                follow += (s.follow - follow) * t; cushion += (s.cushion - cushion) * t;
                checkSide += (s.checkSide - checkSide) * t; handEase += (s.handEase - handEase) * t;
                elbowDrive += (s.elbowDrive - elbowDrive) * t; oneArm += (s.oneArm - oneArm) * t;
                armRoom += (s.armRoom - armRoom) * t;
                openChest += (s.openChest - openChest) * t;
                passBend += (s.passBend - passBend) * t;
                backBend += (s.backBend - backBend) * t;
                wristIn += (s.wristIn - wristIn) * t;
                brush += (s.brush - brush) * t; skip += (s.skip - skip) * t; reach += (s.reach - reach) * t;
                rise += (s.rise - rise) * t; load += (s.load - load) * t; toes += (s.toes - toes) * t;
                push += (s.push - push) * t; hang += (s.hang - hang) * t;
                grasp += (s.grasp - grasp) * t; turnIn += (s.turnIn - turnIn) * t;
            }

            public void Approach(in WalkStyle s, float t)
            {
                BlendBeats(in s, t);
                performance.Approach(s.performance, t);
                step += (s.step - step) * t; arm += (s.arm - arm) * t;
                bend += (s.bend - bend) * t; lean += (s.lean - lean) * t;
                sway += (s.sway - sway) * t; width += (s.width - width) * t;
                bounce += (s.bounce - bounce) * t; chin += (s.chin - chin) * t;
                spread += (s.spread - spread) * t; flourish += (s.flourish - flourish) * t;
                heel += (s.heel - heel) * t; knee += (s.knee - knee) * t;
                lead += (s.lead - lead) * t; arc += (s.arc - arc) * t;
                hips += (s.hips - hips) * t; chest += (s.chest - chest) * t;
                bank += (s.bank - bank) * t; nod += (s.nod - nod) * t; tilt += (s.tilt - tilt) * t;
                lag += (s.lag - lag) * t; back += (s.back - back) * t;
                fan += (s.fan - fan) * t; curl += (s.curl - curl) * t;
                paired = s.paired; carry = s.carry;
            }

            // 元クリップを同一人物で測った肘・手の軌跡と肩・腰の回旋を参考に、移動中に読める形に整理。
            // 順に 歩幅比、腕振り・肘・前傾（度）、左右の重心移動、足幅比、弾み、あごの下げ角。
            public static WalkStyle StyleMotion(string n, string letter)
            {
                switch (n)
                {
                    case "BN_walk_feminine":
                        // 肩を返し、肘を腰の近くに置く。オルテンシアは姿勢を正して歩調を揃える。
                        if (letter == "L")
                            return new WalkStyle(.847f, 15, 24, .6f, .86f, .069f, .93f, -2, 15)
                                .Feet(1.04f, 1, .26f, .74f).Torso(4.6f, 5.5f, .8f, .52f).Arms(.12f, 9, 1.6f, .54f);
                        return new WalkStyle(.817f, 14, 25, 1.6f, 1.15f, .063f, .92f, -1.5f, 15)
                            .Feet(.94f, .96f, .21f, .72f).Torso(5.6f, 7.1f, 1.6f, .58f, .86f).Arms(.19f, 10, 2.7f, .69f);
                    case "M_FemaleWalk":
                        // 肘を伸ばし気味にし、手を少し前に残して静かに返す。
                        return new WalkStyle(.84f, 12, 13, 2.5f, .96f, .075f, .92f, -.6f, 19)
                            .Feet(1.08f, .94f, -.22f, 1.05f).Torso(3.55f, 3.7f, .85f, .45f, .65f).Arms(.42f, -2.2f, 1.9f, .32f);
                    case "BN_walk_happy":
                        // active→happy の既存の割り当てはそのまま。四歩のまとまり方を変える。
                        if (letter == "J") // キッカは小刻みに腕をたたむ
                            return new WalkStyle(.744f, 23, 42, 5.4f, .92f, .082f, 1.16f, -1.5f, 18, .45f)
                                .Feet(.88f, 1.04f, .48f, .86f).Torso(5.1f, 6.3f, 1.7f, 1.16f, 2.4f).Arms(.06f, 11, 4, .67f);
                        if (letter == "K") // セレネは肘から先を遅らせ、腕をふわっと開く
                            return new WalkStyle(.81f, 19, 17, 1.2f, 1.2f, .077f, 1.13f, -3.5f, 20, .86f)
                                .Feet(.83f, .98f, -.38f, 1.26f).Torso(5.2f, 3.5f, 1.45f, .67f, 1.3f).Arms(.47f, 1, 6, .36f);
                        if (letter == "C") // ルピナは体ごと前へ進み、大きく腕を振る
                            return new WalkStyle(.866f, 31, 22, 4, 1.12f, .091f, 1.26f, -2.3f, 18, 1.06f)
                                .Feet(1.03f, 1.075f, .36f, 1.17f).Torso(6.35f, 6.3f, 2.1f, 1.36f, 2.2f).Arms(.11f, 5, 5, .48f);
                        return new WalkStyle(.84f, 28, 20, 1.65f, 1.05f, .078f, 1.22f, -3, 17, 1)
                            .Feet(.93f, 1.055f, .18f).Torso(6, 4.2f, 1.8f, 1.15f, 2.4f).Arms(.16f, 4, 4, .48f);
                    case "BN_walk_proud":
                        return new WalkStyle(.882f, 25, 25, -2.6f, 1.1f, .064f, .92f, -7, 19)
                            .Feet(1.12f, 1.01f, -.19f, .74f).Torso(4.5f, 7, 1.1f, .44f, .6f).Arms(.12f, 5, 3.8f, .57f);
                    case "BN_walk_childish":
                        return new WalkStyle(.768f, 29, 45, 4.7f, 1.22f, .1f, 1.29f, -2, 20, .51f)
                            .Feet(.83f, 1.09f, .43f, 1.51f).Torso(5.7f, 8.3f, 2.9f, 1.5f, 3.8f).Arms(.05f, 10, 7, .64f);
                    case "BN_walk_masculinity":
                        return new WalkStyle(.865f, 22, 30, 4.5f, .8f, .109f, .97f, 1, 22)
                            .Feet(.92f, .98f, .18f, 1.07f).Torso(6.4f, 4, 1.65f, .69f).Arms(.14f, 8, 2.35f, .41f);
                    case "BN_walk_sad":
                        // 手の振りを抑え、あごと肩を落とす。
                        return new WalkStyle(.761f, 4.6f, 13, 8.3f, .79f, .079f, .76f, 17, 15)
                            .Feet(.7f, .86f, -.37f, .77f).Torso(4.1f, 2.75f, .94f, .6f, 1.15f).Arms(.53f, 5, 1.2f, .29f);
                    case "M_SadWalk":
                        return new WalkStyle(.795f, 10.5f, 18, 11, .89f, .075f, .83f, 13.5f, 16)
                            .Feet(.78f, .9f, -.33f, .91f).Torso(4.9f, 5.3f, 1.9f, .83f, 1.3f).Arms(.38f, 11, 1.9f, .47f);
                    case "BN_walk_tired":
                        // 重い上体に腕が遅れてついてくる。頭は左右にゆっくり傾く。
                        return new WalkStyle(.787f, 14, 12, 12.4f, 1.31f, .1f, .84f, 9.3f, 17)
                            .Feet(.71f, .86f, -.4f, 1.38f).Torso(4.45f, 4.6f, 3.6f, 1.65f, 3.5f).Arms(.63f, 2, 3, .28f);
                    case "BN_walk_angry":
                        return new WalkStyle(.87f, 22, 30, 8, .77f, .097f, 1.12f, 4.5f, 16)
                            .Feet(1.18f, 1.075f, .48f, .9f).Torso(4.6f, 6.8f, 1.3f, 1.1f).Arms(.025f, 19, 2, .61f);
                    case "BN_walk_normal":
                        return new WalkStyle(.829f, 20, 16, 2.6f, .94f, .085f, 1, .4f)
                            .Feet(1.01f, 1.015f, .18f).Torso(5.1f, 4.1f, 1.1f, .79f).Arms(.17f, 5, 2.7f, .46f);
                    case "BN_walk_notconfident":
                        return new WalkStyle(.714f, 3.6f, 32, 13.5f, .71f, .077f, .8f, 15, 14)
                            .Feet(.63f, .88f, -.5f, .73f).Torso(3.2f, 2.15f, .8f, .66f, 2.2f).Arms(.57f, 12, 1.1f, .37f);
                    case "BN_walk_old":
                        return new WalkStyle(.712f, 3.4f, 40, 16, 1, .106f, .79f, 11, 14)
                            .Feet(.62f, .85f, -.32f, 1.28f).Torso(3.5f, 2.65f, 1.9f, 1.03f).Arms(.39f, 32, .9f, .36f);
                    case "BN_walk_active":
                        return new WalkStyle(.856f, 27, 34, 5, .97f, .084f, 1.15f, .5f, 20, .33f)
                            .Feet(1.04f, 1.09f, .43f, 1.09f).Torso(5.9f, 6.6f, 1.51f, 1.13f, 1.4f).Arms(.1f, 9, 4.8f, .69f);
                    case "BN_walk_musical":
                        return new WalkStyle(.824f, 31, 29, 1.7f, 1.33f, .082f, 1.34f, -4, 25, 1.88f)
                            .Feet(1, 1.125f, .42f, 1.6f).Torso(6.7f, 9.2f, 3.1f, 1.67f, 4.6f).Arms(.24f, 5, 11, .48f);
                    case "BN_walk_giant":
                        return new WalkStyle(.895f, 23, 28, 9, 1.29f, .138f, 1.17f, 4, 28)
                            .Feet(1.1f, 1.075f, -.35f, 1.74f).Torso(7.5f, 7.8f, 3.4f, 1.45f).Arms(.38f, 14, 9, .5f);
                    case "BN_walk_chimpira":
                        return new WalkStyle(.803f, 24, 23, 4.9f, 1.33f, .14f, .98f, -5, 21)
                            .Feet(.97f, 1, -.26f, 1.82f).Torso(8.2f, 6.5f, 4.1f, .97f, 3.9f).Arms(.24f, 2, 6.1f, .5f);
                    case "M_CatwalkWalk":
                        return new WalkStyle(.873f, 21, 32, 1, 1.29f, .058f, .9f, -3.5f, 18)
                            .Feet(.91f, 1.035f, .07f, .52f).Torso(8.6f, 7.75f, 2.35f, .51f, 1.2f).Arms(.21f, 13, 4.6f, .69f);
                    case "M_CatwalkWalking":
                        return new WalkStyle(.847f, 16, 34, 1.9f, 1.37f, .055f, .95f, -4, 21)
                            .Feet(.81f, 1.075f, -.39f, .45f).Torso(7.9f, 5.6f, 1.79f, .47f, 2.3f).Arms(.38f, 9, 5.9f, .53f);
                    case "M_Walking_1":
                        return new WalkStyle(.798f, 19, 29, 4, .93f, .082f, 1.03f, 0, 18)
                            .Feet(1.1f, 1.034f, .34f).Torso(5.55f, 6.3f, 1.42f, .8f).Arms(.12f, 10, 3.35f, .7f);
                    case "M_Walking":
                        return new WalkStyle(.845f, 21, 14, 3.7f, 1.04f, .086f, .96f, 1, 16)
                            .Feet(.91f, .97f, -.12f, 1.15f).Torso(6.4f, 5.7f, 1.46f, .67f, .75f).Arms(.29f, 1, 3.2f, .4f);
                    case "Walk":
                        return new WalkStyle(.81f, 18, 17, 3, .9f, .086f, 1.03f, .8f, 17)
                            .Feet(1.03f, 1, .12f).Torso(5, 3.9f, .97f, .85f).Arms(.18f, 5, 2.1f, .52f);

                    // 二人の接触点は変えず、組むときは腕振りと腰のねじりを抑える。
                    case "L_ArmWalk_Walk_M":
                        return new WalkStyle(.79f, 11, 19, 2, .68f, .079f, .84f, 0, 17, paired:true)
                            .Feet(.87f, .945f, .1f, .87f).Torso(4.4f, 3.4f, .79f, .49f).Arms(.27f, 6, 1.65f, .41f);
                    case "L_ArmWalk_Walk_F":
                        return new WalkStyle(.79f, 10, 22, 2, .68f, .07f, .84f, -.5f, 16, paired:true)
                            .Feet(.84f, .958f, .03f, .82f).Torso(4.4f, 3.5f, .83f, .48f).Arms(.32f, 7, 1.75f, .44f);
                    case "L_HandWalk_Walk_M":
                        return new WalkStyle(.79f, 15, 16, 2, .72f, .08f, .88f, 0, 18, paired:true)
                            .Feet(.96f, .983f, .15f).Torso(5.15f, 4.15f, 1.03f, .66f).Arms(.23f, 5, 2, .46f);
                    case "L_HandWalk_Walk_F":
                        return new WalkStyle(.79f, 16, 17, 2, .76f, .074f, .88f, -.8f, 17, paired:true)
                            .Feet(.92f, .975f, .06f).Torso(5.1f, 4.25f, 1.05f, .6f, .83f).Arms(.28f, 4, 2.9f, .48f);
                    // 腕・荷物の位置関係は元の上体で再生。骨盤の回転と着地の衝撃を小さくする。
                    case "L_CarryBox_Walk_F":
                        return new WalkStyle(.756f, 0, 0, 3, .64f, .099f, .74f, 3, carry:true)
                            .Feet(.76f, .89f, -.16f, .9f).Torso(2.4f, 0, 0, 0);
                    case "L_PrincessCarry_Walk_M":
                        return new WalkStyle(.738f, 0, 0, 3, .71f, .118f, .8f, 3, carry:true)
                            .Feet(.82f, .917f, -.23f, 1.19f).Torso(3.12f, 0, 0, 0);
                    default: return default;
                }
            }
        }

        WalkStyle walkTarget;

        // 平地で最後の一歩を終えたら、同じ場所で普段の待機へつながる間だけ
        // 歩行の靴底の高さを保つ。待機の骨の曲げ方や、会話・椅子・別動作には介入しない。
        bool walkStopped;
        Vector3 stopPoint;
        float stopFloor, startDrop, initialLift;
        static bool StandingRest(string name)
        {
            switch (name)
            {
                case "Idle": case "R_Light": case "R_Medium":
                case "R_RegularLight": case "R_RegularMedium": case "R_HeadTilts": return true;
                default: return false;
            }
        }
        // 待機から手を振り出す前に、下がっている手だけを裾の外へ。
        // 肩と肘に分けて小さな角度で開き、手首をひねらず腕の長さを保つ。
        void ClearStartingHands()
        {
            if (testMode || sim == null || walkRoom.x <= 0 || walkPartner != null ||
                !AnyVisible() || !BigOnScreen() || sim.WalkReachClip != null) return;
            float amount = 1f - Ease(Mathf.Max(talkW, upperW));
            if (amount <= 0f) return;
            Vector3 right = transform.right, ahead = transform.forward;
            Vector3 hips = walkPelvis.bone.position;
            void Clear(WalkSide s)
            {
                Transform shoulder = s.arm.bone, elbow = s.elbow.bone, hand = s.hand.bone;
                Vector3 delta = hand.position - hips;
                float side = Vector3.Dot(right, delta) * s.sign;
                float height = shoulder.position.y - hand.position.y;
                if (height < .22f || side < .045f || delta.y > .205f) return;
                float allow = amount * Ease((.305f - Mathf.Abs(Vector3.Dot(ahead, delta))) / .135f);
                float clearance = walkRoom.y > .042f ? .062f : walkRoom.x < .245f && walkRoom.y <= 0 ? .044f : .029f;
                // 手を下ろす間だけ脇を少し開き、毛先が落ち着いたら元の立ち姿へ戻す。
                float trailing = Ease(looseStrandTime / .49f);
                clearance += SleeveMargin + .014f * trailing;
                float width = Mathf.Min(.316f, walkRoom.x) * (s.sole == s.shoes ? 1f : .85f) + clearance;
                if (CurrentFit() != null) width = SleeveWidth(s) + SleeveMargin;   // 表のあるキャラは、立ち止まった時も手をすその すぐ外に
                float gap = Mathf.Clamp(width - side, 0f, .23f + SleeveMargin) * allow;
                float lead = walkRoom.y > .042f ? .115f : walkRoom.y > 0f ? .105f : walkRoom.x > .318f ? .079f : -.035f;
                float space = Mathf.Clamp(lead + .009f * trailing - Vector3.Dot(ahead, delta), 0f, .17f) * allow;
                if (gap + space < .0001f) return;
                float turn = s.sign * Mathf.Min(25f + 104f * SleeveMargin, gap * Mathf.Rad2Deg / height);
                float pitch = Mathf.Min(20f, space * Mathf.Rad2Deg / height);
                Quaternion ori = hand.rotation;
                shoulder.rotation = Quaternion.AngleAxis(turn * .92f, ahead) * Quaternion.AngleAxis(-pitch * .61f, right) * shoulder.rotation;
                elbow.rotation = Quaternion.AngleAxis(turn * .29f, ahead) * Quaternion.AngleAxis(-pitch * .85f, right) * elbow.rotation;
                hand.rotation = Quaternion.Slerp(hand.rotation, ori, .18f);
                if (s.fingers.Length >= 6)
                {
                    // 指先が内向きだと、手首が外にあっても裾に指が埋まる。
                    Vector3 palm = s.fingers[3].joint.position - hand.position;
                    float inward = -Vector3.Dot(right, palm) * s.sign;
                    float open = Mathf.Clamp(Mathf.Atan2(inward, Mathf.Max(.04f, -palm.y)) * Mathf.Rad2Deg, 0, 12f);
                    hand.rotation = Quaternion.AngleAxis(s.sign * open * allow, ahead) * hand.rotation;
                }
            }
            Clear(walkLeft); Clear(walkRight);
        }
        bool FinishStride(float dt, AnimationClip clip)
        {
            // 平地で待機から踏み出す時のため、止まった後と同じ靴底を支点にしておく。
            // 最初の移動が来てから合わせると、厚底の靴で数コマ分の沈みと腰の跳ねが残る。
            bool initial = !walkStopped && GroundEnabled && !testMode && StandingRest(clip.name)
                && (speed > .075f || (AnyVisible() && BigOnScreen() && Mathf.Abs(groundShift) < .003f));
            if (!walkStopped && !initial) { initialLift = 0; return false; }
            if (initial) { stopPoint = transform.position; stopFloor = stopPoint.y; }
            // 動き出した次のコマに歩行クリップへ切り替わることがある。最初の一歩分の余裕を取る。
            if (!GroundEnabled || testMode || !StandingRest(clip.name) ||
                (transform.position - stopPoint).sqrMagnitude > .0196f ||
                Mathf.Abs(model.position.y - stopFloor) > .018f)
            {
                walkStopped = false;
                return false;
            }
            UpdateWalkGround(dt, BodyPose.Stand, true);
            StraightenFeet();
            if (!AnyVisible() || !BigOnScreen() || Mathf.Abs(groundShift) > .018f) return true;
            bool other = BareSoles();
            walkLeft.Wear(other); walkRight.Wear(other);
            walkLeft.level = walkRight.level = stopFloor;
            walkLeft.normal = walkRight.normal = Vector3.up;
            float gap = Mathf.Min(BlendGap(walkLeft), BlendGap(walkRight));
            float lift = Mathf.Clamp(.00035f - gap, -.024f, .050f);
            if (initial)
            {
                // 初登場時の直立だけは、画面に出てから厚底の分を下から引き上げない。
                // 歩行中や、座る・話すなどの動作から戻る時には従来の速度制限を使う。
                initialLift = firstPoseAge <= .15f && (speed <= .075f || arrivedMoving) ? lift :
                    Mathf.MoveTowards(initialLift, lift, (speed > .075f ? .64f : .21f) * dt);
                lift = initialLift;
            }
            walkPelvis.bone.position += Vector3.up * lift;
            ClearStartingHands();
            return true;
        }

        bool ApplyStride(float dt, BodyPose pose, AnimationClip clip, bool special)
        {
            if (firstPoseAge < .20f) firstPoseAge += Mathf.Max(.004f, dt);
            looseStrandTime = Mathf.Max(0f, looseStrandTime - dt);
            if (walkJoints == null || !StrideEnabled || UseOriginalWalk || special || pose != BodyPose.Stand || clip == null)
            {
                walkStopped = walkReady = walkTracking = false;
                StrideWeight = startDrop = initialLift = 0;
                return false;
            }
            // 登場時から移動しているとき、高いフレームレートでは速度の平滑化が
            // 表示開始に追い付かない。最初の移動を二回続けて確認してから歩きの型を先に選ぶ。
            // いったん止まった人や、待機から歩き出した人は通常の切り替えに任せる。
            // 初回だけ更新間隔が前のフレームを引き継ぐ場合があるので、
            // 速度の平滑化を考慮した本判定は二回目から行う。
            float arrivalSpeed = Mathf.Min(.075f, Mathf.Max(dt, .004f) * 8.5f);
            bool entering = arrivedMoving && sleeveInterval > 0f && speed > arrivalSpeed;
            bool keepEntry = false;
            if (!testMode && firstPoseAge < .15f && sim && speed > .005f && StandingRest(clip.name)
                && talkW <= 0f && upperW <= 0f)
            {
                string choice = sim.PairWalkClip;
                if (choice == null && speed > arrivalSpeed && (entering ||
                    (!walkTracking && Mathf.Abs(NextToPartner(dt)) > .002f)))
                {
                    choice = MotionBook.WalkFor(StyleNow(), sim.WalkMood, LetterNow(), Clip);
                    keepEntry = entering;
                }
                if (choice != null)
                {
                    var entry = Clip(choice);
                    if (entry) clip = entry;
                }
            }
            float sample = Mathf.Clamp(dt, .004f, .05f);
            // 初表示の時点で既に移動中なら、未確定な待機姿勢を混ぜず歩行の姿勢で入る。
            if (sleeveInterval <= 0f) arrivedMoving = speed > .028f;
            else if (speed <= arrivalSpeed) arrivedMoving = false;
            sleeveInterval = sleeveInterval <= 0f ? sample :
                Mathf.Lerp(sleeveInterval, sample, 1f - Mathf.Exp(-14f * sample));
            if (clip != walkClip)
            {
                // 待機側が足合わせで下げた分を数コマでほどき、歩き始めの腰の跳ねを抑える。
                startDrop = !walkStopped && !walkTracking && !testMode && walkClip && StandingRest(walkClip.name)
                    ? Mathf.Clamp(pelvisDrop + groundShift + initialLift, -.05f, .050f) : 0;
                initialLift = 0;
                walkClip = clip;
                string actor = LetterNow();
                walkTarget = WalkStyle.StyleMotion(clip.name, actor);
                if (walkTarget.step > 0f) walkTarget.Beats(clip.name, actor);
                if (walkTarget.step > 0f && !look.male && NeatWalk) walkTarget.Neaten();
            }
            bool go = walkTarget.step > 0;
            if (!go && !walkTracking)
            {
                parallelSpace = 0;
                return FinishStride(dt, clip);
            }
            if (go)
            {
                if (!walkTracking) walkStyle = walkTarget;
                else walkStyle.Approach(in walkTarget, 1f - Mathf.Exp(-10f * dt));
            }
            walkOrigin = model.position;
            PrepareCompany(dt);
            Vector3 travel = walkOrigin - walkLast; travel.y = 0;
            walkLast = walkOrigin;
            walkRoot = transform.rotation;
            walkForward = walkRoot * Vector3.forward;
            walkAcross = walkRoot * Vector3.right;
            // 横へ合流するときは次に下ろす足を進行方向へ送り、支持脚をまたがないようにする。
            float sx = walkTracking && blendGrip && (walkPartner || leavingPartner) && dt > .0001f
                ? Mathf.Clamp(Vector3.Dot(travel, walkAcross) * .14f / dt, -.085f, .085f) : 0f;
            crossStep = walkReady ? Mathf.Lerp(crossStep, sx, 1f-Mathf.Exp(-dt * 20f)) : 0;
            float beforeTurn = walkYaw;
            walkYaw = Mathf.Atan2(walkForward.x, walkForward.z) * Mathf.Rad2Deg;
            DetectFlight();
            WalkFloor();
            float ds = travel.magnitude;
            if (!walkTracking || ds > Mathf.Max(.35f, dt * 4f))
            {
                walkReady = false; walkBrake = 0;
                ds = 0;
            }
            ReadCorner(dt, ds, beforeTurn);
            walkInPlace = testMode && ds < .00001f && go;
            if (walkInPlace) ds = (speed > .01f ? speed : 1.35f) * dt;
            bool braking = walkReady && ds < .002f * dt && !walkInPlace && stairFade <= 0;
            if (braking && walkBrake <= 0)
            {
                walkLeft.brakeFrom = Quaternion.Inverse(walkRoot) * (walkLeft.planted - walkOrigin);
                walkRight.brakeFrom = Quaternion.Inverse(walkRoot) * (walkRight.planted - walkOrigin);
            }
            walkBrake = Mathf.MoveTowards(walkBrake, braking ? 1 : 0, dt / (braking ? .31f : .15f));
            ProtoBody strideLeader = walkPartner == null ? null : (walkLeader ? this : walkPartner);
            if (strideLeader != null)
                strideLeader.TogetherBeat(walkLeader ? walkPartner : this, dt);
            if (go)
            {
                if (!walkTracking)
                {
                    // 待機からは両脚が近い通過姿勢を通して出す。
                    StridePhase = 7.5f; walkPhrase = StridePhase;
                }
                float v = ds > .00001f ? Mathf.Min(ds / dt, 2.5f) : Mathf.Max(.4f, speed);
                float pace = Mathf.Clamp(Mathf.Sqrt(v / (1.83f * walkLength)), .56f, 1.13f);
                // 短い脚で速く進む時も、最大歩幅に張り付いて全員同じ歩調にならないようにする。
                float limit = Mathf.Clamp(.855f - .67f * (.855f - walkStyle.step), .793f, .855f);
                float step = walkLength * Mathf.Clamp(walkStyle.step * pace, .43f, limit);
                if (walkLeft.heelScale < .5f) step *= .92f;
                if (walkStyle.paired)
                    step = strideLeader != null ? strideLeader.sharedStep : Mathf.Min(.85f * walkLength, .605f * pace);
                if (strideLeader != null && !walkTerrain && stairFade <= 0)
                {
                    // 曲線の外を歩く人は距離を優先。直線に戻ったら遅れた人の歩幅だけを
                    // 少しずつ詰める。支えている足を引きずって拍を合わせない。
                    float behind = (walkLeader ? -1f : 1f) * strideLeader.phaseGap;
                    float factor = strideLeader.matchWeight * (1f - Ease(Mathf.Abs(corner) / .34f));
                    float sync = Mathf.Clamp01(behind / 3.2f);
                    step = Mathf.Lerp(Mathf.Min(.85f * walkLength, .63f), step * (1f - .116f * sync), factor);
                }
                if (!walkTerrain && stairFade <= 0)
                    step *= 1f - .138f * Ease((Mathf.Abs(curvature) - .69f) / 1.69f);
                if (walkTerrain) step = Mathf.Min(step, .636f * walkLength);
                if (!braking) walkStep = walkReady ? Mathf.MoveTowards(walkStep, step, dt * .55f) : step;
                walkIntensity = Mathf.Clamp(walkStep / (.83f * walkLength), .5f, 1.08f);
                // 急な折り返しでは外脚が腰より長い円弧を進む。その分だけ早く荷重を受け渡す。
                float sweep = StridePhase < 16f ? curvature : -curvature;
                float transfer = 1f - Ease((Mathf.Repeat(StridePhase,16f) - 2.5f) / 1.7f);
                float extra = Ease((Mathf.Max(sweep,-sweep * transfer) - 1.60f) / 1.12f) * LegAccent;
                float reach = Ease((walkStep - .49f) / .175f);
                float bendStep = Ease((Mathf.Max(sweep,-sweep * transfer) - .39f) / 1.2f) * LegAccent;
                float advance = ds * (1f + (.203f + .14f * reach) * extra + .19f * reach * bendStep) * 16f / walkStep;
                if (strideLeader != null && !walkTerrain && stairFade <= 0 && !braking && Mathf.Abs(corner) < .04f)
                {
                    float gap = strideLeader.phaseGap;
                    if (Mathf.Abs(gap) < .24f && strideLeader.matchWeight > .999f && companyFade >= 1)
                        advance = Mathf.Max(0, advance + Mathf.Clamp((walkLeader ? -.5f : .5f) * gap, -.045f, .045f));
                }

                walkPhrase = Mathf.Repeat(walkPhrase + advance, 64f);
                StridePhase = stairFade > 0 ? FlightPhase() : Mathf.Repeat(StridePhase + advance, 32f);
            }
            if (arrivedMoving && go && !walkTracking && !walkStyle.paired && !walkStyle.carry && !blendGrip
                && walkPartner == null && talkW <= 0 && upperW <= 0 && !testMode)
                StrideWeight = 1f;
            // 確認用に歩きから直接再生するときも、初回の立ち姿と靴を混ぜない。
            if ((testMode || walkPartner) && go && !walkTracking && firstPoseAge < .16f && !walkTerrain && stairFade <= 0f)
                StrideWeight = 1f;
            arrivedMoving = keepEntry;
            walkTracking = true;
            StrideWeight = Mathf.MoveTowards(StrideWeight, go ? 1 : 0, dt / (go ? .17f : (braking ? .37f : .23f)));
            if (!go)
            {
                walkStopped = braking && !walkTerrain && !testMode && GroundEnabled && StandingRest(clip.name)
                    && Mathf.Abs(strideFloor - transform.position.y) < .012f;
                if (walkStopped)
                {
                    stopPoint = transform.position; stopFloor = strideFloor;
                    // 体は止まっていても、背から外へ流れた髪には揺り戻しが残る。
                    if (walkRoom.y > 0f && walkRoom.y <= .042f && walkStyle.follow > 0f &&
                        !walkStyle.paired && !walkStyle.carry && !blendGrip)
                        looseStrandTime = .90f;
                }
            }
            else if (StrideWeight >= 1 || (transform.position - stopPoint).sqrMagnitude > .09f)
                walkStopped = false;
            if (StrideWeight <= 0)
            {
                walkReady = walkTracking = false;
                return FinishStride(dt, clip);
            }
            bool other = BareSoles();
            walkLeft.Wear(other); walkRight.Wear(other);
            if (!groundBuilt && sim != null && sim.World != null && sim.World.seats.Count > 0) BuildGround(sim.World);
            GroundDebug = null;
            float w = Ease(StrideWeight * (braking && !go ? 1.62f : 1f));
            // 待機の足合わせも同じ時間をかけて混ぜる。最後のコマで膝だけ急に伸びないようにする。
            if (walkStopped && w < 1f)
            {
                UpdateWalkGround(dt, pose, true);
                StraightenFeet();
            }
            else groundShift = pelvisDrop = 0;
            if (w < 1)
            {
                if (!walkTerrain && stairFade <= 0 && !walkStyle.paired && !walkStyle.carry && (go || StandingRest(clip.name)))
                    ClearStartingHands();
                foreach (var j in walkJoints) j.Remember();
            }
            WalkPose(ds, dt);
            if (w < 1)
            {
                foreach (var j in walkJoints) j.Blend(w);
                // 待機との回転補間でも、靴が床を横切らないよう描画直前の底を再評価する。
                float bottom = Mathf.Min(BlendGap(walkLeft), BlendGap(walkRight));
                float lift = Mathf.Clamp(.00035f - bottom, -.045f, .10f);
                float change = lift * (walkStopped ? 1f : Ease(StrideWeight * 2.75f));
                // 停止で既に足裏をそろえた時は、最初のコマからその支えを続ける。
                // 初回は待機時の補正を引き継いでから、その時点の靴底に合わせ直す。
                if (go && !walkStopped && stairFade <= 0 && !walkTerrain && !testMode)
                    change = Mathf.Lerp(startDrop, lift, Ease(StrideWeight * 5.2f));
                walkPelvis.bone.position += Vector3.up * change;
            }
            walkReady = true;
            return true;
        }

        static float Ease(float t) { t = Mathf.Clamp01(t); return t * t * (3f - 2f * t); }
        static float Curve(float[] data, float t)
        {
            int last = data.Length - 1;
            t = Mathf.Clamp(t, 0, last);
            int i = Mathf.Min(last - 1, (int)t);
            float a = data[Mathf.Max(i - 1, 0)], b = data[i], c = data[i + 1], d = data[Mathf.Min(i + 2, last)];
            t -= i;
            return b + .5f * t * (c - a + t * (2f * a - 5f * b + 4f * c - d + t * (3f * (b - c) + d - a)));
        }

        // かかと着きから前足部へ。地面を離れた足は膝が先に進み、かかとが追い越す。
        static readonly float[] RollAngle = {
            -14,-10,-5,-1.4f,0,0,0,0,0,0,0,.2f,1.1f,2.7f,5.5f,10,
            16,24,32,39,42,43,41,36,29,21,13,5,-2,-8,-13,-15,-14
        };
        static readonly float[] AirGap = { 0,.010f,.027f,.044f,.052f,.046f,.033f,.021f,.014f,.013f,.017f,.014f,.006f,0 };
        static readonly float[] ForwardArc = { 0,.008f,.043f,.107f,.193f,.301f,.44f,.592f,.747f,.88f,.971f,1.019f,1.027f,1 };

        static float BlendGap(WalkSide s)
        {
            Quaternion ankle = s.foot.bone.rotation * Quaternion.Inverse(s.foot.bind);
            Quaternion toe = s.toe.bone.rotation * Quaternion.Inverse(s.toe.bind);
            Quaternion leg = s.leg.bone.rotation * Quaternion.Inverse(s.leg.bind);
            float y = float.PositiveInfinity;
            foreach (var pt in s.sole) y = Mathf.Min(y, Vector3.Dot(s.normal, pt.Offset(ankle, toe, leg)));
            return s.foot.bone.position.y - s.level + y / s.normal.y;
        }

        // 接地する時刻を動かさず、離地後の中間だけを進めたり遅らせたりする。
        // 前後端で変位も微分もゼロになるため、支点を離すときと次に着くときの速度を保てる。
        float LegAccent => walkTerrain ? 0 : 1f - stairFade;
        float Strike => 1f + (walkStyle.heel - 1f) * LegAccent;
        float SwingTime(float p)
        {
            if (p <= 19f) return p;
            float arc = Mathf.Sin((p - 19f) * (Mathf.PI / 13f));
            // 膝を上げる脚を早めに送り、すねが前へ出る区間に時間を分ける。
            // 離地と着地では時刻と速度を変えず、片足で支える間だけ効かせる。
            float give = walkStyle.follow * Mathf.Sin((p - 19f) * (2f * Mathf.PI / 13f));
            return p + (walkStyle.lead * (.86f - .2f * walkStyle.skip) + .39f * give) * LegAccent * arc * arc;
        }
        // 足が床を離れている13区間。始点・終点と接地での速度は共有し、中間の時間と高さを変える。
        static readonly float[] QuietFoot = { 0,.008f,.041f,.105f,.198f,.318f,.458f,.602f,.747f,.878f,.966f,1.017f,1.027f,1 };
        static readonly float[] HighFoot  = { 0,.009f,.049f,.135f,.254f,.398f,.539f,.675f,.804f,.905f,.975f,1.019f,1.027f,1 };
        static readonly float[] LineFoot  = { 0,.008f,.05f,.128f,.236f,.37f,.512f,.654f,.796f,.92f,.99f,1.026f,1.027f,1 };
        static readonly float[] QuietGap  = { 0,.005f,.012f,.017f,.021f,.019f,.015f,.012f,.009f,.009f,.011f,.009f,.004f,0 };
        static readonly float[] HighGap   = { 0,.013f,.041f,.075f,.102f,.115f,.099f,.071f,.041f,.025f,.019f,.015f,.006f,0 };
        static readonly float[] LineGap   = { 0,.009f,.025f,.042f,.049f,.048f,.042f,.032f,.025f,.022f,.021f,.015f,.006f,0 };
        float PathAt(float t, float[] standard, float[] low, float[] high, float[] line)
        {
            float r = Curve(standard,t), value = r;
            if (walkStyle.brush > .001f) value += walkStyle.brush * (Curve(low,t) - r);
            if (walkStyle.skip > .001f) value += walkStyle.skip * (Curve(high,t) - r);
            if (walkStyle.reach > .001f) value += walkStyle.reach * (Curve(line,t) - r);
            return Mathf.Lerp(r,value,LegAccent);
        }

        float ToeAngle => walkStyle.width * 64f - 1.8f + LegAccent * walkStyle.toes;
        float PushAngle(WalkSide s, float degrees)
        {
            // 足首からつま先への元の傾きが大きい靴は、旋回してもつま先が裏返らない範囲で返す。
            float strength = Mathf.Min(s.pushScale, s.maxRoll / 47f);
            float full = Mathf.Min(s.maxRoll / 47f, Mathf.Max(strength, .83f));
            float amount = Mathf.Lerp(strength, full, LegAccent);
            float push = Mathf.Lerp(1f,walkStyle.push,LegAccent);
            float tallHeel = Ease((s.flat / s.length - .16f) / .065f);
            push += Mathf.Max(0,.96f-push) * tallHeel * walkStyle.brush * LegAccent;
            return Mathf.Min(s.maxRoll, degrees * amount * push);
        }
        // 体重が乗る位置を脚の長さに合わせる。低く進むときは膝を曲げたまま、長い一歩は片脚で伸びる。
        float SettleHeight => .987f + .001f * walkStyle.rise * LegAccent;
        float BodyDrop => .045f * walkStyle.bounce * Mathf.Lerp(1f, walkStyle.load, LegAccent);
        float WeightCurve(float q, float baseCurve)
        {
            // 接地後の短い沈みと、時間をかけた戻りを分離。蹴り上げる歩きは少し早く立ち上がる。
            float t = Mathf.Repeat(q / Mathf.PI, 1f);
            float down = .136f + .046f * walkStyle.hang - .018f * walkStyle.skip;
            float delay = .62f + .075f * walkStyle.hang - .048f * walkStyle.skip;
            float hit = .75f - .13f * walkStyle.skip;
            float y = t < down ? Mathf.Lerp(hit, 1, Ease(t / down)) :
                t < delay ? 1f - Ease((t-down) / (delay-down)) : hit * Ease((t-delay) / (1f-delay));
            return Mathf.Lerp(baseCurve,y, .79f * LegAccent);
        }

        void SetTarget(WalkSide s, float p, float ds)
        {
            float oldPhase = s.phase;
            s.phase = p;
            bool planted = p < 19f;
            bool same = walkReady && s.locked && p >= oldPhase && oldPhase < 19;
            s.locked = planted;
            float side = s.sign;
            float axis = side * ToeAngle;
            float startZ = Landing(s);
            if (walkReady && !walkTerrain && stairFade <= 0)
                startZ *= 1f - .061f * Mathf.Abs(corner) - .072f * side * corner;
            float baseX = side * walkLength * walkStyle.width;
            // 停止で後ろの足が床へ戻るまでは、もう片方を持ち上げない。
            float settle = p >= 16f ? Ease(walkBrake / .54f) : Ease((walkBrake - .54f) / .46f);
            float t = SwingTime(p);
            // 曲がる間は踵を先に離し、脚を伸ばし切る前につま先で体を送る。
            float early = Mathf.Abs(corner) * LegAccent * Ease((p - 7f) / 4f) * (1f - Ease((p - 14f) / 5f));
            // まっすぐ歩く間だけ、反対の足が着くまで踵を低めに残す。
            // 離地の時刻・角度・角速度は変えずに、母指球へ転がす時間をずらす。
            float late = walkStyle.footDelay * LegAccent * (1f - Ease(Mathf.Abs(corner) / .42f))
                * Ease((p - 11f) / 4.5f) * (1f - Ease((p - 15.5f) / 3.5f));
            float pRoll = Curve(RollAngle, t + 1.55f * early - late) * walkIntensity * (1f - settle);
            if (pRoll < 0) pRoll *= Strike;
            // 高いヒールは基本姿勢ですでに足が下向き。つま先の向きが反転する前に止める。
            s.pitch = pRoll > 0 ? PushAngle(s, pRoll) : pRoll * s.heelScale;
            s.pitch = Mathf.Lerp(s.pitch, Mathf.Clamp(s.pitch * .38f, ascending ? -1 : -3, 13), stairFade);
            float tipPitch = s.pitch > 0 ? s.pitch * (.15f + .64f * Ease((p - 14.5f) / 5.5f)) : s.pitch;
            // つま先の曲げ幅が小さい靴は、着地前から次の進行方向へ少し余計に向ける。
            bool singleTurn = !walkStyle.paired && !blendGrip && !walkStyle.carry;
            float aim = 13f;
            if (singleTurn)
                aim += 9f * Ease((Mathf.Abs(curvature)-1.45f)/.82f) * Ease((37f - s.maxRoll) / 6f);
            float leadYaw = Mathf.Clamp(startZ * curvature * Mathf.Rad2Deg, -aim, aim) * LegAccent;
            float turnTo = planted ? (same ? 0f : 1f) : Ease((p - 19f)/9f);
            float targetYaw = walkYaw + axis + turnTo * leadYaw;
            if (!same && planted) s.heading = targetYaw;
            if (planted) s.plantCurve = Mathf.Max(same ? s.plantCurve : 0f, Mathf.Abs(corner) * LegAccent);
            float yawLag = planted ? 0 : Ease((p - 19f) / 10f);
            if (!walkReady) s.heading = targetYaw;
            float allowYaw = 21f + (19f + 15f * Ease((37f-s.maxRoll) / 6f)) * Ease(s.plantCurve / .45f) * LegAccent;
            if (singleTurn)
            {
                // 急旋回の外足をすぐ回し切らず、靴先へ荷重を移す間は旋回を少し待つ。
                float around = Ease((s.plantCurve - .63f) / .35f) * LegAccent;
                float transfer = Ease((p - 10.6f) / 4.15f) * (1f - Ease((p - 19f) / 7f));
                allowYaw += 11.6f * around * transfer * Ease((s.maxRoll - 34f) / 9f);
            }
            s.heading = targetYaw + Mathf.Clamp(Mathf.DeltaAngle(targetYaw, s.heading), -allowYaw, allowYaw) * (1f - yawLag);
            s.lift = Mathf.Max(0, PathAt(t - 19f, AirGap, QuietGap, HighGap, LineGap))
                * Mathf.Lerp(walkStyle.bounce, 1f, LegAccent * .84f) * walkIntensity * walkLength / .78f;
            s.clearance = 0f;
            if (!planted && walkStyle.follow > 0f)
            {
                // 空中で靴底の最下点が切り替わる瞬間に膝が伸びきらないようにする。
                // 靴ごとに求めた両端の高さと傾きをつなぎ、離地中だけ足首の弧を保つ。
                float transfer = Ease((t - 23.8f) / 3.1f) * Ease((31.5f - t) / 3.6f);
                float scale = walkStyle.follow * LegAccent * walkIntensity;
                s.lift += .006f * transfer * walkLength * scale;
                s.lift *= 1f - .73f * (1f - Ease((32f - t) / 2.8f)) * scale;
                if (s.pitch > -10f && s.pitch < 16f)
                {
                    float v = (s.pitch + 10f) / 26f;
                    float min = Mathf.Lerp(s.heelY,s.tipY,Ease(v))
                        + v * (1f - v) * ((1f - v) * s.heelSlope - v * s.tipSlope);
                    s.clearance = Mathf.Max(0f, min - s.flat) * Ease((t-22f)/2f) * Ease((32f-t)/2.6f);
                    // 停止中は歩行の位相が止まっていても足を下ろす。先に戻す足が接地する時点で、
                    // 空中で踵からつま先へ渡すための余白も使い切り、次の足を支える。
                    s.clearance *= Mathf.Min(1f, walkStyle.follow * 1.22f) * LegAccent * (1f - settle);
                }
            }

            float z = startZ - walkStep * p / 16f;
            float roll = (s.pitch + 14f * Strike * walkIntensity * s.heelScale) * Mathf.Deg2Rad * s.flat;
            // 見えている曲率から、足を着く先を円弧の内寄りに置く。
            // 足が離れて前へ運ぶ間に予告し、着いた後は世界座標の支点を保つ。
            float radius = Mathf.Max(.58f, 1f - 1.66f * baseX * curvature);
            float anticip = Mathf.Clamp(.55f * startZ * startZ * curvature / radius,-.108f,.108f) * LegAccent;
            float x = baseX + (planted ? anticip * Mathf.Clamp01(z * z / Mathf.Max(.006f,startZ*startZ)) : anticip);
            float sideways = crossStep * (1f - Ease(Mathf.Abs(clothTurn)/.15f)) * LegAccent;
            if (planted) { z += roll; x += sideways; }
            else
            {
                float q = t - 19;
                if (same)
                {
                    // このコマの途中で床を離れた場合、離地までの時間は支点を固定する。
                    Vector3 released = s.planted - walkOrigin + walkForward * ds;
                    if (LegAccent > .999f)
                    {
                        float contact = Mathf.Clamp01((19f - oldPhase) / Mathf.Max(.001f, p - oldPhase));
                        float push = PushAngle(s, RollAngle[19] * walkIntensity);
                        float toe = push * (.15f + .64f * Ease(4.5f / 5.5f));
                        Quaternion baseTurn = Quaternion.FromToRotation(Vector3.up, s.contactNormal)
                            * Quaternion.AngleAxis(s.heading, Vector3.up);
                        Quaternion rest = Quaternion.AngleAxis(-s.restYaw, Vector3.up);
                        Vector3 pivot = PivotShift(s, baseTurn * Quaternion.AngleAxis(push, Vector3.right) * rest,
                            baseTurn * Quaternion.AngleAxis(toe, Vector3.right) * rest, s.lastShin);
                        released += pivot - walkForward * (ds * contact);
                    }
                    s.swingStart = Quaternion.Inverse(walkRoot) * released;
                }
                if (!walkReady)
                    s.swingStart = new Vector3(baseX, 0, startZ - walkStep * 19f / 16f + s.flat * .85f * walkIntensity);
                float u = PathAt(q, ForwardArc, QuietFoot, HighFoot, LineFoot);
                // カーブでは外側の足を少し早めに送り出し、真下での速度の山を抑える。
                float curve = Mathf.Abs(corner) * LegAccent;
                if (curve > .001f)
                {
                    float smooth = Ease((p - 19f) / 12.45f);
                    float taper = Ease((32f-p) / 3f);
                    u = Mathf.Lerp(u, smooth, .94f * curve * taper);
                }
                z = Mathf.LerpUnclamped(s.swingStart.z, startZ, u);
                if (walkStyle.follow > 0f)
                {
                    // 最大歩幅を越えてしまう分を、踵が着くまでに少しずつ戻す。
                    float last = 32f - t;
                    float slow = (1f - Ease(last / 3.4f)) * walkStyle.follow * LegAccent;
                    z -= .015f * walkStep * last * slow;
                }
                // 歩幅の狭い歩きでも、左右の靴がすれ違う間だけ運び足を外へ逃がす。
                float arc = walkLength * .017f * (1f + (walkStyle.arc - 1f) * LegAccent);
                float room = (s.sole == s.shoes ? walkRoom.z : .84f * walkRoom.z) - 2f * Mathf.Abs(baseX);
                float pass = Ease((q - .7f) / 4.2f) * Ease((12.6f - q) / 4.4f);
                x = Mathf.Lerp(s.swingStart.x, baseX + anticip + sideways, Ease(q / 13f))
                    + side * (arc * Mathf.Sin(q * Mathf.PI / 13f) + Mathf.Max(0, room - arc) * pass * LegAccent);
            }
            if (!planted && walkReady && (Mathf.Abs(corner) > .005f || Mathf.Abs(clothTurn) > .006f || walkStyle.paired || blendGrip))
            {
                // 支持足が内側へ寄った場合でも、すれ違うときはその外側を通す。
                WalkSide other = s == walkLeft ? walkRight : walkLeft;
                Vector3 rel = other.planted - walkOrigin;
                float separation = z - Vector3.Dot(rel,walkForward);
                float offset = Mathf.DeltaAngle(s.heading, other.heading);
                float turnGap = 22f * Mathf.Abs(corner);
                float yawDiff = Mathf.Sqrt(offset*offset + turnGap*turnGap);
                float margin = walkRoom.z + .021f + .021f * Mathf.Abs(corner) + .145f * Mathf.Sin(Mathf.Min(yawDiff,65f) * Mathf.Deg2Rad);
                float space = margin + side * Vector3.Dot(rel, walkAcross);
                float cross = 1f - Ease((Mathf.Abs(separation) - .065f) / .50f);
                float turnSpace = Mathf.Max(Mathf.Abs(corner),Mathf.Abs(clothTurn));
                if (blendGrip)
                    turnSpace = Mathf.Max(turnSpace, Joining * Ease((.134f - side * (x - Vector3.Dot(rel, walkAcross))) / .056f));
                float allow = Ease((p - 19f) / 4.7f) * Ease((32f - p) / 4.7f) * Mathf.Max(Ease(turnSpace / .42f),
                    Ease((side * Vector3.Dot(rel, walkAcross) + walkRoom.z * .5f) / .043f));
                if (blendGrip)
                    allow = Mathf.Max(allow, Joining * Ease((p - 19f) / 3.3f) * Ease((32f - p) / 3.2f)
                        * Ease(Mathf.Abs(s.swingStart.x - baseX) / .097f));
                if (blendGrip)
                {
                    // 靴底の長さも考慮して前後の距離が十分に開くまで脇を通す。
                    float crowded = Joining * Ease((.140f - side * (x - Vector3.Dot(rel, walkAcross))) / .089f);
                    float reach = 1f - Ease((Mathf.Abs(separation) - .168f) / .47f);
                    cross = Mathf.Lerp(cross, Mathf.Max(cross, reach), crowded);
                    space += .025f * crowded;
                }
                float putAside = space - side * x;
                putAside = Mathf.Clamp(putAside, 0, .180f + .022f * Joining);
                if (!walkStyle.paired && Mathf.Abs(corner) <= .005f && Mathf.Abs(clothTurn) <= .006f)
                    putAside *= Joining;
                x += side * putAside * cross * allow * LegAccent;
            }
            if (settle > 0)
            {
                // 急に止まったら、運び足を先に、支えていた足を後から腰の下へ戻す。
                s.lift = s.lift * (1f - settle) + .018f * Mathf.Sin(settle * Mathf.PI);
                float stopped = Ease(walkBrake / .35f);
                if (ds < .0001f) stopped = 1f;
                z = Mathf.Lerp(Mathf.Lerp(z, s.brakeFrom.z, stopped), -.024f, settle);
                float landing = walkLength * .105f;
                if (p >= 16f && walkStyle.follow > 0f && !walkTerrain && !walkStyle.paired &&
                    !walkStyle.carry && !blendGrip && walkPartner == null)
                {
                    // 片足を中央に寄せる歩きで途中停止すると、まだ動かせない軸足に
                    // 運び足の踵が触れる。靴幅の不足分だけ、先に下ろす足の着地点を外へ。
                    WalkSide support = s == walkLeft ? walkRight : walkLeft;
                    float width = s.sole == s.shoes ? walkRoom.z : .84f * walkRoom.z;
                    float room = landing - side * support.brakeFrom.x;
                    landing += Mathf.Clamp(width + .012f - room, 0f, .033f);
                }
                x = Mathf.Lerp(Mathf.Lerp(x, s.brakeFrom.x, stopped), side * landing, settle);
                same = false;
            }
            s.goal = walkOrigin + walkAcross * x + walkForward * z;
            if (stairFade > 0)
            {
                s.level = ApproachLevel();
                ClimbFoot(s, x);
            }
            else WalkLevel(s, same, startZ, x);
            Quaternion horizon = Quaternion.FromToRotation(Vector3.up, s.normal) * Quaternion.AngleAxis(s.heading, Vector3.up);
            Quaternion undo = Quaternion.AngleAxis(-s.restYaw, Vector3.up);
            s.footRot = horizon * Quaternion.AngleAxis(s.pitch, Vector3.right) * undo;
            s.toeRot = horizon * Quaternion.AngleAxis(tipPitch, Vector3.right) * undo;
            if (!walkReady) s.shinRot = walkRoot;
            s.intended = s.goal;
            s.keepPoint = same && planted && stairFade <= 0;
            if (s.keepPoint)
            {
                HoldPoint(s, ds);
                WalkLevel(s, same, startZ, x);
            }
            SoleHeight(s);
        }

        // 前後の両方で床に近い同一の頂点を選ぶ。支点が隣へ移る距離は滑りに含めない。
        static Vector3 PivotShift(WalkSide s, Quaternion foot, Quaternion toe, Quaternion shin)
        {
            float best = float.PositiveInfinity;
            Vector3 pivot = Vector3.zero;
            foreach (var point in s.sole)
            {
                Vector3 old = point.Offset(s.lastFoot, s.lastToe, s.lastShin);
                Vector3 now = point.Offset(foot, toe, shin);
                float y2 = Vector3.Dot(s.normal, old + now);
                if (y2 < best) { best = y2; pivot = old - now; }
            }
            return pivot;
        }
        void HoldPoint(WalkSide s, float ds)
        {
                float side = s.sign, baseX = side * walkLength * walkStyle.width;
                Vector3 held = s.planted + PivotShift(s, s.footRot, s.toeRot, s.shinRot);
                if (walkInPlace) held -= walkForward * ds;
                s.goal = s.intended;
                held.y = s.goal.y;
                // 曲がり角で脚を交差させない。急な方向転換や段差だけ固定をゆるめる。
                Vector3 shift = held - s.goal;
                // 旋回時は着地点が内寄りにずれる。運び足の予測位置を支持足へ押し付けず、
                // この一歩の曲がり具合に応じて、腰に対する安全な範囲だけを使う。
                float offset = Vector3.Dot(s.goal - walkOrigin,walkAcross) * side;
                float min = Mathf.Lerp(-.10f * Mathf.Abs(baseX), -.052f, Ease(s.plantCurve));
                float sideBias = Ease(Mathf.Abs(crossStep)/.028f) * LegAccent;
                if (blendGrip && !walkTerrain && stairFade<=0)
                    sideBias = Mathf.Max(sideBias, Joining * Ease((Mathf.Abs(Vector3.Dot(held - walkOrigin, walkAcross) - baseX) - .028f) / .031f));
                min -= (.092f + .069f * Joining) * sideBias;
                float bias = Mathf.Max(Ease(s.plantCurve / .5f), sideBias) * LegAccent;
                float max = Mathf.Abs(baseX) + .104f + .032f * s.plantCurve + (.078f + .041f * Joining) * bias;
                float drift = Mathf.Clamp(Vector3.Dot(shift, walkAcross) * side, min - offset, max - offset);

                float along = Mathf.Clamp(Vector3.Dot(shift, walkForward), walkTerrain ? -.159f : -.089f - .10f*bias, .12f + .11f*bias);
                s.goal += walkAcross * (side * drift) + walkForward * along;
        }

        // 同じ歩幅でも足首高さと脚の長さでかかとの届く位置は違う。着地の直前に腰が落ちないよう逆算。
        float Landing(WalkSide s)
        {
            float strike = -14f * Strike * walkIntensity * s.heelScale;
            Quaternion pitch = Quaternion.AngleAxis(strike, Vector3.right) * Quaternion.AngleAxis(-s.restYaw, Vector3.up);
            float footY = 0;
            foreach (var point in s.sole) footY = Mathf.Max(footY, -(pitch * (point.shoe + point.tip + point.calf)).y);
            float drop = .91f * walkIntensity * walkIntensity * BodyDrop;
            float dy = s.length * (SettleHeight - drop) + s.flat - footY + .002f;
            float dx = Mathf.Abs(s.upOffset.x) + (.017f * walkStyle.sway * walkIntensity - walkStyle.width) * walkLength;
            float reach = Mathf.Sqrt(Mathf.Max(0, .989f * s.length * s.length - dy * dy - dx * dx));
            float offset = s.upOffset.z + Mathf.Abs(s.upOffset.x) * .09f * walkIntensity;
            return Mathf.Clamp(reach + offset + .006f, (s.heelScale < .5f ? .44f : .422f) * walkStep, .477f * walkStep);
        }

        bool walkInPlace;
        static void SoleHeight(WalkSide s)
        {
            float y = float.PositiveInfinity;
            foreach (var pt in s.sole)
            {
                Vector3 v = pt.Offset(s.footRot, s.toeRot, s.shinRot);
                y = Mathf.Min(y, Vector3.Dot(s.normal, v));
            }
            float support = -y / s.normal.y;
            if (s.clearance > 0f) support = Mathf.Max(support, s.flat + s.clearance);
            s.goal.y = s.level + support + s.lift + .00035f;
        }

        // 保持している骨長のまま届く腰の高さ。最大伸展より少し手前で膝が反り返らないようにする。
        static readonly float[] AirKnee = { 12, 19, 35, 47, 54, 53, 48, 40, 30, 21, 14, 9, 6, 5 };
        float Ceiling(WalkSide s, Vector3 root, Quaternion turn, float desired)
        {
            s.hip = root + turn * s.upOffset;
            Vector3 d = s.goal - s.hip;
            float driftYaw = Mathf.DeltaAngle(s.heading, walkYaw + s.sign * ToeAngle);
            if (s.phase <= 19 && s.keepPoint && Mathf.Abs(driftYaw) > 2f)
            {
                float dy = Mathf.Max(0, desired + s.hip.y - s.goal.y - .018f);
                float r = Mathf.Sqrt(Mathf.Max(.005f, s.length * s.length * .997f - dy * dy));
                // 旋回の外側で足を残し過ぎると、腰が沈み込む。大きく外れた分だけ置き直す。
                if (s.phase > 10)
                {
                    float x = Vector3.Dot(d, walkAcross);
                    float z = Vector3.Dot(d, walkForward);
                    float limit = Mathf.Sqrt(Mathf.Max(.0025f, r * r - x * x));
                    float move = Mathf.Min(.005f - .00365f * Joining, Mathf.Max(0, -z - limit - .063f)) * Ease((s.phase - 10) / 3f);
                    s.goal += walkForward * move;
                    d = s.goal - s.hip;
                }
            }
            if (s.phase > 19f)
            {
                float kneeTime = SwingTime(s.phase) - 19f;
                float bend = Curve(AirKnee, kneeTime) * Mathf.Deg2Rad * (1f - Ease(walkBrake / .65f));
                bend *= 1f + (walkStyle.knee - 1f) * LegAccent;
                // 膝を高く上げたときは、すねを一度に伸ばさずに踵から下ろす。
                bend += 13f * Mathf.Deg2Rad * LegAccent * walkStyle.skip *
                    Ease((kneeTime - 4f) / 2.6f) * (1f-Ease((kneeTime - 7.1f) / 3.9f));
                float rise = Mathf.Sqrt(Mathf.Max(.1f, s.a * s.a + s.b * s.b + 2f * s.a * s.b * Mathf.Cos(bend) - d.x * d.x - d.z * d.z));
                float need = desired + s.hip.y - rise;
                float margin = Mathf.Max(0, .021f - Mathf.Abs(s.goal.y - need));
                float extra = Mathf.Max(0, need - s.goal.y) + margin * margin / .084f;
                // 足を送るための膝上げは、踵が一気に落ちないよう前もってゆるめる。
                float send = 1.6f + 2.0f * walkStyle.follow * LegAccent;
                s.goal.y += extra * (1f - Ease(walkBrake / .65f)) * Ease((s.phase - 19f) / 2f) * Ease((32f - s.phase) / send);
            }
            // 長い一歩の後ろ脚が伸び切ったまま止まると、離地直後に膝が急に折れる。
            // つま先を支点にする間から膝を少しゆるめ、靴底の位置を保ったまま体重を渡す。
            float soften = Ease((s.phase - 11.8f) / 7.6f) * (1f - Ease((s.phase - 19.5f) / 3.5f));
            soften *= LegAccent * walkStyle.softenKnee * (1f - Ease(walkBrake));
            if (walkStyle.follow > 0f)
            {
                float last = Mathf.Min(s.phase,32f - s.phase);
                float land = Ease((3.65f - last) / 3.5f) * walkStyle.follow;
                soften += .68f * land * LegAccent * (1f - Ease(walkBrake));
            }
            return s.goal.y + Mathf.Sqrt(Mathf.Max(.15f * s.length * s.length,
                s.length * s.length * (.9982f - .0102f * soften) - d.x * d.x - d.z * d.z)) - s.hip.y + root.y;
        }
        static float SmoothLower(float a, float b)
        {
            float h = Mathf.Max(.018f - Mathf.Abs(a - b), 0f);
            return Mathf.Min(a, b) - h * h / .072f;
        }
        void BendLeg(WalkSide s, float height)
        {
            Vector3 from = s.hip + Vector3.up * height;
            Vector3 v = s.goal - from;
            float r = Mathf.Clamp(v.magnitude, Mathf.Abs(s.a - s.b) + .001f, s.length - .0001f);
            Vector3 line = v.normalized;
            Vector3 ahead = walkForward + walkAcross * (Mathf.Lerp(.075f + .013f * LegAccent * walkStyle.toes, 0f, walkStyle.neat) * s.sign);
            Vector3 pole = (ahead - Vector3.Dot(ahead, line) * line).normalized;
            float a = (s.a * s.a - s.b * s.b + r * r) / (2 * r);
            Vector3 knee = line * a + pole * Mathf.Sqrt(Mathf.Max(0, s.a * s.a - a * a));
            s.thighRot = Quaternion.FromToRotation(walkRoot * s.upper, knee) * walkRoot;
            s.shinRot = Quaternion.FromToRotation(walkRoot * s.lower, line * r - knee) * walkRoot;
        }
        static void PutLeg(WalkSide s)
        {
            s.thigh.Turn(s.thighRot); s.leg.Turn(s.shinRot);
            s.foot.Turn(s.footRot); s.toe.Turn(s.toeRot);
            s.planted = s.goal;
            s.lastLevel = s.level;
            if (s.locked) s.contactNormal = s.normal;
            s.lastFoot = s.footRot; s.lastToe = s.toeRot; s.lastShin = s.shinRot;
        }

        // 袖に手を置く向き。相手の向きを基準に、前腕と中指の付け根の角度を小さくする。
        Quaternion hookTurn;
        static Vector3 HookAngle(string key)
        {
            switch (key)
            {
                case "ProtoFemale": return new Vector3(-2.4f, -9.5f, 4.6f);
                case "B": return new Vector3(4.9f, -10.7f, -0.9f);
                case "C": return new Vector3(-0.8f, -8.4f, 0.8f);
                case "G": return new Vector3(-6.8f, 4.2f, 7.2f);
                case "H": return new Vector3(-8.0f, 0.6f, 7.2f);
                case "I": return new Vector3(-5.8f, 3.6f, 7.0f);
                case "J": return new Vector3(-7.8f, -3.2f, 8.1f);
                case "K": return new Vector3(-1.3f, -11.4f, 2.0f);
                case "L": return new Vector3(0.4f, -5.9f, -0.4f);
                case "M": return new Vector3(1.0f, -6.3f, -1.0f);
                case "Q": return new Vector3(-4.7f, 0.1f, 7.0f);
                case "AE": return new Vector3(-7.8f, -1.2f, 7.5f);
                default: return Vector3.zero;
            }
        }

        // 相手の手の大きさや指の角度による差。手の表面と、篤の手または制服の袖を計測（mm）。
        static Vector3 GripOffset(string key, bool linked)
        {
            switch (key)
            {
                case "ProtoFemale": return linked ? new Vector3(12.8f, -3.3f, -4.3f) : new Vector3(1.0f, -7.0f, -2.4f);
                case "AE": return linked ? new Vector3(-4.4f, 6.9f, 4.7f) : new Vector3(-3.4f, -23.6f, -5.2f);
                case "B": return linked ? new Vector3(10.7f, 19.2f, -12.1f) : new Vector3(4.6f, 2.4f, 3.1f);
                case "C": return linked ? new Vector3(26.8f, 11.6f, -8.3f) : new Vector3(-2.4f, 0.3f, 1.4f);
                case "G": return linked ? new Vector3(-7.5f, 0.4f, 14.8f) : new Vector3(2.5f, -4.7f, -0.1f);
                case "H": return linked ? new Vector3(-5.2f, 8.5f, 5.7f) : new Vector3(-3.1f, -19.1f, -6.1f);
                case "I": return linked ? new Vector3(1.0f, -2.1f, 8.2f) : new Vector3(0.6f, -20.7f, -8.1f);
                case "J": return linked ? new Vector3(-1.7f, -1.0f, 5.2f) : new Vector3(7.8f, 1.9f, 4.3f);
                case "K": return linked ? new Vector3(25.4f, 13.5f, -16.4f) : new Vector3(0.8f, -4.4f, -2.5f);
                case "L": return linked ? new Vector3(22.5f, 20.2f, -8.5f) : new Vector3(4.1f, 1.3f, 0.0f);
                case "M": return linked ? new Vector3(25.3f, 14.0f, -4.1f) : new Vector3(0.3f, -1.7f, 0.1f);
                case "Q": return linked ? new Vector3(1.3f, -6.8f, 1.8f) : new Vector3(-2.7f, -24.0f, -4.7f);
                default: return Vector3.zero;
            }
        }

        // 同行中は体の幅を足して表示用の間隔を決める。住人の座標、経路、追従処理はそのまま。
        ProtoBody walkPartner, leavingPartner;
        float meetDistance, meetTime, leaveDistance, lastGap, spreadSpeed, crossStep, armReturn;
        bool meetOutside;
        bool walkLeader, walkLinked;
        float walkSpacing, commonSwing, spaceFrom, spaceTo, spaceNow, companyFade;
        bool changedGrip, armsKnown, blendGrip;
        // 足が一度ずつ着き直すまで横歩きの余裕を保ち、その後は通常の歩幅に戻す。
        float Joining => blendGrip ? Ease((2f - meetTime) * 2.9f) : 0f;
        Vector3 sleeveNow, sleeveBefore;
        int sleeveFrame = -3, sleevePreviousFrame = -3;
        Vector3 commonLast;
        int commonFrame = -2;
        // 二人の共通の歩幅と拍。先に更新される側に関係なく、篤の移動量を1回だけ数える。
        float sharedStep, sharedSpeed, phaseGap, matchWeight;
        ProtoBody commonGirl;
        void TogetherBeat(ProtoBody girl, float dt)
        {
            int frame = Time.frameCount;
            if (commonFrame == frame && commonGirl == girl) return;
            Vector3 delta = transform.position - commonLast;
            delta.y = 0;
            bool start = commonGirl != girl || commonFrame != frame - 1 || delta.sqrMagnitude > .16f;
            float travel = start ? 0f : delta.magnitude;
            float leg = Mathf.Min(walkLength, girl.walkLength);
            float current = Mathf.Clamp(travel / Mathf.Max(dt,.001f), 0f, 2.5f);
            sharedSpeed = start ? 1.4f : Mathf.Lerp(sharedSpeed,current,1f - Mathf.Exp(-12f * dt));
            float pace = Mathf.Clamp(Mathf.Sqrt(sharedSpeed / 1.42f), .59f, 1.08f);
            float aim = Mathf.Min(.835f * leg,.582f * pace);
            phaseGap = start ? 0f : Mathf.Repeat(StridePhase - girl.StridePhase + 16f,32f) - 16f;
            float speedDiff = Mathf.Abs(girl.speed - speed);
            matchWeight = 1f - Ease((speedDiff - .065f) / .21f);
            if (start)
            {
                sharedStep = aim;
                commonSwing = (walkTracking ? StridePhase : 7.5f) * (Mathf.PI / 16f);
            }
            else if (travel > .00001f)
            {
                sharedStep = Mathf.MoveTowards(sharedStep, aim, dt * .56f);
                commonSwing = Mathf.Repeat(commonSwing + travel * Mathf.PI / sharedStep, 2f * Mathf.PI);
            }
            commonLast = transform.position;
            commonFrame = frame;
            commonGirl = girl;
        }
        float PairedSwing() => Mathf.Cos(commonSwing - .26f);

        bool GuidedGrip => StrideEnabled && !UseOriginalWalk && walkPartner != null && walkTracking;

        // 手を取る・離す途中の腰と腕を、直前の姿勢から一歩ぶんかけて移す。
        // 合流の指示より前からすぐ横を同じ向きで進む時は、袖の通り道を両側に分ける。
        // 位置と経路は変えず、同じ高さで短い距離を並んで歩く間だけ表示に反映する。
        float parallelSpace;
        float NextToPartner(float dt)
        {
            float want = 0f;
            if (!testMode && sim && sim.World && !sim.IsMob && !walkStyle.carry &&
                !walkTerrain && stairFade <= 0f && speed > .075f && walkBrake < .02f)
            {
                bool leader = sim.IsTarget;
                Vector3 p = transform.position;
                Vector3 right = transform.right, forward = transform.forward;
                // 篤以外は相手が一人に決まる。寮全体を人数分走査しない。
                var world = sim.World;
                var target = !leader && world.romance != null && world.romance.targetId >= 0
                    ? world.RomanceTarget : null;
                var people = world.residents;
                int count = target ? 1 : people.Count;
                for (int i = 0; i < count; ++i)
                {
                    var other = target ? target : people[i];
                    if (!other || other == sim || other.IsMob || other.IsTarget == leader ||
                        !other.gameObject.activeInHierarchy || other.WalkingTogether) continue;
                    Transform t = other.transform;
                    Vector3 offset = p - t.position;
                    if (offset.sqrMagnitude > .43f || Mathf.Abs(offset.y) > .065f) continue;
                    float lateral = Vector3.Dot(offset,right) * (leader ? 1f : -1f);
                    if (lateral < .15f || lateral >= .595f) continue;
                    float facing = Ease((Vector3.Dot(t.forward,forward)-.87f)/.10f);
                    float along = Ease((.35f-Mathf.Abs(Vector3.Dot(offset,forward)))/.21f);
                    if (along * facing < .001f || !other.TryGetComponent(out ProtoBody pb) ||
                        pb.UseOriginalWalk || (pb.speed < .075f && pb.firstPoseAge > .15f)) continue;
                    float pass = Ease((.595f-lateral)/.072f) * Ease((lateral-.15f)/.07f);
                    // 表示の間隔が長いときは、一コマ先に振り出す手の分も確保する。
                    want = Mathf.Max(want, .5f * (.665f + SleeveMargin - lateral) * pass * facing * along);
                }
                if (!leader) want = -want;
            }
            // すれ違いと方向転換では走行経路に沿ってゆっくり戻す。
            parallelSpace = !walkTracking && firstPoseAge < .15f ? want :
                Mathf.MoveTowards(parallelSpace, want, dt * .39f);
            return parallelSpace;
        }
        void PrepareCompany(float dt)
        {
            var before = walkPartner;
            bool linked = walkLinked;
            FindCompany();
            changedGrip = walkTracking && (before != walkPartner || (walkPartner != null && linked != walkLinked));
            if (!walkTracking || changedGrip)
            {
                float original = walkLinked ? SimCharacter.WalkSideArm : SimCharacter.WalkSideHand;
                spaceFrom = walkTracking ? spaceNow : 0f;
                spaceTo = walkPartner == null ? 0f : (walkLeader ? .5f : -.5f) * (walkSpacing - original);
                companyFade = changedGrip || walkPartner != null ? 0f : 1f;
                if (!walkTracking && walkPartner && firstPoseAge < .15f)
                {
                    // 二人で歩いている状態で初めて表示される場合は、肩が重なった状態を経由しない。
                    spaceFrom = spaceTo;
                    companyFade = 1f;
                }
                blendGrip = changedGrip && armsKnown;
                if (!walkTracking) armsKnown = false;
                leavingPartner = changedGrip && walkPartner == null ? before : null;
                if (leavingPartner)
                    leaveDistance = lastGap = Vector3.Distance(transform.position, leavingPartner.transform.position);
                spreadSpeed = 0f;
                meetOutside = false;
                meetTime = 0;
                if (changedGrip && !walkLeader && walkPartner)
                {
                    Vector3 axis = walkPartner.transform.right;
                    meetDistance = Vector3.Dot(walkPartner.transform.position - walkLast, axis);
                    if (spaceFrom < -.012f)
                    {
                        // 二人の見た目の間隔を使い、すでに並んでいる手を袖の前から近づける。
                        meetDistance -= spaceFrom;
                    }
                    else meetOutside = meetDistance > walkSpacing - .015f && meetDistance < 1.04f;
                }
            }
            companyFade = Mathf.Min(1f, companyFade + dt / .43f);
            spaceNow = Mathf.Lerp(spaceFrom, spaceTo, Ease(companyFade));
            if (!walkPartner && !leavingPartner) spaceNow += NextToPartner(dt);
            else parallelSpace = 0;
            // 経路を追う側が急に相手へ寄っても、表示上は元の間隔から一歩かけて合流する。
            // 二人が所属する通路や目的地には触れない。
            meetTime = Mathf.Min(2f, meetTime + dt / (meetOutside ? .96f + 1.45f * Mathf.Clamp(meetDistance-.78f,0f,.20f) : .65f));
            if (meetTime >= 2f) blendGrip = false;
            if (meetOutside && walkPartner && meetTime < 1f)
            {
                Vector3 axis = walkPartner.transform.right;
                float gap = Vector3.Dot(walkPartner.transform.position - transform.position, axis);
                float along = Vector3.Dot(axis, transform.right);
                // 幅だけを縮めると先導側の横移動が足され、内側の支持脚が滑る。
                // 二人が並ぶ位置までの全体で加速と減速をつける。
                // 内側の足が地面を離れるまで、最初の横移動を少し遅くする。
                float approach = Ease(meetTime);
                if (walkLinked) approach *= .78f + .22f * meetTime;
                float male = -spaceTo * approach;
                float width = Mathf.Lerp(meetDistance, walkSpacing, approach);
                float aim = (gap + male - width) / Mathf.Max(.82f, along);
                float blend = Ease((along-.6f)/.25f) * Ease((1f-meetTime)/.23f);
                spaceNow = Mathf.Lerp(spaceNow, Mathf.Clamp(aim, -.47f - Mathf.Clamp(meetDistance-.78f,0f,.20f), .12f), blend);
            }
            if (leavingPartner)
            {
                // 手を離してすぐ両腕が腰の横へ戻るとき、先に肩の間を残す。
                Vector3 diff = leavingPartner.transform.position - transform.position;
                float sign = Mathf.Sign(spaceFrom);
                float apart = -Vector3.Dot(diff, transform.right)*sign;
                float extra = .067f * Ease(companyFade * 2.4f);
                float stay = Mathf.Abs(spaceFrom) + extra;
                if (apart < .48f)
                    stay += .039f * Ease((.48f - apart)/.11f) * Ease((companyFade-.42f)/.55f);
                float keep = Mathf.Max(0,stay-.5f*Mathf.Max(0,apart-leaveDistance));
                float straight = Ease((Vector3.Dot(transform.forward,leavingPartner.transform.forward)-.40f)/.48f);
                float ahead = 1f-Ease((Mathf.Abs(Vector3.Dot(diff,transform.forward))-.14f)/.48f);
                // 手が体側に降りる瞬間は、向かい合う両腕がすれ違う余白を残す。
                float room = .5f * Mathf.Max(0f, .684f - apart);
                // 横へ流れる長い髪をよける手の分だけ、二人の間を少し広く取る。
                float hairRoom = Mathf.Max(walkRoom.y, leavingPartner.walkRoom.y);
                room *= Ease((hairRoom - .030f) / .022f);
                room *= Ease((companyFade - .46f) / .54f) * Ease((1.69f - meetTime) / .73f);
                spaceNow = sign * Mathf.Max(Mathf.Abs(spaceNow), Mathf.Max(keep, room) * straight * ahead);
                // 離れるときは支持足を内側に残し過ぎない。歩幅一つ分の間だけ重心の移動を遅らせる。
                if (walkLinked && blendGrip)
                {
                    float lag = .036f * Ease((apart - leaveDistance - .095f) / .22f) * Ease((.93f - apart) / .18f);
                    spaceNow += lag * straight * ahead * Ease((1.30f - meetTime) / .56f);
                }
                // 急に真横へ離れるときは、足を残したまま胴体だけが先に引かれないようにする。
                if (blendGrip)
                {
                    spreadSpeed = Mathf.Max(spreadSpeed, (apart - lastGap) / Mathf.Max(dt, .001f));
                    lastGap = apart;
                    float fast = Ease((spreadSpeed - (walkLinked ? 1.23f : 1.09f)) / .29f);
                    float lag = fast * (sign < 0f ? .130f : .072f) * Ease((apart - .515f) / .39f);
                    spaceNow += lag * straight * ahead * Ease((1.54f - meetTime) / .72f) * Ease((1.08f - apart) / .16f);
                }
                if (companyFade>=1f && (apart<.04f || apart>1.08f || diff.sqrMagnitude>1.20f || straight<.001f || ahead<.001f))
                    leavingPartner = null;
            }
            // 体がまっすぐに戻っても、前髪は少し遅れて袖の方へ振り返す。
            if (!walkTracking) armReturn = 0f;
            float armTarget = blendGrip && (meetOutside || leavingPartner) ? 1f : 0f;
            armReturn = Mathf.MoveTowards(armReturn, armTarget, dt * 3.1f);
            walkOrigin += transform.right * spaceNow;
        }

        // 並んだときの手と胴・袖を全身の表面で照合した値。
        // x, y は手つなぎと腕組みでそれぞれ足す表示間隔(mm)、z は前腕を外へ回す割合。
        Vector3 pairRoom;
        Vector2 pairMinimum;
        // 肩幅で求めた距離で上着や前髪に触れてしまう場合の下限。見た目の間隔だけを変える。
        static Vector2 TogetherMinimum(string key)
        {
            switch (key)
            {
                case "B":  return new Vector2(.494f,.510f);
                case "G":  return new Vector2(.524f,.496f);
                case "H":  return new Vector2(.515f,.488f);
                case "J":  return new Vector2(.513f,.483f);
                case "K":  return new Vector2(.500f,.532f);
                case "Q":  return new Vector2(.534f,.495f);
                case "AE": return new Vector2(.520f,.542f);
                default:   return new Vector2(.490f,.474f);
            }
        }
        static Vector3 PairRoom(string key)
        {
            switch (key)
            {
                case "ProtoFemale": return new Vector3(15, 117, -.02f);
                case "B":  return new Vector3(26, 115, .10f);
                case "C":  return new Vector3(16, 102, .08f);
                case "G":  return new Vector3(32, 163, -.23f);
                case "H":  return new Vector3(28, 144, -.19f);
                case "I":  return new Vector3(96, 162, -.44f);
                case "J":  return new Vector3(41, 176, .67f);
                case "K":  return new Vector3(29, 136, .02f);
                case "L":  return new Vector3(15, 105, .15f);
                case "M":  return new Vector3(11, 114, .07f);
                case "Q":  return new Vector3(27, 142, -.22f);
                case "AE": return new Vector3(45, 166, -.04f);
                default:   return new Vector3(26, 119, .03f);
            }
        }

        void FindCompany()
        {
            walkPartner = null;
            if (!walkStyle.paired || testMode || sim == null) return;
            walkLeader = sim.IsTarget;
            SimCharacter other;
            if (walkLeader) other = sim.WalkGirl;
            else
            {
                sim.MotionPartners(reachPartners);
                other = reachPartners.Count > 0 ? reachPartners[0] : null;
            }
            if (!other || !other.TryGetComponent(out ProtoBody pb) || pb.walkJoints == null || pb.UseOriginalWalk) return;
            if ((pb.transform.position - transform.position).sqrMagnitude > .95f) return;
            walkPartner = pb;
            walkLinked = walkLeader ? other.WalkArm : sim.WalkArm;
            ProtoBody m = walkLeader ? this : pb, f = walkLeader ? pb : this;
            walkSpacing = Mathf.Abs(m.walkLeft.arm.rest.x) + Mathf.Abs(f.walkRight.arm.rest.x)
                + (walkLinked ? .117f + .00068f * f.pairRoom.y : .185f + .00080f * f.pairRoom.x);
            walkSpacing = Mathf.Max(walkSpacing, walkLinked ? f.pairMinimum.y : f.pairMinimum.x);
        }

        // 二人の共通の目標を二人のルートから計算する。相手の LateUpdate の順番には依存しない。
        void TogetherArm(WalkSide s)
        {
            ProtoBody m = walkLeader ? this : walkPartner, f = walkLeader ? walkPartner : this;
            Vector3 right = m.transform.right, forward = m.transform.forward, up = Vector3.up;
            Vector3 origin = m.transform.position + right * (.5f * (walkSpacing - (walkLinked ? SimCharacter.WalkSideArm : SimCharacter.WalkSideHand)));
            float wave = m.PairedSwing();
            float dy = .5f * Mathf.Clamp(f.transform.position.y - m.transform.position.y, -.24f, .24f);
            Vector3 target, bend;
            float armY = f.walkRight.arm.rest.y;
            float tall = Mathf.InverseLerp(1.26f, 1.42f, armY);
            float small = Mathf.InverseLerp(1.19f, 1.09f, armY);
            float low = Mathf.InverseLerp(1.36f, 1.21f, armY);
            origin += forward * ((walkLinked ? .007f : .021f) * wave) + up * (.004f * wave * wave);
            if (walkLinked)
            {
                target = origin + right * (walkLeader ? -.185f : -.271f - .031f * tall) + up * ((walkLeader ? 1.064f : 1.163f + .005f * tall) + dy) + forward * (walkLeader ? .206f : .075f);
                bend = walkLeader ? -up - .47f * right - .82f * forward : -up - (.56f + 1.18f * low) * right - .34f * forward;
            }
            else
            {
                float girlLow = armY - .90f * (f.walkRight.alongArm.magnitude + f.walkRight.alongForearm.magnitude);
                float floor = Mathf.Max(.930f, girlLow + .019f * tall);
                float gapX = .053f - .004f * small - .033f * tall;
                float gapY = .059f - .019f * small - .030f * tall;
                float gapZ = .053f + .008f * (small + tall);
                target = origin - right * (.5f * walkSpacing + (walkLeader ? -.5f : .5f) * gapX)
                    + up * (floor + dy + (walkLeader ? 0 : gapY)) + forward * (.058f + (walkLeader ? 0 : gapZ));
                target += right * (.014f * Ease((f.pairRoom.x - 51f) / 40f));

                bend = -forward + .26f * s.sign * right - .35f * up;
                if (!walkLeader) bend += low * (.25f * right + .31f * up);
            }
            if (!walkLeader)
            {
                // 長い後ろ髪と袖に余裕を残す人は、合流の最後で手が胴の横に寄りすぎないようにする。
                if (!walkLinked && meetOutside)
                    target += right * (.022f * Ease((pairRoom.x - 56f) / 36f) * Joining);
                Vector3 local = walkLinked ? walkHook : walkGrip;
                // 袖の中央は、篤の肘と手首の向きで少し上下する。前のコマの差だけを使う。
                if (walkLinked)
                {
                    int previous = Time.frameCount - 1;
                    if (m.sleeveFrame == previous) local += m.sleeveNow;
                    else if (m.sleevePreviousFrame == previous) local += m.sleeveBefore;
                }
                target += m.transform.rotation * local;
            }
            Vector3 line = target - s.arm.bone.position;
            float a = s.alongArm.magnitude, b = s.alongForearm.magnitude;
            float r = Mathf.Clamp(line.magnitude, Mathf.Abs(a - b) + .005f, a + b - .002f);
            line.Normalize();
            float u = (a * a + r * r - b * b) / (2f * r);
            // 腕組みで、相手の袖に手を置いたまま肘だけが自分の胴へ入らないようにする。
            // 肩と手首を結ぶ軸に垂直な円周上から、体の横で下を向く位置を選ぶ。
            if (walkLinked && !walkLeader)
            {
                float outside = pairRoom.z;
                Vector3 down = Vector3.Cross(right, line);
                Vector3 pole = Vector3.ProjectOnPlane(right, line) * outside + down * Mathf.Sqrt(1f - outside * outside);
                bend = Vector3.Lerp(bend, pole, Ease((down.magnitude - .10f) / .26f));
            }
            Vector3 upper = line * u + Vector3.ProjectOnPlane(bend, line).normalized * Mathf.Sqrt(Mathf.Max(.00001f, a * a - u * u));
            Vector3 lower = line * r - upper;
            Quaternion arm = Quaternion.FromToRotation(walkRoot * s.alongArm, upper) * walkRoot;
            Quaternion fore = Quaternion.FromToRotation(arm * s.alongForearm, lower) * arm;
            Quaternion wrist;
            if (walkLinked)
                wrist = walkLeader ? fore : m.transform.rotation * hookTurn * Quaternion.Euler(-6f - 18f * low, -38f, 5f + 9f * low) * Quaternion.FromToRotation(s.alongForearm, Vector3.right);
            else
                wrist = m.transform.rotation * Quaternion.AngleAxis(walkLeader ? -30f : -42f - 21f * low, Vector3.right)
                    * Quaternion.AngleAxis(walkLeader ? -12f : 10f, Vector3.forward)
                    * Quaternion.AngleAxis(-67f, Vector3.up) * Quaternion.FromToRotation(s.alongForearm, Vector3.down);
            s.arm.Turn(arm); s.elbow.Turn(fore); s.hand.Turn(wrist);
            if (walkLinked && walkLeader)
            {
                sleevePreviousFrame = sleeveFrame; sleeveBefore = sleeveNow;
                sleeveFrame = Time.frameCount;
                Vector3 rel = Quaternion.Inverse(walkRoot) * -lower;
                Vector3 diff = rel - new Vector3(-.045f, .0845f, -.244f);
                sleeveNow = Vector3.ClampMagnitude(Vector3.Scale(diff, new Vector3(.48f, .47f, .72f)), .018f);
            }
        }

        void WalkPose(float ds, float dt)
        {
            float q = StridePhase * Mathf.PI / 16f;
            float drive = walkIntensity * (1f - .74f * Ease(walkBrake));
            float sway = drive * walkStyle.sway;
            float accent = LegAccent;
            float pulse = walkPhrase * (Mathf.PI / 32f);
            float breath = drive * accent * Mathf.Sin(pulse - .9f);
            float contact = WeightCurve(q, .5f + .5f * Mathf.Cos(2f * q - .56f + .31f * walkStyle.lead * accent));
            float side = -.031f * walkLength * sway * Mathf.Cos(q - .98f - (.62f + .14f * walkStyle.hang) * accent);
            side += walkLength * (.008f * corner * accent - .011f * startWeight);
            float twist = Mathf.Lerp(5.2f, walkStyle.hips, accent) * drive * Mathf.Cos(q - .07f);
            float roll = -3.4f * sway * Mathf.Cos(q - 1.15f) - .54f * corner * accent;
            if (walkStyle.carry) roll *= 1f - .5f * accent;
            Vector3 center = walkOrigin + walkAcross * side + walkForward * (.006f * drive * Mathf.Sin(2f * q));
            center.y = 0;
            Quaternion pelvis = walkRoot * Quaternion.Euler(1.8f + .7f * Mathf.Sin(2f * q), twist, roll);
            SetTarget(walkLeft, StridePhase, ds);
            SetTarget(walkRight, Mathf.Repeat(StridePhase + 16f, 32), ds);
            float total = .5f * (walkLeft.flat + walkRight.flat - walkLeft.upOffset.y - walkRight.upOffset.y);
            float baseY = strideFloor;
            if (stairFade > 0) baseY = Mathf.Lerp(ApproachLevel(), ClimbHeight(), stairFade);
            else if (walkTerrain || Mathf.Abs(walkLeft.contactLevel - walkRight.contactLevel) > .012f)
            {
                WalkSide lead = StridePhase < 16 ? walkLeft : walkRight;
                WalkSide trail = StridePhase < 16 ? walkRight : walkLeft;
                baseY = lead.contactLevel;
                if (trail.contactLevel < lead.contactLevel)
                    baseY = Mathf.Lerp(trail.contactLevel, lead.contactLevel, Ease((lead.phase - 1.6f) / 8.1f));
                // 下りで次の足が着く前に腰を下げる。着地の瞬間に一段分落ちるのを避ける。
                if (trail.phase > 21 && trail.landingLevel < lead.contactLevel)
                    baseY = Mathf.Lerp(baseY, trail.landingLevel, Ease((trail.phase - 21f) / 10.4f));
            }
            float bob = BodyDrop * drive * drive;
            float desired = baseY + total + walkLength * Mathf.Lerp(SettleHeight - bob * contact, .954f - .014f * contact, stairFade);
            if (walkStyle.cushion > 0f)
            {
                // 軸脚を伸ばしたまま着く直前の、腰の急な押し戻しを避ける。
                float until = Mathf.Abs(Mathf.Repeat(StridePhase + 8f,16f) - 8f);
                desired -= walkLength * walkStyle.cushion * accent * drive * .012f * Ease((5.3f - until) / 4.7f);
            }
            // 踵が高くて足首の角度で着地を吸収できない靴では、長く伸ばす足が床に
            // 届く直前から腰を下げておく。接地の瞬間だけ膝と腰が折れるのを避ける。
            if (walkLeft.heelScale < .5f && walkStyle.rise > 4f)
            {
                float before = Mathf.Abs(Mathf.Repeat(StridePhase + 8f,16f) - 8f);
                float prepare = 1f - Ease(before / 4.5f);
                desired -= .024f * walkLength * drive * prepare * Ease((walkStyle.rise - 4f) / 9f) * accent;
            }
            float y = 0;
            // すねの影響がある靴は、膝を解いたあとに支点をもう一度求める。
            for (int pass = 0; pass < 2; ++pass)
            {
                float leftY = Ceiling(walkLeft, center, pelvis, desired), rightY = Ceiling(walkRight, center, pelvis, desired);
                y = SmoothLower(desired, SmoothLower(leftY, rightY));
                // 外脚を残して腰が下がった後、足を離す1コマで元の高さまで跳ね戻さない。
                if (walkReady && !walkTerrain && stairFade <= 0)
                {
                    if (Mathf.Abs(clothTurn) > .08f)
                        y = Mathf.Min(y, baseY + hipAboveGround + dt * .46f);
                    else if (walkStyle.brush > .08f)
                        y = Mathf.Min(y, baseY + hipAboveGround + dt * Mathf.Lerp(.76f, .39f, walkStyle.brush));
                }
                BendLeg(walkLeft, y); BendLeg(walkRight, y);
                if (pass == 0)
                {
                    if (walkLeft.keepPoint) HoldPoint(walkLeft, ds);
                    if (walkRight.keepPoint) HoldPoint(walkRight, ds);
                    SoleHeight(walkLeft); SoleHeight(walkRight);
                }
            }
            hipAboveGround = y - baseY;
            walkPelvis.bone.SetPositionAndRotation(center + Vector3.up * y, pelvis * walkPelvis.bind);
            PutLeg(walkLeft); PutLeg(walkRight);
            // 手つなぎ・荷物・身振りは再生中の上体を尊重し、その後の Reach と Look も通常どおり通す。
            if ((walkStyle.paired && walkPartner == null) || walkStyle.carry) return;
            float overlay = Mathf.Clamp01(Mathf.Max(upperW, talkW));
            if (overlay > .999f) return;
            // 体幹から肩、首、前腕へ順番に伝える。四歩でゆっくり戻る小さな左右差もつける。
            // 歩幅を変えても元の歩きの背筋、肩の返し、左右で異なる肘の間が足から外れない。
            float amountOriginal = drive * accent * (walkStyle.paired ? 0f : .83f);
            Vector3 ca = new Vector3(Mathf.Cos(q), Mathf.Cos(2f*q), Mathf.Cos(3f*q)) * amountOriginal;
            Vector3 sa = new Vector3(Mathf.Sin(q), Mathf.Sin(2f*q), Mathf.Sin(3f*q)) * amountOriginal;
            var original = walkStyle.performance;
            float delay = walkStyle.lag - .22f;
            float chestYaw = -walkStyle.chest * drive * Mathf.Cos(q - .21f - .42f * delay);
            float lean = walkStyle.lean + stairFade * (ascending ? 5f : 1f)
                + (.31f + .55f * walkStyle.nod) * drive * Mathf.Cos(2f * q - 1.4f - .42f * delay)
                + .22f * walkStyle.tilt * breath;
            float counter = walkStyle.bank * drive * Mathf.Cos(q - 1.64f - .53f * delay)
                + .41f * walkStyle.tilt * breath;
            float weight = Mathf.Repeat(StridePhase, 16f);
            float impact = Ease(weight / 2.6f) * (1f - Ease((weight - 2.6f) / 6.2f)) - .27f;
            lean += original.back.At(ca,sa) + impact * drive * accent * (.75f + 1.42f * walkStyle.hang);
            counter += .84f * original.bank.At(ca,sa);
            float steer = corner * accent * (walkStyle.paired ? .36f : 1f);
            counter -= 2.95f * steer;
            chestYaw += original.yaw.At(ca,sa) + 4.1f * steer;
            lean += 2.2f * startWeight;
            // 片脚で支える間に胸が開く。四歩の一番大きな腕振りに少しだけ重ねる。
            float free = drive * accent * (1f - .75f * Ease(Mathf.Abs(corner)));
            float bloom = walkStyle.openChest * free *
                (.44f + .32f * (1f - contact) + .24f * Mathf.Cos(pulse - 3.06f));
            lean -= bloom;
            void Spine(WalkJoint j, float f)
            {
                float bend = lean * f + walkStyle.roundBack * free * f * (2f * f - 1.35f);
                Quaternion delta = walkRoot * Quaternion.Euler(bend, Mathf.Lerp(twist, chestYaw, f), Mathf.Lerp(roll, counter, f));
                j.bone.rotation = Quaternion.Slerp(delta * j.bind, j.bone.rotation, overlay);
            }
            Spine(walkSpine, .28f); Spine(walkMiddle, .67f); Spine(walkChest, 1f);
            float nod = walkStyle.chin + walkStyle.nod * drive * Mathf.Cos(2f * q - 1.82f - .62f * delay)
                + .35f * walkStyle.tilt * drive * accent * Mathf.Cos(pulse - .98f);
            float tilt = walkStyle.tilt * drive * accent * Mathf.Sin(pulse - 1.13f);
            float lagWeight = Mathf.Repeat(StridePhase - 1.06f - .82f * walkStyle.hang,16f);
            float recoil = Ease(lagWeight / 2.8f) * (1f - Ease((lagWeight - 2.8f) / 6.8f)) - .30f;
            nod += drive * accent * recoil * (.84f + 1.5f * walkStyle.hang);
            // 気落ちした歩きでは、沈んだ顔が肩から少し遅れて戻る。
            float linger = walkStyle.hang * walkStyle.brush * accent * drive;
            tilt -= linger * 1.6f * Ease(.45f + .75f * Mathf.Cos(pulse - 1.14f));
            nod += linger * 1.3f * Ease(.41f + .76f * Mathf.Sin(pulse - .64f));
            tilt += .42f * original.bank.At(ca,sa);
            // この一歩で腰が上がってもすぐに首を上げない。四歩に一度、次の行き先へ目線を戻す。
            float recover = Ease((Mathf.Sin(pulse - .97f) + .61f) / 1.45f);
            nod -= free * walkStyle.lookAhead * recover + .48f * bloom;
            float glance = 14f * corner * accent;
            if (walkStyle.checkSide != 0f && !walkPartner)
            {
                // 顔が先に横をうかがい、わずかに遅れて頭の傾きが戻る。
                float search = Ease((Mathf.Sin(pulse - .26f) - .03f) / .88f);
                glance += walkStyle.checkSide * free * (search - .24f);
                tilt -= .24f * walkStyle.checkSide * free * recover;
            }
            if (walkPartner != null)
            {
                // 四歩のうち一度、顔が先に相手へ向き、少し遅れて視線を戻す。
                float toward = walkLeader ? -1f : 1f;
                float look = Ease((Mathf.Sin(pulse - .36f * toward) - .06f) / .87f);
                float together = Ease(companyFade) * accent;
                glance = .76f * glance + toward * (1.8f + 12f * look) * together * (1f - .82f * Mathf.Abs(corner));
                tilt -= toward * (1.7f + .85f * look) * together;
                nod += (walkLeader ? 4.2f : -3.2f) * look * together;
            }
            Quaternion neck = walkRoot * Quaternion.Euler(.5f * (lean + nod), .38f * chestYaw + .55f * glance, .6f * counter + .51f * tilt);
            Quaternion head = walkRoot * Quaternion.Euler(nod, .18f * chestYaw + glance, .32f * counter + tilt);
            walkNeck.bone.rotation = Quaternion.Slerp(neck * walkNeck.bind, walkNeck.bone.rotation, overlay);
            walkHead.bone.rotation = Quaternion.Slerp(head * walkHead.bind, walkHead.bone.rotation, overlay);
            ArmSwing(walkLeft, q, overlay, original.left.At(ca,sa));
            ArmSwing(walkRight, q + Mathf.PI, overlay, original.right.At(ca,sa));
            float handEase = 1f;
            if (blendGrip)
            {
                // すでに体を横へ逃がして並んでいる場合は、後ろへ振った腕を
                // 袖の上まで無理に急がせず、左右とも約0.6秒かけて引き寄せる。
                // 長い房がある二人は、毛先が戻る前に袖の上を通す。二人で同じ時間を使う。
                bool sideBySide = walkLinked && walkPartner && Mathf.Abs(spaceFrom) > .10f;
                bool longHair = sideBySide && Mathf.Max(walkRoom.y, walkPartner.walkRoom.y) > 0f;
                float when = meetOutside && walkLinked ? meetTime * 1.68f :
                    sideBySide ? meetTime * (longHair ? 1.30f : 1.06f) : companyFade * 1.06f;
                handEase = Ease(when);
            }
            void FinishArm(WalkSide s)
            {
                s.shoulder.ChangeGrip(changedGrip, handEase);
                s.arm.ChangeGrip(changedGrip, handEase);
                s.elbow.ChangeGrip(changedGrip, handEase);
                s.hand.ChangeGrip(changedGrip, handEase);
                bool joined = walkPartner != null && (s.sign < 0) == walkLeader;
                if (handEase < 1f && overlay < .2f)
                {
                    // 手を出し入れするときは、手の甲が自分の腰を横切らないよう外側から回す。
                    float safe = 4f * handEase * (1f - handEase);
                    bool inside = (s.sign < 0) == walkLeader;
                    bool looseHair = !walkLeader && !joined && walkRoom.y > .042f;
                    // すでに肩が並んでいるときには、前方から大きく寄せる手の軌道を短くする。
                    float sweep = !walkLeader && joined ? Ease((meetDistance - .415f) / .22f) : 1f;
                    float arc = !inside ? 9.8f : walkLeader ? 3.8f : walkLinked ? (looseHair ? 2.5f : -.5f) : 3.1f;
                    if (inside && !joined && !walkLeader && walkRoom.y > 0f && !looseHair) arc += 3.5f;
                    if (inside)
                    {
                        // 腕を抜く動きが一コマで上着を横切らないように、肘をわずかに外へ回す。
                        if (!walkLeader && walkLinked && SleeveMargin > 0f)
                        {
                            float across = joined ? safe * Ease((handEase - .26f) / .27f)
                                : Ease(companyFade * 13f) * (1f - Ease(companyFade * 1.95f));
                            s.arm.bone.rotation = Quaternion.AngleAxis(210f * SleeveMargin * across, Vector3.up) * s.arm.bone.rotation;
                        }
                        float pitch = walkLeader ? -12f : !walkLinked ? -16f : looseHair ? -49f : -22f;
                        arc = Mathf.Lerp(walkLinked ? 15f : 9.8f, arc, sweep);
                        s.arm.bone.rotation = Quaternion.AngleAxis(pitch * safe * sweep, walkAcross) * s.arm.bone.rotation;
                        if (!walkLeader && walkLinked && !looseHair)
                            s.arm.bone.rotation = Quaternion.AngleAxis(-26f * safe * sweep, Vector3.up) * s.arm.bone.rotation;
                    }
                    s.arm.bone.rotation = Quaternion.AngleAxis(s.sign * arc * safe, walkForward) * s.arm.bone.rotation;
                }
                if (joined && walkLeader && !walkLinked) return;
                float amount = (1f - overlay) * Ease(StrideWeight) * handEase;
                // 上げた手で軽く開き、折り返した手で小指側から緩く丸める。
                float ease = joined ? (walkLeader ? 3.04f : (walkLinked ? 1.44f : .77f))
                    : Mathf.Clamp(walkStyle.grasp * (1f + .12f * drive * Mathf.Cos(q - .9f) * s.sign
                        - .08f * walkStyle.flourish), .49f, 1.94f);

                if (!joined) ease -= .13f * walkStyle.reach * Ease(-s.sign * Mathf.Cos(q - walkStyle.lag));
                if (joined && walkLeader && walkLinked && s.thumb)
                    s.thumb.localRotation = Quaternion.Slerp(s.thumb.localRotation, s.thumbRest, amount);
                foreach (var finger in s.fingers) finger.Curl(amount, ease);
            }
            FinishArm(walkLeft); FinishArm(walkRight);
            armsKnown = true;
        }

        // 制服で腕を下ろした各体型の横断面を採寸。腰から手首、後ろで髪を避ける余裕、
        // すれ違う靴の内側を足した幅（mm）。身長変更は脚の倍率を一度だけ使う。
        Vector3 walkRoom;
        static Vector3 WalkingRoom(string key)
        {
            switch (key)
            {
                case "ProtoFemale": return new Vector3(246, 0, 73);
                case "ProtoMale":   return new Vector3(265, 0, 84);
                case "B":  return new Vector3(302, 0, 94);
                case "C":  return new Vector3(279, 0, 102);
                case "F":  return new Vector3(241, 0, 118);
                case "G":  return new Vector3(216, 0, 98);
                case "H":  return new Vector3(265, 0, 80);
                case "I":  return new Vector3(242, 26, 117);
                case "J":  return new Vector3(216, 0, 104);
                case "K":  return new Vector3(241, 55, 109);
                case "L":  return new Vector3(275, 0, 80);
                case "M":  return new Vector3(260, 0, 89);
                case "Q":  return new Vector3(250, 0, 114);
                case "AE": return new Vector3(274, 0, 129);
                case "E":  return new Vector3(266, 0, 106);
                case "Y":  return new Vector3(263, 0, 105);
                case "D":  return new Vector3(238, 0, 105);
                case "T":  return new Vector3(220, 0, 99);
                case "N":  return new Vector3(242, 0, 99);
                case "X":  return new Vector3(220, 0, 90);
                case "AD": return new Vector3(213, 0, 75);
                case "Mob":return new Vector3(348, 0, 104);
                default:   return Vector3.zero;
            }
        }

        // 長い髪のある2人だけ。体側に落ちる毛束を肘の後ろへ小さく逃がす。
        // ばねの初期角・長さ・係数は変えない。前フレームの毛先と速度を使い、急に押し戻さない。
        struct WalkStrand
        {
            public SpringBone spring;
            public int layer, index, side;
        }
        WalkStrand[] walkStrands;
        void GatherStrands()
        {
            var result = new List<WalkStrand>(16);
            foreach (SpringBone strand in springs)
            {
                if (!strand.collide || strand.kind != 0) continue;
                string id = BaseName(strand.bone);
                if (!id.StartsWith("Spring_Hair")) continue;
                int layer = id.StartsWith("Spring_HairBack") ? 1 : id.StartsWith("Spring_HairSide") ? 2 :
                    (id.StartsWith("Spring_HairFL") || id.StartsWith("Spring_HairFR")) ? 3 : 0;
                result.Add(new WalkStrand { spring = strand, layer = layer, index = ChainIndex(id), side = id.StartsWith("Spring_HairFL") ? -1 : 1 });
            }
            walkStrands = result.ToArray();
        }
        void GuideWalkStrands()
        {
            if (walkRoom.y <= 0 || !walkReady || !walkTracking || springsAsleep || walkStyle.carry) return;
            if (walkStrands == null) GatherStrands();
            float dt = Time.deltaTime;
            if (dt <= 0 || dt > .10f) return;
            bool frontFalls = walkRoom.y > .042f;
            // 停止時にも、前に揺れ戻る房が指を通過するまでは内側のガイドを残す。
            float brakeHold = frontFalls && walkStopped ? .83f * Ease(walkBrake) : 0;
            float strength = Mathf.Max(Ease(StrideWeight), brakeHold) * (1f - Mathf.Max(talkW, upperW));
            float swingRoom = Ease(walkStyle.armRoom / .012f) * (1f - Ease(armReturn));
            Vector3 torso = walkPelvis.bone.position;
            // 長い房は旋回を少し先取りする。前回のばねの座標と速度を同じ割合で回し、
            // 角を曲がるだけで毛先が顔の反対側まで飛ぶのを抑える。
            bool follow = frontFalls && Mathf.Abs(strandYaw) > .0001f &&
                (transform.position - lastSpringRoot).sqrMagnitude < .0625f;
            Quaternion heading = Quaternion.AngleAxis(.97f * strength * strandYaw, Vector3.up);
            // 発進と停止で速度を一度に変える場面だけ、髪のばねにも体の加減速を分ける。
            // 全長を変えず、遅れと揺り戻しを残す。通常の歩行・旋回では従来のばねだけで動く。
            float forwardSpeed = Mathf.Clamp(Vector3.Dot(transform.position - lastSpringRoot, walkForward) / dt, 0f, 2.4f);
            float launch = Mathf.Max(1f - Ease(strideTime / .29f), walkBrake > 0 ? .82f : 0f)
                * .79f * (forwardSpeed - hairSpeed);
            float damping = (1f - Ease((strideTime - .35f) / .39f)) * (1f - Mathf.Exp(-12f * dt));
            hairSpeed = forwardSpeed;
            if (walkStyle.paired || walkPartner != null) launch = damping = 0f;
            // 二人が離れる時の横への加速だけを前髪に分ける。手を広げず、毛束の遅れも残す。
            // 同じ量だけ前回の根・先端・目標を動かし、ばねの長さと速度を保つ。
            float depart = 0f;
            if (frontFalls && blendGrip && leavingPartner && !walkLeader)
                depart = (walkLinked ? .85f : .64f) * strength * Ease((1.88f - meetTime) / .52f)
                    * Mathf.Clamp(Vector3.Dot(transform.position - lastSpringRoot, walkAcross), -1.6f * dt, 1.6f * dt);
            foreach (WalkStrand strand in walkStrands)
            {
                var s = strand.spring;
                s.vel += walkForward * launch;
                if (frontFalls && strand.layer == 3)
                {
                    if (depart != 0f)
                    {
                        Vector3 shift = walkAcross * depart;
                        s.tip += shift;
                        s.rootPrev += shift;
                        s.goalPrev += shift;
                    }
                    // 急な発進で前髪が手元まで振り戻すのを、一歩分だけ減衰させる。
                    // 加速の向きが変わる時は、前に落ちる房の横への拡がりを減衰させる。
                    float lateralOut = Vector3.Dot(s.vel, walkAcross) * strand.side;
                    float late = Ease((StrideSample - sleeveInterval) * 120f);
                    if (lateralOut > 0 && !walkStyle.paired && walkPartner == null)
                        s.vel -= walkAcross * (strand.side * lateralOut * late * (1f - Mathf.Exp(-21f * dt)));
                    float rebound = Mathf.Max(0f, Vector3.Dot(s.vel, walkForward) - forwardSpeed);
                    float slow = walkStyle.paired || walkPartner != null ? 0f : late * Ease(walkBrake * 4f) * (1f - Mathf.Exp(-18f * dt));
                    s.vel -= walkForward * (rebound * Mathf.Max(damping, slow));
                }
                if (follow)
                {
                    s.tip = lastSpringRoot + heading * (s.tip - lastSpringRoot);
                    s.rootPrev = lastSpringRoot + heading * (s.rootPrev - lastSpringRoot);
                    s.goalPrev = lastSpringRoot + heading * (s.goalPrev - lastSpringRoot);
                    s.vel = heading * s.vel;
                }
                int i = strand.index;
                Vector3 old = s.tip - s.rootPrev;
                if (old.sqrMagnitude < .0001f) continue;
                Vector3 tip = s.bone.position + old;
                float lateral = Vector3.Dot(tip - torso,walkAcross);
                float z = Vector3.Dot(tip - torso,walkForward);
                Vector3 offset = Vector3.zero;
                if (!frontFalls)
                {
                    if (strand.layer == 2)
                    {
                        float bound = (i == 1 ? -.065f : -.184f) - .028f * Mathf.Abs(corner);
                        offset -= walkForward * Mathf.Max(0,z - bound);
                    }
                    else if (strand.layer == 1 && i >= 2)
                    {
                        float bound = i == 2 ? -.100f : i == 3 ? -.158f : -.198f;
                        offset -= walkForward * Mathf.Max(0,z - bound);
                    }
                    else continue;
                }
                else
                {
                    if (strand.layer == 3 && i >= 2)
                    {
                        float width = walkStyle.paired ? .109f : .128f - .029f * Ease(Mathf.Abs(clothTurn) / .44f);
                        // 手を引く時は前の二房を少し内側にまとめ、前腕が通る余地をつくる。
                        width = Mathf.Lerp(width, Mathf.Min(.092f, width), swingRoom);
                    // 腕を抜く間も前の房が指の上を横切らないようにする。
                    if (leavingPartner && walkLinked && !walkLeader)
                        width = Mathf.Lerp(width, Mathf.Min(width, .096f), Ease(armReturn));
                        float bound = Mathf.Clamp(lateral * strand.side, i > 2 ? .068f : .078f, width);
                        offset -= walkAcross * (lateral - bound * strand.side);
                    }
                    else if (strand.layer == 1 && i >= 2 || strand.layer == 0 && i >= 2)
                    {
                        float outer = strand.layer == 1 ? (walkStyle.paired ? .156f : .184f) : .244f;
                        if (strand.layer == 1 && walkStyle.paired)
                            offset -= walkForward * Mathf.Max(0,z + .129f);
                        if (strand.layer == 0)
                        {
                            float curve = Ease(Mathf.Abs(clothTurn) / .44f);
                            float push = walkStyle.paired ? 1f : .64f + .36f * curve;
                            offset -= walkForward * (push * Mathf.Max(0,z + (i > 2 ? .125f : .08f)));
                            outer -= .030f + .020f * curve;
                            outer -= .018f * swingRoom;
                            offset -= walkForward * (.28f * swingRoom * Mathf.Max(0, z + .12f));
                        }
                        offset -= walkAcross * (lateral - Mathf.Clamp(lateral,-outer,outer));
                    }
                    else continue;
                }
                if (offset.sqrMagnitude < 1e-9f) continue;
                float turn = frontFalls ? Ease(Mathf.Abs(clothTurn) / .44f) * .61f : 0f;
                if (frontFalls && strand.layer == 3) turn = Mathf.Max(turn, .28f * swingRoom);
                float weight = strength * (1f - Mathf.Exp(-dt * (23f + 13f * turn)));
                // 角度の上限と補間係数の両方に dt が掛かると、短い刻みでガイドが効かなくなる。
                float angleStep = dt * (2.2f + 2.7f * turn) * strength;
                if (dt < StrideSample && !walkStyle.paired && walkPartner == null)
                {
                    float reference = strength * (1f - Mathf.Exp(-StrideSample * (23f + 13f * turn)));
                    angleStep *= Mathf.Min(1f, reference * 2.5f) / Mathf.Max(.0001f, Mathf.Min(1f, weight * 2.5f));
                }
                Vector3 limited = Vector3.RotateTowards(old, old + offset, angleStep, 0);
                Vector3 guided = Vector3.Slerp(old, limited, Mathf.Min(1f, weight * 2.5f));
                s.tip = s.rootPrev + guided.normalized * s.length;
                Vector3 axis = offset.normalized;
                float outward = -Vector3.Dot(s.vel - (s.bone.position - s.rootPrev) / dt,axis);
                if (outward > 0) s.vel += axis * (weight * outward);
            }
        }

        // 手の通り道を前後の位置から選び、肘の開きと手首の位置を別々に決める。
        // 長い髪が腰の後ろへ落ちる体型では、上腕よりも前腕を前へ返し、髪と裾の間を通す。
        void ClearSleeve(WalkSide s, ref float pitch, ref float flex, ref float spread, ref float fore)
        {
            float a = s.alongArm.magnitude, b = s.alongForearm.magnitude;
            if (a < .05f || b < .05f) return;
            Vector3 shoulder = s.arm.bone.position - walkPelvis.bone.position;
            float sx = Vector3.Dot(shoulder, walkAcross) * s.sign;
            float sz = Vector3.Dot(shoulder, walkForward);
            float upper = Mathf.Sin(spread * Mathf.Deg2Rad);
            float lower = Mathf.Sin(fore * Mathf.Deg2Rad);
            float wrist = sz - a * Mathf.Cos(spread * Mathf.Deg2Rad) * Mathf.Sin(pitch * Mathf.Deg2Rad)
                - b * Mathf.Cos(fore * Mathf.Deg2Rad) * Mathf.Sin((pitch - flex) * Mathf.Deg2Rad);
            float hair = Ease((walkRoom.y - .032f) / .017f);
            float arc = 0f;
            float trail = 0;
            float reserve = Mathf.Clamp((StrideSample - sleeveInterval) * 2.0f, 0f, .022f) * hair;
            if (walkRoom.y > 0)
            {
                float reach = walkStyle.paired ? .090f * Ease(Mathf.Abs(corner) / .45f)
                    + .105f * Ease((.92f-strideTime) / .47f)
                    + .060f * (1f - Ease((strideTime-.07f)/.22f)) :
                    .078f * (1f - Ease((strideTime - .10f) / .25f));
                float behind = Mathf.Lerp(-.060f + reach, (walkStyle.paired ? .114f : .083f) + .058f * Ease(Mathf.Abs(clothTurn)/.47f), hair) - wrist;
                // 肩を開かず、手首が髪の前を通るように肘を返す。
                behind += .039f * hair * Ease(armReturn);
                // 長い髪を避けるときも両手を前に止めない。手つなぎ・旋回中は従来の余白に戻す。
                float room = walkStyle.armRoom * (1f - Ease(Mathf.Abs(clothTurn) / .26f))
                    * (1f - Ease(armReturn)) * (1f - stairFade) * walkIntensity;
                float freeArm = !blendGrip && !walkPartner && !walkStyle.paired && !walkStyle.carry
                    ? walkStyle.follow * LegAccent : 0f;
                if (!blendGrip && walkPartner == null && !walkStyle.paired)
                {
                    trail = room * Ease((behind + .05f + .105f * freeArm) / (.12f + .175f * freeArm));
                    room *= 1f - .75f * hair;
                    float rebound = Mathf.Max(1f - Ease((strideTime - .40f) / .32f), Ease(walkBrake * 3f));
                    room -= hair * (.010f + .032f * Ease((walkStyle.lean - 12f) / 4.5f) + .042f * rebound);
                    // 起動直後は前の毛束が落ち着くまで前腕を少し前へ逃がす。
                    room -= .058f * (1f - Ease((strideTime - .064f) / .20f)) * walkStyle.follow;
                    float returnArc = Ease((.044f - wrist) / .116f) * walkStyle.follow;
                    room -= (.010f + .018f * hair) * returnArc;
                    behind -= room;
                    behind += reserve * (.36f + .64f * rebound);
                }
                // 腕が後方から腰の横を通る間は髪との空きを先読みし、手の速度を急に変えない。
                float slack = .04f + .115f * freeArm * Ease((walkStyle.arm - 10f) / 17f);
                float give = .5f * (behind + Mathf.Sqrt(behind * behind + (freeArm > 0 ? slack * slack : .0016f)));
                float needAngle = give * Mathf.Rad2Deg / (a * .52f + b);
                float adjust = Mathf.Min(36f, needAngle);
                // 厚い横髪と後ろ髪が重なる時は、肘の曲げだけで避けず上腕ごと少し前に残す。
                float guard = freeArm;
                float beforeLimit = Mathf.Max(0, 12f - Mathf.Abs(needAngle - 36f));
                adjust -= beforeLimit * beforeLimit * guard / 48f;
                float advanceArm = (.19f + .17f * hair) * guard * Ease((needAngle - 12f) / 27f);
                // 長い横髪に沿って振る腕は、手が真横へ来る前から前へ回す。
                // 手前と奥で別々に制限すると途中で一度手が止まるため、一つの弧で肩と肘を返す。
                arc = hair * Ease(freeArm / .75f);
                if (arc > 0)
                {
                    float z = behind + 0.018f - .028f * Ease((.044f - wrist) / .116f) * walkStyle.follow;
                    float arcFactor = .5f + .5f * z / Mathf.Sqrt(z * z + 0.3f * 0.3f);
                    adjust = Mathf.Lerp(adjust, 40.5f * arcFactor, arc);
                    advanceArm = Mathf.Lerp(advanceArm, 0.2f + 0.15f * arcFactor, arc);
                }
                pitch -= (.52f + advanceArm) * adjust;
                flex += (.48f - .72f * advanceArm) * adjust;
                wrist = sz - a * Mathf.Cos(spread * Mathf.Deg2Rad) * Mathf.Sin(pitch * Mathf.Deg2Rad)
                    - b * Mathf.Cos(fore * Mathf.Deg2Rad) * Mathf.Sin((pitch - flex) * Mathf.Deg2Rad);
            }
            float size = SleeveWidth(s) + .008f;
            // 早い腕振りでも、手首が一度に袖幅を横切らないようにする。
            // 裾の一番広い部分を通る前から肘を開き、前腕を返す区間全体で幅を戻す。
            float roundSleeve = walkRoom.y <= 0f && !blendGrip && walkPartner == null
                && !walkStyle.paired && !walkStyle.carry ? walkStyle.follow * LegAccent : 0f;
            float front = Ease((wrist - .047f + .038f * roundSleeve) / (.17f + .118f * roundSleeve));
            float back = Ease((-wrist - .03f + .022f * roundSleeve) / (.18f + .112f * roundSleeve));
            float need = size - .051f * front - .031f * back + trail * (.29f + .25f * hair);

            if (walkRoom.y > 0)
            {
                // 肘を深くたたむときだけ、手を上着の前で少し外へ送る。
                float high = Ease((flex - pitch - 44f) / 23f);
                float hem = Mathf.Lerp(.211f + .036f * high, .223f, hair);
                if (walkStyle.follow > 0 && !walkStyle.carry && !walkStyle.paired && !blendGrip)
                {
                    // 肘を持ち上げる時、手首が裾のすぐ外から上着の前へ折れ線状に動くのを防ぐ。
                    float ease = walkStyle.follow * LegAccent;
                    float forward = Ease((flex - pitch - 20f) / 46f);
                    float coat = Mathf.Lerp(.218f + .031f * forward, .223f, hair);
                    float d = need - coat;
                    float envelope = .5f * (need + coat + Mathf.Sqrt(d * d + .0016f));
                    need = Mathf.Lerp(Mathf.Max(need,hem), envelope, ease);
                }
                else need = Mathf.Max(need, hem);
            }
            // 毛先が肘の前に落ちてくる型では、手を返す間も前腕の外側に空きを保つ。
            float round = .034f * Ease((walkStyle.lean - 12f) / 4.5f);
            need += (.018f + .017f * front + round + reserve) * hair * Ease(walkStyle.armRoom / .012f) * (1f - Ease(armReturn));
            if (walkRoom.x > .278f) need += .007f;
            if (walkRoom.y > .042f)
                need += .018f * Ease(.5f + (.099f - wrist) / Mathf.Lerp(.052f, 0.225f, arc)) - .006f;
            if (walkRoom.y <= 0 && walkRoom.x < .278f)
                need -= .025f * Ease((wrist - .084f + .049f * roundSleeve) / (.14f + .17f * roundSleeve));
            if (walkRoom.y > 0)
                need += (1f - hair) * .013f * Ease((.026f - wrist) / .10f) + hair * .011f;
            // 振り出しで裾が開く時間だけ、手を少し外から回す。
            if (!blendGrip && !walkStyle.paired && !walkStyle.carry)
                need += (walkRoom.y > 0 ? .041f : mobModel ? .061f : walkRoom.x > .29f ? .014f : .043f)
                    * Mathf.Max(1f - Ease((strideTime - .17f) / .42f), Ease(walkBrake * 1.85f));
            // 1回で裾が進む距離が長い時は、腰の脇を手が通る間だけ余白を増やす。
            if (!walkStyle.paired && walkPartner == null && !walkStyle.carry && walkRoom.x > 0)
            {
                // 離れた直後も外側の手は裾から離し、内側の手は相手が離れてから
                // 徐々に一人歩きの間隔へ戻す。腕を解き終える一コマで横に跳ばせない。
                float free = !blendGrip || (!walkLeader && s.sign < 0f) ? 1f : 1f - Joining;
                need += free * SleeveMargin * (1f - .75f * Ease((Mathf.Abs(wrist) - .09f) / .14f));
            }
            float outside = Ease(-s.sign * clothTurn / .72f);
            // 後ろへ引いた手が、曲がり角の外へ遅れて流れる裾をかすめないように。
            if (!blendGrip && !walkStyle.paired && walkPartner == null && walkRoom.x > .26f)
            {
                // 曲がり終えても、外へ振られた裾が戻るまでは手が脇へ降りる時の空きを残す。
                float trailing = Ease(-s.sign * clothTurn / .080f) * (1f - Ease(Mathf.Abs(wrist) / .115f));
                need += (.023f * outside * Ease((-wrist - .025f) / .085f) + .014f * trailing)
                    * Ease(walkStyle.footDelay / .3f);
            }
            if (hair > 0f)
                need += .015f * hair * Ease(Mathf.Abs(clothTurn) / .037f);
            need += .017f * Mathf.Abs(corner) + outside * (walkRoom.x > .26f || walkRoom.y > .042f ? .051f : .025f);
            if (blendGrip)
            {
                need += .020f * Ease((1f-companyFade) * 5f);
                need += (.030f + .036f * hair) * Joining;
                // 内側の手は相手から離れてから少し外を通し、最後の一振りで元の幅へ戻す。
                if (leavingPartner && !walkLeader && s.sign > 0)
                    need += .026f * hair * Ease(armReturn) * Ease((companyFade - .20f) / .72f)
                        * Ease((1.91f - meetTime) / .59f);
                if (leavingPartner && !walkLeader && s.sign < 0 && walkRoom.y <= 0f)
                    // 外側の空いた手を広がった裾の外に残し、横移動の後から戻す。
                    need += .025f * Ease((walkRoom.x - .25f) / .025f) * Joining;
            }
            if (walkStyle.paired && !walkLeader && s.sign < 0)
                need += .78f * SleeveMargin * Ease((.18f - Mathf.Abs(wrist)) / .13f);
            if (walkStyle.paired && walkRoom.y > 0f && !walkLeader) need += .004f;
            if (walkStyle.paired && !blendGrip)
                need += .029f * (1f - Ease((strideTime-.075f)/.25f));
            // 腕を組んでいた時だけ肘を抜く分を残す。手をつないでいた時は
            // 相手の上着とすれ違うまで自分の体側へ手を戻しておく。
            if (leavingPartner && walkLinked && !walkLeader && s.sign > 0)
                need += .011f * Joining;
            if (!blendGrip && !walkPartner && !walkStyle.paired)
            {
                float straight = (1f - Ease(Mathf.Abs(clothTurn) / .18f)) * LegAccent;
                // 腕が前に出た時間は腰幅に縛らず、手を少し内側へ返す。
                float inside = Ease((wrist - .11f) / .14f) * (1f - hair);
                float quiet = .002f + .008f * inside;
                float openSkirt = Ease((walkRoom.x - .251f) / .014f);
                float closeSleeve = Ease((.236f - walkRoom.x) / .008f);
                float t = Ease((.238f + .10f * roundSleeve - Mathf.Abs(wrist - .03f)) / (.117f + .16f * roundSleeve));
                need -= quiet * walkStyle.handEase * straight * (1f - hair)
                    * (1f - openSkirt) * (1f - closeSleeve);
                // 足と同じ側の裾を指が追い越す時間だけ、前腕を外周に沿わせる。
                float spare = (.021f * openSkirt + .016f * closeSleeve + .025f * hair) * t;
                float fringe = walkRoom.y > 0 ? .010f + .009f * Ease((.08f - wrist) / .16f) : 0;
                need += walkStyle.follow * LegAccent * (spare + .006f * openSkirt + .006f * hair
                    + fringe * Ease((.343f - Mathf.Abs(wrist)) / .239f));
            }
            // 肘の高さまで前に房が垂れる体型。手が腰をかすめる時と、
            // 腕をほどいて戻す時だけ、指の分だけ房の外側に余白を残す。
            if (hair > 0f && !walkStyle.carry && !walkStyle.paired && !walkPartner)
            {
                float fringe = .013f * Ease(.50f + (.076f - wrist) / Mathf.Lerp(.126f, 0.36f, arc));
                float opening = leavingPartner && walkLinked && !walkLeader && s.sign > 0
                    ? .008f * Ease(armReturn) * Ease((companyFade - .19f) / .61f)
                        * (1f - Ease((meetTime - .81f) / .21f)) : 0f;
                need += hair * (blendGrip ? opening : fringe);
            }
            float x = sx + a * upper + b * lower;
            float gap = need - x;
            float soft = .012f + .021f * roundSleeve;
            float add = .5f * (gap + Mathf.Sqrt(gap * gap + soft * soft));
            // 肘を体から離し過ぎず、袖の厚みは前腕にも分けて確保する。
            spread = Mathf.Asin(Mathf.Min(.82f, upper + .25f * add / a)) * Mathf.Rad2Deg;
            fore = Mathf.Asin(Mathf.Min(.76f, lower + .75f * add / b)) * Mathf.Rad2Deg;
        }

        void ArmSwing(WalkSide s, float q, float overlay, float elbowAccent)
        {
            if (walkPartner != null && (s.sign < 0) == walkLeader)
            {
                TogetherArm(s);
                return;
            }
            float sign = s.sign;
            // 脚と反対に振り、前へ出た腕は肘から先を遅らせて返す。
            float pulse = (walkPhrase - 33f) * (Mathf.PI / 32f);
            float accent = .5f + .5f * Mathf.Cos(pulse);
            float effort = walkIntensity * (1f - .8f * Ease(walkBrake)) * (1f - .29f * stairFade)
                * (1f - .31f * startWeight) * (1f - .12f * Mathf.Abs(corner));
            float open = walkStyle.flourish * accent * accent * accent * (1f - stairFade) * Mathf.Min(1, effort);
            float swing = effort * (walkStyle.arm + 8f * open)
                * (1f + .033f * sign + .029f * Mathf.Sin(pulse) * sign);
            float phase = q - walkStyle.lag - .055f * sign * Mathf.Sin(pulse);
            float wave = Mathf.Cos(phase);
            float delay = .23f + .47f * walkStyle.lag;
            float angle = walkStyle.back + swing * (wave + .063f * Mathf.Sin(2f * phase));
            float flex = Mathf.Max(7f, walkStyle.bend + elbowAccent - walkStyle.curl * swing * Mathf.Cos(phase - delay) - 5.8f * open);
            float passing = 1f - Mathf.Abs(Mathf.Cos(q - .04f));
            flex += effort * LegAccent * (walkStyle.backBend * Ease(wave)
                + walkStyle.passBend * Ease(passing) * (sign < 0f ? 1f : .21f));
            // 前へ振った手を肘から引き寄せる。片腕を強く使う時も四歩で力を抜く。
            float gather = Mathf.Max(0, sign * walkStyle.oneArm);
            float reachFront = Ease(.44f - .54f * Mathf.Cos(phase - delay));
            float drive = effort * LegAccent * (1f - .74f * Ease(Mathf.Abs(corner)));
            float carry = gather * (.57f + .30f * accent + .13f * reachFront);
            flex += drive * (carry + walkStyle.elbowDrive * reachFront);
            angle += drive * (.18f * carry - .19f * walkStyle.elbowDrive * reachFront);
            float arc = effort * walkStyle.fan;
            float sweep = open * (4f + .48f * walkStyle.fan);
            float spread = 8.45f - 1.65f * walkStyle.handEase * LegAccent + .19f * (walkStyle.spread - 14f) + sweep
                + arc * (.35f * wave - .32f * Mathf.Cos(2f * phase - .21f) + .21f * sign * Mathf.Sin(pulse));
            spread += .17f * drive * carry;
            float lift = effort * (1.1f + .12f * walkStyle.fan) * Mathf.Cos(phase - .25f);
            s.shoulder.bone.localRotation = Quaternion.Slerp(s.shoulder.localRot * Quaternion.Euler(0, lift, 0), s.shoulder.bone.localRotation, overlay);
            float lowerSpread = 2f - 1.2f * walkStyle.handEase * LegAccent + .08f * (walkStyle.spread - 14f) + .95f * sweep
                + arc * (.23f * Mathf.Cos(phase - delay) - .27f * Mathf.Cos(2f * phase - .5f));
            ClearSleeve(s, ref angle, ref flex, ref spread, ref lowerSpread);

            Vector3 upper = Quaternion.Euler(angle, 0, spread * sign) * Vector3.down;
            Vector3 lower = Quaternion.Euler(angle - flex, 0, lowerSpread * sign) * Vector3.down;
            Quaternion bicep = walkRoot * Quaternion.FromToRotation(s.alongArm, upper);
            Quaternion fore = Quaternion.FromToRotation(bicep * s.alongForearm, walkRoot * lower) * bicep;
            float relax = Mathf.Min(10.5f, 1.6f + swing * .39f) * Mathf.Sin(phase - delay - .34f);
            // 腕を前へ振りきっても手首を反らし続けず、肘の返しに少し遅れて脱力する。
            relax = Mathf.Lerp(relax, .78f * Mathf.Min(9f, 1.6f + swing * .39f)
                * Mathf.Sin(phase - delay - .59f), walkStyle.handEase * LegAccent);
            float wristIn = sign > 0 ? effort * walkStyle.wristIn * (.76f + .24f * Mathf.Cos(phase + .35f)) : 0;
            Vector3 axis = walkRoot * lower;
            if (s.palm.sqrMagnitude > .1f)
            {
                Vector3 normal = Vector3.ProjectOnPlane(fore * s.palm, axis);
                Vector3 inner = Vector3.ProjectOnPlane(-sign * walkAcross, axis);
                float twist = Mathf.Clamp(Vector3.SignedAngle(normal, inner, axis), -38f, 38f);
                fore = Quaternion.AngleAxis(twist * .88f, axis) * fore;
            }
            Quaternion wrist = walkRoot * Quaternion.Euler(-2f + relax, -sign * (walkStyle.turnIn + wristIn + 2f * open),
                sign * (1.1f + relax * .21f) - .72f * Mathf.Sin(phase)) * Quaternion.Inverse(walkRoot) * fore;

            // 裾が大きく動く長い刻みでは、手が脚の脇へ来た時に指先も少し外に向ける。
            if (SleeveMargin > 0 && !blendGrip && !walkStyle.paired && walkPartner == null && !walkStyle.carry)
            {
                float envelope = Ease((SleeveMargin - .024f) / .024f) * Ease((16f - Mathf.Abs(angle - flex * .45f)) / 12f);
                wrist = Quaternion.AngleAxis(8f * sign * envelope, walkForward) * wrist;
            }

            void Move(WalkJoint j, Quaternion rot)
            {
                j.bone.localPosition = Vector3.Lerp(j.local, j.bone.localPosition, overlay);
                j.bone.rotation = Quaternion.Slerp(rot * j.bind, j.bone.rotation, overlay);
            }
            Move(s.arm, bicep); Move(s.elbow, fore); Move(s.hand, wrist);
        }
    }
}


using System.Collections.Generic;
using UnityEngine;

namespace LifeSimProto
{
    /// <summary>
    /// 生きて見える小さな動き（2026-12-30 famuru「OK」。X の @UT_Codex の投稿「キャラが生きて見える動き」をもとに、ライフシムに合わせて作った）。
    /// 今までの動きの上に、小さく重ねる：
    ///   ・呼吸（AliveBreath）：約4秒で1回。吸うほうが短く、吐くほうが長い。背骨の上と肩だけ（胸の骨は動かさない）
    ///   ・立ち姿の揺れ（AliveSway）：パーリンノイズ。同じ待機の動きのくり返しでも、毎回ちがう揺れになる
    ///   ・小さく跳ねる（AliveHop）：しゃがむ→放物線→着地。するのは HopBook のキャラだけ（クールな子は跳ねない）
    ///   ・耳としっぽ（AliveEarTail）：ばねの「目ざす向き」に波を足す。しっぽは根元から先へ遅れて流れ、耳はときどきぴくっとする
    ///   ・表情を保つ（AliveFace）：変わったばかりの表情は少しの間保つ（チカチカ切りかわらない）
    ///   ・まばたき・口（AliveBlink）：まばたきの間隔は指数分布＋短すぎない下限。口パクは大きさと間を不規則に
    /// 足もとは動かさない（跳ねるときも、しゃがむ間は足首を固定）。腕の向きは元の動きのまま。
    /// 確認用の体（testMode）では、ほかのチャットの測り方が変わらないよう、aliveTest を立てたときだけ動く。
    /// 二人きりの時間・寝る・お風呂では効かない。命令 alive on／off／info／（breath・sway・hop・eartail・face・blink・look）on／off／video。
    /// </summary>
    public partial class ProtoBody
    {
        public static bool AliveBreath = true, AliveSway = true, AliveHop = true, AliveEarTail = true, AliveFace = true, AliveBlink = true;
        public static float BreathPower = 1.5f, SwayPower = 1f;     // 強さ（1.5 で肩の上下が約1cm）
        [System.NonSerialized] public bool aliveTest;              // 確認用の体でも動かす

        bool AliveOn { get { return aliveTest || perfClone || !testMode; } }

        /// <summary>跳ねるキャラ：高さ（m）と回数。無い子は跳ねない（Claude の仮決め。性格に合わせた）。</summary>
        public static readonly Dictionary<string, Vector2> HopBook = new Dictionary<string, Vector2>
        {
            { "C", new Vector2(0.045f, 2f) },   // ルピナ
            { "H", new Vector2(0.026f, 2f) },   // ニナ
            { "J", new Vector2(0.045f, 2f) },   // キッカ
            { "T", new Vector2(0.045f, 2f) },   // ハンナ
            { "Q", new Vector2(0.045f, 2f) },   // ティナ
            { "K", new Vector2(0.035f, 1f) },   // セレネ
            { "AE", new Vector2(0.035f, 1f) },  // メリッサ
            { "D", new Vector2(0.030f, 1f) },   // ミレイユ
            { "I", new Vector2(0.030f, 1f) },   // リア
            { "E", new Vector2(0.030f, 1f) },   // ラフィーナ
        };

        sealed class TailWay
        {
            public float period = 4.4f, amp = 2.6f, joyPeriod = 1.5f, joyAmp = 4.5f; public bool lean;   // lean＝左右に傾ける（立ったしっぽ）
        }
        static readonly TailWay TailPlain = new TailWay();
        static readonly Dictionary<string, TailWay> TailWays = new Dictionary<string, TailWay>
        {
            { "C", new TailWay { period = 3.6f, amp = 2.4f, joyPeriod = 0.55f, joyAmp = 9f } },               // 狼：うれしいと大きく振る
            { "T", new TailWay { period = 3.2f, amp = 1.8f, joyPeriod = 0.42f, joyAmp = 8f } },               // 犬：小さく速く振る
            { "J", new TailWay { period = 4.0f, amp = 1.3f, joyPeriod = 0.70f, joyAmp = 2.6f, lean = true } }, // リス：立ったしっぽ
        };
        static readonly Dictionary<string, float> EarWays = new Dictionary<string, float> { { "H", 9f }, { "D", 12f }, { "T", 11f }, { "J", 16f }, { "C", 18f } };

        bool aliveReady;
        float aliveSeed, aliveTime, aliveRate, breathPhase, breathW, swayW;
        float tailPhase, tailJoy, tailW, earWait = 3f, earT = -1f; int earMask = 3, earBeats = 1;
        float hopT = -1f, hopH, hopY; int hopLeft; bool hopFresh;
        public float AliveBreathNow { get; private set; }
        public float AliveHopY { get { return hopY; } }
        public string AliveFaceShown { get { return faceHeld; } }

        void AliveSetup()
        {
            aliveReady = true;
            aliveSeed = Random.Range(0f, 500f);
            aliveRate = 1f / Random.Range(3.7f, 4.5f);     // 息の速さは一人ずつ少しちがう
            breathPhase = Random.value; tailPhase = Random.value;
            earWait = 1f + AliveExp(5f);
        }

        /// <summary>指数分布のくじ（平均 mean 秒）。</summary>
        public static float AliveExp(float mean) { return -mean * Mathf.Log(Mathf.Max(1e-4f, 1f - Random.value)); }

        float AliveNoise(int k, float hz) { return (Mathf.PerlinNoise(aliveSeed + k * 17.31f, aliveTime * hz + k * 3.7f) - 0.5f) * 2f; }

        /// <summary>小さく跳ねて喜ぶ。立ち止まっているときだけ。始められたら true。</summary>
        public bool Hop()
        {
            Vector2 v;
            if (!AliveHop || !AliveOn || hopT >= 0f || model == null || !humanOk || speed > 0.12f) return false;
            if (!testMode && (sim == null || sim.BodyPoseNow != BodyPose.Stand || sim.WalkReachClip != null)) return false;
            if (gestureName != null && Time.time < gestureUntil) return false;   // ほかの身ぶりの途中
            if (!HopBook.TryGetValue(LetterNow() ?? "", out v)) return false;
            hopH = v.x * Random.Range(0.9f, 1.1f); hopLeft = Mathf.RoundToInt(v.y); hopT = 0f; hopFresh = true;
            return true;
        }

        /// <summary>毎コマ、足を床に合わせたあと・姿勢と手と顔を合わせる前に呼ぶ。</summary>
        void UpdateAlive(float dt, BodyPose pose, AnimationClip clip, bool talking, bool special)
        {
            AliveBreathNow = 0f; hopOk = false;
            if (!AliveOn) return;
            if (!aliveReady) AliveSetup();
            dt = Mathf.Min(dt, 0.1f);
            aliveTime += dt;
            if (aliveTime > 5000f) aliveTime -= 5000f;
            if (hips == null || !AnyVisible() || !BigOnScreen()) return;

            bool ok = clip != null && !special && !dozingNow;
            bool calm = clip != null && (StandingRest(clip.name) || talking || clip.name == MotionBook.WaitClip || clip.name == MotionBook.FlirtClip);
            float still = 1f - Mathf.InverseLerp(0.08f, 0.4f, speed), want = 0f, sway = 0f;
            if (ok && pose == BodyPose.Stand && floorPhase != FloorPhase.Up) { want = (calm ? 1f : 0.5f) * still; sway = (calm ? (talking ? 0.6f : 1f) : 0.25f) * still; }
            else if (ok && pose == BodyPose.Sit && !chairDown) { want = 1f; sway = 0.5f; }
            else if (ok && pose == BodyPose.SitFloor && floorPhase == FloorPhase.Seated) { want = 0.5f; sway = 0.4f; }   // 正座は動きにも息が入っている
            breathW = Mathf.MoveTowards(breathW, AliveBreath ? want * BreathPower : 0f, dt / 0.6f);
            swayW = Mathf.MoveTowards(swayW, AliveSway ? sway * SwayPower : 0f, dt / 0.8f);

            UpdateTailEar(dt, pose, special);
            breathPhase = Mathf.Repeat(breathPhase + dt * aliveRate, 1f);
            if (breathW > 0.001f || swayW > 0.001f) BreathSway();
            hopOk = ok && pose == BodyPose.Stand && speed < 0.2f;
        }

        void BreathSway()
        {
            Transform sp0 = B("Spine"), sp1 = B("Spine1"), sp2 = B("Spine2"), nk = B("Neck"), hd = B("Head");
            Transform shL = B("LeftShoulder"), shR = B("RightShoulder"), la = B("LeftArm"), ra = B("RightArm");
            if (sp0 == null || sp1 == null || sp2 == null || nk == null || hd == null || shL == null || shR == null || la == null || ra == null) return;
            Quaternion by = BodyYaw;
            Vector3 right = by * Vector3.right, fwd = by * Vector3.forward, up = by * Vector3.up;
            Quaternion a0 = la.rotation, a1 = ra.rotation;

            // 息：0（吐ききった）〜1（吸いきった）。翼のある子は翼の息に合わせる
            float u = Mathf.Repeat((wingBones.Count > 0 ? wingPhase : breathPhase) + 0.17f, 1f);
            float b = u < 0.42f ? AliveEase(u / 0.42f) : 1f - AliveEase((u - 0.42f) / 0.58f);
            AliveBreathNow = b;
            float br = (b - 0.35f) * breathW;

            // 揺れ：軸ごとに速さの違うノイズ
            float roll = AliveNoise(1, 0.19f) * swayW, yaw = AliveNoise(2, 0.15f) * swayW, pitch = AliveNoise(3, 0.17f) * swayW;
            float hRoll = AliveNoise(4, 0.23f) * swayW, hYaw = AliveNoise(5, 0.21f) * swayW, hPitch = AliveNoise(6, 0.26f) * swayW;

            AliveTurn(sp0, 0.6f * roll, 0.5f * yaw, 0.4f * pitch, fwd, up, right);
            AliveTurn(sp1, 0.7f * roll, 0.7f * yaw, 0.4f * pitch - 0.9f * br, fwd, up, right);
            AliveTurn(sp2, 0.5f * roll, 0.6f * yaw, -2.0f * br, fwd, up, right);
            // 首と頭：体の傾きを戻しながら、少しだけ別に動く
            AliveTurn(nk, -0.8f * roll + 0.7f * hRoll, -0.6f * yaw + 0.9f * hYaw, 1.6f * br + 0.4f * hPitch, fwd, up, right);
            AliveTurn(hd, -0.6f * roll + 1.1f * hRoll, -0.6f * yaw + 1.3f * hYaw, 1.1f * br + 0.8f * hPitch, fwd, up, right);
            // 肩：吸うと上がる
            shL.rotation = Quaternion.AngleAxis(-5.5f * br, fwd) * shL.rotation;
            shR.rotation = Quaternion.AngleAxis(5.5f * br, fwd) * shR.rotation;
            la.rotation = a0; ra.rotation = a1;    // 腕の向きは元の動きのまま（手がスカートや太ももに入らないように）
        }

        static float AliveEase(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }
        static void AliveTurn(Transform t, float roll, float yaw, float pitch, Vector3 fwd, Vector3 up, Vector3 right)
        {
            t.rotation = Quaternion.AngleAxis(roll, fwd) * Quaternion.AngleAxis(yaw, up) * Quaternion.AngleAxis(pitch, right) * t.rotation;
        }

        // ---- 小さく跳ねる ----
        const float HopDip = 0.17f, HopLand = 0.20f;
        bool hopOk;
        /// <summary>立ち姿の直し（ProtoBody.Posture.cs）のあとに呼ぶ（先にしゃがむと、ひざをのばす直しが打ち消すため）。</summary>
        void UpdateHop(float dt)
        {
            hopY = 0f;
            if (hopT < 0f) return;
            if (!hopOk) { hopT = -1f; return; }
            dt = Mathf.Min(dt, 0.1f);
            if (hopFresh) hopFresh = false; else hopT += dt;
            float air = 2f * Mathf.Sqrt(2f * hopH / 9.81f), depth = Mathf.Clamp(hopH * 0.6f, 0.018f, 0.04f);
            if (hopT >= HopDip + air + HopLand)
            {
                hopT -= HopDip + air + HopLand;
                if (--hopLeft <= 0) { hopT = -1f; return; }
                hopH *= 0.85f;                                  // 2回目は少し低く
                air = 2f * Mathf.Sqrt(2f * hopH / 9.81f);
            }
            Vector3 up = transform.up;
            Transform lf = B("LeftFoot"), rf = B("RightFoot");
            if (lf == null || rf == null || B("LeftLeg") == null || B("RightLeg") == null) { hopT = -1f; return; }
            float down = 0f, u = 0f;
            if (hopT < HopDip) down = depth * Mathf.Sin(Mathf.PI * Mathf.Pow(hopT / HopDip, 0.8f));
            else if (hopT < HopDip + air) { u = (hopT - HopDip) / air; hopY = 4f * hopH * u * (1f - u); }      // 放物線
            else { float v = (hopT - HopDip - air) / HopLand; down = depth * 0.8f * Mathf.Sin(Mathf.PI * Mathf.Pow(v, 0.7f)); }
            if (down > 0.0002f)
            {
                Vector3 l = lf.position, r = rf.position; Quaternion lq = lf.rotation, rq = rf.rotation;
                hips.position -= up * down;
                PostureLeg("Left", l, lq); PostureLeg("Right", r, rq);
                hopY = -down;
            }
            else if (hopY > 0f)
            {
                model.position += up * hopY;
                float toe = 16f * Mathf.Sin(Mathf.PI * u);     // 空中では、つま先が少し下がる
                Vector3 right = BodyYaw * Vector3.right;
                Lean(lf, toe, right); Lean(rf, toe, right);
                Transform la = B("LeftArm"), ra = B("RightArm");
                if (la != null && ra != null)
                {
                    float open = 9f * Mathf.Sin(Mathf.PI * u);
                    la.rotation = OpenArm(la.rotation, -right, up, open); ra.rotation = OpenArm(ra.rotation, right, up, open);
                }
            }
        }

        // ---- 耳としっぽ ----
        void SetupAliveSprings()
        {
            foreach (var s in springs)
            {
                string n = BaseName(s.bone);
                s.alive = n.StartsWith("Spring_EarL") ? 1 : n.StartsWith("Spring_EarR") ? 2 : n.StartsWith("Spring_Tail") ? 3 : 0;
                s.chain = s.alive > 0 ? ChainIndex(n) : 0;
            }
        }

        void UpdateTailEar(float dt, BodyPose pose, bool special)
        {
            string letter = LetterNow() ?? "";
            TailWay t; if (!TailWays.TryGetValue(letter, out t)) t = TailPlain;
            bool glad = faceHeld == "Smile" || hopT >= 0f || (gestureName != null && Time.time < gestureUntil && gestureName == "Joy");
            tailJoy = Mathf.MoveTowards(tailJoy, glad ? 1f : 0f, dt / (glad ? 0.35f : 0.9f));
            float w = !AliveEarTail || special || pose != BodyPose.Stand ? 0f : faceHeld == "Sad" ? 0.35f : 1f;   // 座る・寝る間は、しっぽは置いたまま
            tailW = Mathf.MoveTowards(tailW, w, dt / 0.5f);
            tailPhase = Mathf.Repeat(tailPhase + dt * Mathf.Lerp(1f / t.period, 1f / t.joyPeriod, tailJoy), 1f);

            if (earT >= 0f) { earT += dt; if (earT > EarBeat * earBeats) earT = -1f; }
            else
            {
                earWait -= dt;
                if (earWait <= 0f && AliveEarTail && !special)
                {
                    float r = Random.value;
                    AliveEarTwitch(r < 0.36f ? 1 : r < 0.72f ? 2 : 3, Random.value < 0.4f ? 2 : 1);
                    earWait = 2.2f + AliveExp(5f);
                }
            }
        }
        const float EarBeat = 0.2f;
        void AliveEarTwitch(int mask, int beats) { earMask = mask; earBeats = beats; earT = 0f; }

        /// <summary>ばねの計算の前に、骨の「目ざす向き」を波の分だけ回す（ばね・当たり・角度の上限は今までのまま効く）。</summary>
        void AliveSpring(SpringBone s)
        {
            if (!AliveOn || !AliveEarTail || !aliveReady) return;
            string letter = LetterNow() ?? "";
            if (s.alive == 3)
            {
                if (tailW <= 0.001f) return;
                TailWay t; if (!TailWays.TryGetValue(letter, out t)) t = TailPlain;
                float a = Mathf.Lerp(t.amp, t.joyAmp, tailJoy) * tailW * Mathf.Sin(2f * Mathf.PI * (tailPhase - 0.11f * (s.chain - 1)));
                s.bone.rotation = Quaternion.AngleAxis(a, t.lean ? transform.forward : transform.up) * s.bone.rotation;
            }
            else if (earT >= 0f && (earMask & s.alive) != 0)
            {
                float amp; if (!EarWays.TryGetValue(letter, out amp)) amp = 14f;
                float a = amp * Mathf.Abs(Mathf.Sin(Mathf.PI * earT / EarBeat)) * (s.chain > 1 ? 0.6f : 1f);
                s.bone.rotation = Quaternion.AngleAxis(s.alive == 1 ? a : -a, transform.forward) * s.bone.rotation;   // 左右とも外へ倒れる
            }
        }

        // ---- 表情を保つ ----
        string faceHeld = "", faceNext = ""; float faceHeldT = 99f, faceNextT;
        const float FaceKeep = 1.5f, FaceKeepSurprise = 0.8f, FaceSettle = 0.15f;
        string AliveFaceNow(string raw, float dt)
        {
            raw = raw ?? "";
            if (!AliveFace || !AliveOn || (!testMode && sim != null && sim.verifyFace != null)) { faceHeld = raw; faceHeldT = 99f; return raw; }
            faceHeldT += dt;
            if (raw != faceNext) { faceNext = raw; faceNextT = 0f; } else faceNextT += dt;
            if (raw == faceHeld) return faceHeld;
            bool now = raw == "Surprised";                                       // 驚きはすぐに
            float keep = faceHeld == "Surprised" ? FaceKeepSurprise : FaceKeep;
            if (now || (faceHeldT >= keep && faceNextT >= FaceSettle))
            {
                faceHeld = raw; faceHeldT = 0f;
                if (now && AliveEarTail) AliveEarTwitch(3, 1);
            }
            return faceHeld;
        }

        // ---- まばたき・口 ----
        float aliveBlinkWait = 2f, aliveBlinkT = -1f, mouthLeft, mouthGoal;
        const float BlinkClose = 0.06f, BlinkHold = 0.03f, BlinkOpen = 0.11f;
        float AliveBlinkNow(float dt)
        {
            aliveBlinkWait -= dt;
            if (aliveBlinkT < 0f && aliveBlinkWait <= 0f)
            {
                aliveBlinkT = 0f;
                aliveBlinkWait = Random.value < 0.12f ? 0.32f : 0.9f + Mathf.Min(10f, AliveExp(3.1f));   // ときどき続けて2回。長くても約11秒
            }
            if (aliveBlinkT < 0f) return 0f;
            float t = aliveBlinkT;
            aliveBlinkT += dt;
            if (aliveBlinkT > BlinkClose + BlinkHold + BlinkOpen) aliveBlinkT = -1f;
            if (t < BlinkClose) return 100f * Mathf.Max(0.35f, t / BlinkClose);
            if (t < BlinkClose + BlinkHold) return 100f;
            return 100f * (1f - (t - BlinkClose - BlinkHold) / BlinkOpen);
        }
        float AliveMouthNow(float dt)
        {
            mouthLeft -= dt;
            if (mouthLeft <= 0f)
            {
                bool open = mouthGoal < 30f;                                     // 開く・閉じるを交互に
                bool rest = !open && Random.value < 0.18f;                       // ときどき息つぎ
                mouthGoal = open ? Random.Range(38f, 85f) : Random.Range(0f, 18f);
                mouthLeft = rest ? Random.Range(0.18f, 0.34f) : Random.Range(0.07f, 0.15f);
            }
            return mouthGoal;
        }

        public string AliveDebug
        {
            get
            {
                return "息 " + breathW.ToString("0.00") + "・揺れ " + swayW.ToString("0.00") + "・しっぽ " + tailW.ToString("0.00") + "（うれしい " + tailJoy.ToString("0.00") + "）・跳ねる "
                    + (hopT >= 0f ? (hopY * 100f).ToString("0.0") + "cm" : "なし") + "・表情 " + (faceHeld == "" ? "ふつう" : faceHeld) + "・見る " + (LookWhy ?? "なし");
            }
        }
    }
}

using System.Collections.Generic;
using UnityEngine;

namespace LifeSimProto
{
    /// <summary>
    /// 検証パネル（F7。VerifyTool.cs・SimHud.Verify.cs。2026-12-27 本体）の、キャラの側。
    /// ・VerifyReset：どんな途中からでも、立って何もしていない状態に戻す（会話・授業・部活・できごと・外出を片づける）
    /// ・VerifyDo：座る・食べる・お風呂など、ゲームのふだんの動作をすぐに始める
    /// ・VerifyHold：考えるのを止めて、選んだ動きだけを流す（ProtoBody.Verify.cs）
    /// 検証パネルを使わない間は何もしない。
    /// </summary>
    public partial class SimCharacter
    {
        [System.NonSerialized] public bool verifyHeld;      // 考えるのを止めて、動きだけを流している
        [System.NonSerialized] public bool verifyKeep;      // 今していることを、やめずにずっと続ける
        [System.NonSerialized] public string verifyOutfit;  // 服を決め打ち（null＝ふだんどおり）
        [System.NonSerialized] public string verifyFace;    // 表情を決め打ち（null＝ふだんどおり。""＝ふつうの顔）
        bool verifyWarp;                                     // 歩く所を飛ばして、すぐに着く
        List<Vector3> verifyPatrol;                          // 行ったり来たり歩く
        int verifyPatrolAt;
        Gathering verifyGather;                              // 検証で始めた行事に、終わるまでいる

        public bool VerifyTouched { get { return verifyHeld || (verifyKeep && verifyGather == null) || verifyOutfit != null || verifyFace != null || verifyPatrol != null; } }

        /// <summary>今は動かせないわけ（動かせるなら null）。</summary>
        public string VerifyBusy
        {
            get
            {
                if (InDungeon) return "ダンジョン実習の途中";
                return null;
            }
        }

        /// <summary>立って何もしていない状態に戻す。できなければわけを返す。</summary>
        public string VerifyReset()
        {
            string busy = VerifyBusy;
            if (busy != null) return displayName + "は" + busy + "なので動かせない";
            VerifyRelease();
            VerifyEndPrivate();
            verifyGather = null;
            verifyKeep = false; verifyPatrol = null; verifyWarp = false;
            if (lifeEv != null) { LifeRelease(false); lifeEv = null; }
            if (touchF != null) EndTouch();
            if (IsTarget) { var tg = TouchGirl; if (tg != null) tg.EndTouch(); }
            if (walkWith != null) EndWalkTogether(null);
            if (IsTarget && WalkGirl != null) WalkGirl.EndWalkTogether(null);
            pendingOrder = null;
            if (state == State.Sleeping) { sickRest = false; napping = false; dozing = false; }
            if (state == State.Talking)
            {
                var p = talkPartner;
                StopAllCoroutines();
                if (p != null)
                {
                    p.pendingOrder = null;
                    p.StopAllCoroutines();
                    if (p.state == State.Talking) p.ExitTalk();
                    p.target = null; p.hasOrder = false; p.intent = Intent.Talk;
                }
                sickRest = false;
                ExitTalk();
            }
            if (intent == Intent.Give && target != null) RefundGift(intent);
            ReleaseEscorts();
            escortLeader = null;
            inPlaceClass = false; classRoom = false; classTeaching = false; classScene = null;
            clubPhase = ClubPhase.None;
            strolling = false;
            swimDetour = false; changeUntil = -1f;
            hasPendingRequest = false; requestEffort = -1f;
            gathering = null;
            napping = false; dozing = false; lifeNightWoken = false; lifePretend = false; lifeLie = false;
            sceneLabel = null;
            if (state == State.Away)
            {
                transform.position = world.NearestFree(leaveSet ? leaveTo : world.entrancePoint);
                leaveSet = false;
                SetState(State.Idle);
                SetVisible(true);
            }
            LeaveCurrentSpot();
            // 立ち上がるのを待たない
            if (standUpUntil > 0f) { transform.position = standUpAfter; standUpUntil = -1f; }
            path.Clear();
            goal = Goal.None; act = Act.None; choice = Choice.None;
            target = null; hasOrder = false; intent = Intent.Talk;
            SetState(State.Idle);
            actionText = "立っている（検証）";
            thinkTimer = 2f;
            return null;
        }

        /// <summary>二人きりの時間（向かっている途中も）を終わらせる。</summary>
        void VerifyEndPrivate()
        {
            if (hs != null) hs.End();
            else if (privatePending)
            {
                // 部屋へ向かっている組：みんなとりやめ
                foreach (var c in world.characters)
                {
                    if (c == null || !c.privatePending) continue;
                    c.StopAllCoroutines();
                    c.talkPartner = null; c.target = null; c.hasOrder = false; c.intent = Intent.Talk;
                    c.CancelPrivateSelf();
                    c.thinkTimer = 1f;
                }
            }
            if (state == State.Private) EndPrivate();
        }

        // ================= 動きだけを流す =================
        /// <summary>考えるのを止めて、その場に立たせる（動きは ProtoBody.VerifyPlay）。</summary>
        public string VerifyHold()
        {
            if (verifyHeld) return null;
            string why = VerifyReset();
            if (why != null) return why;
            verifyHeld = true;
            hasOrder = true;      // ほかの子が話しかけたり、できごとに呼んだりしないように
            enabled = false;
            actionText = "動きを流している（検証）";
            return null;
        }

        public void VerifyRelease()
        {
            if (!verifyHeld) return;
            verifyHeld = false;
            enabled = true;
            hasOrder = false;
            var pb = GetComponent<ProtoBody>();
            if (pb != null) pb.VerifyStop();
            actionText = "ぼんやりしている";
            thinkTimer = 1f;
        }

        /// <summary>自由にもどす：自分で考えて動くふだんの状態へ。</summary>
        public void VerifyFree()
        {
            VerifyRelease();
            bool was = verifyKeep || verifyPatrol != null;
            verifyGather = null;
            verifyKeep = false; verifyPatrol = null; verifyWarp = false;
            verifyOutfit = null; verifyFace = null;
            if (touchF != null) EndTouch();
            if (was) { hasOrder = false; thinkTimer = 0.5f; if (sleepUntil > world.Now + 600) sleepUntil = world.Now; }
        }

        // ================= ふだんの動作を始める =================
        Seat VerifySeat(System.Predicate<Seat> ok)
        {
            Seat best = null; float bd = float.MaxValue;
            foreach (var s in world.seats)
            {
                if ((s.occupant != null && s.occupant != this) || !ok(s)) continue;
                float d = (s.position - transform.position).sqrMagnitude + Mathf.Abs(s.position.y - transform.position.y) * 200f;
                if (d < bd) { bd = d; best = s; }
            }
            return best;
        }

        /// <summary>ふだんの動作を始める。できなければわけを返す（できたら null）。warp＝歩く所を飛ばす、keep＝ずっと続ける。</summary>
        public string VerifyDo(string a, string arg, SimCharacter other, bool warp, bool keep)
        {
            if (IsMob) return displayName + "は寮生ではないので、この動作はできない";
            string why = VerifyReset();
            if (why != null) return why;
            bool ok = true, stay = true;
            switch (a)
            {
                case "stand": break;
                case "sit": { var s = VerifySeat(x => x.kind == SeatKind.Sit && !x.floorSeat); if (s == null) return "空いている椅子がない"; ok = StartSitAt(s, Act.Rest, null); break; }
                case "floor": { var s = VerifySeat(x => x.kind == SeatKind.Sit && x.floorSeat); if (s == null) return "空いている座布団がない"; ok = StartSitAt(s, Act.Rest, null); break; }
                case "bed":
                {
                    if (room == null || room.bed == null) return displayName + "には部屋がない";
                    string r = LifeTestSleep(keep ? 100000f : 240f);
                    if (state != State.Sleeping) return r;
                    break;
                }
                case "nap": ok = StartNap(); break;
                case "sick":
                {
                    if (room == null || room.bed == null) return displayName + "には部屋がない";
                    SetStage(StatusLine.Cold, 2, true);
                    string r = LifeTestSleep(keep ? 100000f : 240f);
                    if (state != State.Sleeping) return r;
                    sickRest = true;
                    actionText = "寝込んでいる";
                    break;
                }
                case "meal": if (!FreeDiningSeat()) return "食堂の席が空いていない"; StartMeal(Act.Meal, "食事"); ok = state == State.Walking; break;
                case "tea": if (!FreeDiningSeat()) return "食堂の席が空いていない"; StartMeal(Act.Tea, "お茶"); ok = state == State.Walking; break;
                case "snack": ok = StartSnack(); if (!ok) return "おやつのワゴンが空いていない"; break;
                case "bath": StartBath(); ok = goal == Goal.Bath; if (!ok) return "お風呂の空きがない"; break;
                case "study": ok = StartStudy(); break;
                case "read": ok = StartReadingSeat(); if (!ok) return "本を読む席が空いていない"; break;
                case "poi":
                {
                    Poi best = null; float bd = float.MaxValue;
                    foreach (var p in world.pois)
                    {
                        if (string.IsNullOrEmpty(p.label) || p.label.IndexOf(arg ?? "", System.StringComparison.OrdinalIgnoreCase) < 0) continue;
                        int fs = p.FreeSlot();
                        if (fs < 0) continue;
                        float d = (p.slots[fs] - transform.position).sqrMagnitude;
                        if (d < bd) { bd = d; best = p; }
                    }
                    if (best == null) return "「" + arg + "」の場所がないか、空いていない";
                    ok = GoToPoi(best, Act.Fun, best.label, keep ? 100000f : 60f);
                    break;
                }
                case "stroll": { string r = LifeTestStroll(); if (!strolling) return r; stay = false; warp = false; break; }
                case "patrol": why = VerifyStartPatrol(); if (why != null) return why; stay = false; warp = false; break;
                case "talk":
                {
                    if (other == null || other == this) return "話す相手を選んで";
                    why = other.VerifyReset();
                    if (why != null) return why;
                    // 話の途中で考えごとが割りこまないように、少し待たせておく
                    other.thinkTimer = 5f;
                    if (warp) transform.position = world.NearestFree(other.transform.position + other.transform.forward * 1.1f);
                    BeginApproach(other, true, Intent.Talk);
                    stay = false; warp = false;
                    break;
                }
                default: return "「" + a + "」という動作はない";
            }
            if (!ok) { VerifyReset(); return "そこへ行く道がない"; }
            verifyWarp = warp && state == State.Walking;
            verifyKeep = keep && stay;
            if (verifyKeep) thinkTimer = 100f;
            return null;
        }

        /// <summary>行ったり来たり歩かせる（歩き方の確かめ）。いちばん長くまっすぐ歩ける向きを探す。</summary>
        public string VerifyStartPatrol()
        {
            var nav = world.NavAt(transform.position);
            Vector3 from = world.NearestFree(transform.position);
            float bestL = 0f; Vector3 bestP = from;
            for (int i = 0; i < 24; i++)
            {
                float ang = i * Mathf.PI * 2f / 24f;
                Vector3 dir = new Vector3(Mathf.Sin(ang), 0f, Mathf.Cos(ang));
                float l = 0f;
                while (l < 9f && nav.IsFree(from + dir * (l + 0.25f))) l += 0.25f;
                if (l > bestL) { bestL = l; bestP = from + dir * Mathf.Max(0f, l - 0.4f); }
            }
            if (bestL < 1.5f) return "ここは狭くて歩けない（広い所へ移してから）";
            transform.position = from;
            verifyPatrol = new List<Vector3> { bestP, from };
            verifyPatrolAt = 0;
            thinkTimer = 100f;
            actionText = "行ったり来たり歩いている（検証）";
            return null;
        }

        /// <summary>行事に加える（warp＝すぐに会場へ）。</summary>
        public bool VerifyJoin(Gathering g, bool warp, bool keep)
        {
            if (IsMob || VerifyBusy != null || verifyHeld || verifyPatrol != null || (verifyKeep && verifyGather == null)) return false;
            if (g.invited != null && !g.invited.Contains(this)) return false;
            if (VerifyReset() != null) return false;
            g.declined.Remove(this);
            JoinGathering(g);
            verifyWarp = warp && state == State.Walking;
            if (keep && gathering == g) { verifyGather = g; verifyKeep = true; }   // 夕食や眠気で抜けないように
            return true;
        }

        /// <summary>好きな所へ移す（瞬間移動）。look の方を向く。</summary>
        public string VerifyMoveTo(Vector3 p, Vector3 look)
        {
            bool held = verifyHeld;
            if (!held) { string why = VerifyReset(); if (why != null) return why; }
            transform.position = world.NearestFree(p);
            Vector3 d = look - transform.position; d.y = 0f;
            if (d.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(d.normalized);
            thinkTimer = Mathf.Max(thinkTimer, 3f);
            var pb = GetComponent<ProtoBody>();
            if (held && pb != null) pb.VerifyMoveProp();
            return null;
        }

        // ================= 篤との二人の動き =================
        /// <summary>篤との二人の動き L_（形）_（部品）を流す（呼ばれるのは女の子の側）。</summary>
        public string VerifyPair(SimCharacter f, string form, string part, float seconds)
        {
            if (f == null || IsTarget || IsMob) return "相手はヒロインを選んで";
            if (ProtoBody.FindClip("L_" + form + "_" + part + "_F") == null || ProtoBody.FindClip("L_" + form + "_" + part + "_M") == null) return "その動きがない";
            string why = VerifyReset() ?? f.VerifyReset();
            if (why != null) return why;
            f.transform.position = world.NearestFree(transform.position + transform.forward * 0.9f);
            Vector3 toF = f.transform.position - transform.position; toF.y = 0f;
            if (toF.sqrMagnitude > 1e-4f) transform.rotation = Quaternion.LookRotation(toF);
            var sp = new LifePairBook.Spec { form = form, parts = new[] { part } };
            LifePairBook.Anchor(sp, transform.position, transform.rotation, out touchPos, out touchRot);
            touchF = f; touchForm = form; touchPart = part;
            touchT0 = Time.time; touchEnd = Time.time + seconds;
            actionText = f.displayName + "と二人の動き（検証）";
            f.actionText = displayName + "と二人の動き（検証）";
            thinkTimer = 0.5f; f.thinkTimer = 0.5f;
            return null;
        }

        /// <summary>手をつないで（arm なら腕を組んで）、篤と行ったり来たり歩く。</summary>
        public string VerifyWalkPair(SimCharacter f, bool arm)
        {
            if (f == null || IsTarget || IsMob) return "相手はヒロインを選んで";
            string why = VerifyReset() ?? f.VerifyReset();
            if (why != null) return why;
            f.transform.position = world.NearestFree(transform.position + transform.right * 0.6f);
            world.romance.love[id] = Mathf.Max(world.romance.love[id], 80f);
            world.romance.lover[id] = true;
            if (!AskWalkTogether(f, arm)) return "歩けなかった";
            return f.VerifyStartPatrol();
        }

        // ================= 毎コマ（SimHud.Verify.cs から） =================
        public void VerifyTick(float dt)
        {
            if (verifyHeld)
            {
                if (bubbleTimer > 0f) { bubbleTimer -= dt; if (bubbleTimer <= 0f) bubble = null; }
                return;
            }
            if (verifyWarp)
            {
                if (state == State.Walking)
                {
                    if (path.Count > 0) { transform.position = path[path.Count - 1]; path.Clear(); }
                }
                else if (state != State.Idle && !(state == State.Activity && (mealPending || snackPick || readingPick))) verifyWarp = false;
            }
            if (verifyGather != null && !verifyGather.Active(world.Now)) VerifyFree();   // 行事が終わったら自由に
            if (verifyKeep)
            {
                // ふだんの考えを止めたまま、食堂の受け取り→席 などのつなぎだけを進める
                thinkTimer = 100f;
                if (state == State.Activity && mealPending) { if (stateTime >= 1.5f) GoDiningSeat(); }
                else if (state == State.Activity && snackPick)
                {
                    if (stateTime >= 1.5f) { snackPick = false; var s = BestSeat(x => x.area == "談話室"); if (s == null || !StartSitAt(s, Act.Snack, "おやつを食べている")) SetState(State.Idle); }
                }
                else if (state == State.Activity && readingPick)
                {
                    if (stateTime >= 1.5f) { readingPick = false; if (!StartReadingSeat()) SetState(State.Idle); }
                }
            }
            if (verifyPatrol != null)
            {
                thinkTimer = 100f;
                if (state == State.Idle && path.Count == 0)
                {
                    goal = Goal.None;
                    if (!GoTo(verifyPatrol[verifyPatrolAt % verifyPatrol.Count], State.Walking)) { verifyPatrol = null; thinkTimer = 1f; return; }
                    verifyPatrolAt++;
                    actionText = "行ったり来たり歩いている（検証）";
                }
            }
        }

        /// <summary>試験用：今のようす（1行）。</summary>
        public string VerifyText()
        {
            return displayName + "（" + letter + "）｜" + state + "｜" + actionText + (verifyHeld ? "｜動きだけ" : "") + (verifyKeep ? "｜続ける" : "") + (verifyPatrol != null ? "｜往復" : "") + (verifyWarp ? "｜すぐに" : "")
                + (verifyOutfit != null ? "｜服 " + verifyOutfit : "") + (verifyFace != null ? "｜顔 " + verifyFace : "") + "｜" + world.AreaName(transform.position) + " " + Fmt(transform.position);
        }
    }
}

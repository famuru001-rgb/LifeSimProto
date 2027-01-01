using System.Collections.Generic;
using UnityEngine;

namespace LifeSimProto
{
    /// <summary>
    /// ほかの人の部屋へ行くときの決まり（2027-01-02 famuru「ヒロインが他の人の部屋に行くタイミングを絞って、他の人が一緒にいない時にその他の人の部屋には行かないように」。本体）。
    /// ・行くのは、授業の日は 16:30〜21:30、休日は 10:00〜21:30。寮生の部屋へは授業の日1回・休日2回まで。同時に入るお客は2人まで
    /// ・部屋の主が、その部屋に起きているときだけ。向かう途中で主が出たら行くのをやめ、いる間に主が出たら（寝たら）自分も出る。22時には帰る
    /// ・主より先に着いたら、扉の前で待つ（できごとで一緒に向かっているとき）
    /// ・この決まりの外：お見舞い（9〜21時）・けがの手当て・二人きりの時間・表のできごと（起こしに行く・夜に篤を訪ねる など。どれも主が部屋にいる）・篤の命令
    /// 篤（操作するキャラ）が自分で入るのは、これまでどおり。
    /// </summary>
    public partial class SimCharacter
    {
        public const float VisitFromClassDay = 16.5f * 60f, VisitFromHoliday = 10f * 60f, VisitUntil = 21.5f * 60f, VisitLeaveAt = 22f * 60f;
        const int VisitMaxClassDay = 1, VisitMaxHoliday = 2, VisitGuestsMax = 2;

        int visitDay = -1, visitCount;
        RoomInfo visitRoom;
        float visitTimer, visitAlone, doorWait, doorWaitAt = -10f;
        /// <summary>試験用：主のいない部屋に入っていた秒数・行くのをやめた回数・帰った回数・扉の前で待った回数。</summary>
        public static float VisitAloneSec; public static int VisitCancels, VisitLeaves, VisitDoorWaits, VisitEnters;

        /// <summary>扉の前で、部屋の主を待っている。</summary>
        public bool DoorWaiting { get { return Time.time - doorWaitAt < 0.5f; } }

        /// <summary>その点が、ほかの人が住んでいる部屋の中ならその部屋（自分の部屋・空き部屋・部屋の外は null）。</summary>
        RoomInfo OthersRoomAt(Vector3 p)
        {
            int fl = LoungeWorld.FloorOf(p.y);
            var q = new Vector2(p.x, p.z);
            foreach (var r in world.rooms)
            {
                if (r.vacant || r.floor != fl || !r.rect.Contains(q)) continue;
                if (Same(r, room)) return null;
                foreach (var c in world.residents) if (Same(c.room, r)) return r;
                return null;
            }
            return null;
        }

        /// <summary>同じ部屋か（先生3人の部屋は、ひとりずつ別の RoomInfo で同じ場所）。</summary>
        static bool Same(RoomInfo a, RoomInfo b) { return a != null && b != null && (a == b || (a.shared && b.shared && a.floor == b.floor && a.rect == b.rect)); }

        static bool InRoom(SimCharacter c, RoomInfo r)
        {
            Vector3 p = c.transform.position;
            return LoungeWorld.FloorOf(p.y) == r.floor && r.rect.Contains(new Vector2(p.x, p.z));
        }

        /// <summary>できごとの場所が、主が留守のほかの人の部屋か（いっしょに行く相手の部屋ならよい）。篤はいつでも行ける。</summary>
        public bool VisitBlocked(Vector3 p, SimCharacter with)
        {
            if (IsTarget || IsMob) return false;
            var r = OthersRoomAt(p);
            return r != null && HostIn(r) == null && !(with != null && Same(with.room, r));
        }

        /// <summary>部屋の主が部屋の中にいれば、その人（先生の部屋は、だれか1人）。起きている人を先に。</summary>
        SimCharacter HostIn(RoomInfo r)
        {
            SimCharacter asleep = null;
            foreach (var c in world.residents)
            {
                if (c == this || !Same(c.room, r) || !c.Present) continue;
                if (!InRoom(c, r) && !(r.shared && c.AtOwnRoom)) continue;   // 先生：自分の寝室にいるときも「いる」
                if (c.state != State.Sleeping || c.sickRest) return c;
                asleep = c;
            }
            return asleep;
        }

        bool VisitHoursNow { get { float m = world.MinuteOfDay; return m >= (world.IsHolidayToday ? VisitFromHoliday : VisitFromClassDay) && m < VisitUntil; } }

        /// <summary>遊びに行ってよい部屋か。</summary>
        bool CanVisitRoom(RoomInfo r)
        {
            if (r == null || Same(r, room)) return false;
            var h = HostIn(r);
            if (h == null || h.InPrivate || h.privatePending || h.ChangingWear || h.state == State.Sleeping) return false;
            if (h.IsTarget ? LoveStage < 2 : IsTarget ? h.LoveStage < 2 : world.rel.Get(id, h.id) < 40f) return false;
            if (InRoom(this, r)) return world.MinuteOfDay < VisitLeaveAt;   // もう中にいる：席を変えるだけ
            if (!VisitHoursNow || NearMeal(20)) return false;
            if (!h.IsTarget && !IsTarget && visitDay == world.Day && visitCount >= (world.IsHolidayToday ? VisitMaxHoliday : VisitMaxClassDay)) return false;
            int guests = 0;
            foreach (var c in world.residents) if (c != this && !Same(c.room, r) && c.Present && InRoom(c, r)) guests++;
            return guests < VisitGuestsMax;
        }

        /// <summary>その相手に、今会いに行ってよいか（相手がほかの人の部屋・相手の部屋にいるとき）。</summary>
        bool ApproachRoomOk(SimCharacter who, Intent why, bool order)
        {
            if (order || IsTarget || IsMob || who == null || why == Intent.Heal) return true;
            if (InSleepwear && !DormInside(who.transform.position)) return false;   // 寝巻きで寮の外までは追いかけない
            var r = OthersRoomAt(who.transform.position);
            if (r == null) return true;
            if (Same(who.room, r))
            {
                if (why == Intent.Private || why == Intent.Bake || why == Intent.Give || why == Intent.Request) return true;
                float m = world.MinuteOfDay;
                if (who.sickRest) return m >= 9f * 60f && m < 21f * 60f;   // お見舞い
            }
            return CanVisitRoom(r);
        }

        bool VisitRuleOff { get { return IsTarget || IsMob || hasOrder || privatePending || escortLeader != null || InPrivate || InDungeon || verifyHeld || verifyKeep || verifyPatrol != null; } }

        /// <summary>Move の初め：ほかの人の部屋の扉の前まで来たのに主がいなければ、待つか引き返す。true なら今は進まない。</summary>
        bool DoorGate(float dt)
        {
            bool together = privatePending && !IsTarget && !IsMob && !InPrivate;   // みんなでだれかの部屋へ向かっている：主が着くまで扉の前で待つ（長くても20秒）
            if ((VisitRuleOff && !together) || swimDetour || path.Count == 0) { doorWait = 0f; return false; }
            var r = OthersRoomAt(path[path.Count - 1]);
            if (r == null || InRoom(this, r) || HostIn(r) != null) { doorWait = 0f; return false; }
            Vector3 p = transform.position;
            const float near = 1.3f;
            if (LoungeWorld.FloorOf(p.y) != r.floor || p.x < r.rect.xMin - near || p.x > r.rect.xMax + near || p.z < r.rect.yMin - near || p.z > r.rect.yMax + near) return false;
            if (together && doorWait > 20f) return false;
            if (lifeEv == null && !together) { VisitCancel(); return true; }
            // できごとで、主も向かっている途中：少し待つ（いつまでも来なければ、できごとの方が「集まれなかった」で終わる）
            if (doorWait <= 0f) VisitDoorWaits++;
            doorWait += dt;
            doorWaitAt = Time.time;
            return true;
        }

        void VisitCancel()
        {
            VisitCancels++;
            doorWait = 0f;
            if (state == State.Approaching) { GiveUp(); return; }
            LeaveCurrentSpot();
            path.Clear();
            goal = Goal.None;
            choice = Choice.None;
            SetState(State.Idle);
            actionText = "留守だったので引き返す";
        }

        /// <summary>毎コマ（UpdateCore2）：0.5秒ごとに、部屋の主がいるかを見る。</summary>
        void VisitTick(float dt)
        {
            visitTimer -= dt;
            if (visitTimer > 0f) return;
            float step = 0.5f - visitTimer; visitTimer = 0.5f;
            if (IsMob || IsTarget || !Present) { visitRoom = null; return; }
            var r = OthersRoomAt(transform.position);
            if (r != visitRoom)
            {
                visitRoom = r; visitAlone = 0f;
                if (r != null && lifeEv == null && !VisitRuleOff)
                {
                    VisitEnters++;
                    var h0 = HostIn(r);
                    if (visitDay != world.Day) { visitDay = world.Day; visitCount = 0; }
                    if (h0 == null || !h0.IsTarget) visitCount++;
                }
            }
            if (VisitRuleOff || lifeEv != null || walkWith != null) { visitAlone = 0f; return; }
            // 向かっている途中で、主が部屋を出た・寝た
            if (state == State.Walking && path.Count > 0)
            {
                var d = OthersRoomAt(path[path.Count - 1]);
                if (d != null && !Same(d, r)) { var h = HostIn(d); if (h == null || (h.state == State.Sleeping && !h.sickRest)) VisitCancel(); return; }
                if (r == null || d == null) { visitAlone = 0f; return; }   // 部屋の外を歩いている・出て行くところ
            }
            if (r == null) return;
            var host = HostIn(r);
            if (host == null) VisitAloneSec += step;
            if (state == State.Talking || state == State.Approaching || state == State.Waiting || chatting) { if (host != null) return; if (state == State.Talking || chatting) return; }
            float m = world.MinuteOfDay;
            bool late = (m >= VisitLeaveAt || m < 6f * 60f) && !(host != null && host.IsTarget && IsLover);
            if (host != null && host.state != State.Sleeping && !late) { visitAlone = 0f; return; }
            visitAlone += step;
            if (visitAlone >= 1f) VisitLeave(r);
        }

        /// <summary>ほかの人の部屋から出る。</summary>
        void VisitLeave(RoomInfo r)
        {
            VisitLeaves++;
            visitAlone = 0f;
            if (state == State.Sleeping) { napping = false; dozing = false; }
            LeaveCurrentSpot();
            goal = Goal.Wander;
            act = Act.None;
            choice = Choice.None;
            actionText = r.AreaName + "から出る";
            if (world.MinuteOfDay < VisitLeaveAt && world.MinuteOfDay >= 6f * 60f || room == null || room.bed == null)
            {
                if (!GoTo(world.nav0.RandomFreePoint(LoungeWorld.LoungeWanderRect), State.Walking)) SetState(State.Idle);
            }
            else if (!GoTo(room.bed.approach, State.Walking)) SetState(State.Idle);   // 夜おそくは自分の部屋へ
        }

        /// <summary>試験用：いま主のいない、ほかの人の部屋にいるか。</summary>
        public string VisitDebug { get { var r = world != null && Present && !IsMob ? OthersRoomAt(transform.position) : null; if (r == null) return null; var h = HostIn(r); return r.AreaName + (h == null ? "（主がいない）" : "（" + h.displayName + "が" + (h.state == State.Sleeping ? "寝ている" : "いる") + "）"); } }
    }
}

using UnityEngine;

namespace LifeSimProto
{
    /// <summary>
    /// 私服と寝巻きを使うところ（2027-01-02 famuru「ゲーム内で、私服と寝巻きを使うポイントを作って」。本体）。
    /// ・授業の日：朝〜授業・部活が終わるまで 制服 → 自分の部屋で 私服 → お風呂上がりから 寝巻き
    /// ・休日：私服（試験や授業が残っていれば、終わるまで制服） → お風呂上がりから 寝巻き
    /// ・21:00 を過ぎたらお風呂がまだでも、自分の部屋で寝巻きに着がえる。寝込んでいるときも寝巻き。朝は自分の部屋で着がえてから出る
    /// ・着がえる所は、自分の部屋とお風呂（脱衣所）だけ。廊下や談話室で急に服が変わらないようにする
    /// ・その服（Outfit_Casual_…・Outfit_Sleep_…）がまだ無い子は制服のまま（着がえにも行かない）。服ができて入れば、そのまま使われる
    /// 水着（SimCharacter.Swim.cs）・お風呂のタオル・検証パネルの服は、これより先に決まる（OutfitNow）。
    /// </summary>
    public partial class SimCharacter
    {
        public enum Wear { Uniform, Casual, Sleep }

        public const float WearAfterSchool = 16.25f * 60f;  // 授業の日に私服へ着がえ始める時刻
        public const float WearNightFrom = 21f * 60f;       // お風呂がまだでも寝巻きにする時刻（浴場が混んで入れない日も多いため）
        public const float WearBathFrom = 19f * 60f;        // これより後のお風呂上がりは寝巻き
        const float WearDawn = 5f * 60f;
        const float WearSeconds = 5f;

        Wear wearNow; bool wearSet; double wearSeen = -1e9;
        int wearBathDay = -1;
        Wear wearTo; float wearUntil = -1f; bool wearThenBed;
        double wearTripAt = -1e9;

        /// <summary>今着ている服（制服・私服・寝巻き）。</summary>
        public Wear WearNow { get { return wearNow; } }
        /// <summary>自分の部屋で着がえている途中。</summary>
        public bool ChangingWear { get { return wearUntil > 0f; } }
        /// <summary>寝巻き姿で起きている（外へは出ない）。</summary>
        public bool InSleepwear { get { return wearSet && wearNow == Wear.Sleep && HasWear(Wear.Sleep); } }

        bool HasWear(Wear w) { if (w == Wear.Uniform) return true; if (pbCache == null) pbCache = GetComponent<ProtoBody>(); return pbCache != null && pbCache.HasOutfit(w.ToString()); }
        /// <summary>その服が無い子では何に見えるか（寝巻きだけ無い子は私服のまま、どちらも無い子は制服）。</summary>
        Wear Shown(Wear w) { return HasWear(w) ? w : w == Wear.Sleep && HasWear(Wear.Casual) ? Wear.Casual : Wear.Uniform; }
        static string WearName(Wear w) { return w == Wear.Casual ? "私服" : w == Wear.Sleep ? "寝巻き" : "制服"; }

        /// <summary>今の時刻と予定なら、どの服がよいか。</summary>
        Wear WearWant()
        {
            float m = world.MinuteOfDay;
            if (InDungeon || inPlaceClass || classRoom || clubPhase != ClubPhase.None) return Wear.Uniform;
            if (sickRest) return Wear.Sleep;
            if (state == State.Sleeping && !napping && !dozing) return Wear.Sleep;
            if (m >= WearNightFrom || m < WearDawn || (wearBathDay == world.Day && m >= WearBathFrom))
                if (!GatheringOutside()) return Wear.Sleep;   // 夜の行事（花火・星見など）に出るときは、寝巻きのままにしない
            foreach (var it in schedule) if (it.kind == TaskKind.Class && it.end > world.Now && it.start < world.Now + 1000) return Wear.Uniform;
            if (world.IsHolidayToday) return Wear.Casual;
            if (m < WearAfterSchool) return Wear.Uniform;
            if (club >= 0 && !IsTeacher && clubDay != world.Day && m < Clubs.EndMin - 30 && Clubs.ActiveDay(world, world.Day)) return Wear.Uniform;
            return Wear.Casual;
        }

        /// <summary>自分の部屋の中か、自分のベッドのそば（先生の部屋は、寝る所が別の区画なので）。</summary>
        bool AtOwnRoom
        {
            get
            {
                if (LifeInOwnRoom) return true;
                if (room == null || room.bed == null) return false;
                Vector3 d = transform.position - room.bed.position;
                return Mathf.Abs(d.y) < 1.5f && Flat(d).magnitude < 2.5f;
            }
        }

        /// <summary>眠っている・寝込んでいるときの服：自分の部屋なら寝巻き、部屋の外で倒れたときは着ていた服のまま。</summary>
        string SleepOutfit() { return Shown(!wearSet || AtOwnRoom ? Wear.Sleep : wearNow).ToString(); }

        /// <summary>寮の建物の中か（寝巻きで出歩いてよい所）。</summary>
        bool DormInside(Vector3 p)
        {
            if (LoungeWorld.InSchool(p)) return false;
            var a = world.AreaAt(p);
            return a != null && !a.name.Contains("庭") && !a.name.Contains("外") && !a.name.Contains("プール") && !a.name.Contains("浜");
        }

        /// <summary>着がえに戻りたい（ほかの子について行くより先にする）。</summary>
        bool WearPending { get { return !IsMob && !IsTarget && wearSet && Shown(WearWant()) != Shown(wearNow); } }

        /// <summary>今参加できる行事が、談話室と食堂の外であるか。</summary>
        bool GatheringOutside()
        {
            var g = gathering ?? world.ActiveGatheringFor(this);
            if (g == null || !g.Active(world.Now) || g.declined.Contains(this)) return false;
            return g.outing || (g.area != "談話室" && g.area != "食堂");
        }

        /// <summary>毎コマ（UpdateCore2）。着がえの進み・始めの服決め。</summary>
        void WearTick()
        {
            if (IsMob || world == null) return;
            // はじめ・セーブを読んだ後・時刻が大きく飛んだ後は、その時刻の服にしておく
            if (System.Math.Abs(world.Now - wearSeen) > 120) wearSet = false;
            wearSeen = world.Now;
            if (!wearSet) { EnsureSchedule(); wearNow = WearWant(); wearSet = true; wearUntil = -1f; return; }
            if (wearUntil <= 0f) return;
            if (state != State.Activity || poi != null || !AtOwnRoom) { wearUntil = -1f; wearThenBed = false; return; } // 話しかけられた など：あとでやり直す
            if (Time.time < wearUntil) return;
            wearUntil = -1f;
            wearNow = wearTo;
            SetState(State.Idle);
            actionText = WearName(wearNow) + "に着がえた";
            thinkTimer = Mathf.Min(thinkTimer, 0.4f);
            if (wearThenBed) { wearThenBed = false; StartBed(); }
        }

        void BeginWear(Wear w, bool thenBed)
        {
            LeaveCurrentSpot();
            path.Clear();
            goal = Goal.None;
            act = Act.None;
            choice = Choice.None;
            SetState(State.Activity);
            activityDuration = WearSeconds;
            actionText = WearName(w) + "に着がえている";
            wearTo = w;
            wearThenBed = thenBed;
            wearUntil = Time.time + WearSeconds + Mathf.Max(0f, standUpUntil - Time.time);
        }

        /// <summary>Think から：自分の部屋にいて、着がえる時なら着がえる（予定より先）。true ならこの回はこれで終わり。</summary>
        bool WearInRoom()
        {
            if (ChangingWear) return true;
            if (IsMob || !wearSet || hasOrder || privatePending || lifeEv != null || sickRest || wearingSwim) return false;
            if (state != State.Idle && state != State.Sitting && state != State.Activity) return false;
            Wear w = Shown(WearWant());
            if (w == Shown(wearNow)) { wearNow = WearWant(); return false; }
            if (!AtOwnRoom) return false;
            BeginWear(w, false);
            return true;
        }

        /// <summary>Think から：着がえに自分の部屋へ戻る（すぐ次の予定があるときは行かない）。篤は自分からは戻らない。</summary>
        bool WearTrip(double now)
        {
            if (IsMob || IsTarget || !wearSet || wearingSwim || room == null || room.bed == null) return false;
            if (state != State.Idle && !((state == State.Sitting || state == State.Activity) && stateTime > 8f)) return false;
            if (state == State.Activity && stateTime < activityDuration) return false;
            if (gathering != null) return false;
            if (Shown(WearWant()) == Shown(wearNow) || AtOwnRoom) return false;
            if (now < wearTripAt) return false;
            foreach (var it in schedule) if (!it.done && it.start > now - 5 && it.start - now < 12 && it.kind != TaskKind.Bed) return false;
            wearTripAt = now + 20;   // 途中で話しかけられたりしたら、少ししてからまた
            LeaveCurrentSpot();
            goal = Goal.Follow;      // 着いたら Idle になるだけの行き先
            act = Act.None;
            choice = Choice.None;
            actionText = WearName(Shown(WearWant())) + "に着がえに部屋へ戻る";
            if (GoTo(room.bed.approach, State.Walking)) return true;
            goal = Goal.None; SetState(State.Idle);
            return false;
        }

        /// <summary>ベッドに着いたとき（Arrive）：まだ寝巻きでなければ、着がえてから寝る。true なら今は寝ない。</summary>
        bool WearBeforeBed()
        {
            if (IsMob || !wearSet || ChangingWear || !HasWear(Wear.Sleep) || wearNow == Wear.Sleep || !AtOwnRoom) return false;
            BeginWear(Wear.Sleep, true);
            return true;
        }

        /// <summary>お風呂から上がったとき：脱衣所で次の服を着て出てくる。</summary>
        void WearAfterBath()
        {
            if (IsMob || world == null) return;
            if (world.MinuteOfDay >= WearBathFrom) wearBathDay = world.Day;
            wearNow = WearWant(); wearSet = true;
        }

        /// <summary>夜の眠り・寝込みから起きたとき：寝巻きのまま起きる（このあと自分の部屋で着がえる）。</summary>
        void WearWokeUp() { if (!IsMob && HasWear(Wear.Sleep) && AtOwnRoom) { wearNow = Wear.Sleep; wearSet = true; } }

        /// <summary>OutfitNow の最後：制服・私服・寝巻き。</summary>
        string WearOutfit()
        {
            if (IsMob || !wearSet) return world != null && world.IsHolidayToday ? "Casual" : "Uniform";
            if (InDungeon || inPlaceClass || classRoom) return "Uniform";
            return Shown(wearNow).ToString();
        }

        /// <summary>試験用：服のようす（命令 life who・検証パネル）。</summary>
        public string WearDebug { get { return " 服=" + OutfitNow + "（着る物 " + wearNow + "・今よい服 " + (world != null ? WearWant().ToString() : "?") + (ChangingWear ? "・着がえ中" : "") + "）"; } }
    }
}

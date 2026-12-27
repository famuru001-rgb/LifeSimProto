using System.Collections.Generic;
using UnityEngine;

namespace LifeSimProto
{
    // 検証パネル（F7。VerifyTool.cs。2026-12-27 本体）：行事と偶然の出来事を、日付・時刻に関係なく始める。
    // 中身（集まる場所・終わったときの結果）はふだんの行事と同じ仕組みをそのまま使う。

    public partial class EventDirector
    {
        /// <summary>寮の行事・偶然の出来事をすぐに起こす。できなければわけを返す。</summary>
        public string VerifyFire(string key, SimCharacter who, out Gathering made)
        {
            made = null;
            float m = Mathf.Max(0.01f, world.MinuteOfDay);
            switch (key)
            {
                case "tea":
                    made = new Gathering { key = "tea", label = "お茶会に参加している", area = "談話室", focus = LoungeWorld.LoungeCenter, start = world.Now, end = world.Now + 60, joinChance = 0.85f };
                    world.gatherings.Add(made);
                    world.Log("談話室でお茶会が始まった（検証）");
                    return null;
                case "birthday":
                    if (who == null) return "主役を選んで";
                    made = new Gathering { key = "birthday", label = who.displayName + "の誕生日会", area = "談話室", focus = LoungeWorld.BirthdaySpot, start = world.Now, end = world.Now + 60, joinChance = 0.9f, honoree = who };
                    world.gatherings.Add(made);
                    world.Log("★ " + who.displayName + "の誕生日会が始まった！（検証）");
                    return null;
                case "snack": snackTime = m; fired.Remove("snack"); return null;
                case "blackout": blackoutTime = m; fired.Remove("blackout"); fired.Remove("blackoutEnd"); return null;
                case "creature":
                    if (creature != null) return "使い魔はもう来ている";
                    creatureTime = m; fired.Remove("creature"); return null;
                case "exam": AnnounceExam(world.Day); return null;
                case "assign":
                    foreach (var c in world.residents) if (!c.IsTeacher) c.GiveAssignment(ScheduleMaker.DayStart(world.Day + 2) + 23 * 60);
                    world.Log("課題が出た！（検証）");
                    return null;
                case "bake":
                    if (who == null) return "お菓子を作る子を選んで";
                    { string why = who.VerifyReset(); if (why != null) return why; }
                    if (!who.StartBaking()) return "台所が空いていない";
                    world.Log(who.displayName + "がお菓子を作りはじめた（検証）");
                    return null;
            }
            return "「" + key + "」という出来事はない";
        }
    }

    public partial class YearEvents
    {
        int verifyCount;

        /// <summary>1年の行事をすぐに始める（ふだんの長さで終わり、結果も出る）。</summary>
        public string VerifyFire(YearEvent e, out Gathering made)
        {
            made = null;
            if (e.key.StartsWith("riacook")) riaCooked = false;
            string k = e.key + "_検証" + (++verifyCount);
            Begin(e, k);
            Gathering g;
            if (!running.TryGetValue(k, out g)) return "始められなかった";
            g.end = world.Now + e.hours * 60.0;
            made = g;
            return null;
        }

        /// <summary>雷の夜（thunder）・寒い日（cold）。</summary>
        public string VerifyWeatherEvent(string key)
        {
            float m = Mathf.Max(0.01f, world.MinuteOfDay);
            if (key == "thunder") { once.Remove("thunder" + world.Day); thunderAt = m; return null; }
            if (key == "cold") { once.Remove("cold" + world.Day); coldAt = m; return null; }
            return "「" + key + "」という出来事はない";
        }
    }
}

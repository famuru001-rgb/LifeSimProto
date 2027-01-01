using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace LifeSimProto
{
    /// <summary>
    /// 検証の道具（2026-12-27 本体。famuru「ゲーム内で検証するために特定の動きや場面を任意に起こせる機能」）。
    /// ・画面は SimHud.Verify.cs（F7 で開く）。パネルのボタンも、チャットからの命令（claude_cmd.txt の verify …）も、ここの Run に1行の命令を渡すだけ
    /// ・最初に何かを変えたときに、ゲームの中身をまるごと控えて「検証中」になる。検証中はセーブしない（自動も手動も）ので、本番のセーブは変わらない
    /// ・restore で、控えた時の状態に戻す（寮を作り直すので、キャラの今の行動だけはやり直しになる）
    /// ・何行もの命令を書いたファイル（LifeSimProto\検証セット\*.txt）を1回で流せる
    /// 使わない間は何もしない。
    /// </summary>
    public static class VerifyTool
    {
        // ---- 検証中か ----
        public static bool Active;
        static string backup;              // 検証の前の中身（セーブと同じ形の文字）
        static string backupWhen = "";
        public static string BackupWhen { get { return backupWhen; } }

        // ---- 決め打ち ----
        /// <summary>天気の決め打ち（-1＝ふだんどおり。Calendar.WeatherOf が見る）。</summary>
        public static int WeatherForce = -1;
        public static bool Warp = true;         // 歩く所を飛ばして、すぐに始める
        public static bool Keep = true;         // やめずに、ずっと続ける
        public static bool GatherNow = true;    // 行事を始めたら、みんなをすぐ会場へ
        public static bool IgnoreCond = true;   // できごとの条件（時間・好感度など）を見ない
        public static bool Look = true;         // パネルで起こしたら、カメラがそこを見に行く
        static string lastVenue;
        /// <summary>時間やくじで起きるできごと・行事を起こさない（LifeEventDirector・EventDirector・YearEvents が見る）。</summary>
        public static bool NoAuto;

        // ---- 選んでいる子 ----
        public static string TargetLetter = "I", OtherLetter = "F";

        // ---- 続けて流す命令・履歴・記録 ----
        static bool fromQueue;
        static readonly List<string> queue = new List<string>();
        static float waitReal; static double waitGame = -1;
        public static readonly List<string> History = new List<string>();
        public static List<string> Recording;
        public static string Message = "";
        public static bool QueueRunning { get { return queue.Count > 0 || waitReal > 0f || waitGame >= 0; } }

        // ---- 写真・画面 ----
        public static bool HideUi;
        static int shotStep, shotWait; static string shotPath; static bool shotUiWas;
        static int stepFrames; static float stepSpeedWas;

        // ---- カメラ ----
        static Transform camPoint; static string camPreset; static float camYaw, camOff; static SimCharacter camWho; static bool camPick; static float camCover; static Vector3 camPrev;
        public static bool CamTurn;        // 子の向きに合わせて回りこむ
        public static string CamPreset { get { return camPreset; } }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetAll()
        {
            Clear();
            backup = null; backupWhen = ""; History.Clear(); Message = ""; TargetLetter = "I"; OtherLetter = "F";
            Warp = Keep = GatherNow = IgnoreCond = Look = true;
        }

        static void Clear()
        {
            Active = false; WeatherForce = -1; NoAuto = false;
            queue.Clear(); waitReal = 0f; waitGame = -1; Recording = null;
            HideUi = false; shotStep = 0; stepFrames = 0;
            freshFrames = 0; camPoint = null; camPreset = null; camWho = null; CamTurn = false;
        }

        /// <summary>セーブの読み込み・寮の作り直しのとき（SaveSystem.LoadData から）。</summary>
        public static void OnLoad() { Clear(); }

        static LoungeWorld W { get { return LoungeWorld.Instance; } }

        /// <summary>検証を始める：今の中身を控えて、セーブを止める。</summary>
        public static void Begin()
        {
            var w = W;
            if (Active || w == null) return;
            backup = JsonUtility.ToJson(SaveSystem.Capture(w));
            backupWhen = w.Day + "日目 " + ScheduleMaker.Clock(w.Now);
            Active = true;
            w.Log("（検証を始めた。ここからはセーブされない）");
        }

        // ================= 子を探す =================
        public static SimCharacter Find(string l)
        {
            var w = W;
            if (w == null || string.IsNullOrEmpty(l)) return null;
            if (l == "対象" || l == "{対象}") l = TargetLetter;
            if (l == "相手" || l == "{相手}") l = OtherLetter;
            foreach (var c in w.characters) if (c != null && string.Equals(c.letter, l, System.StringComparison.OrdinalIgnoreCase)) return c;
            foreach (var c in w.residents) if (c != null && c.displayName == l) return c;
            return null;
        }
        public static SimCharacter Target { get { return Find(TargetLetter); } }
        public static SimCharacter Other { get { return Find(OtherLetter); } }

        // ================= 命令 =================
        // 中身を変えない命令（検証を始めない・履歴に残さない）
        static readonly HashSet<string> Quiet = new HashSet<string> { "help", "status", "list", "cam", "ui", "shot", "target", "other", "set", "restore", "end", "begin", "opt", "wall", "sample", "toon", "swimgloss", "skinband", "aa", "rscale", "fog", "panel", "clipinfo", "wait", "waitgame", "stopset" };

        /// <summary>命令を1つ行う。結果の1行を返す。</summary>
        public static string Run(string line)
        {
            line = (line ?? "").Trim();
            if (line.Length == 0 || line.StartsWith("#")) return "";
            var w = W;
            if (w == null || w.romance == null) return "ゲームが動いていない";
            var a = new List<string>(line.Split(new[] { ' ', '\t', '　' }, System.StringSplitOptions.RemoveEmptyEntries)).ToArray();
            string cmd = a[0].ToLowerInvariant();
            bool quiet = Quiet.Contains(cmd);
            if (!quiet) Begin();
            string res;
            try { res = Do(w, cmd, a, line); }
            catch (System.Exception e) { res = "×失敗：" + e.Message; Debug.LogWarning("検証の命令「" + line + "」：" + e); }
            if (cmd != "wait" && cmd != "panel" && cmd != "status" && cmd != "list" && cmd != "clipinfo") Message = res;
            bool runSet = cmd == "set" && Arg(a, 1) == "run";
            if ((!quiet || runSet) && !fromQueue && !res.StartsWith("×") && !line.EndsWith("#2"))
            {
                // 履歴には、今選んでいる子の記号のまま残す（あとで同じ場面を起こせるように）
                History.Remove(line); History.Insert(0, line);
                if (History.Count > 30) History.RemoveAt(History.Count - 1);
                if (Recording != null && !runSet) Recording.Add(line);
            }
            return res;
        }

        static string Arg(string[] a, int i, string d = "") { return i < a.Length ? a[i] : d; }
        static float Num(string s) { return float.Parse(s, CultureInfo.InvariantCulture); }
        static string Ng(string why) { return "×" + why; }
        static string Rest(string[] a, int i) { return i < a.Length ? string.Join(" ", a, i, a.Length - i) : ""; }

        static string Do(LoungeWorld w, string cmd, string[] a, string line)
        {
            switch (cmd)
            {
                case "help": return "time・day・weather・speed・step・do・clip・pose・gest・say・outfit・face・pair・pairwalk・life・event・story・dungeon・need・status（一覧）・state・rel・love・lover・move・openall・cam・ui・shot・set・free・freeall・restore・end・list";
                case "begin": Begin(); return "検証を始めた（" + backupWhen + "の状態を控えた）";
                case "panel": if (SimHud.Instance != null) SimHud.Instance.VerifyShow(Arg(a, 1, "on") != "off", a.Length > 2 ? (int)Num(a[2]) : -1, a.Length > 3 ? (int)Num(a[3]) : -1); return "パネル " + Arg(a, 1, "on");
                case "target": { var c = Find(Arg(a, 1)); if (c == null) return Ng("その子がいない"); TargetLetter = c.letter; return "対象：" + c.displayName; }
                case "other": { var c = Find(Arg(a, 1)); if (c == null) return Ng("その子がいない"); OtherLetter = c.letter; return "相手：" + c.displayName; }
                case "opt":
                {
                    bool on = Arg(a, 2, "on") != "off";
                    switch (Arg(a, 1).ToLowerInvariant()) { case "warp": Warp = on; break; case "keep": Keep = on; break; case "gather": GatherNow = on; break; case "nocond": IgnoreCond = on; break; case "camturn": CamTurn = on; break; case "noauto": if (on) Begin(); NoAuto = on; break; }
                    return "すぐに始める " + (Warp ? "○" : "－") + "・ずっと続ける " + (Keep ? "○" : "－") + "・みんなをすぐ集める " + (GatherNow ? "○" : "－") + "・条件を見ない " + (IgnoreCond ? "○" : "－") + "・勝手なできごとを止める " + (NoAuto ? "○" : "－");
                }

                // ---------------- 時間・天気・速さ ----------------
                case "time": return SetTime(w, Arg(a, 1));
                case "day":
                {
                    int s = (int)Num(Arg(a, 1)), d = (int)Num(Arg(a, 2));
                    int day = w.Day;
                    for (int i = 0; i <= Calendar.YearDays; i++, day++)
                    {
                        if (Calendar.Season(day) != s || Calendar.Weekday(day) != d) continue;
                        double t = ScheduleMaker.DayStart(day) + 7 * 60;
                        if (t <= w.Now) continue;
                        Jump(w, t);
                        return "日付：" + Calendar.DateText(w.Day, w.holidayWeekdays) + " " + ScheduleMaker.Clock(w.Now);
                    }
                    return Ng("その日が見つからない");
                }
                case "weather":
                {
                    switch (Arg(a, 1).ToLowerInvariant())
                    {
                        case "sunny": case "晴れ": WeatherForce = 0; break;
                        case "cloudy": case "くもり": WeatherForce = 1; break;
                        case "rain": case "雨": WeatherForce = 2; break;
                        case "snow": case "雪": WeatherForce = 3; break;
                        default: WeatherForce = -1; break;
                    }
                    return "天気：" + (WeatherForce < 0 ? "ふだんどおり（" : "決め打ち（") + Calendar.WeatherName(Calendar.WeatherOf(w.Day)) + "）";
                }
                case "fresh": Fresh(w); return "みんなの疲れ・空腹・眠気を軽くした";
                case "arrive": { int n = 0; foreach (var c in w.characters) if (c != null && c.state == SimCharacter.State.Walking && c.Present) { c.VerifyWarpLife(); n++; } return "歩いている" + n + "人を、すぐに着かせた"; }
                case "speed": w.SetUserSpeed(Mathf.Clamp(Num(Arg(a, 1, "1")), 0f, 60f)); return "速さ：" + w.userSpeed.ToString("0.##") + "倍" + (w.userSpeed <= 0f ? "（止めている）" : "");
                case "step":
                {
                    // コマ送り：1/30秒ずつ n コマ進めて止める
                    if (stepFrames <= 0) stepSpeedWas = 0f;
                    stepFrames = Mathf.Clamp(a.Length > 1 ? (int)Num(a[1]) : 1, 1, 300);
                    Time.captureDeltaTime = 1f / 30f;
                    w.SetUserSpeed(1f);
                    return "コマ送り " + stepFrames;
                }

                // ---------------- 動き ----------------
                case "clip":
                {
                    var c = Find(Arg(a, 1)); if (c == null) return Ng("その子がいない");
                    if (Arg(a, 2).ToLowerInvariant() == "off") { c.VerifyFree(); return c.displayName + "を自由にもどした"; }
                    var pb = c.GetComponent<ProtoBody>(); if (pb == null) return Ng("体のモデルがない");
                    if (ProtoBody.VerifyFindName(Arg(a, 2)) == null) return Ng("「" + Arg(a, 2) + "」という動きがない");
                    string why = c.VerifyHold(); if (why != null) return Ng(why);
                    why = pb.VerifyPlay(Arg(a, 2), c.letter); if (why != null) return Ng(why);
                    if (a.Length > 3) pb.VerifySpeed = Num(a[3]);
                    c.actionText = "動き：" + VerifyNames.Label(ProtoBody.VerifyFindName(Arg(a, 2))) + "（検証）";
                    return c.displayName + "に「" + VerifyNames.Label(ProtoBody.VerifyFindName(Arg(a, 2))) + "」を流した";
                }
                case "pose":
                {
                    // pose 子 walk [気分 sad|tired|happy|angry]／stand
                    var c = Find(Arg(a, 1)); if (c == null) return Ng("その子がいない");
                    var pb = c.GetComponent<ProtoBody>(); if (pb == null) return Ng("体のモデルがない");
                    string why = c.VerifyHold(); if (why != null) return Ng(why);
                    bool walk = Arg(a, 2) != "stand";
                    why = walk ? pb.VerifyWalkInPlace(c.letter, Arg(a, 3)) : pb.VerifyStand(c.letter);
                    if (why != null) return Ng(why);
                    c.actionText = walk ? "その場で歩く（検証）" : "立っている（検証）";
                    return c.displayName + (walk ? "をその場で歩かせた" : "を立たせた");
                }
                case "clipspeed": { var c = Find(Arg(a, 1)); var pb = c != null ? c.GetComponent<ProtoBody>() : null; if (pb == null || !pb.VerifyOn) return Ng("動きを流していない"); pb.VerifySpeed = Num(Arg(a, 2, "1")); return "動きの速さ " + pb.VerifySpeed.ToString("0.##") + "倍"; }
                case "cliptime": { var c = Find(Arg(a, 1)); var pb = c != null ? c.GetComponent<ProtoBody>() : null; if (pb == null || !pb.VerifyOn) return Ng("動きを流していない"); pb.VerifySpeed = 0f; pb.VerifyTime = Num(Arg(a, 2, "0")); return "動きを " + Arg(a, 2) + "秒で止めた"; }
                case "clipinfo": { var c = Find(Arg(a, 1)); var pb = c != null ? c.GetComponent<ProtoBody>() : null; if (pb == null) return Ng("体がない"); return pb.VerifyNow + " " + pb.VerifyTime.ToString("0.00") + "/" + pb.VerifyLength.ToString("0.00") + "秒・速さ " + pb.VerifySpeed.ToString("0.##") + (pb.VerifyOn ? "・流している" : "・ふだん"); }
                case "gest": { var c = Find(Arg(a, 1)); if (c == null) return Ng("その子がいない"); c.LifeGesture(ProtoBody.VerifyFindName(Arg(a, 2)) ?? Arg(a, 2), a.Length > 3 ? Num(a[3]) : 3f); return c.displayName + "：身ぶり " + VerifyNames.Label(Arg(a, 2)); }
                case "say": { var c = Find(Arg(a, 1)); if (c == null) return Ng("その子がいない"); c.ShowBubble(Rest(a, 2), 4f); return c.displayName + "「" + Rest(a, 2) + "」"; }
                case "outfit": { var c = Find(Arg(a, 1)); if (c == null) return Ng("その子がいない"); string o = Cap(Arg(a, 2)); var ob = c.GetComponent<ProtoBody>(); if (o != "Auto" && o != "" && ob != null && ob.OutfitNames().Count > 0 && !ob.HasOutfit(o)) return Ng(c.displayName + "の「" + VerifyNames.Outfit(o) + "」の3Dはまだない"); c.verifyOutfit = o == "Auto" || o == "" ? null : o; return c.displayName + "の服：" + (c.verifyOutfit != null ? VerifyNames.Outfit(c.verifyOutfit) : "ふだんどおり"); }
                case "face": { var c = Find(Arg(a, 1)); if (c == null) return Ng("その子がいない"); string o = Cap(Arg(a, 2)); c.verifyFace = o == "Auto" || o == "" ? null : (o == "Normal" ? "" : o); return c.displayName + "の表情：" + (c.verifyFace != null ? VerifyNames.Face(c.verifyFace) : "ふだんどおり"); }
                case "free": { var c = Find(Arg(a, 1)); if (c == null) return Ng("その子がいない"); c.VerifyFree(); return c.displayName + "を自由にもどした"; }
                case "freeall": { int n = 0; foreach (var c in w.characters) if (c != null && c.VerifyTouched) { c.VerifyFree(); n++; } return n + "人を自由にもどした"; }

                // ---------------- ふだんの動作 ----------------
                case "do":
                {
                    // do 子 動作 [場所の名前・話す相手]
                    var c = Find(Arg(a, 1)); if (c == null) return Ng("その子がいない");
                    string act = Arg(a, 2).ToLowerInvariant();
                    var o = act == "talk" ? Find(Arg(a, 3)) : null;
                    string why = StartAct(w, c, act, Rest(a, 3), o, Keep);
                    return why != null ? Ng(why) : c.displayName + "：" + VerifyNames.Act(act) + (o != null ? "（" + o.displayName + "と）" : "") + (act == "poi" ? "「" + Rest(a, 3) + "」" : "");
                }
                case "pair":
                {
                    var c = Find(Arg(a, 1)); if (c == null) return Ng("その子がいない");
                    string f = null, p = null;
                    foreach (var kv in VerifyNames.Pairs()) if (string.Equals(kv.Key, Arg(a, 2) + "_" + Arg(a, 3), System.StringComparison.OrdinalIgnoreCase)) { var s = kv.Key.Split('_'); f = s[0]; p = s[1]; }
                    if (f == null) return Ng("その二人の動きがない");
                    string why = c.VerifyPair(w.RomanceTarget, f, p, Keep ? 100000f : 12f);
                    return why != null ? Ng(why) : "篤と" + c.displayName + "：" + VerifyNames.PairLabel(f + "_" + p);
                }
                case "pairwalk": { var c = Find(Arg(a, 1)); if (c == null) return Ng("その子がいない"); string why = c.VerifyWalkPair(w.RomanceTarget, Arg(a, 2) == "arm"); return why != null ? Ng(why) : "篤と" + c.displayName + "：" + (Arg(a, 2) == "arm" ? "腕を組んで歩く" : "手をつないで歩く"); }

                // ---------------- できごと・行事・物語 ----------------
                case "life": return Life(w, a);
                case "event": return FireEvent(w, a);
                case "story":
                {
                    if (Arg(a, 1) == "end") { int g = 0; while (Story.IsActive && g++ < 300) Story.Next(w); return "物語の場面を終わりまで進めた"; }
                    var c = Find(Arg(a, 1)); if (c == null) return Ng("その子がいない");
                    var d = StoryText.Get(c.letter);
                    if (d == null) return Ng(c.displayName + "の物語はまだ書かれていない");
                    if (Story.IsActive) return Ng("物語の場面の途中（スペースで進める）");
                    int ep = Mathf.Clamp((int)Num(Arg(a, 2, "1")) - 1, 0, 2);
                    Story.Done[c.letter] = ep;
                    Story.Pending.Add(c.letter);
                    Story.OnTalk(w, c);
                    return Story.ActiveTitle;
                }
                case "dungeon": return Dungeon(w, a);
                case "tournament": Clubs.Tournament(w); return "部の大会を行った";

                // ---------------- 状態 ----------------
                case "need": { var c = Find(Arg(a, 1)); if (c == null) return Ng("その子がいない"); int k = NeedIndex(Arg(a, 2)); if (k < 0) return Ng("その欲求がない"); c.LifeAddNeed(k, Num(Arg(a, 3)) - c.LifeNeed(k)); return c.displayName + "：" + NeedNames[k] + " " + Mathf.RoundToInt(c.LifeNeed(k)); }
                case "state":
                {
                    var c = Find(Arg(a, 1)); if (c == null) return Ng("その子がいない");
                    if (Arg(a, 2) == "clear") { foreach (var d in StatusBook.All) c.SetStage(d.line, 0, true, true); return c.displayName + "：状態を全部消した"; }
                    foreach (var d in StatusBook.All)
                    {
                        if (!string.Equals(d.line.ToString(), Arg(a, 2), System.StringComparison.OrdinalIgnoreCase)) continue;
                        int st = Mathf.Clamp((int)Num(Arg(a, 3, "1")), 0, d.MaxStage);
                        c.SetStage(d.line, st, true);
                        return c.displayName + "：" + (st == 0 ? "［" + d.NameOf(1) + "］を消した" : "［" + d.NameOf(st) + "］");
                    }
                    return Ng("その状態がない");
                }
                case "rel": { var c = Find(Arg(a, 1)); var o = a.Length > 3 ? Find(a[2]) : w.RomanceTarget; if (c == null || o == null || c == o) return Ng("ふたりを選んで"); w.rel.SetRaw(c.id, o.id, Num(a[a.Length - 1])); return c.displayName + "と" + o.displayName + "の好感度 " + Mathf.RoundToInt(w.rel.Get(c.id, o.id)); }
                case "love": { var c = Find(Arg(a, 1)); if (c == null || c.IsTarget) return Ng("ヒロインを選んで"); w.romance.love[c.id] = Mathf.Clamp(Num(Arg(a, 2)), 0f, 100f); return c.displayName + "の篤への気持ち " + Mathf.RoundToInt(w.romance.love[c.id]) + "（" + Romance.StageName(c.LoveStage) + "）"; }
                case "lover": { var c = Find(Arg(a, 1)); if (c == null || c.IsTarget) return Ng("ヒロインを選んで"); bool on = Arg(a, 2, "on") != "off"; w.romance.lover[c.id] = on; if (on) w.romance.love[c.id] = Mathf.Max(80f, w.romance.love[c.id]); return c.displayName + (on ? "を恋人にした" : "の恋人をやめた"); }
                case "wary": { var c = Find(Arg(a, 1)); if (c == null || c.IsTarget || c.IsMob) return Ng("ヒロインを選んで"); w.bond.wary[c.id] = Mathf.Clamp(Num(Arg(a, 2)), 0f, 100f); return c.displayName + "の警戒 " + Mathf.RoundToInt(w.bond.wary[c.id]); }
                case "trust": { var c = Find(Arg(a, 1)); if (c == null || c.IsTarget || c.IsMob) return Ng("ヒロインを選んで"); w.bond.trust[c.id] = Mathf.Clamp(Num(Arg(a, 2)), 0f, 100f); return c.displayName + "の信頼 " + Mathf.RoundToInt(w.bond.trust[c.id]); }
                case "money": if (w.player == null) return Ng("篤がいない"); w.player.money = Mathf.Max(0, (int)Num(Arg(a, 1, "1000"))); return "銀貨 " + w.player.money;

                // ---------------- 場所 ----------------
                case "move":
                {
                    // move 子 区画の名前／move 子 @（カメラの見ている所）／move 子 =記号（その子のそば）
                    var c = Find(Arg(a, 1)); if (c == null) return Ng("その子がいない");
                    string to = Rest(a, 2);
                    Vector3 p, look;
                    if (to == "@")
                    {
                        var rig = Rig(w); if (rig == null) return Ng("カメラがない");
                        int fl = LoungeWorld.FloorOf(rig.pivot.y - 0.5f);
                        p = new Vector3(rig.pivot.x, LoungeWorld.FloorY(fl), rig.pivot.z);
                        look = w.mainCamera.transform.position;
                    }
                    else if (to.StartsWith("="))
                    {
                        var o = Find(to.Substring(1)); if (o == null) return Ng("その子がいない");
                        p = o.transform.position + o.transform.forward * 1.2f; look = o.transform.position;
                    }
                    else
                    {
                        var ar = FindArea(w, to); if (ar == null) return Ng("「" + to + "」という場所がない");
                        p = new Vector3(ar.rect.center.x, LoungeWorld.FloorY(ar.floor), ar.rect.center.y); look = p + Vector3.back;
                    }
                    string why = c.VerifyMoveTo(p, look);
                    if (why != null) return Ng(why);
                    var now = w.AreaAt(c.transform.position);
                    return c.displayName + "を" + (now != null ? "「" + now.name + "」" : "そこ") + "へ移した";
                }
                case "openall": OpenAll(); return "中庭・温室・図書室・工房・天文台を開けた";

                // ---------------- 見る ----------------
                case "cam": return Cam(w, a);
                case "rscale": return ProtoBody.SetRenderScale(Num(Arg(a, 1, "1")));   // 大きく描いて縮める倍率（2026-12-30）
                case "aa": return ProtoBody.SetEdgeSmooth((int)Num(Arg(a, 1, "1")));   // ぎざぎざ消し 0/1（2026-12-30）
                case "skinband":   // 肌の影の赤み 0〜3・強さ 0/1（2027-01-01。ProtoBody.SkinBand.cs）。shots 記号 保存名 ランプ／v 赤 オレンジ 落ちる影のふち 影の奥
                    if (Arg(a, 1) == "shots") return SkinBandShots.Begin(Arg(a, 2, "Y"), Arg(a, 3, "a"), Num(Arg(a, 4, "0")));
                    if (Arg(a, 1) == "v") return ProtoBody.SkinBandValues(Num(Arg(a, 2, "0")), Num(Arg(a, 3, "0")), Num(Arg(a, 4, "0")), Num(Arg(a, 5, "0")));
                    return ProtoBody.SetSkinBand((int)Num(Arg(a, 1, ProtoBody.SkinBandDefault.ToString())), (int)Num(Arg(a, 2, ProtoBody.SkinBandPower.ToString())));
                case "swimgloss": if (a.Length >= 9) return ProtoBody.SwimValues(Num(a[1]), Num(a[2]), Num(a[3]), Num(a[4]), Num(a[5]), Num(a[6]), Num(a[7]), Num(a[8])); return ProtoBody.SetSwimGloss((int)Num(Arg(a, 1, "2")));   // 水着の艶 0〜2（2026-12-30）
                case "sample": return LifeSampler.Switch(Arg(a, 1, "on") != "off");   // いつ・どこで・何の服か（LifeSampler.cs。2027-01-02）
                case "toon": if (Arg(a, 1) == "list") { File.WriteAllText(Path.GetFullPath(Path.Combine(Application.dataPath, "../Logs/塗り分け_一覧.txt")), ProtoBody.ToonPartList(), new UTF8Encoding(false)); return "Logs\\塗り分け_一覧.txt に書いた"; } return ProtoBody.SetToonStyle((int)Num(Arg(a, 1, "0")));   // キャラの塗り方 0〜3（2026-12-30）
                case "wall": w.wallMode = Arg(a, 1) == "all" ? WallMode.All : Arg(a, 1) == "auto" ? WallMode.Auto : WallMode.Low; return "壁：" + w.wallMode;
                case "fog": LoungeWorld.FogEnabled = Arg(a, 1, "off") == "on"; return "視界の制限：" + (LoungeWorld.FogEnabled ? "あり" : "なし");
                case "ui": HideUi = Arg(a, 1, "off") == "off"; return HideUi ? "画面の文字を隠した（F7 で戻る）" : "画面の文字を出した";
                case "shot":
                {
                    string dir = Path.Combine(ProtoPhotoBooth.OutDir, "検証");
                    Directory.CreateDirectory(dir);
                    string name = Rest(a, 1); if (name.Length == 0) { var c = Target; name = c != null ? c.displayName : "写真"; }
                    foreach (var ch in Path.GetInvalidFileNameChars()) name = name.Replace(ch, '_');
                    shotPath = Path.Combine(dir, System.DateTime.Now.ToString("MMdd_HHmmss") + "_" + name + ".png");
                    if (shotStep == 0) shotUiWas = HideUi;
                    shotStep = 1;
                    return "写真：仮モデル\\Unity確認\\検証\\" + Path.GetFileName(shotPath);
                }

                // ---------------- セット・片づけ ----------------
                case "set": return Set(a);
                case "wait": waitReal = Num(Arg(a, 1, "1")); return "待つ " + Arg(a, 1, "1") + "秒";
                case "waitgame": waitGame = w.Now + Num(Arg(a, 1, "10")); return "待つ（ゲームの" + Arg(a, 1, "10") + "分）";
                case "stopset": queue.Clear(); waitReal = 0f; waitGame = -1; return "セットを止めた";
                case "restore": return Restore();
                case "end": return End(w);
                case "status": return Status(w);
                case "list": return WriteList(w);
            }
            return Ng("「" + cmd + "」という命令はない");
        }

        static string Cap(string s) { return string.IsNullOrEmpty(s) ? "" : char.ToUpperInvariant(s[0]) + s.Substring(1).ToLowerInvariant(); }

        // ================= 時間 =================
        static int freshFrames;
        /// <summary>時刻を進める。2時間より長く飛ばしたら、その間の疲れ・空腹・眠気を軽くする（そのままだと、みんな寝に帰ってしまう）。夜中へ飛ばすときはそのまま。</summary>
        static void Jump(LoungeWorld w, double t)
        {
            double d = t - w.gameMinutes;
            w.gameMinutes = t;
            float m = w.MinuteOfDay;
            if (d >= 120 && m >= 5 * 60 && m < 22 * 60) freshFrames = 20;
        }

        static void Fresh(LoungeWorld w)
        {
            foreach (var c in w.residents)
                foreach (int k in new[] { 0, 1, 4 }) { float v = c.LifeNeed(k); if (v > 20f) c.LifeAddNeed(k, 20f - v); }
        }

        static string SetTime(LoungeWorld w, string s)
        {
            double t;
            if (s.StartsWith("+")) t = w.Now + Num(s.Substring(1));      // +10＝10分後
            else
            {
                var p = s.Split(':');
                float m = Num(p[0]) * 60f + (p.Length > 1 ? Num(p[1]) : 0f);
                t = ScheduleMaker.DayStart(w.Day) + m;
                if (t <= w.Now) t += 1440.0;                                // 過ぎていたら次の日（時刻は戻せない）
            }
            Jump(w, t);
            return w.Day + "日目 " + ScheduleMaker.Clock(w.Now) + " にした";
        }

        // ================= 欲求 =================
        public static readonly string[] NeedNames = { "疲れ", "空腹", "退屈", "さみしさ", "眠気", "性欲", "恋心", "勉強", "趣味" };
        static int NeedIndex(string s) { int i = System.Array.IndexOf(NeedNames, s); int k; return i >= 0 ? i : (int.TryParse(s, out k) && k >= 0 && k < NeedNames.Length ? k : -1); }

        static string ToLounge(LoungeWorld w, SimCharacter c)
        {
            var ar = FindArea(w, "談話室");
            return ar == null ? "談話室がない" : c.VerifyMoveTo(new Vector3(ar.rect.center.x, LoungeWorld.FloorY(ar.floor), ar.rect.center.y), Vector3.zero);
        }

        /// <summary>ふだんの動作を始める。歩いて行けない所にいて始められないときは、談話室に移してもう一度。</summary>
        static string StartAct(LoungeWorld w, SimCharacter c, string act, string arg, SimCharacter o, bool keep)
        {
            string why = c.VerifyDo(act, arg, o, Warp, keep);
            if (why == null || !Warp || c.VerifyBusy != null || act == "talk") return why;
            string y = ToLounge(w, c);
            return y != null ? why : c.VerifyDo(act, arg, o, Warp, keep);
        }

        static void OpenAll() { foreach (var g in PlaceGates.All) if (!Loop.OpenedPlaces.Contains(g.place)) Loop.OpenedPlaces.Add(g.place); }

        // ================= 生活のできごと =================
        static string Life(LoungeWorld w, string[] a)
        {
            var d = LifeEventDirector.Instance;
            if (d == null) return Ng("できごとの仕組みがない");
            string id = Arg(a, 1);
            if (id == "end") { int n = d.runs.Count; foreach (var r in d.runs) r.until = w.Now; return n + "件を終わらせる"; }
            if (id == "clear") { d.Command(new[] { "life", "clear" }); return "できごとを全部止めた"; }
            var g = LifeBook.Events.FindAll(x => x.enabled && string.Equals(x.id, id, System.StringComparison.OrdinalIgnoreCase));
            if (g.Count == 0) return Ng("「" + id + "」というできごとがない");
            var def = g[0];
            SimCharacter mn = Arg(a, 2) == "-" ? null : Find(Arg(a, 2)), pt = Arg(a, 3) == "-" ? null : Find(Arg(a, 3));
            if (mn != null && mn.IsTarget) mn = null;        // 主役はヒロイン
            if (def.partnerKind == "なし") pt = null;
            else if (def.partnerKind == "篤") pt = w.RomanceTarget;
            else if (def.partnerKind == "寮生" && pt != null && pt.IsTarget) pt = null;
            if (pt == mn) pt = null;
            bool second = Arg(a, a.Length - 1) == "#2";      // お風呂に入るのを待ってからの2回目
            if (IgnoreCond && !second)
            {
                // 要る物をそろえる：場所を開け、関わる子を立たせる（寝ている・風邪・入浴中が要るできごとは、その状態にする）
                OpenAll();
                if (pt == null && def.partnerKind != "なし" && (def.partnerCond.WantsSleeping || def.partnerCond.WantsBathing))
                {
                    var l = w.residents.FindAll(c => c != mn && !c.IsTarget && !c.IsMob && c.Present && c.VerifyBusy == null && !c.VerifyTouched && c.room != null);
                    if (l.Count > 0) pt = l[Random.Range(0, l.Count)];
                }
                bool wait = false;
                string y = Prepare(def, mn, def.mainCond, ref wait) ?? Prepare(def, pt, def.partnerCond, ref wait);
                if (y != null) return Ng(y);
                if (wait)
                {
                    queue.Insert(0, "life " + id + " " + (mn != null ? mn.letter : "-") + " " + (pt != null ? pt.letter : "-") + " #2");
                    waitReal = 4f;
                    return "「" + def.name + "」：お風呂に入ってから始める（少し待つ）";
                }
            }
            else if (!IgnoreCond) { if (mn != null && mn.VerifyTouched) mn.VerifyFree(); if (pt != null && pt.VerifyTouched) pt.VerifyFree(); }
            if (IgnoreCond && (Warp || pt == null || mn == null || def.place == "その場")) BringTogether(w, def, mn, pt);
            if (d.runs.Count >= LifeEventDirector.MaxRuns) d.Command(new[] { "life", "clear" });
            string why;
            if (!d.TryStart(g, mn, pt, true, null, out why, IgnoreCond)) return Ng("始まらない（" + why + "）");
            var run = d.runs[d.runs.Count - 1];
            if (Warp) { run.main.VerifyWarpLife(); if (run.partner != null) run.partner.VerifyWarpLife(); foreach (var x in run.extras) x.VerifyWarpLife(); }
            return "「" + run.def.name + "」（" + run.Names + "・" + (run.area != null ? run.area.name : "?") + "）";
        }

        static bool Resting(SimCharacter c) { return c != null && (c.state == SimCharacter.State.Sleeping || c.state == SimCharacter.State.Bathing); }

        /// <summary>できごとに関わる子を、その場所へ先に移す（寝ている子・入浴中の子はそのままで、ほかの子がそばへ行く）。</summary>
        static void BringTogether(LoungeWorld w, LifeEventDef def, SimCharacter mn, SimCharacter pt)
        {
            SimCharacter stay = Resting(pt) ? pt : (Resting(mn) ? mn : null);
            if (stay != null)
            {
                var o = stay == pt ? mn : pt;
                if (o != null && !Resting(o)) o.VerifyMoveTo(w.LifeNear(stay.transform.position, 1.2f), stay.transform.position);
                return;
            }
            AreaInfo area = null;
            switch (def.place)
            {
                case "その場": case "篤のいる所": break;
                case "主役の部屋": if (mn != null) area = w.LifeRoomArea(mn); break;
                case "相手の部屋": if (pt != null) area = w.LifeRoomArea(pt); break;
                case "篤の部屋": area = w.LifeRoomArea(w.RomanceTarget); break;
                default:
                    var l = w.LifeRoleAreas(def.place, true);
                    if (l.Count == 0) return;
                    var from = mn ?? pt;
                    if (from != null) { Vector3 fp = from.transform.position; l.Sort((a, b) => AreaDist(a, fp).CompareTo(AreaDist(b, fp))); }
                    area = l[0];
                    break;
            }
            if (area != null)
            {
                Vector3 p = w.RandomPointIn(area);
                if (mn != null) mn.VerifyMoveTo(p, p + Vector3.back);
                if (pt != null) pt.VerifyMoveTo(w.LifeNear(p, 1.1f), p);
            }
            else if (mn != null && pt != null)
            {
                if (def.place == "篤のいる所" && !pt.IsTarget) { var fc = w.RomanceTarget; if (fc != null) { mn.VerifyMoveTo(w.LifeNear(fc.transform.position, 1.2f), fc.transform.position); pt.VerifyMoveTo(w.LifeNear(fc.transform.position, 1.2f), fc.transform.position); } }
                else pt.VerifyMoveTo(w.LifeNear(mn.transform.position, 1.1f), mn.transform.position);
            }
        }

        static float AreaDist(AreaInfo a, Vector3 p) { return (new Vector3(a.rect.center.x, LoungeWorld.FloorY(a.floor), a.rect.center.y) - p).sqrMagnitude; }

        static string Prepare(LifeEventDef def, SimCharacter c, LifeCond cond, ref bool wait)
        {
            if (c == null) return null;
            if (!c.IsTarget && cond.WantsSleeping)
            {
                if (c.state == SimCharacter.State.Sleeping && !c.VerifyTouched) return null;
                return StartAct(W, c, def.kind == "体調" ? "sick" : "bed", "", null, false);
            }
            if (!c.IsTarget && cond.WantsBathing)
            {
                if (c.state == SimCharacter.State.Bathing && !c.VerifyTouched) return null;
                wait = true;
                return StartAct(W, c, "bath", "", null, false);
            }
            return c.VerifyReset();
        }

        // ================= 行事 =================
        static string FireEvent(LoungeWorld w, string[] a)
        {
            var ed = w.GetComponent<EventDirector>(); var ye = w.GetComponent<YearEvents>();
            string key = Arg(a, 1).ToLowerInvariant();
            if (key == "end")
            {
                int n = 0; foreach (var g in w.gatherings) if (g.Active(w.Now)) { g.end = w.Now; n++; }
                w.blackoutUntil = System.Math.Min(w.blackoutUntil, w.Now); w.snackBonusUntil = System.Math.Min(w.snackBonusUntil, w.Now);
                return n + "件の行事を終わらせた";
            }
            foreach (var g in w.gatherings) if (g.Active(w.Now) && (g.key == key || g.key == "year_" + key)) g.end = w.Now;   // 同じ行事が続いていたら、そちらは終わり
            Gathering made = null; string why;
            YearEvent y = YearEvents.All.Find(x => string.Equals(x.key, key, System.StringComparison.OrdinalIgnoreCase));
            string name;
            if (y != null) { why = ye.VerifyFire(y, out made); name = y.name; }
            else if (key == "thunder" || key == "cold") { why = ye.VerifyWeatherEvent(key); name = VerifyNames.Event(key); }
            else { why = ed.VerifyFire(key, Find(Arg(a, 2)), out made); name = VerifyNames.Event(key); }
            if (why != null) return Ng(why);
            lastVenue = made != null ? made.area : null;
            int joined = 0;
            if (made != null && GatherNow) foreach (var c in w.residents) if (c.VerifyJoin(made, Warp, Keep) || (Warp && !c.VerifyTouched && c.VerifyBusy == null && ToLounge(w, c) == null && c.VerifyJoin(made, Warp, Keep))) joined++;
            return "「" + name + "」を起こした" + (made != null ? "（会場：" + made.area + (joined > 0 ? "・" + joined + "人" : "") + "）" : "");
        }

        static string Dungeon(LoungeWorld w, string[] a)
        {
            var dd = DungeonDirector.Instance;
            if (dd == null) return Ng("ダンジョンの仕組みがない");
            bool tr = Arg(a, 1) == "training";
            float m = w.MinuteOfDay;
            if (m < 8 * 60 || m > 16 * 60 + 30) SetTime(w, "9:00");
            var f = w.RomanceTarget;
            string why = f.VerifyReset(); if (why != null) return Ng(why);
            dd.fPicks.Clear();
            for (int i = tr ? 2 : 1; i < a.Length; i++) { var c = Find(a[i]); if (c == null || c.IsTarget || dd.fPicks.Contains(c)) continue; if (c.VerifyReset() == null) { c.tired = 0f; dd.fPicks.Add(c); } }
            if (!tr) DungeonDirector.TrainingDone = true;
            dd.StartF(tr);
            return dd.FRun != null ? (tr ? "事前研修" : "ダンジョン実習") + "に出発（" + dd.FRun.MemberNames() + "）" : Ng("出発できなかった");
        }

        // ================= 場所 =================
        public static AreaInfo FindArea(LoungeWorld w, string n)
        {
            if (string.IsNullOrEmpty(n)) return null;
            int ix;
            if (n[0] == '#' && int.TryParse(n.Substring(1), out ix) && ix >= 0 && ix < w.areaList.Count) return w.areaList[ix];   // #番号（同じ名前の場所が2つあるとき）
            foreach (var ar in w.areaList) if (ar.name == n) return ar;
            foreach (var ar in w.areaList) if (ar.name.IndexOf(n, System.StringComparison.OrdinalIgnoreCase) >= 0) return ar;
            return null;
        }

        /// <summary>パネルで何かを起こしたあと、カメラがそこを見に行く（SimHud.Verify.cs から）。</summary>
        public static void LookAfter(string cmd)
        {
            var w = W; if (!Look || w == null) return;
            var a = cmd.Split(' ');
            SimCharacter c = null;
            switch (a[0])
            {
                case "do": case "clip": case "pose": case "pair": case "pairwalk": case "move": c = Find(Arg(a, 1)); break;
                case "life":
                    var d = LifeEventDirector.Instance;
                    if (Arg(a, 1) != "end" && Arg(a, 1) != "clear" && d != null && d.runs.Count > 0) c = d.runs[d.runs.Count - 1].main;
                    break;
                case "event": if (Arg(a, 1) != "end" && lastVenue != null) Cam(w, new[] { "cam", "area", lastVenue }); return;
            }
            if (c == null || (camPreset != null && camWho == c)) return;
            Cam(w, new[] { "cam", camPreset ?? "diag", c.letter });
        }

        // ================= カメラ =================
        class View { public string name; public float yaw, pitch, dist, fov; public int focus; }   // focus 0＝体 1＝顔 2＝胸 3＝足もと
        static readonly Dictionary<string, View> Views = new Dictionary<string, View>
        {
            { "front", new View { name = "全身・前", yaw = 180f, pitch = 6f, dist = 4.2f, fov = 32f } },
            { "diag", new View { name = "全身・ななめ", yaw = 215f, pitch = 10f, dist = 4.2f, fov = 32f } },
            { "side", new View { name = "全身・横", yaw = 90f, pitch = 6f, dist = 4.2f, fov = 32f } },
            { "back", new View { name = "全身・後ろ", yaw = 0f, pitch = 6f, dist = 4.2f, fov = 32f } },
            { "face", new View { name = "顔", yaw = 180f, pitch = 2f, dist = 2f, fov = 17f, focus = 1 } },
            { "facediag", new View { name = "顔・ななめ", yaw = 215f, pitch = 4f, dist = 2f, fov = 17f, focus = 1 } },
            { "bust", new View { name = "上半身", yaw = 195f, pitch = 4f, dist = 2.6f, fov = 22f, focus = 2 } },
            { "feet", new View { name = "足もと", yaw = 120f, pitch = 8f, dist = 2.4f, fov = 20f, focus = 3 } },
            { "top", new View { name = "上から", yaw = 180f, pitch = 60f, dist = 9f, fov = 40f } },
        };
        public static IEnumerable<KeyValuePair<string, string>> ViewNames { get { foreach (var kv in Views) yield return new KeyValuePair<string, string>(kv.Key, kv.Value.name); } }

        static CameraRig Rig(LoungeWorld w) { return w.mainCamera != null ? w.mainCamera.GetComponent<CameraRig>() : null; }

        static string Cam(LoungeWorld w, string[] a)
        {
            var rig = Rig(w); if (rig == null) return Ng("カメラがない");
            string k = Arg(a, 1).ToLowerInvariant();
            if (k == "off") { CamOff(w); rig.follow = null; return "カメラをふだんどおりにした"; }
            if (k == "area")
            {
                var ar = FindArea(w, Rest(a, 2)); if (ar == null) return Ng("その場所がない");
                CamOff(w);
                rig.follow = null;
                rig.pivot = new Vector3(ar.rect.center.x, LoungeWorld.FloorY(ar.floor) + 0.8f, ar.rect.center.y);
                rig.distance = Mathf.Clamp(Mathf.Max(ar.rect.width, ar.rect.height) * 1.15f, 6f, 40f);
                rig.pitch = 52f;
                w.wallMode = WallMode.Low;
                return "「" + ar.name + "」を見る";
            }
            View v;
            if (!Views.TryGetValue(k, out v)) return Ng("その見方がない");
            var c = a.Length > 2 ? Find(a[2]) : Target;
            if (c == null) return Ng("対象の子がいない");
            if (camPoint == null) camPoint = new GameObject("VerifyCamPoint").transform;
            camPreset = k; camWho = c;
            PickCamYaw(w);
            camPrev = c.transform.position; camPick = false;
            PlaceCamPoint();
            rig.follow = camPoint;
            rig.pivot = camPoint.position + Vector3.up;
            rig.yaw = camYaw; rig.pitch = camLow ? v.pitch : Mathf.Max(v.pitch, v.focus == 0 ? 32f : 14f); rig.distance = v.dist;
            w.mainCamera.fieldOfView = v.fov;
            w.mainCamera.nearClipPlane = 0.05f;
            w.wallMode = WallMode.Low;
            return c.displayName + "を見る（" + v.name + "）";
        }

        static bool camLow = true;
        static readonly float[] CamTry = { 35f, -35f, 60f, -60f, 15f, -15f, 90f, -90f, 125f, -125f, 180f };
        /// <summary>ななめ・上半身は、間に壁や家具のない向きを選ぶ（前寄りを先に）。前・横・後ろ・顔は決まった向きのまま。どこもふさがっていれば、高めから見る。</summary>
        static void PickCamYaw(LoungeWorld w)
        {
            var v = Views[camPreset];
            float body = camWho.transform.eulerAngles.y;
            camOff = v.yaw; camLow = true;
            if (camPreset == "diag" || camPreset == "bust" || camPreset == "facediag")
            {
                float best = -1f;
                foreach (var o in CamTry)
                {
                    float open = CamOpen(w, body + 180f + o, v.dist);
                    if (open > best + 0.01f) { best = open; camOff = 180f + o; }
                    if (best >= 1f) break;
                }
                camLow = best >= 1f;
            }
            else if (camPreset != "top") camLow = CamOpen(w, body + v.yaw, v.dist) >= 0.7f;
            camYaw = body + camOff;
        }

        /// <summary>その向きに、カメラまでの床がどれだけ空いているか（0〜1）。</summary>
        static float CamOpen(LoungeWorld w, float yaw, float dist)
        {
            Vector3 p = camWho.transform.position, dir = Quaternion.Euler(0f, yaw, 0f) * Vector3.back;
            var nav = w.NavAt(p);
            int n = 0, ok = 0;
            for (float d = 0.7f; d <= dist + 0.3f; d += 0.25f) { n++; if (nav.IsFree(p + dir * d)) ok++; }
            return ok / (float)n;
        }

        static void CamOff(LoungeWorld w)
        {
            if (camPreset == null) return;
            camPreset = null; camWho = null;
            if (w.mainCamera != null) { w.mainCamera.fieldOfView = 50f; w.mainCamera.nearClipPlane = 0.1f; }
        }

        static void PlaceCamPoint()
        {
            var v = Views[camPreset];
            var pb = camWho.GetComponent<ProtoBody>();
            Vector3 p = camWho.transform.position + Vector3.up * 0.85f;
            if (pb != null)
            {
                Transform hp = pb.Bone("Hips"), ch = pb.Bone("Spine2") ?? pb.Bone("Spine1");
                if (v.focus == 1) p = pb.HeadPos;
                else if (v.focus == 2 && ch != null) p = ch.position + Vector3.up * 0.05f;
                else if (v.focus == 3) p = (hp != null ? new Vector3(hp.position.x, camWho.transform.position.y, hp.position.z) : camWho.transform.position) + Vector3.up * 0.3f;
                else if (hp != null) p = hp.position + Vector3.up * (hp.position.y - camWho.transform.position.y > 0.6f ? -0.05f : 0.2f);
            }
            // 検証パネルが左を隠している分だけ、右へずらして見せる
            var cam = W.mainCamera; var hud = SimHud.Instance;
            float cover = hud != null && !HideUi ? hud.VerifyCover : 0f;
            var rg = Rig(W);
            if (cover > 0f && rg != null) p -= Quaternion.Euler(0f, rg.yaw, 0f) * Vector3.right * (rg.distance * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * cam.aspect * cover);
            if (!Mathf.Approximately(cover, camCover)) { camCover = cover; if (rg != null) rg.pivot = p; }
            camPoint.position = p - Vector3.up;   // CameraRig は follow の1m上を見る
        }

        // ================= 検証セット =================
        public static string SetDir { get { return Path.GetFullPath(Path.Combine(Application.dataPath, "../検証セット")); } }

        /// <summary>セットの一覧（ファイル名・1行目の # の説明）。</summary>
        public static List<KeyValuePair<string, string>> Sets()
        {
            var l = new List<KeyValuePair<string, string>>();
            if (!Directory.Exists(SetDir)) return l;
            var files = Directory.GetFiles(SetDir, "*.txt");
            System.Array.Sort(files, System.StringComparer.Ordinal);
            foreach (var f in files)
            {
                string d = "";
                foreach (var ln in File.ReadAllLines(f, Encoding.UTF8)) if (ln.StartsWith("#")) { d = ln.Substring(1).Trim(); break; }
                l.Add(new KeyValuePair<string, string>(Path.GetFileNameWithoutExtension(f), d));
            }
            return l;
        }

        static string Set(string[] a)
        {
            string sub = Arg(a, 1).ToLowerInvariant();
            if (sub == "record") { Recording = new List<string>(); return "記録を始めた（これからしたことを覚える）"; }
            if (sub == "cancel") { Recording = null; return "記録をやめた"; }
            if (sub == "save")
            {
                if (Recording == null || Recording.Count == 0) { Recording = null; return Ng("記録がない"); }
                Directory.CreateDirectory(SetDir);
                string name = Rest(a, 2); if (name.Length == 0) name = "自作_" + System.DateTime.Now.ToString("MMdd_HHmmss");
                var lines = new List<string> { "# 記録した手順（" + System.DateTime.Now.ToString("yyyy-MM-dd HH:mm") + "）" };
                lines.AddRange(Recording);
                File.WriteAllLines(Path.Combine(SetDir, name + ".txt"), lines.ToArray(), new UTF8Encoding(false));
                int n = Recording.Count; Recording = null;
                return "「" + name + "」に" + n + "件の手順を残した";
            }
            if (sub == "run")
            {
                string name = Rest(a, 2);
                foreach (var kv in Sets())
                {
                    if (!string.Equals(kv.Key, name, System.StringComparison.OrdinalIgnoreCase)) continue;
                    queue.Clear(); waitReal = 0f; waitGame = -1;
                    foreach (var ln in File.ReadAllLines(Path.Combine(SetDir, kv.Key + ".txt"), Encoding.UTF8)) { var t = ln.Trim(); if (t.Length > 0 && !t.StartsWith("#")) queue.Add(t); }
                    return "セット「" + kv.Key + "」を始めた（" + queue.Count + "手順）";
                }
                return Ng("セット「" + name + "」がない");
            }
            return Ng("set run 名前／record／save 名前／cancel");
        }

        // ================= 片づけ =================
        static string Restore()
        {
            if (!Active || string.IsNullOrEmpty(backup)) return Ng("検証中ではない");
            var d = JsonUtility.FromJson<SaveData>(backup);
            LoungeWorld.Instance.SetUserSpeed(1f);
            Time.captureDeltaTime = 0f;
            SaveSystem.LoadData(d);      // 寮を作り直す（OnLoad で検証中も終わる）
            return "検証の前（" + backupWhen + "）に戻した";
        }

        /// <summary>戻さずに、今の状態のまま検証を終える（セーブがまた始まる）。</summary>
        static string End(LoungeWorld w)
        {
            foreach (var c in w.characters) if (c != null && c.VerifyTouched) c.VerifyFree();
            CamOff(w);
            bool was = Active;
            Clear();
            backup = null;
            if (was) w.Log("（検証を終えた。ここからはまたセーブされる）");
            return "検証を終えた。今の状態のまま続ける（セーブもまた始まる）";
        }

        // ================= 毎コマ（SimHud.Verify.cs から。止めていても動く） =================
        public static void Tick(LoungeWorld w)
        {
            // コマ送り
            if (stepFrames > 0 && --stepFrames == 0) { w.SetUserSpeed(stepSpeedWas); Time.captureDeltaTime = 0f; }
            foreach (var c in w.characters)
            {
                if (c == null) continue;
                c.VerifyTick(Time.deltaTime);
                if (c.verifyHeld) { var pb = c.GetComponent<ProtoBody>(); if (pb != null) pb.VerifyTick(c); }
            }
            if (freshFrames > 0) { freshFrames--; Fresh(w); }
            // カメラ
            if (camPreset != null)
            {
                var rig = Rig(w);
                if (camWho == null || rig == null || rig.follow != camPoint) CamOff(w);
                else
                {
                    PlaceCamPoint();
                    // すぐ移ったとき（歩く所を飛ばしたとき）は、着いてから見る向きを選び直す
                    Vector3 cp = camWho.transform.position;
                    if ((cp - camPrev).sqrMagnitude > 1f) camPick = true;
                    camPrev = cp;
                    if (camPick && camWho.state != SimCharacter.State.Walking) { camPick = false; PickCamYaw(w); rig.yaw = camYaw; var cv = Views[camPreset]; rig.pitch = camLow ? cv.pitch : Mathf.Max(cv.pitch, cv.focus == 0 ? 32f : 14f); }
                    if (CamTurn) rig.yaw = camWho.transform.eulerAngles.y + camOff;
                }
            }
            // 写真：文字を隠して1コマ待ってから撮る
            if (shotStep > 0)
            {
                if (shotStep == 1) { HideUi = true; shotStep = 2; shotWait = 6; }
                else if (shotStep == 2 && --shotWait > 0) { }   // 文字が消えて、カメラの真ん中が戻るのを待つ
                else if (shotStep == 2) { ScreenCapture.CaptureScreenshot(shotPath); shotStep = 3; }
                else if (++shotStep > 5) { HideUi = shotUiWas; shotStep = 0; }
            }
            // セット
            if (waitReal > 0f) { waitReal -= Time.unscaledDeltaTime; return; }
            if (waitGame >= 0) { if (w.Now < waitGame) return; waitGame = -1; }
            if (queue.Count > 0 && stepFrames <= 0 && shotStep == 0)
            {
                string ln = queue[0]; queue.RemoveAt(0);
                fromQueue = true;
                string r = Run(ln);
                fromQueue = false;
                if ((ln.StartsWith("time ") || ln.StartsWith("day ")) && waitReal < 1.5f) waitReal = 1.5f;   // 時間を飛ばしたあとの、みんなの予定の組み直しを待つ
                if (r.StartsWith("×")) { w.Log("（検証セット：「" + ln + "」" + r.Substring(1) + "）"); }
            }
        }

        // ================= 一覧・ようす =================
        static string Status(LoungeWorld w)
        {
            var sb = new StringBuilder();
            sb.Append(Active ? "検証中（控え " + backupWhen + "）" : "ふだん").Append("・").Append(w.Day).Append("日目 ").Append(ScheduleMaker.Clock(w.Now)).Append("・").Append(Calendar.WeatherName(Calendar.WeatherOf(w.Day))).Append("・").Append(w.userSpeed.ToString("0.##")).Append("倍");
            foreach (var c in w.residents) if (c != null && (c.VerifyTouched || c.letter == TargetLetter || c.letter == OtherLetter)) sb.Append("\n  ").Append(c.VerifyText());
            foreach (var g in w.gatherings) if (g.Active(w.Now)) { int at = 0; foreach (var c in g.members) if (c.state == SimCharacter.State.Sitting || c.state == SimCharacter.State.Activity) at++; sb.Append("\n  行事 ").Append(g.key).Append("（").Append(g.area).Append("）加わった ").Append(g.members.Count).Append("人・着いた ").Append(at).Append("人"); }
            var d = LifeEventDirector.Instance;
            if (d != null) foreach (var r in d.runs) sb.Append("\n  できごと ").Append(r.def.id).Append("（").Append(r.Names).Append("）").Append(r.phase);
            return sb.ToString();
        }

        /// <summary>使える名前の一覧を Logs\検証_一覧.txt に書く。</summary>
        static string WriteList(LoungeWorld w)
        {
            var sb = new StringBuilder();
            sb.AppendLine("■ 子（記号 名前 部屋 今）");
            foreach (var c in w.residents) sb.AppendLine(c.letter + " " + c.displayName + "｜" + (c.room != null ? c.room.AreaName : "部屋なし") + "｜" + c.VerifyText());
            sb.AppendLine("■ 動き");
            foreach (var n in ProtoBody.VerifyClipNames()) { var cl = ProtoBody.FindClip(n); sb.AppendLine(n + "｜" + VerifyNames.Label(n) + "｜" + VerifyNames.CategoryOf(n) + "｜" + cl.length.ToString("0.00") + "秒" + (cl.isLooping ? "・くり返し" : "")); }
            sb.AppendLine("■ 二人の動き"); foreach (var kv in VerifyNames.Pairs()) sb.AppendLine(kv.Key + "｜" + kv.Value);
            sb.AppendLine("■ 場所の動作（do 子 poi 名前）"); foreach (var s in PoiLabels(w)) sb.AppendLine(s);
            sb.AppendLine("■ 区画"); foreach (var ar in w.areaList) sb.AppendLine(ar.name + "｜" + (ar.floor + 1) + "階｜" + ar.rect);
            sb.AppendLine("■ 生活のできごと"); foreach (var e in LifeBook.Events) if (e.enabled) sb.AppendLine(e.id + "｜" + e.kind + "｜" + e.name + "｜" + e.place + "｜相手 " + e.partnerKind);
            sb.AppendLine("■ 行事"); foreach (var y in YearEvents.All) sb.AppendLine(y.key + "｜" + y.name);
            string p = Path.GetFullPath(Path.Combine(Application.dataPath, "../Logs/検証_一覧.txt"));
            File.WriteAllText(p, sb.ToString(), new UTF8Encoding(false));
            return "一覧：" + p;
        }

        static List<string> poiCache; static LoungeWorld poiCacheOf;
        /// <summary>場所の動作の名前（同じ名前は1つに。個室の机などは入れない）。</summary>
        public static List<string> PoiLabels(LoungeWorld w)
        {
            if (poiCache != null && poiCacheOf == w) return poiCache;
            var l = new List<string>();
            foreach (var p in w.pois) if (!string.IsNullOrEmpty(p.label) && p.owner < 0 && !p.counter && !p.snack && !p.dynamicSpot && !l.Contains(p.label)) l.Add(p.label);
            l.Sort(System.StringComparer.Ordinal);
            poiCache = l; poiCacheOf = w;
            return l;
        }
    }

    public partial class SimCharacter
    {
        /// <summary>生活のできごと：場所まで歩くのを待たずに着く。</summary>
        public void VerifyWarpLife() { if (state == State.Walking) verifyWarp = true; }
    }
}

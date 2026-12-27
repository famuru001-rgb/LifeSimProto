using System.Collections.Generic;
using UnityEngine;

namespace LifeSimProto
{
    /// <summary>検証パネル（F7）で使う、動き・動作などの日本語の名前と分類（2026-12-27 本体）。ここに無い動きも「そのほか」に元の名前で出る。</summary>
    public static class VerifyNames
    {
        public static readonly string[] Categories = { "立つ・待つ", "歩く", "座る・寝る", "話す・聞く", "気持ち", "あいさつ", "暮らし", "食べる・学ぶ", "魔法・剣・遊び", "体を動かす", "そのほか" };

        // 動きの名前（始まり）→ 分類・日本語。長い名前を先に見る
        static readonly Dictionary<string, KeyValuePair<int, string>> Book = new Dictionary<string, KeyValuePair<int, string>>();
        static void A(int cat, params string[] kv) { for (int i = 0; i + 1 < kv.Length; i += 2) Book[kv[i]] = new KeyValuePair<int, string>(cat, kv[i + 1]); }

        static readonly Dictionary<string, string> Styles = new Dictionary<string, string>
        {
            { "normal", "ふつう" }, { "feminine", "女らしい" }, { "happy", "うれしい" }, { "sad", "悲しい" }, { "angry", "怒っている" }, { "proud", "得意げ" }, { "notconfident", "自信なさげ" },
            { "masculinity", "男らしい" }, { "childish", "無邪気" }, { "old", "お年寄り" }, { "tired", "疲れた" }, { "active", "元気" }, { "musical", "音楽にのって" }, { "giant", "大きな人" }, { "chimpira", "いばった" },
        };

        static VerifyNames()
        {
            A(0, "Idle", "ふつうに立つ", "R_RegularLight", "立つ（軽く）", "R_RegularMedium", "立つ（ふつう）", "R_RegularHeavyCHECK", "立つ（重く・要確認）", "R_Light", "立つ（軽く2）", "R_Medium", "立つ（ふつう2）", "R_HeadTilts", "首をかしげる",
                "R_FootTapping", "足でとんとん待つ", "R_Flirty", "気を引く", "SadIdle", "沈んで立つ", "M_SadIdle", "沈んで立つ（別）", "HY_Sad", "しょんぼり", "M_Disappointed", "がっかり", "M_Rejected", "ふられて落ちこむ", "M_LookAround", "見まわす", "HY_Gaze", "ながめる");
            A(1, "Walk", "歩く（はじめの動き）", "M_Walking", "別の歩き（ふつう）", "M_FemaleWalk", "別の歩き（女らしい）", "M_CatwalkWalking", "モデル歩き2", "M_CatwalkWalk", "モデル歩き", "M_SadWalk", "とぼとぼ歩く", "L_HandWalk_Walk", "手をつないで歩く", "L_ArmWalk_Walk", "腕を組んで歩く", "L_CarryBox_Walk", "荷物を持って歩く", "L_PrincessCarry_Walk", "お姫さまだっこで歩く");
            A(2, "Sit", "椅子に座る（はじめの形）", "Sit_Closed", "椅子・ひざを閉じる", "Sit_Normal", "椅子・ふつう", "Sit_Open", "椅子・ひらく", "SitFloor", "床・正座", "SitFloor_Yoko", "床・横座り", "SitFloor_Girl", "床・女の子座り", "SitFloor_Agura", "床・あぐら", "SitFloor_HY1", "床・正座（案1）", "SitFloor_HY2", "床・正座（案2）", "SitFloor_Hand", "床・正座（手づけ）",
                "Lie", "あおむけに寝る", "Soak", "湯につかる", "L_BedLie_LieDown", "ベッドに横になる", "L_BedLie_GetUp", "ベッドから起きる", "L_BedLie_Roll", "寝返り", "L_BathInOut_In", "湯船に入る", "L_BathInOut_Out", "湯船から出る");
            A(3, "Talk", "話す", "HY_Talk", "話す（HY）", "M_TalkingAtWatercooler", "立ち話", "M_Talking", "話す（M）", "M_TellingASecret", "ないしょ話", "HY_Listen", "聞く", "SitTalk", "座って話す", "M_SittingTalking", "座って話す（別）", "Nod", "うなずく", "HY_Nod", "うなずく（HY）", "M_Acknowledging", "うん、とうなずく", "HeadShake", "首をふる", "HY_HeadShake", "首をふる（HY）", "M_No", "いいえ", "M_ShakingHeadNo", "首をふる（M）", "M_AnnoyedHeadShake", "いらいらして首をふる", "M_ThoughtfulHeadShake", "考えて首をふる");
            A(4, "Joy", "喜ぶ", "Surprised", "驚く", "Surprised2", "驚く2", "HY_Surprised", "驚く（HY）", "M_Surprised", "驚く（M）", "M_Reacting", "びくっとする", "R_DoubleTakes", "二度見する", "M_SittingDisbelief", "座って驚く", "Troubled", "困る", "HY_Troubled", "困る（HY）", "Shy", "照れる", "HY_Shy", "照れる（HY）", "M_Bashful", "はにかむ",
                "Angry", "怒る", "M_AngryGesture", "怒る・身ぶり", "M_AngryPoint", "怒って指さす", "M_Angry", "怒る（M）", "HY_Annoyed", "むっとする", "M_StandingArguing", "言いあう", "M_SittingAngry", "座って怒る", "Cry", "泣く", "M_Crying", "泣く（M）", "Thanks", "お礼を言う", "M_Thankful", "感謝する", "Think", "考える", "M_Thinking", "考える（M）",
                "R_Laughs", "笑う", "R_Shrugging", "肩をすくめる", "R_FacePalms", "頭を抱える", "R_ClapSlowClap", "拍手", "R_FistPumps", "ガッツポーズ", "R_HappyDance", "うれしくて踊る", "N_Victory", "勝った！", "N_ListenNoise", "物音に耳をすます", "N_HitReact", "ぶつけられる");
            A(5, "Wave", "手を振る");
            foreach (var kv in Styles) { A(5, "BN_bow_" + kv.Key, "おじぎ（" + kv.Value + "）", "BN_bye_" + kv.Key, "手を振る（" + kv.Value + "）"); A(1, "BN_walk_" + kv.Key, "歩く（" + kv.Value + "）"); }
            A(6, "HY_Wash", "洗い物", "HY_Serve", "料理を配る", "HY_Cook", "料理する", "R_ChefCooking", "料理する（コック）", "HY_StirPot", "鍋をかきまぜる", "HY_WarmHands", "暖炉で手をあたためる", "N_LaundryWash", "洗濯する", "N_LaundryHang", "洗濯物を干す", "N_LaundryFold", "洗濯物をたたむ", "N_Iron", "アイロンがけ", "N_BrushTeeth", "歯みがき", "N_WashFace", "顔を洗う", "N_Shower", "シャワー", "N_WakeStretch", "のびをする",
                "N_Knock", "戸をたたく", "N_GiveItem", "物を渡す", "L_Sweep_Sweep", "ほうきではく", "L_Sweep_Wipe", "ふき掃除", "L_CarryBox_Hold", "荷物を持つ", "L_DropPick_Drop", "荷物を落とす", "L_DropPick_Pick", "落とし物を拾う", "L_Knit_Knit", "編み物（座って）", "L_Polish_Polish", "宝物をみがく（座って）", "L_Polish_Admire", "宝物をながめる（座って）", "L_Shiver_Shiver", "寒くてふるえる", "L_Shiver_Wring", "ぬれた服をしぼる",
                "HY_Herbs", "薬草の手入れ", "M_watering", "水やり", "M_pullplant", "草を抜く", "M_plantaplant", "苗を植える", "M_pickfruit", "実をつむ", "M_digandplantseeds", "土を掘って種をまく", "HY_PetFamiliar", "使い魔をなでる");
            A(7, "HY_Eat", "食べる（座って）", "R_SomethingBehindMeEating", "食べる・ふり向く（座って）", "N_EatStand", "立って食べる", "N_SnackTake", "おやつを取る", "N_Toast", "乾杯", "HY_Tea", "お茶を飲む（座って）", "M_Drinking", "飲む（座って）", "L_Drink_Sip", "お酒をちびちび（座って）", "L_Drink_Tipsy", "ほろ酔い（座って）", "HY_Read", "本を読む（座って）", "HY_BrowseBooks", "本を選ぶ", "HY_Write", "机で書く（座って）", "R_TypingUsingMouse", "机で作業（座って）", "R_SitDownUseLaptop", "机で作業2（座って）", "R_ClipboardLeverComputer", "書類を見る");
            A(8, "HY_Magic", "魔法の練習", "R_WandSpells", "杖の魔法", "R_MagicSnaps", "指をならす魔法", "R_MagicShields", "盾の魔法", "R_DrStrangeMagic", "大きな魔法", "R_Fireballs", "火の玉", "HY_Sword", "剣の素振り", "R_SwordIdleLight", "剣をかまえる", "R_SwordGeneric", "剣をふる", "R_SwordFight", "剣で戦う", "HY_Tinker", "工作する", "HY_Telescope", "望遠鏡をのぞく",
                "N_Broom", "ほうきで飛ぶ", "N_OpenChest", "宝箱を開ける", "N_Fireworks", "花火を見る", "N_SnowPlay", "雪あそび", "N_WaterPlay", "水あそび", "R_PlayingGuitar", "ギターをひく", "R_PlayingPiano", "ピアノをひく", "R_Singer", "歌う");
            A(9, "N_Squat", "スクワット", "N_JumpingJack", "ジャンピングジャック", "N_PushUp", "腕立てふせ", "N_SitUp", "腹筋", "N_StretchWarm", "準備体操", "L_Jog_Jog", "その場でかけ足");
        }

        static readonly Dictionary<string, KeyValuePair<int, string>> cache = new Dictionary<string, KeyValuePair<int, string>>();

        static KeyValuePair<int, string> Entry(string n)
        {
            KeyValuePair<int, string> e;
            if (n == null) return new KeyValuePair<int, string>(10, "");
            if (cache.TryGetValue(n, out e)) return e;
            if (!Book.TryGetValue(n, out e))
            {
                // いちばん長く合う名前＋残りの印（_a・_1・_In・_Down など）
                string best = null;
                foreach (var k in Book.Keys) if (n.StartsWith(k) && (best == null || k.Length > best.Length) && (n.Length == k.Length || n[k.Length] == '_' || char.IsDigit(n[k.Length]))) best = k;
                if (best == null) e = new KeyValuePair<int, string>(10, n);
                else
                {
                    string rest = n.Substring(best.Length).Trim('_'), tail = "";
                    foreach (var p in rest.Split('_'))
                        switch (p)
                        {
                            case "": case "F": break;
                            case "M": tail += "（する側）"; break;
                            case "a": tail += "1"; break;
                            case "b": tail += "2"; break;
                            case "In": tail += "・始め"; break;
                            case "Out": tail += "・終わり"; break;
                            case "Down": tail += "・座るまで"; break;
                            case "Up": tail += "・立つまで"; break;
                            default: tail += p; break;
                        }
                    e = new KeyValuePair<int, string>(Book[best].Key, Book[best].Value + tail);
                }
            }
            cache[n] = e;
            return e;
        }

        public static string Label(string n) { return Entry(n).Value; }
        public static string CategoryOf(string n) { return Entry(n).Key == 10 && n.StartsWith("L_") ? "二人" : Categories[Entry(n).Key]; }

        static List<string>[] byCat;
        /// <summary>分類ごとの動き（二人の動き L_…_F／_M の組は「二人」の欄に出すので除く）。</summary>
        public static List<string> ClipsOf(int cat)
        {
            if (byCat == null)
            {
                byCat = new List<string>[Categories.Length];
                for (int i = 0; i < byCat.Length; i++) byCat[i] = new List<string>();
                foreach (var n in ProtoBody.VerifyClipNames())
                {
                    if (n.StartsWith("L_") && (n.EndsWith("_M") || ProtoBody.FindClip(n.Substring(0, n.Length - 1) + "M") != null)) continue;
                    byCat[Entry(n).Key].Add(n);
                }
            }
            return byCat[Mathf.Clamp(cat, 0, byCat.Length - 1)];
        }

        // ---- 二人の動き（篤と） ----
        static readonly Dictionary<string, string> PairBook = new Dictionary<string, string>
        {
            { "HeadPat_Pat", "頭をなでる" }, { "Hug_Hold", "抱きしめる" }, { "Cling_Cling", "しがみつく" }, { "Cling_Hide", "うしろに隠れる" }, { "MorningCling_Hug", "朝の甘え・抱きつく" }, { "MorningCling_ArmCling", "朝の甘え・腕にくっつく" },
            { "Kabedon_Don", "壁ドン・始め" }, { "Kabedon_Hold", "壁ドン" }, { "PrincessCarry_Hold", "お姫さまだっこ" }, { "PrincessCarry_Walk", "お姫さまだっこで歩く" }, { "TripCatch_Catch", "転びかけて支える" }, { "TripCatch_Hold", "支えたまま" },
            { "LapPillow_Idle", "ひざまくら" }, { "LapPillow_EarClean", "ひざまくらで耳そうじ" }, { "Massage_Rub", "肩をもむ" }, { "Massage_Pat", "肩をたたく" }, { "HairBrush_Brush", "髪をとかす" }, { "DressHelp_Button", "着がえを手伝う・ボタン" }, { "DressHelp_Fix", "着がえを手伝う・えり" },
            { "BackWash_Wash", "背中を流す" }, { "BackWash_Rinse", "背中にお湯をかける" }, { "NurseCare_Feed", "看病・食べさせる" }, { "NurseCare_Wipe", "看病・汗をふく" }, { "NurseCare_Hold", "看病・手をにぎる" }, { "WakeShake_Shake", "ゆすって起こす" }, { "WakeShake_Wake", "起こされて目を覚ます" },
        };
        static List<KeyValuePair<string, string>> pairs;
        /// <summary>二人の動き（形_部品 → 日本語）。並んで歩く2つは別のボタンなので除く。</summary>
        public static List<KeyValuePair<string, string>> Pairs()
        {
            if (pairs != null) return pairs;
            pairs = new List<KeyValuePair<string, string>>();
            foreach (var kv in PairBook) if (Has(kv.Key)) pairs.Add(kv);
            foreach (var n in ProtoBody.VerifyClipNames())
            {
                if (!n.StartsWith("L_") || !n.EndsWith("_F")) continue;
                string k = n.Substring(2, n.Length - 4);
                if (k.Split('_').Length != 2 || k.StartsWith("HandWalk") || k.StartsWith("ArmWalk") || PairBook.ContainsKey(k) || !Has(k)) continue;
                pairs.Add(new KeyValuePair<string, string>(k, k));
            }
            return pairs;
        }
        static bool Has(string k) { return ProtoBody.FindClip("L_" + k + "_F") != null && ProtoBody.FindClip("L_" + k + "_M") != null; }
        public static string PairLabel(string k) { string v; return PairBook.TryGetValue(k, out v) ? v : k; }

        // ---- ふだんの動作 ----
        public static readonly KeyValuePair<string, string>[] Acts =
        {
            K("sit", "椅子に座る"), K("floor", "床（座布団）に座る"), K("bed", "ベッドで寝る"), K("nap", "昼寝する"), K("sick", "風邪で寝込む"), K("meal", "食事をする"), K("tea", "お茶を飲む"), K("snack", "おやつを食べる"), K("bath", "お風呂に入る"),
            K("study", "勉強する"), K("read", "本を読む"), K("patrol", "行ったり来たり歩く"), K("stroll", "外を散歩する"), K("talk", "相手と話す"), K("stand", "立たせる"),
        };
        static KeyValuePair<string, string> K(string a, string b) { return new KeyValuePair<string, string>(a, b); }
        public static string Act(string a) { foreach (var k in Acts) if (k.Key == a) return k.Value; return a == "poi" ? "場所の動作" : a; }

        public static readonly KeyValuePair<string, string>[] Outfits = { K("auto", "自動"), K("Uniform", "制服"), K("Casual", "私服"), K("Sleep", "寝間着"), K("Swim", "水着"), K("Underwear", "下着"), K("Towel", "タオル") };
        public static string Outfit(string o) { foreach (var k in Outfits) if (k.Key == o) return k.Value; return o; }

        public static readonly KeyValuePair<string, string>[] Faces = { K("auto", "自動"), K("Normal", "ふつう"), K("Smile", "笑顔"), K("Shy", "照れ"), K("Sad", "悲しい"), K("Angry", "怒り"), K("Surprised", "驚き") };
        public static string Face(string f) { if (f == "") return "ふつう"; foreach (var k in Faces) if (k.Key == f) return k.Value; return f; }

        public static readonly KeyValuePair<string, string>[] Gestures = { K("Wave", "手を振る"), K("Bow", "おじぎ"), K("Joy", "喜ぶ"), K("Nod", "うなずく"), K("HeadShake", "首をふる"), K("Surprised", "驚く"), K("Shy", "照れる"), K("Troubled", "困る"), K("Angry", "怒る"), K("Cry", "泣く"), K("Thanks", "お礼"), K("Think", "考える"), K("R_Laughs", "笑う"), K("R_ClapSlowClap", "拍手"), K("R_FistPumps", "ガッツポーズ") };

        // ---- 偶然の出来事・寮の行事 ----
        public static readonly KeyValuePair<string, string>[] Events = { K("tea", "お茶会"), K("birthday", "対象の子の誕生日会"), K("blackout", "魔法灯の停電"), K("snack", "差し入れが届く"), K("creature", "迷いこんだ使い魔"), K("bake", "対象の子がお菓子作り"), K("thunder", "雷の夜"), K("cold", "雪の日の暖炉"), K("assign", "課題が出る"), K("exam", "試験の結果発表") };
        public static string Event(string k) { foreach (var e in Events) if (e.Key == k) return e.Value; return k; }
    }
}

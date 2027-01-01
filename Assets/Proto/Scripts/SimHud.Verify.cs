using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace LifeSimProto
{
    /// <summary>
    /// 検証パネル（2026-12-27 本体。famuru「ゲーム内で検証するために特定の動きや場面を任意に起こせる機能」）。F7 か、右上の「検証」ボタンで開く。
    /// ボタンは VerifyTool.Run に1行の命令を渡すだけ（チャットからの命令 verify … と同じ物）。
    /// </summary>
    public partial class SimHud
    {
        bool verifyOpen;
        public bool VerifyOpen { get { return verifyOpen; } }
        int vTab, vClipCat, vLifeKind, vAreaKind, vLifeTargetMain = 1;
        readonly Vector2[] vScroll = new Vector2[12];
        float vScrollH = 400f;
        static readonly string[] VTabs = { "動き", "暮らし", "二人", "できごと", "行事・物語", "その子の状態", "時間・場所", "カメラ", "セット" };
        static readonly string[] VLifeKinds = { "夜", "朝", "ハプニング", "体調", "共同作業", "エッチ要素" };
        static readonly string[] VAreaKinds = { "寮", "個室", "学校", "外・その他" };
        bool vConfirmRestore;
        GUIStyle vMsg, vTiny;

        float VBottom { get { return Screen.height / Scale; } }
        Rect VerifyPanel { get { return new Rect(12f, 104f, 640f, Mathf.Min(960f, VBottom - 116f)); } }
        /// <summary>パネルが画面の左をどれだけ隠しているか（0〜0.5）。</summary>
        public float VerifyCover { get { return verifyOpen ? Mathf.Clamp(VerifyPanel.xMax / VW, 0f, 0.45f) : 0f; } }
        Rect VerifyButtonRect { get { return new Rect(FloorButtonsRect.x - 8 - 84, GearRect.y, 84, GearRect.height); } }

        bool OverVerify(Vector2 v) { return VerifyButtonRect.Contains(v) || (verifyOpen && VerifyPanel.Contains(v)); }

        /// <summary>チャットから開く・見出しを切りかえる（verify panel on 見出し 分類）。</summary>
        public void VerifyShow(bool on, int tab, int sub)
        {
            verifyOpen = on;
            if (tab >= 0) vTab = Mathf.Clamp(tab, 0, VTabs.Length - 1);
            if (sub >= 0) { if (vTab == 0) vClipCat = Mathf.Clamp(sub, 0, VerifyNames.Categories.Length - 1); if (vTab == 3) vLifeKind = Mathf.Clamp(sub, 0, VLifeKinds.Length - 1); if (vTab == 6) vAreaKind = Mathf.Clamp(sub, 0, VAreaKinds.Length - 1); }
            vConfirmRestore = false;
        }

        /// <summary>SimHud.Update のはじめに毎コマ（止めていても動く）。</summary>
        void UpdateVerify()
        {
            var kb = Keyboard.current;
            if (kb != null && kb.f7Key.wasPressedThisFrame)
            {
                if (VerifyTool.HideUi) VerifyTool.HideUi = false;
                else { verifyOpen = !verifyOpen; vConfirmRestore = false; if (verifyOpen && selected != null) VerifyTool.TargetLetter = selected.letter; }
            }
            VerifyTool.Tick(world);
        }

        // 画面でキャラを選んだら、対象もその子にする
        SimCharacter vLastSelected;
        void VerifySync()
        {
            if (selected == vLastSelected) return;
            vLastSelected = selected;
            if (selected != null && !selected.IsMob) VerifyTool.TargetLetter = selected.letter;
        }

        void V(string cmd) { vConfirmRestore = false; if (!VerifyTool.Run(cmd).StartsWith("×")) VerifyTool.LookAfter(cmd); }

        bool VB(Rect r, string t, bool on = false) { return GUI.Button(r, t, on ? buttonOn : smallButton); }

        void VHead(ref float y, float w, string t) { GUI.Label(new Rect(0, y, w, 32), t, title); y += 34; }

        /// <summary>ボタンを並べる。押された番号（なければ -1）。</summary>
        int VGrid(ref float y, float w, int cols, IList<string> names, System.Predicate<int> on = null, float h = 30f)
        {
            int hit = -1;
            float cw = (w - (cols - 1) * 6f) / cols;
            for (int i = 0; i < names.Count; i++)
                if (VB(new Rect((i % cols) * (cw + 6f), y + (i / cols) * (h + 5f), cw, h), names[i], on != null && on(i))) hit = i;
            y += ((names.Count + cols - 1) / cols) * (h + 5f) + 6f;
            return hit;
        }

        static List<string> Values(IEnumerable<KeyValuePair<string, string>> kv) { var l = new List<string>(); foreach (var k in kv) l.Add(k.Value); return l; }

        void DrawVerifyButton()
        {
            Color old = GUI.color;
            if (VerifyTool.Active) GUI.color = new Color(1f, 0.6f, 0.45f);
            if (GUI.Button(VerifyButtonRect, VerifyTool.Active ? "検証中" : "検証", verifyOpen ? buttonOn : smallButton)) { verifyOpen = !verifyOpen; vConfirmRestore = false; }
            GUI.color = old;
        }

        void DrawVerify()
        {
            VerifySync();
            if (!verifyOpen) return;
            if (vMsg == null) { vMsg = new GUIStyle(small) { wordWrap = true, fontSize = 15 }; vTiny = new GUIStyle(tiny) { wordWrap = false, clipping = TextClipping.Clip }; }
            Rect r = VerifyPanel;
            Deco(r, GUIContent.none, panel);
            Deco(r, GUIContent.none, panel);   // 後ろの字が透けないように2回
            var tg = VerifyTool.Target; var ot = VerifyTool.Other;
            float x = r.x + 14, w = r.width - 28, y = r.y + 8;
            GUI.Label(new Rect(x, y - 1, 200, 34), "検証（F7）", title);
            Color oc = GUI.color;
            GUI.color = VerifyTool.Active ? new Color(1f, 0.65f, 0.5f) : new Color(0.75f, 0.9f, 0.75f);
            GUI.Label(new Rect(x + 130, y + 4, w - 220, 24), VerifyTool.Active ? "検証中：セーブは止めている（控え " + VerifyTool.BackupWhen + "）" : "何かを起こすと、今の状態を控えて始まる", small);
            GUI.color = oc;
            if (VB(new Rect(r.xMax - 82, y, 68, 28), "閉じる")) verifyOpen = false;
            y += 36;

            // ---- 対象と相手 ----
            VWho(new Rect(x, y, w / 2 - 4, 50), "対象", tg, true);
            VWho(new Rect(x + w / 2 + 4, y, w / 2 - 4, 50), "相手", ot, false);
            y += 56;
            float hw = (w - 18) / 4f;
            if (VB(new Rect(x, y, hw, 28), "対象を見る")) V("cam front " + VerifyTool.TargetLetter);
            if (VB(new Rect(x + (hw + 6), y, hw, 28), "ここへ呼ぶ")) V("move " + VerifyTool.TargetLetter + " @");
            if (VB(new Rect(x + (hw + 6) * 2, y, hw, 28), "自由にもどす", tg != null && tg.VerifyTouched)) V("free " + VerifyTool.TargetLetter);
            if (VB(new Rect(x + (hw + 6) * 3, y, hw, 28), "みんな自由に")) V("freeall");
            y += 36;

            // ---- 見出し ----
            float tw = (w - 4 * 5) / 5f;
            for (int i = 0; i < VTabs.Length; i++)
                if (VB(new Rect(x + (i % 5) * (tw + 5), y + (i / 5) * 32, tw, 28), VTabs[i], vTab == i)) { vTab = i; vConfirmRestore = false; }
            y += 70;

            // ---- 下の帯 ----
            float footH = 78f;
            Rect foot = new Rect(x, r.yMax - footH - 6, w, footH);
            Rect body = new Rect(x, y, w, foot.y - y - 6);
            float iw = w - 20f;
            vScroll[vTab] = GUI.BeginScrollView(body, vScroll[vTab], new Rect(0, 0, iw, Mathf.Max(vScrollH, body.height - 2)));
            float iy = 2f;
            switch (vTab)
            {
                case 0: VTabMotion(ref iy, iw, tg); break;
                case 1: VTabLife(ref iy, iw, tg, ot); break;
                case 2: VTabPair(ref iy, iw, tg, ot); break;
                case 3: VTabEvent(ref iy, iw, tg, ot); break;
                case 4: VTabYear(ref iy, iw, tg); break;
                case 5: VTabState(ref iy, iw, tg, ot); break;
                case 6: VTabTime(ref iy, iw, tg); break;
                case 7: VTabCam(ref iy, iw, tg); break;
                default: VTabSet(ref iy, iw); break;
            }
            GUI.EndScrollView();
            if (Event.current.type == EventType.Repaint) vScrollH = iy + 10f;

            // ---- 結果・もう一度・戻す ----
            string msg = VerifyTool.Message;
            GUI.color = msg.StartsWith("×") ? new Color(1f, 0.6f, 0.5f) : new Color(0.8f, 0.95f, 1f);
            GUI.Label(new Rect(foot.x, foot.y, foot.width, 40), msg.StartsWith("×") ? "できなかった：" + msg.Substring(1) : msg, vMsg);
            GUI.color = oc;
            float fw = (w - 12) / 3f, fy = foot.yMax - 32;
            if (VB(new Rect(x, fy, fw, 30), "もう一度") && VerifyTool.History.Count > 0) V(VerifyTool.History[0]);
            GUI.enabled = VerifyTool.Active;
            if (!vConfirmRestore) { if (VB(new Rect(x + fw + 6, fy, fw, 30), "検証の前に戻す")) vConfirmRestore = true; }
            else if (VB(new Rect(x + fw + 6, fy, fw, 30), "本当に戻す？", true)) V("restore");
            if (VB(new Rect(x + (fw + 6) * 2, fy, fw, 30), "戻さずに検証を終える")) V("end");
            GUI.enabled = true;
        }

        void VWho(Rect r, string head, SimCharacter c, bool target)
        {
            Deco(r, GUIContent.none, panel);
            var list = world.residents;
            if (GUI.Button(new Rect(r.x + 4, r.y + 10, 30, 30), "◀", smallButton)) VStep(target, -1);
            if (GUI.Button(new Rect(r.xMax - 34, r.y + 10, 30, 30), "▶", smallButton)) VStep(target, 1);
            var face = c != null ? Portrait(c, "face") : null;
            if (face != null) GUI.DrawTexture(new Rect(r.x + 38, r.y + 5, 40, 40), face, ScaleMode.ScaleToFit, true);
            GUI.Label(new Rect(r.x + 84, r.y + 1, r.width - 122, 26), head + "：" + (c != null ? c.displayName + "（" + c.letter + "）" : "なし"), small);
            GUI.Label(new Rect(r.x + 84, r.y + 24, r.width - 122, 24), c != null ? c.StateName() : "", vTiny);
        }

        void VStep(bool target, int d)
        {
            var l = world.residents;
            if (l.Count == 0) return;
            int i = l.FindIndex(c => c.letter == (target ? VerifyTool.TargetLetter : VerifyTool.OtherLetter));
            i = ((i < 0 ? 0 : i + d) + l.Count) % l.Count;
            if (target) VerifyTool.TargetLetter = l[i].letter; else VerifyTool.OtherLetter = l[i].letter;
            if (target && VerifyTool.CamPreset != null) V("cam " + VerifyTool.CamPreset + " " + l[i].letter);
        }

        // ================= 動き =================
        void VTabMotion(ref float y, float w, SimCharacter tg)
        {
            string T = VerifyTool.TargetLetter;
            var pb = tg != null ? tg.GetComponent<ProtoBody>() : null;
            GUI.Label(new Rect(0, y, w, 22), "選んだ動きを、その子の体でその場に流す（考えるのは止まる）", tiny); y += 24;
            // 流している動きの速さと位置
            if (pb != null && pb.VerifyOn)
            {
                GUI.Label(new Rect(0, y, w, 22), "いま：" + VerifyNames.Label(pb.VerifyNow) + "　" + pb.VerifyTime.ToString("0.00") + " / " + pb.VerifyLength.ToString("0.00") + "秒（" + Mathf.RoundToInt(pb.VerifyTime * 30f) + "コマめ）", small); y += 25;
                if (pb.VerifyCanSeek)
                {
                    float t0 = pb.VerifyTime, t1 = GUI.HorizontalSlider(new Rect(0, y + 4, w, 18), t0, 0f, Mathf.Max(0.01f, pb.VerifyLength));
                    if (Mathf.Abs(t1 - t0) > 0.001f && Event.current.type == EventType.Used) { pb.VerifySpeed = 0f; pb.VerifyTime = t1; }
                    y += 26;
                    float[] sp = { 0f, 0.1f, 0.25f, 0.5f, 1f };
                    int s = VGrid(ref y, w, 6, new[] { "止める", "0.1倍", "0.25倍", "0.5倍", "ふつう", pb.VerifyLoop ? "くり返す" : "1回だけ" }, i => i < 5 ? Mathf.Approximately(pb.VerifySpeed, sp[i]) : pb.VerifyLoop, 28f);
                    if (s >= 0 && s < 5) pb.VerifySpeed = sp[s]; else if (s == 5) pb.VerifyLoop = !pb.VerifyLoop;
                }
            }
            int q = VGrid(ref y, w, 5, new[] { "その場で歩く", "とぼとぼ歩く", "疲れた歩き", "うれしい歩き", "ふつうに立つ" });
            if (q == 4) V("pose " + T + " stand"); else if (q >= 0) V("pose " + T + " walk" + new[] { "", " sad", " tired", " happy" }[q]);
            int c = VGrid(ref y, w, 4, VerifyNames.Categories, i => vClipCat == i, 28f);
            if (c >= 0) vClipCat = c;
            var clips = VerifyNames.ClipsOf(vClipCat);
            string now = pb != null && pb.VerifyOn ? pb.VerifyNow : null;
            int k = VGrid(ref y, w, 3, clips.ConvertAll(VerifyNames.Label), i => clips[i] == now);
            if (k >= 0) V("clip " + T + " " + clips[k]);
        }

        // ================= 暮らし =================
        void VToggles(ref float y, float w)
        {
            if (VB(new Rect(0, y, w, 28), (VerifyTool.Look ? "☑" : "☐") + " 起こしたら、カメラがそこを見に行く", VerifyTool.Look)) VerifyTool.Look = !VerifyTool.Look;
            y += 34;
            if (VB(new Rect(0, y, w / 2 - 3, 28), VerifyTool.Warp ? "☑ 歩く所を飛ばす" : "☐ 歩く所を飛ばす", VerifyTool.Warp)) VerifyTool.Warp = !VerifyTool.Warp;
            if (VB(new Rect(w / 2 + 3, y, w / 2 - 3, 28), VerifyTool.Keep ? "☑ ずっと続ける" : "☐ ずっと続ける", VerifyTool.Keep)) VerifyTool.Keep = !VerifyTool.Keep;
            y += 36;
        }

        void VTabLife(ref float y, float w, SimCharacter tg, SimCharacter ot)
        {
            string T = VerifyTool.TargetLetter;
            GUI.Label(new Rect(0, y, w, 22), "ゲームのふだんの動作をさせる（席や道具・足の合わせもゲームのまま）", tiny); y += 24;
            VToggles(ref y, w);
            VHead(ref y, w, "動作");
            var acts = new List<string>(); foreach (var a in VerifyNames.Acts) acts.Add(a.Key == "talk" && ot != null ? ot.displayName + "と話す" : a.Value);
            int k = VGrid(ref y, w, 3, acts);
            if (k >= 0) V("do " + T + " " + VerifyNames.Acts[k].Key + (VerifyNames.Acts[k].Key == "talk" ? " " + VerifyTool.OtherLetter : ""));
            VHead(ref y, w, "服");
            int o = VGrid(ref y, w, 7, Values(VerifyNames.Outfits), i => tg != null && (tg.verifyOutfit ?? "auto") == VerifyNames.Outfits[i].Key);
            if (o >= 0) V("outfit " + T + " " + VerifyNames.Outfits[o].Key);
            VHead(ref y, w, "表情");
            int f = VGrid(ref y, w, 7, Values(VerifyNames.Faces), i => tg != null && (tg.verifyFace == null ? "auto" : (tg.verifyFace == "" ? "Normal" : tg.verifyFace)) == VerifyNames.Faces[i].Key);
            if (f >= 0) V("face " + T + " " + VerifyNames.Faces[f].Key);
            VHead(ref y, w, "身ぶり（今の姿勢のまま）");
            int g = VGrid(ref y, w, 5, Values(VerifyNames.Gestures));
            if (g >= 0) V("gest " + T + " " + VerifyNames.Gestures[g].Key);
            VHead(ref y, w, "場所の動作（いちばん近い所で）");
            var pl = VerifyTool.PoiLabels(world);
            int p = VGrid(ref y, w, 2, pl);
            if (p >= 0) V("do " + T + " poi " + pl[p]);
        }

        // ================= 二人 =================
        void VTabPair(ref float y, float w, SimCharacter tg, SimCharacter ot)
        {
            string T = VerifyTool.TargetLetter;
            GUI.Label(new Rect(0, y, w, 22), "篤と、対象の子の二人の動き（気持ち・好感度に関係なく流す）", tiny); y += 24;
            VToggles(ref y, w);
            if (tg != null && tg.IsTarget) { GUI.Label(new Rect(0, y, w, 24), "対象をヒロインにすると、篤との動きを選べる", small); y += 30; return; }
            int q = VGrid(ref y, w, 3, new[] { "手をつないで歩く", "腕を組んで歩く", (ot != null ? ot.displayName : "相手") + "と話す" });
            if (q == 0) V("pairwalk " + T + " hand"); else if (q == 1) V("pairwalk " + T + " arm"); else if (q == 2) V("do " + T + " talk " + VerifyTool.OtherLetter);
            VHead(ref y, w, "その場の動き");
            var ps = VerifyNames.Pairs();
            int k = VGrid(ref y, w, 3, Values(ps));
            if (k >= 0) V("pair " + T + " " + ps[k].Key.Replace('_', ' '));
        }

        // ================= できごと =================
        void VTabEvent(ref float y, float w, SimCharacter tg, SimCharacter ot)
        {
            GUI.Label(new Rect(0, y, w, 22), "生活のできごとの表（できごと.csv）から選んで起こす", tiny); y += 24;
            int m = VGrid(ref y, w, 3, new[] { (VerifyTool.IgnoreCond ? "☑" : "☐") + " 条件を見ない", (VerifyTool.Warp ? "☑" : "☐") + " すぐに集まる", vLifeTargetMain == 1 ? "主役：対象の子" : "主役：おまかせ" }, i => i == 0 ? VerifyTool.IgnoreCond : i == 1 ? VerifyTool.Warp : vLifeTargetMain == 1, 28f);
            if (m == 0) VerifyTool.IgnoreCond = !VerifyTool.IgnoreCond; else if (m == 1) VerifyTool.Warp = !VerifyTool.Warp; else if (m == 2) vLifeTargetMain = 1 - vLifeTargetMain;
            VNoAuto(ref y, w);
            var d = LifeEventDirector.Instance;
            if (d != null && d.runs.Count > 0)
            {
                foreach (var r in d.runs) { GUI.Label(new Rect(0, y, w, 22), "進行中：" + r.def.name + "（" + r.Names + "・" + (r.area != null ? r.area.name : "?") + "）" + (r.phase == LifeRun.Phase.Gather ? "集まっている" : ""), small); y += 24; }
                int e = VGrid(ref y, w, 2, new[] { "終わりまで進める（結果が出る）", "全部とりやめる" }, null, 28f);
                if (e == 0) V("life end"); else if (e == 1) V("life clear");
            }
            int c = VGrid(ref y, w, 6, VLifeKinds, i => vLifeKind == i, 28f);
            if (c >= 0) vLifeKind = c;
            var evs = LifeBook.Events.FindAll(x => x.enabled && x.kind == VLifeKinds[vLifeKind]);
            // 名前が同じ行は、相手や場所の違い（性格・関係で変わる分）
            var names = evs.ConvertAll(x => x.name + "（" + x.place + (x.partnerKind == "なし" ? "" : "・" + x.partnerKind) + "）\n" + x.id);
            int k = VGrid(ref y, w, 2, names, null, 42f);
            if (k >= 0) V("life " + evs[k].id + " " + (vLifeTargetMain == 1 ? VerifyTool.TargetLetter : "-") + " " + VerifyTool.OtherLetter);
        }

        void VNoAuto(ref float y, float w)
        {
            if (VB(new Rect(0, y, w, 28), (VerifyTool.NoAuto ? "☑" : "☐") + " 勝手なできごと・行事を起こさない（検証のあいだ）", VerifyTool.NoAuto)) V("opt noauto " + (VerifyTool.NoAuto ? "off" : "on"));
            y += 34;
        }

        // ================= 行事・物語 =================
        void VTabYear(ref float y, float w, SimCharacter tg)
        {
            int m = VGrid(ref y, w, 2, new[] { (VerifyTool.GatherNow ? "☑" : "☐") + " みんなをすぐ会場へ集める", "今の行事を終わらせる（結果が出る）" }, i => i == 0 && VerifyTool.GatherNow, 28f);
            if (m == 0) VerifyTool.GatherNow = !VerifyTool.GatherNow; else if (m == 1) V("event end");
            VNoAuto(ref y, w);
            foreach (var g in world.gatherings) if (g.Active(world.Now)) { GUI.Label(new Rect(0, y, w, 22), "開催中：" + g.label + "（" + g.area + "・" + g.members.Count + "人）", small); y += 24; }
            VHead(ref y, w, "1年の行事");
            int k = VGrid(ref y, w, 3, YearEvents.All.ConvertAll(e => e.name + (e.key == "riacook2" ? "2" : "")));
            if (k >= 0) V("event " + YearEvents.All[k].key);
            VHead(ref y, w, "寮の行事・偶然の出来事");
            int q = VGrid(ref y, w, 3, Values(VerifyNames.Events));
            if (q >= 0) V("event " + VerifyNames.Events[q].Key + " " + VerifyTool.TargetLetter);
            VHead(ref y, w, "物語（" + (tg != null ? tg.displayName : "対象") + "）");
            var sd = tg != null ? StoryText.Get(tg.letter) : null;
            if (sd == null) { GUI.Label(new Rect(0, y, w, 22), "この子の物語はまだ書かれていない", small); y += 28; }
            else
            {
                int s = VGrid(ref y, w, 3, new[] { "第1話「" + sd.titles[0] + "」", "第2話「" + sd.titles[1] + "」", "第3話「" + sd.titles[2] + "」" });
                if (s >= 0) V("story " + tg.letter + " " + (s + 1));
            }
            VHead(ref y, w, "ダンジョン（篤・対象・相手）・部活");
            int z = VGrid(ref y, w, 3, new[] { "3人でダンジョン実習", "3人で事前研修", "部の大会を行う" });
            if (z == 0) V("dungeon " + VerifyTool.TargetLetter + " " + VerifyTool.OtherLetter); else if (z == 1) V("dungeon training " + VerifyTool.TargetLetter + " " + VerifyTool.OtherLetter); else if (z == 2) V("tournament");
        }

        // ================= その子の状態 =================
        bool VSlider(ref float y, float w, string name, ref float v)
        {
            GUI.Label(new Rect(0, y, 150, 22), name, small);
            float n = Mathf.Round(GUI.HorizontalSlider(new Rect(156, y + 5, w - 156 - 60, 18), v, 0f, 100f));
            GUI.Label(new Rect(w - 50, y, 50, 22), Mathf.RoundToInt(v).ToString(), small);
            y += 26;
            if (Mathf.Abs(n - Mathf.Round(v)) < 0.5f) return false;
            v = n;
            return true;
        }

        void VTabState(ref float y, float w, SimCharacter tg, SimCharacter ot)
        {
            if (tg == null) return;
            string T = VerifyTool.TargetLetter;
            var f = world.RomanceTarget;
            VHead(ref y, w, "関係");
            if (ot != null && ot != tg) { float v = world.rel.Get(tg.id, ot.id); if (VSlider(ref y, w, ot.displayName + "との好感度", ref v)) { VerifyTool.Begin(); world.rel.SetRaw(tg.id, ot.id, v); } }
            if (!tg.IsTarget && f != null)
            {
                if (ot != f) { float a = world.rel.Get(tg.id, f.id); if (VSlider(ref y, w, "篤との好感度", ref a)) { VerifyTool.Begin(); world.rel.SetRaw(tg.id, f.id, a); } }
                float l = world.romance.love[tg.id]; if (VSlider(ref y, w, "篤への気持ち", ref l)) { VerifyTool.Begin(); world.romance.love[tg.id] = l; }
                float wa = world.bond.wary[tg.id]; if (VSlider(ref y, w, "警戒", ref wa)) { VerifyTool.Begin(); world.bond.wary[tg.id] = wa; }
                float tr = world.bond.trust[tg.id]; if (VSlider(ref y, w, "信頼", ref tr)) { VerifyTool.Begin(); world.bond.trust[tg.id] = tr; }
                int lv = VGrid(ref y, w, 3, new[] { "恋人にする", "恋人をやめる", "気持ち：" + Romance.StageName(Mathf.Clamp(tg.LoveStage, 0, 3)) }, i => i == 0 && tg.IsLover, 28f);
                if (lv == 0) V("lover " + T + " on"); else if (lv == 1) V("lover " + T + " off");
            }
            VHead(ref y, w, "欲求（大きいほど強い）");
            for (int k = 0; k < VerifyTool.NeedNames.Length; k++) { float v = tg.LifeNeed(k); if (VSlider(ref y, w, VerifyTool.NeedNames[k], ref v)) { VerifyTool.Begin(); tg.LifeAddNeed(k, v - tg.LifeNeed(k)); } }
            VHead(ref y, w, "状態");
            if (VB(new Rect(0, y, 180, 28), "状態を全部消す")) V("state " + T + " clear");
            y += 34;
            foreach (var d in StatusBook.All)
            {
                int now = tg.GetStage(d.line);
                float cw = (w - 3 * 6) / 4f;
                for (int s = 0; s <= d.MaxStage; s++)
                    if (VB(new Rect(s * (cw + 6), y, cw, 26), s == 0 ? "なし" : d.NameOf(s), now == s && s > 0)) V("state " + T + " " + d.line + " " + s);
                y += 30;
            }
        }

        // ================= 時間・場所 =================
        static readonly string[] VTimeNames = { "早朝 5:30", "朝 7:00", "授業 9:30", "昼 12:30", "放課後 16:00", "部活 16:45", "夕食 18:30", "夜 21:00", "寝る前 22:45", "深夜 2:00" };
        void VTabTime(ref float y, float w, SimCharacter tg)
        {
            GUI.Label(new Rect(0, y, w, 24), Calendar.DateText(world.Day, world.holidayWeekdays) + "　" + ScheduleMaker.Clock(world.Now), small); y += 28;
            VHead(ref y, w, "時刻（過ぎていれば次の日へ）");
            int t = VGrid(ref y, w, 5, VTimeNames);
            if (t >= 0) V("time " + VTimeNames[t].Split(' ')[1]);
            int pl = VGrid(ref y, w, 4, new[] { "＋10分", "＋30分", "＋1時間", "＋3時間" }, null, 28f);
            if (pl >= 0) V("time +" + new[] { 10, 30, 60, 180 }[pl]);
            int ar = VGrid(ref y, w, 2, new[] { "歩いている子を全員すぐ着かせる", "みんなの疲れ・空腹・眠気を軽く" }, null, 28f);
            if (ar == 0) V("arrive"); else if (ar == 1) V("fresh");
            VHead(ref y, w, "速さ");
            float[] sp = { 0f, 0.1f, 0.25f, 0.5f, 1f, 10f };
            int s = VGrid(ref y, w, 6, new[] { "止める", "0.1倍", "0.25倍", "0.5倍", "1倍", "10倍" }, i => Mathf.Approximately(world.userSpeed, sp[i]), 28f);
            if (s >= 0) SetSpeed(sp[s]);
            int st = VGrid(ref y, w, 3, new[] { "1コマ進める", "5コマ進める", "30コマ（1秒）進める" }, null, 28f);
            if (st >= 0) V("step " + new[] { 1, 5, 30 }[st]);
            VHead(ref y, w, "天気");
            int we = VGrid(ref y, w, 5, new[] { "自動", "晴れ", "くもり", "雨", "雪" }, i => VerifyTool.WeatherForce == i - 1, 28f);
            if (we >= 0) V("weather " + new[] { "auto", "sunny", "cloudy", "rain", "snow" }[we]);
            VHead(ref y, w, "日付（次に来るその日の朝7時へ）");
            for (int se = 0; se < 4; se++)
            {
                GUI.Label(new Rect(0, y + 3, 30, 22), Calendar.SeasonNames[se], small);
                float cw = (w - 34 - 6 * 4) / 7f;
                for (int d = 0; d < 7; d++)
                    if (VB(new Rect(34 + d * (cw + 4), y, cw, 26), Calendar.WeekdayNames[d].Substring(0, 1), Calendar.Season(world.Day) == se && Calendar.Weekday(world.Day) == d)) V("day " + se + " " + d);
                y += 30;
            }
            y += 6;
            VHead(ref y, w, "場所（左で見る・右で" + (tg != null ? tg.displayName : "対象") + "を移す）");
            if (VB(new Rect(0, y, w, 28), "まだ開いていない場所（中庭・温室・図書室・工房・天文台）を全部開ける")) V("openall");
            y += 34;
            int ak = VGrid(ref y, w, 4, VAreaKinds, i => vAreaKind == i, 28f);
            if (ak >= 0) vAreaKind = ak;
            float half = (w - 6) / 2f; int n = 0;
            for (int ai = 0; ai < world.areaList.Count; ai++)
            {
                var a = world.areaList[ai];
                if (VAreaKind(a) != vAreaKind) continue;
                float ax = (n % 2) * (half + 6), ay = y + (n / 2) * 32;
                // 同じ名前の場所が2つ以上あるときは、番号で区別する
                string id = world.areaList.FindIndex(b => b.name == a.name) == ai && world.areaList.FindLastIndex(b => b.name == a.name) == ai ? a.name : "#" + ai;
                if (VB(new Rect(ax, ay, half - 58, 28), a.name + (a.floor > 0 && !a.name.Contains("階") ? "（" + (a.floor + 1) + "階）" : ""))) V("cam area " + id);
                if (VB(new Rect(ax + half - 54, ay, 54, 28), "移す")) V("move " + VerifyTool.TargetLetter + " " + id);
                n++;
            }
            y += ((n + 1) / 2) * 32 + 6;
        }

        static int VAreaKind(AreaInfo a)
        {
            if (a.name.EndsWith("の部屋")) return 1;
            Vector2 c = a.rect.center;
            if (c.x > -17.5f && c.x < 17.5f && c.y > -24.3f && c.y < 18.5f) return 0;
            if (a.name.Contains("本館") || (a.rect.yMax <= -24.3f && c.x > -30f && c.x < 45f)) return 2;
            return 3;
        }

        // ================= カメラ =================
        void VTabCam(ref float y, float w, SimCharacter tg)
        {
            VHead(ref y, w, "対象の子を見る");
            var vs = new List<KeyValuePair<string, string>>(VerifyTool.ViewNames);
            int k = VGrid(ref y, w, 3, Values(vs), i => VerifyTool.CamPreset == vs[i].Key);
            if (k >= 0) V("cam " + vs[k].Key + " " + VerifyTool.TargetLetter);
            int q = VGrid(ref y, w, 2, new[] { (VerifyTool.CamTurn ? "☑" : "☐") + " 子の向きに合わせて回りこむ", "カメラをふだんどおりに" }, i => i == 0 && VerifyTool.CamTurn, 28f);
            if (q == 0) VerifyTool.CamTurn = !VerifyTool.CamTurn; else if (q == 1) V("cam off");
            GUI.Label(new Rect(0, y, w, 22), "見ている間も、右ドラッグで回す・ホイールで近づくは使える", tiny); y += 26;
            VHead(ref y, w, "見え方");
            int m = VGrid(ref y, w, 4, new[] { "壁：低く", "壁：全部", "壁：自動", LoungeWorld.FogEnabled ? "視界の制限：あり" : "視界の制限：なし" }, i => i == 0 ? world.wallMode == WallMode.Low : i == 1 ? world.wallMode == WallMode.All : i == 2 ? world.wallMode == WallMode.Auto : LoungeWorld.FogEnabled, 28f);
            if (m == 0) V("wall low"); else if (m == 1) V("wall all"); else if (m == 2) V("wall auto"); else if (m == 3) V("fog " + (LoungeWorld.FogEnabled ? "off" : "on"));
            VHead(ref y, w, "キャラの塗り方");
            int ts = VGrid(ref y, w, 2, ProtoBody.ToonStyleNames, i => ProtoBody.ToonStyleNow == i);
            if (ts >= 0) V("toon " + ts);
            VHead(ref y, w, "肌の影の赤み");
            int sb = VGrid(ref y, w, 2, ProtoBody.SkinBandNames, i => ProtoBody.SkinBandNow == i);
            if (sb >= 0) V("skinband " + sb);
            int sp = VGrid(ref y, w, 2, ProtoBody.SkinBandPowerNames, i => ProtoBody.SkinBandPower == i, 28f);
            if (sp >= 0) V("skinband " + ProtoBody.SkinBandNow + " " + sp);
            VHead(ref y, w, "水着の艶");
            int sg = VGrid(ref y, w, 3, ProtoBody.SwimGlossNames, i => ProtoBody.SwimGlossNow == i);
            if (sg >= 0) V("swimgloss " + sg);
            VHead(ref y, w, "写真");
            int p = VGrid(ref y, w, 2, new[] { "写真を撮る（文字なし）", "画面の文字を隠す（F7 で戻る）" });
            if (p == 0) V("shot"); else if (p == 1) V("ui off");
            GUI.Label(new Rect(0, y, w, 22), "写真の場所：ゲーム本体\\仮モデル\\Unity確認\\検証\\", tiny); y += 26;
        }

        // ================= セット =================
        List<KeyValuePair<string, string>> vSets; float vSetsAt = -99f;
        void VTabSet(ref float y, float w)
        {
            GUI.Label(new Rect(0, y, w, 22), "手順をまとめたものを1回で流す（LifeSimProto\\検証セット\\ の .txt）", tiny); y += 24;
            if (Event.current.type == EventType.Layout && Time.unscaledTime - vSetsAt > 2f) { vSets = VerifyTool.Sets(); vSetsAt = Time.unscaledTime; }
            if (VerifyTool.QueueRunning) { if (VB(new Rect(0, y, w, 28), "流している途中…（押すと止める）", true)) V("stopset"); y += 34; }
            VHead(ref y, w, "場面のセット");
            if (vSets != null)
                foreach (var kv in vSets)
                {
                    if (VB(new Rect(0, y, 210, 32), kv.Key)) V("set run " + kv.Key);
                    GUI.Label(new Rect(218, y + 6, w - 218, 22), kv.Value, tiny);
                    y += 37;
                }
            VHead(ref y, w, "自分で作る");
            if (VerifyTool.Recording == null)
            {
                if (VB(new Rect(0, y, w, 30), "手順の記録を始める")) V("set record");
                y += 36;
                GUI.Label(new Rect(0, y, w, 22), "始めてから、このパネルで起こしたことを順に覚える", tiny); y += 26;
            }
            else
            {
                int q = VGrid(ref y, w, 2, new[] { "記録を終えてセットにする（" + VerifyTool.Recording.Count + "手順）", "記録をやめる" });
                if (q == 0) { V("set save"); vSetsAt = -99f; } else if (q == 1) V("set cancel");
            }
            VHead(ref y, w, "さっき起こしたこと（押すともう一度）");
            for (int i = 0; i < Mathf.Min(12, VerifyTool.History.Count); i++) { if (VB(new Rect(0, y, w, 26), VerifyTool.History[i])) { V(VerifyTool.History[i]); break; } y += 30; }
        }
    }
}

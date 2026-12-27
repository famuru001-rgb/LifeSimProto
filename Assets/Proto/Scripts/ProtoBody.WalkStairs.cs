using UnityEngine;

namespace LifeSimProto
{
    public partial class SimCharacter
    {
        // 次の通過点を読むだけ。校舎の共通の踊り場で、反対の階段を先に拾わないために使う。
        internal bool WalkWaypoint(out Vector3 target)
        {
            target = path.Count > 0 ? path[0] : default;
            return path.Count > 0;
        }
    }

    // 経路に登録された階段は、足元の点だけでなく階段全体の向きと段数で次の足場を決める。
    // 表示用の骨だけを動かす。住人の目的地と経路には書き込まない。
    public partial class ProtoBody
    {
        Stair walkFlight;
        // 浜の階段だけは階の経路に登録されず GroundLift が坂として扱う。
        // Beach_Stairs_Model の中央を実測。海岸の座標を使い、岸の位置を固定しない。
        static Stair shoreFlight;
        bool onShoreFlight;
        const float ShoreTread = .375f;
        const int ShoreCount = 15;
        const float ShoreRise = 2.579f / (ShoreCount - 1);
        static Stair ShoreSteps()
        {
            if (shoreFlight != null) return shoreFlight;
            float along = CampusPreview.StairAlongPos;
            Vector3 bottom = CampusPreview.ShoreW(along, CampusPreview.ShoreBank - 5.8f);
            Vector3 top = bottom + CampusPreview.ShoreIn(along) * (ShoreTread * ShoreCount);
            bottom.y = -2.8f; top.y = .05f;
            shoreFlight = new Stair { bottom = bottom, top = top };
            return shoreFlight;
        }
        float ApproachLevel()
        {
            if (!onShoreFlight) return walkOrigin.y;
            float a = ascending ? stairAlong : stairsRun - stairAlong;
            return a < 1f ? -2.790f + a * .034f : 0f;
        }
        bool ascending, leaveFlight, turnLanding;
        Vector3 landingOrigin, stairAxis;
        float landingY;
        // ゲーム側は最後の通過点を越えてから階の高さに戻る。足裏は踊り場に載せたままにする。
        void WalkLanding()
        {
            if (!leaveFlight) return;
            float d = Mathf.Abs(landingY - walkOrigin.y);
            if (d < .001f || d > .4f || Horizontal(walkOrigin - landingOrigin) > 3.4f) leaveFlight = false;
            else walkOrigin.y = landingY;
        }
        float tread, riser, stairsRun, firstY, finalY, stairAlong, stairAhead, stairMark;
        float stairFade, stairShift;
        int stairParity;

        static float Horizontal(Vector3 d) => Mathf.Sqrt(d.x * d.x + d.z * d.z);

        void DetectFlight()
        {
            stairFade = 0; onShoreFlight = false;
            if (!walkTracking) leaveFlight = false;
            if (!GroundEnabled || testMode || sim == null || sim.World == null)
            {
                walkFlight = null;
                return;
            }
            Stair match = null;
            float score = float.PositiveInfinity;
            bool up = false;
            Vector3 edgeShift = Vector3.zero;
            bool hasRoute = sim.WalkWaypoint(out var target);
            turnLanding = false;
            foreach (var flight in sim.World.stairs)
            {
                if (flight == null) continue;
                Vector3 delta = flight.top - flight.bottom;
                float run = Horizontal(delta);
                if (run < .8f || delta.y < .3f) continue;
                Vector3 dir = new Vector3(delta.x / run, 0, delta.z / run);
                float facing = Vector3.Dot(dir, walkForward);
                // 校舎では段の手前と踊り場の出口に直角の曲がり角がある。
                Vector3 approach = flight.bottomApproach - flight.bottom;
                Vector3 lateral = approach - Vector3.Dot(approach, dir) * dir;
                bool corner = lateral.sqrMagnitude > 1.44f;
                bool onWay = false;
                if (hasRoute && corner)
                {
                    bool entry = target == flight.UpBottom || target == flight.UpTop;
                    bool exit = target == flight.DownTop || target == flight.DownBottom;
                    onWay = entry || exit;
                    if (onWay) facing = entry ? 1 : -1;
                    else if (walkFlight != flight && target != flight.topApproach && target != flight.bottomApproach) continue;
                }
                float pos = Vector3.Dot(walkOrigin - flight.bottom, dir);
                bool nearBottom = pos < run * .5f;
                if (corner && (pos < .4f || pos > run - .4f) && Mathf.Abs(facing) < .61f)
                    facing = Vector3.Dot(lateral.normalized, walkForward) * (nearBottom ? -1 : 1);
                if (Mathf.Abs(facing) < (corner ? .52f : .7f)) continue;
                Vector3 rel = walkOrigin - (facing > 0 ? flight.UpBottom : flight.DownBottom);
                float u = Vector3.Dot(rel, dir);
                if (u < -1.02f || u > run + 1.02f) continue;
                float x = Mathf.Abs(rel.x * dir.z - rel.z * dir.x);
                float h = Mathf.Abs(rel.y - Mathf.Clamp01(u / run) * delta.y);
                // 踊り場で前後二つの階段が候補になる。経路の端から遠い方を除く。
                float cost = x + h + Mathf.Abs(u - Mathf.Clamp(u, 0f, run)) - (onWay ? 1.75f : 0);
                if (x > (corner ? 1.64f : .68f) || h > .46f || cost >= score) continue;
                Vector3 change = Vector3.zero;
                if (corner)
                {
                    // 移動処理は通過点の少し手前で次の点に向きを変える。足元だけ縁の外まで運ぶ。
                    float side = Mathf.Max(0, x - .13f);
                    float edge = Ease((1.10f - (nearBottom ? u : run - u)) / .78f);
                    float extend = edge * side * .77f;
                    u += (nearBottom ? -1f : 1f) * extend;
                    if (u < -1.02f || u > run + 1.02f) continue;
                    change = dir * ((nearBottom ? -1 : 1) * Mathf.Min(extend, .29f) * Ease((1.36f - x) / .68f)
                        * Ease((Mathf.Min(u, run - u) + 1.02f) / .52f));
                }
                edgeShift = change;
                turnLanding = corner;
                score = cost; match = flight; up = facing > 0;
                stairAxis = dir;
                stairAlong = up ? u : run - u;
                stairsRun = run;
            }
            if (match == null && walkOrigin.y <= .20f && walkOrigin.y >= -3.2f && CampusPreview.PoolBeachOn)
            {
                Stair f = ShoreSteps();
                Vector3 rel = walkOrigin - f.bottom;
                Vector3 dir = f.top - f.bottom; dir.y = 0; dir.Normalize();
                float z = Vector3.Dot(rel, dir);
                float facing = Vector3.Dot(dir, walkForward);
                float x = Mathf.Abs(rel.x * dir.z - rel.z * dir.x);
                const float run = ShoreCount * ShoreTread;
                if (z >= -1.18f && z <= run + 1.18f && x < 1.12f && Mathf.Abs(facing) > .78f &&
                    Mathf.Abs(rel.y - Mathf.Clamp01(z / run) * (f.top.y - f.bottom.y)) < .5f)
                {
                    match = f; onShoreFlight = true; up = facing > 0;
                    stairAlong = up ? z : run - z;
                    stairsRun = run;
                }
            }
            if (match == null) { walkFlight = null; WalkLanding(); return; }

            walkOrigin += edgeShift;
            bool newFlight = match != walkFlight || up != ascending;
            walkFlight = match; ascending = up;
            if (newFlight)
            {
                firstY = up ? match.bottom.y : match.top.y;
                finalY = up ? match.top.y : match.bottom.y;
                float height = Mathf.Abs(finalY - firstY);
                // 最下段の高さから段数を求める。踏み面が無い場所は経路を等分する。
                Vector3 low = Vector3.Lerp(match.UpBottom, match.UpTop, .016f);
                low.y = match.bottom.y + .43f;
                int n = Mathf.Max(2, Mathf.RoundToInt(height / .22f));
                if (Physics.Raycast(low, Vector3.down, out RaycastHit hit, .47f, GroundMask, QueryTriggerInteraction.Ignore) && hit.normal.y > .97f)
                {
                    float a = hit.point.y - match.bottom.y;
                    if (a > .08f && a < .35f) n = Mathf.RoundToInt(height / a);
                }
                if (onShoreFlight) n = ShoreCount;
                int span = stairsRun / n < .205f && n % 2 == 0 ? 2 : 1;
                tread = stairsRun * span / n;
                riser = height * span / n;
                stairMark = up ? tread - Mathf.Max(walkLeft.front, walkRight.front) - .045f :
                    Mathf.Max(walkLeft.back, walkRight.back) + .035f;
                stairAhead = .44f * tread;
                float q = (stairAlong + stairAhead - stairMark) / tread;
                stairParity = Mathf.RoundToInt(StridePhase / 16f - q);
                stairShift = walkTracking ? StridePhase - (q + stairParity) * 16f : 0f;
            }
            if (!onShoreFlight && stairAlong >= stairsRun - .34f)
            {
                landingOrigin = walkOrigin; leaveFlight = true;
                landingY = finalY;
                walkOrigin.y = finalY;
            }
            else if (stairAlong < 0f && !onShoreFlight) walkOrigin.y = firstY;
            else if (stairAlong > 0f) leaveFlight = false;
            float lead = onShoreFlight ? 1.18f : 1.02f;
            stairFade = Ease((stairAlong + lead) / .67f) * Ease((stairsRun + lead - stairAlong) / .67f);
        }

        // 足を置く段の番号と歩行の時刻は必ず同じ補間から算出する。
        float FlightProgress => (stairAlong + stairAhead - stairMark) / tread
            + stairShift * (1f - Ease((stairAlong + (onShoreFlight ? 1.18f : 1.02f)) / .58f)) / 16f;
        float FlightPhase() => Mathf.Repeat((FlightProgress + stairParity) * 16f, 32f);

        float Level(int i)
        {
            if (onShoreFlight)
            {
                int k = ascending ? i : ShoreCount - 1 - i;
                if (k < 0) return -2.800f + (k + 1) * .013f;
                if (k >= ShoreCount) return 0f;
                return .0545f - (ShoreCount - 1 - k) * ShoreRise;
            }
            float y = ascending ? firstY + (i + 1) * riser : firstY - i * riser;
            return Mathf.Clamp(y, Mathf.Min(firstY, finalY), Mathf.Max(firstY, finalY));
        }

        float ClimbHeight()
        {
            int step = Mathf.FloorToInt(FlightProgress);
            float phase = Mathf.Repeat(StridePhase, 16f);
            // 足の前後移動を待つ間も、腰は次の段の高さへ少しずつ運ぶ。
            // 浜の端は縁石があるので、専用の上げ下げと時間を合わせる。
            if (!onShoreFlight)
            {
                float t = phase / 16f;
                float z = t - .28f * Mathf.Sin(t * 2f * Mathf.PI) / (2f * Mathf.PI);
                return ascending
                    ? Mathf.Lerp(Level(step - 1), Level(step), z)
                    : Mathf.Lerp(Level(step), Level(step + 1), z);
            }
            return ascending
                ? Mathf.Lerp(Level(step - 1), Level(step), Ease((phase - 1f) / 12.5f))
                : Mathf.Lerp(Level(step), Level(step + 1), Ease((phase - 2f) / 13.5f));
        }

        void ClimbFoot(WalkSide s, float x)
        {
            int i = Mathf.FloorToInt(FlightProgress);
            if (s.phase >= 16) --i;
            // 支える足へ早めに重さを移す。上るときは縁を越すまで前へ出さず、
            // 下るときは逆に、靴のかかとが段を抜けてから足を下ろす。
            float start = onShoreFlight ? 18.5f : 16.9f;
            float t = Mathf.Clamp01((s.phase - start) / (32f - start));
            float h = Level(i), next = Level(i + 2);
            bool single = Mathf.Abs(h - next) < riser * 1.5f;
            float trigger = single ? (turnLanding ? .295f : .38f) : .365f;
            float span = single ? (turnLanding ? .623f : .568f) : .83f;
            if (onShoreFlight)
            {
                trigger = .18f;
                span = single ? .395f : .65f;
            }
            float u = ascending ? Ease((t - trigger) / (1f - trigger))
                : Ease(t / (onShoreFlight ? .78f : 1f - trigger - .039f));
            float v = ascending ? Ease(t / span) : Ease((t - (1 - span)) / span);
            int from = ascending ? i : ShoreCount - 1 - i;
            bool overEdge = onShoreFlight && (ascending ? (from == 13 || from == 14) : (from == 15 || from == 16));
            if (overEdge) u = Ease((t - .185f) / .63f);
            float mark = stairMark;
            if (onShoreFlight)
            {
                // 砂の手前と上端の縁の両側に、靴一足が載る余白を取る。
                float SafeMark(int k)
                {
                    if (ascending && k >= ShoreCount) return Mathf.Max(stairMark, s.back + .085f);
                    if (!ascending && k < 0) return Mathf.Min(stairMark, tread - s.front - .101f);
                    if (ascending && k < 0) return Mathf.Min(stairMark, tread - s.front - .085f);
                    return stairMark;
                }
                mark = Mathf.Lerp(SafeMark(i), SafeMark(i + 2), u);
            }
            float z = (i + 2f * u) * tread + mark - stairAlong;
            z += s.flat * (s.pitch + (ascending ? 1f : 3f)) * Mathf.Deg2Rad;
            Vector3 at = walkOrigin + walkAcross * x + walkForward * z;
            if (!onShoreFlight)
            {
                // 横から入るときは靴の幅、斜めに出るときはかかとも含めて、上の段に入らない位置へ。
                float face = Vector3.Dot(walkForward, stairAxis);
                float ext = Mathf.Max(0, face) * (s.front + .016f) + Mathf.Max(0, -face) * (s.back + .018f)
                    + .059f * Mathf.Abs(Vector3.Dot(walkAcross, stairAxis));
                float high = ascending ? i + 1 + 2f * u : stairsRun / tread - i - 2f * u;
                float limit = Mathf.Max(0, high * tread);
                float overshoot = Vector3.Dot(at - walkFlight.bottom, stairAxis) + ext - limit;
                at -= stairAxis * (Mathf.Clamp(overshoot, 0, .29f) * Ease((stairsRun - limit) / (.82f * tread)));
                if (turnLanding && !ascending && h > finalY + .5f * riser && h < finalY + 1.5f * riser)
                {
                    // 校舎の最後は細い二段で一歩。体を横に向けても、後足を一段低い所まで引きずらない。
                    float first = .5f * tread + .020f;
                    float leave = Ease((t - .04f) / .42f);
                    float shortfall = first - Vector3.Dot(at - walkFlight.bottom, stairAxis);
                    at += stairAxis * (Mathf.Clamp(shortfall, 0, .21f) * (1f - leave));
                }
            }
            float weight = Mathf.Max(stairFade, Ease((stairAlong + .62f) / .42f) * Ease((stairsRun + .64f - stairAlong) / .21f));
            s.goal = Vector3.Lerp(s.goal, at, weight);
            s.level = Mathf.Lerp(s.level, Mathf.Lerp(h, next, v), weight);
            float arc = Mathf.Sin(t * Mathf.PI);
            s.lift = Mathf.Lerp(s.lift, .058f * arc * arc, weight);
            // 上端の縁を越えるときは、先に膝を上げてから前へ運び、下ろす時間もとる。
            if (overEdge) s.lift += .163f * Ease(t / .36f) * Ease((1f - t) / .36f);
            s.normal = Vector3.up;
            s.contactLevel = h;
            s.landingLevel = next;
        }
    }
}

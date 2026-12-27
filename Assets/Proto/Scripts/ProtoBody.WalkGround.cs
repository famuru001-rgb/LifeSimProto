using UnityEngine;

namespace LifeSimProto
{
    public partial class ProtoBody
    {
        // 元の接地処理は移動経路上の高さが基準。砂浜で歩き始める前や停止直後は
        // 表示にすでに高低差が入っており、足を経路まで持ち上げると脚が反転してしまう。
        bool LowerShore(BodyPose pose)
        {
            return StrideEnabled && !testMode && pose == BodyPose.Stand && CampusPreview.PoolBeachOn &&
                transform.position.y < .5f && model.position.y < transform.position.y - .01f &&
                CampusPreview.GroundLift(transform.position) < -.01f;
        }
        void UpdateWalkGround(float dt, BodyPose pose, bool on)
        {
            UpdateGround(dt, pose, on && !LowerShore(pose));
        }

        // 浜辺では移動経路の高さと砂や踏み面の高さが異なる。歩き始めと停止後も
        // 髪や服が腰より高い架空の床で押し上げられないよう、表示側の足元にそろえる。
        void PrepareWalkHits(BodyPose pose, bool special)
        {
            PrepareExtraHits(pose);
            if (pose == BodyPose.Stand && !special) GuideWalkStrands();
            if (!special && LowerShore(pose)) extraFloorY = model.position.y;
        }

        // 通路の下の島を誤って踏まない。坂と階段では足元より低い面も使う。
        bool WalkSurface(Vector3 p, out float y, out Vector3 normal)
        {
            y = walkOrigin.y; normal = Vector3.up;
            if (!GroundEnabled || testMode) return false;
            p.y = walkOrigin.y + .54f;
            if (!Physics.Raycast(p, Vector3.down, out RaycastHit hit, 1.15f, GroundMask, QueryTriggerInteraction.Ignore)
                || hit.normal.y < .72f) return false;
            // 位置がずれた階段モデルや別の階を、目の前の小さな段差として乗り越えない。
            if (Mathf.Abs(hit.point.y - walkOrigin.y) > .35f) return false;
            if (hit.point.y < walkOrigin.y - .022f && hit.normal.y > .9996f && !NameHas(hit.transform, StairWords)) return false;
            normal = hit.normal; y = hit.point.y;
            return true;
        }

        float SurfaceAt(WalkSide s, Vector3 pos, Vector3 dir, out Vector3 n)
        {
            bool hit = WalkSurface(pos, out float y, out n);
            if (!hit && !walkTerrain) return y;
            float top = y;
            float ahead = s.front + .072f;
            if (WalkSurface(pos + dir * ahead, out float toe, out _))
                top = Mathf.Max(top, toe + Vector3.Dot(n, dir) * ahead / n.y);
            if (WalkSurface(pos - dir * s.back, out float heel, out _))
                top = Mathf.Max(top, heel - Vector3.Dot(n, dir) * s.back / n.y);
            return top;
        }

        float AdjustTread(WalkSide s, Vector3 center, Vector3 dir)
        {
            if (!walkTerrain) return 0;
            WalkSurface(center, out float y, out Vector3 n);
            if (n.y < .9996f) return 0;
            WalkSurface(center + dir * (s.front + .080f), out float top, out _);
            WalkSurface(center - dir * (s.back + .055f), out float rear, out _);
            float sign = top > y + .035f ? -1 : rear > y + .035f ? 1 : 0;
            if (sign == 0) return 0;
            float z = sign < 0 ? s.front + .080f : -s.back - .055f;
            for (int i = 1; i <= 5; i++)
            {
                float dz = .023f * i * sign;
                WalkSurface(center + dir * (z + dz), out float next, out _);
                if (next < y + .025f) return dz;
            }
            return 0;
        }

        bool walkTerrain;
        float strideFloor;
        void WalkFloor()
        {
            walkTerrain = false; strideFloor = walkOrigin.y;
            if (testMode || !GroundEnabled) return;
            WalkSurface(walkOrigin, out float h, out Vector3 n);
            WalkSurface(walkOrigin + walkForward * .5f, out float next, out _);
            WalkSurface(walkOrigin - walkForward * .5f, out float last, out _);
            walkTerrain = Mathf.Abs(next - last) > .018f || Mathf.Abs(h - walkOrigin.y) > .012f || n.y < .9996f;
            strideFloor = h;
        }

        // 着地前に次の段を見て足を上げ、下りでは前の段を越えるまで高さを保つ。
        void WalkLevel(WalkSide s, bool same, float startZ, float x)
        {
            if (same && s.locked)
            {
                Vector3 d = s.goal - s.planted; d.y = 0;
                s.level = s.lastLevel - Vector3.Dot(d, s.normal) / s.normal.y;
                s.contactLevel = s.level;
                return;
            }
            Vector3 dir = Quaternion.AngleAxis(s.heading, Vector3.up) * Vector3.forward;
            if (s.locked)
            {
                // 着地の予測と同じ位置を使い、段の角だけにつま先がかかるのを避ける。
                float offsetZ = AdjustTread(s, s.goal + walkForward * (s.phase * walkStep / 16f), dir);
                s.goal += walkForward * offsetZ;
                s.level = SurfaceAt(s, s.goal, dir, out s.normal);
                s.contactLevel = s.level;
            }
            else
            {
                float remain = (32f - s.phase) * walkStep / 16f;
                Vector3 landing = walkOrigin + walkAcross * x + walkForward * (startZ + remain);
                float shift = AdjustTread(s, landing, walkForward);
                landing += walkForward * shift;
                s.goal += walkForward * (shift * Ease((s.phase - 20f) / 9f));
                float h = SurfaceAt(s, landing, walkForward, out Vector3 floor);
                s.landingLevel = h;
                if (!walkReady) s.contactLevel = strideFloor;
                float up = h - s.contactLevel;
                float t = (s.phase - 19) / 13f;
                if (up > .018f)
                {
                    // つま先が段を越えるまで、前に運ぶより先に持ち上げる。
                    float hold = Mathf.Min(2.9f, 13f * t) * Ease((.65f - t) / .43f);
                    s.goal -= walkForward * (hold * walkStep / 16f);
                }
                float blend = up > 0 ? Ease(t * 3.4f) : Ease((t - .52f) / .48f);
                float arc = Mathf.Sin(Mathf.PI * t);
                s.level = Mathf.Lerp(s.contactLevel, h, blend);
                s.lift += Mathf.Min(.07f, Mathf.Abs(up) * .32f) * arc * arc;
                s.normal = Vector3.Slerp(s.contactNormal, floor, Ease(t));
                if (!walkReady) s.normal = floor;
            }
        }
    }
}

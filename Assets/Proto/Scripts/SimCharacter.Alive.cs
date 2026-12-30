using UnityEngine;

namespace LifeSimProto
{
    /// <summary>
    /// 生きて見える小さな動き（2026-12-30 famuru「OK」）のうち、だれを見るか・いつ跳ねるか。体の動きは ProtoBody.Alive.cs。
    /// ・あいさつした相手を見る（すれ違い）
    /// ・ひまなとき、ときどき近くの子やあたりを見る（間隔は指数分布）
    /// ・うれしい吹き出し（♪・♥・うれしい）や、気分が上がったときに、小さく跳ねる（ProtoBody.HopBook の子だけ）
    /// </summary>
    public partial class SimCharacter
    {
        public static bool AliveLook = true;
        SimCharacter greetLook; float greetLookUntil;
        float idleLookNext = -1f, idleLookUntil; SimCharacter idleLookWho; Vector3 idleLookAt;
        float hopReadyAt;

        /// <summary>あいさつした二人が、少しの間お互いを見る。</summary>
        void AliveGreet(SimCharacter o)
        {
            greetLook = o; greetLookUntil = Time.time + 1.6f;
            o.greetLook = this; o.greetLookUntil = Time.time + 1.6f;
        }

        bool AliveGreetLook(out Vector3 p, out string why)
        {
            p = Vector3.zero; why = null;
            if (!AliveLook || greetLook == null || Time.time > greetLookUntil || !greetLook.Present) return false;
            p = greetLook.HeadPos; why = "あいさつ（" + greetLook.displayName + "）";
            return true;
        }

        bool AliveIdleLook(out Vector3 p, out string why)
        {
            p = Vector3.zero; why = null;
            if (!AliveLook || classRoom || IsMoving || (state != State.Idle && state != State.Waiting && state != State.Sitting)) { idleLookUntil = 0f; return false; }
            float now = Time.time;
            if (idleLookNext < 0f) idleLookNext = now + 1f + ProtoBody.AliveExp(4f);
            if (now >= idleLookNext)
            {
                idleLookUntil = now + Random.Range(1.2f, 3.2f);
                idleLookNext = idleLookUntil + 1.5f + Mathf.Min(16f, ProtoBody.AliveExp(5f));
                idleLookWho = Random.value < 0.65f ? AliveNear() : null;
                float yaw = Random.Range(14f, 42f) * (Random.value < 0.5f ? -1f : 1f), pitch = Random.Range(-6f, 9f);
                idleLookAt = HeadPos + transform.rotation * Quaternion.Euler(pitch, yaw, 0f) * Vector3.forward * 3f;
            }
            if (now > idleLookUntil) return false;
            if (idleLookWho != null && idleLookWho.Present && Flat(idleLookWho.transform.position - transform.position).magnitude < 6f) { p = idleLookWho.HeadPos; why = "近くの子（" + idleLookWho.displayName + "）"; }
            else { p = idleLookAt; why = "あたり"; }
            return true;
        }

        SimCharacter AliveNear()
        {
            SimCharacter best = null; float bd = 4.5f;
            foreach (var o in world.residents)
            {
                if (o == null || o == this || !o.Present || o.state == State.Sleeping || o.state == State.Private || o.state == State.Bathing) continue;
                Vector3 d = o.transform.position - transform.position;
                float m = Flat(d).magnitude;
                if (Mathf.Abs(d.y) > 0.5f || m < 0.5f || Vector3.Angle(transform.forward, Flat(d)) > 85f) continue;
                m *= Random.Range(0.6f, 1.4f);
                if (m < bd) { bd = m; best = o; }
            }
            return best != null && world.AreaAt(best.transform.position) == world.AreaAt(transform.position) ? best : null;   // 壁の向こうの子は見ない
        }

        /// <summary>うれしい言葉の吹き出しで、ときどき跳ねる。</summary>
        void AliveJoyBubble(string t)
        {
            if (t.Contains("♪") || t.Contains("♥") || t.Contains("♡") || t.Contains("うれし") || t.Contains("嬉し") || t.Contains("わーい")) AliveJoyHop(0.35f);
        }

        void AliveJoyHop(float chance)
        {
            if (Time.time < hopReadyAt || Random.value > chance) return;
            var pb = GetComponent<ProtoBody>();
            if (pb != null && pb.Hop()) hopReadyAt = Time.time + 20f;     // 続けて何度も跳ねない
        }
    }
}

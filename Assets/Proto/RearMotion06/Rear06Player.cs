using UnityEngine;

namespace LifeSimProto.Rear06
{
    // Opt-in player. No GameObject, resident data, scene or save file is created on import.
    [DisallowMultipleComponent, AddComponentMenu("LifeSim/後背位/反応06 プレイヤー")]
    public sealed class Rear06Player : MonoBehaviour
    {
        [SerializeField] Rear06Take take;
        [SerializeField] bool playOnEnable = true;
        [SerializeField] bool loop = false;
        [SerializeField, Range(0f, 2f)] float speed = 1f;
        [SerializeField] bool showHair = true, showFluid = true, showSet = true;
        public Rear06Motion Motion { get; private set; }
        public bool Playing { get; private set; }
        public float Seconds => Motion?.TimeSeconds ?? 0f;
        public Rear06Take Take => take;
        double elapsed;
        int visible;

        void OnEnable()
        {
            if (take) Load(take, playOnEnable);
        }
        void OnDisable() => Clear();
        void Clear()
        {
            Playing = false;
            Motion?.Dispose();
            Motion = null;
            elapsed = 0;
        }
        int Flags => (showHair ? 1 : 0) + (showFluid ? 2 : 0) + (showSet ? 4 : 0);
        void ApplyView()
        {
            visible = Flags;
            Motion.SetView(Rear06Motion.View.Both, showHair, showFluid, showSet);
        }
        public void Load(Rear06Take value, bool play = true)
        {
            Clear();
            take = value;
            if (!take || !isActiveAndEnabled) return;
            Motion = new Rear06Motion(take, transform);
            ApplyView();
            Playing = play;
        }
        public void Seek(float seconds)
        {
            if (Motion == null) return;
            Motion.Sample(seconds);
            elapsed = Seconds;
        }
        public void Pause() => Playing = false;
        public void Play()
        {
            if (Motion == null) return;
            if (Seconds >= take.Duration) Seek(0);
            Playing = true;
        }
        void Update()
        {
            if (Motion?.Take != take) Load(take, playOnEnable);
            if (Motion == null) return;
            if (visible != Flags) ApplyView();
            if (!Playing || speed <= 0) return;
            elapsed += Time.deltaTime * speed;
            if (elapsed >= take.Duration)
            {
                if (loop) elapsed %= take.Duration;
                else { elapsed = take.Duration; Playing = false; }
            }
            Motion.Sample((float)elapsed);
        }
    }
}

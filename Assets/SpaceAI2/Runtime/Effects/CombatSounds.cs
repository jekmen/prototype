using UnityEngine;
using UnityEngine.Audio;

namespace SpaceAI2
{
    [CreateAssetMenu(menuName = "SpaceAI2/Combat Sounds", fileName = "Combat Sounds")]
    public class CombatSounds : ScriptableObject
    {
        [System.Serializable]
        public struct Sound
        {
            public AudioClip Clip;
            [Range(0f, 1f)] public float Volume;
            [Range(0.5f, 2f)] public float Pitch;
            [Tooltip("Audible distance in metres."), Min(1f)] public float Range;
        }

        public AudioMixerGroup Output;
        [Range(0f, 1f)] public float Volume = 1f;
        [Tooltip("Simultaneous one-shots per scene, plus one engine loop.")]
        [Range(4, 48)] public int Voices = 20;

        [Header("Weapons")]
        public Sound Cannon;
        public Sound Laser;
        public Sound Battery;
        public Sound PointDefense;
        public Sound Flak;
        public Sound Launch;

        [Header("Impacts")]
        public Sound Shield;
        public Sound Hull;
        public Sound Surface;

        [Header("Explosions")]
        public Sound Airburst;
        public Sound Warhead;
        public Sound Rupture;
        public Sound Ship;
        public Sound Reactor;

        [Header("Flight")]
        public Sound Engine;

        internal Sound Shot(WeaponKind kind, TurretRole? turret)
        {
            if (kind == WeaponKind.Laser) return Laser;
            if (kind == WeaponKind.Flak) return Flak;
            if (turret == TurretRole.PointDefense) return PointDefense;
            return turret.HasValue ? Battery : Cannon;
        }
    }
}

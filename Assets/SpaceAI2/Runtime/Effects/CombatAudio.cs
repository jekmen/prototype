using UnityEngine;

namespace SpaceAI2
{
    /// <summary>One bounded set of spatial voices per battle, shared by every ship.</summary>
    internal sealed class CombatAudio
    {
        private struct Voice
        {
            public AudioSource Source;
            public AudioClip Clip;
            public Vector3 Position;
            public double Start, End;
            public float Gain;
        }

        private readonly CombatSounds sounds;
        private readonly Voice[] voices;
        private readonly AudioSource engine;
        // Keep cosmetic pitch variation independent of simulation and weapon spread.
        private readonly System.Random random = new System.Random();
        private readonly AnimationCurve falloff = new AnimationCurve(
            new Keyframe(0f, 1f), new Keyframe(.04f, 1f), new Keyframe(.20f, .43f, -2f, -2f),
            new Keyframe(.50f, .13f, -.55f, -.55f), new Keyframe(1f, 0f));
        private float engineGain, engineThrust;
        private Vector3 enginePosition;

        public Transform Listener { get; set; }

        public CombatAudio(Transform parent, CombatSounds profile)
        {
            sounds = profile;
            voices = new Voice[Mathf.Clamp(sounds.Voices, 4, 48)];
            for (int i = 0; i < voices.Length; i++)
            {
                AudioSource source = CreateSource(parent, "Combat SFX");
                source.SetCustomCurve(AudioSourceCurveType.CustomRolloff, falloff);
                source.rolloffMode = AudioRolloffMode.Custom;
                voices[i].Source = source;
            }
            engine = CreateSource(parent, "Engine");
            engine.clip = sounds.Engine.Clip;
            engine.loop = true;
            engine.spatialBlend = .4f;
            // The mix already includes distance when comparing engines.
            engine.SetCustomCurve(AudioSourceCurveType.CustomRolloff, AnimationCurve.Constant(0f, 1f, 1f));
            engine.rolloffMode = AudioRolloffMode.Custom;
            engine.volume = 0f;
        }

        private AudioSource CreateSource(Transform parent, string name)
        {
            // Stay under the scene root so floating-origin shifts also move active sounds.
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            AudioSource source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.outputAudioMixerGroup = sounds.Output;
            source.spatialBlend = 1f;
            source.dopplerLevel = 0f;
            return source;
        }

        public void Play(CombatSounds.Sound sound, Vector3 point)
        {
            if (Listener == null || sound.Clip == null || sounds.Volume <= 0f || sound.Volume <= 0f) return;
            float distanceSquared = (point - Listener.position).sqrMagnitude;
            if (distanceSquared >= sound.Range * sound.Range) return;
            float gain = sound.Volume * falloff.Evaluate(Mathf.Sqrt(distanceSquared) / sound.Range);
            double now = AudioSettings.dspTime;
            int index = SelectVoice(sound.Clip, point, gain, now);
            if (index < 0) return;

            ref Voice voice = ref voices[index];
            AudioSource source = voice.Source;
            float pitch = sound.Pitch * (.94f + .12f * (float)random.NextDouble());
            source.transform.position = point;
            source.maxDistance = sound.Range;
            source.spread = distanceSquared < 40f * 40f ? 130f : 20f;
            source.clip = sound.Clip;
            source.pitch = pitch;
            source.volume = sound.Volume * sounds.Volume;
            source.Play();
            voice.Clip = sound.Clip;
            voice.Position = point;
            voice.Gain = gain;
            voice.Start = now;
            voice.End = now + sound.Clip.length / pitch;
        }

        private int SelectVoice(AudioClip clip, Vector3 point, float gain, double now)
        {
            int best = -1;
            float quietest = gain;
            for (int i = 0; i < voices.Length; i++)
            {
                ref Voice voice = ref voices[i];
                if (now >= voice.End)
                {
                    best = i;
                    quietest = 0f;
                    continue;
                }
                // Merge a salvo at the same mount. Let a full explosion replace a smaller burst
                // using the same recording if both happen during one physics step.
                if (voice.Clip == clip && now - voice.Start < .035 && (point - voice.Position).sqrMagnitude < 30f * 30f)
                    return gain > voice.Gain * 1.25f ? i : -1;
                if (quietest == 0f) continue;
                float remaining = (float)((voice.End - now) / (voice.End - voice.Start));
                float level = voice.Gain * remaining;
                if (level >= quietest) continue;
                quietest = level;
                best = i;
            }
            return best;
        }

        // ShipEffects already measures distance for each exhaust. Only the strongest nearby motor
        // needs a loop, even when the spectator changes ships during a large fight.
        public void OfferEngine(Vector3 point, float distanceSquared, float thrust)
        {
            if (Listener == null) return;
            float range = sounds.Engine.Range;
            if (distanceSquared >= range * range) return;
            float proximity = 1f - Mathf.Sqrt(distanceSquared) / range;
            float gain = proximity * proximity * thrust;
            if (gain <= engineGain) return;
            engineGain = gain;
            enginePosition = point;
            engineThrust = thrust;
        }

        public void MixEngine()
        {
            float target = Mathf.Min(1.5f, engineGain) * sounds.Engine.Volume * sounds.Volume;
            engineGain = 0f;
            if (target > 0f && engine.clip != null)
            {
                engine.transform.position = enginePosition;
                float pitch = sounds.Engine.Pitch * (.75f + .34f * engineThrust);
                engine.pitch = Mathf.MoveTowards(engine.pitch, pitch, Time.unscaledDeltaTime * 2f);
                if (!engine.isPlaying) engine.Play();
            }
            else if (!engine.isPlaying) return;
            engine.volume = Mathf.MoveTowards(engine.volume, target, Time.unscaledDeltaTime);
            if (engine.volume == 0f) engine.Stop();
        }

        public void Stop()
        {
            Listener = null;
            for (int i = 0; i < voices.Length; i++)
            {
                voices[i].Source.Stop();
                voices[i].End = 0d;
            }
            engine.Stop();
            engine.volume = engineGain = 0f;
        }
    }
}

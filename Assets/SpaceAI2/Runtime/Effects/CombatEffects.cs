using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace SpaceAI2
{
    /// <summary>
    /// Plays pooled particles and spatial sounds for shots, hits and explosions in one scene.
    /// </summary>
    [DisallowMultipleComponent]
    public class CombatEffects : MonoBehaviour
    {
        [Header("Prefabs")]
        [SerializeField] private ParticleSystem muzzleFlash;
        [SerializeField] private ParticleSystem hullHit;
        [SerializeField] private ParticleSystem shieldHit;
        [SerializeField] private ParticleSystem surfaceHit;
        [SerializeField] private ParticleSystem shipExplosion;
        [SerializeField] private ParticleSystem missileExplosion;
        [SerializeField] private ParticleSystem breachVent;
        [SerializeField] private ParticleSystem driveRupture;
        [SerializeField] private ParticleSystem reactorRupture;
        [Tooltip("Attached to every ship nozzle by ShipEffects.")]
        [SerializeField] private ParticleSystem engineExhaust;
        [Tooltip("Follows each missile and torpedo while its motor burns, scaled by the profile's width.")]
        [SerializeField] private ParticleSystem missileFlame;
        [Tooltip("The SpaceAI2/Effects/Shield material ShipEffects draws around a ship when its shield is hit.")]
        [SerializeField] private Material shieldMaterial;

        [Header("Audio")]
        [SerializeField] private CombatSounds sounds;

        [Header("Limits")]
        [Tooltip("Small effects farther than this from the camera are skipped.")]
        [SerializeField, Min(10f)] private float cullDistance = 1500f;
        [SerializeField, Min(10f)] private float explosionCullDistance = 4000f;
        [Tooltip("Most copies of one effect alive at once; the oldest is reused past this.")]
        [SerializeField, Min(1)] private int maxPerEffect = 48;
        [Tooltip("Idle copies of each explosion prefab to prepare at scene start, one per frame.")]
        [SerializeField, Min(0)] private int prewarmExplosions = 6;

        private static CombatEffects instance;

        private readonly Dictionary<ParticleSystem, Pool> pools = new Dictionary<ParticleSystem, Pool>();
        private readonly Dictionary<int, ParticleSystem> flames = new Dictionary<int, ParticleSystem>();
        private readonly HashSet<int> liveIds = new HashSet<int>();
        private readonly List<int> staleIds = new List<int>();
        private ParticleSystem.Particle[] shiftBuffer = new ParticleSystem.Particle[256];
        private ProjectileSystem projectiles;
        private MissileSystem missiles;
        private Transform view;
        private CombatAudio soundPlayer;

        public CombatSounds Sounds { get => sounds; set => sounds = value; }
        public ParticleSystem EngineExhaust => engineExhaust;
        public ParticleSystem BreachVent { get => breachVent; set => breachVent = value; }
        public ParticleSystem DriveRupture { get => driveRupture; set => driveRupture = value; }
        public ParticleSystem ReactorRupture { get => reactorRupture; set => reactorRupture = value; }

        public Material ShieldMaterial
        {
            get => shieldMaterial;
            set => shieldMaterial = value;
        }

        /// <summary>The unit sphere the shield is drawn on; the shader expects a radius of 0.5.</summary>
        public Mesh ShieldMesh { get; private set; }

        public static bool TryGet(out CombatEffects effects)
        {
            if (instance == null) instance = FindFirstObjectByType<CombatEffects>();
            effects = instance;
            return effects != null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => instance = null;

        public void SetPrefabs(ParticleSystem muzzle, ParticleSystem hull, ParticleSystem shield, ParticleSystem surface,
            ParticleSystem ship, ParticleSystem missile, ParticleSystem exhaust, ParticleSystem flame)
        {
            missileFlame = flame;
            muzzleFlash = muzzle;
            hullHit = hull;
            shieldHit = shield;
            surfaceHit = surface;
            shipExplosion = ship;
            missileExplosion = missile;
            engineExhaust = exhaust;
        }

        private void Awake()
        {
            instance = this;
            ShieldMesh = Resources.GetBuiltinResource<Mesh>("New-Sphere.fbx");
            if (sounds != null) soundPlayer = new CombatAudio(transform, sounds);
        }

        private void OnEnable()
        {
            SpaceAI.OriginShifted += OnOriginShifted;
            if (soundPlayer != null) soundPlayer.Listener = Camera.main != null ? Camera.main.transform : null;
        }

        // The weapon systems may be created lazily by the first shot, so this keeps looking until both are found.
        private void Connect()
        {
            if (projectiles == null && ProjectileSystem.TryGet(out projectiles))
            {
                projectiles.MuzzleFired += OnFired;
                projectiles.Impact += OnImpact;
                projectiles.Detonated += OnBurst;
            }
            if (missiles == null && MissileSystem.TryGet(out missiles))
            {
                missiles.Launched += OnMissileLaunched;
                missiles.Detonated += OnMissileDetonated;
                missiles.Expired += OnMissileExpired;
                if (missileFlame != null) missiles.DrawFlames = false;
            }
        }

        private void OnDisable()
        {
            SpaceAI.OriginShifted -= OnOriginShifted;
            soundPlayer?.Stop();
        }

        private void OnDestroy()
        {
            if (instance == this) instance = null;
            if (projectiles != null)
            {
                projectiles.MuzzleFired -= OnFired;
                projectiles.Impact -= OnImpact;
                projectiles.Detonated -= OnBurst;
            }
            if (missiles != null)
            {
                missiles.Launched -= OnMissileLaunched;
                missiles.Detonated -= OnMissileDetonated;
                missiles.Expired -= OnMissileExpired;
                missiles.DrawFlames = true;
            }
        }

        private IEnumerator Start()
        {
            Connect();
            // Spread instantiation over the approach, before the first volley lands.
            int count = Mathf.Min(prewarmExplosions, maxPerEffect);
            for (int i = 0; i < count; i++)
            {
                if (shipExplosion != null)
                {
                    GetPool(shipExplosion).ReserveOne(count);
                    yield return null;
                }
                if (missileExplosion != null)
                {
                    GetPool(missileExplosion).ReserveOne(count);
                    yield return null;
                }
                if (breachVent != null)
                {
                    GetPool(breachVent).ReserveOne(count);
                    yield return null;
                }
                if (driveRupture != null && i < 4)
                {
                    GetPool(driveRupture).ReserveOne(Mathf.Min(count, 4));
                    yield return null;
                }
                if (reactorRupture != null && i < 2)
                {
                    GetPool(reactorRupture).ReserveOne(Mathf.Min(count, 2));
                    yield return null;
                }
            }
        }

        // Consume all the engine levels submitted in LateUpdate, regardless of script order.
        private void Update() => soundPlayer?.MixEngine();

        internal void Engine(Vector3 point, float distanceSquared, float thrust) =>
            soundPlayer?.OfferEngine(point, distanceSquared, thrust);

        private void LateUpdate()
        {
            Connect();
            view = Camera.main != null ? Camera.main.transform : null;
            if (soundPlayer != null) soundPlayer.Listener = view;
            if (missileFlame != null && missiles != null && (missiles.Count > 0 || flames.Count > 0)) MoveFlames();
        }

        // Missiles are drawn one physics step behind, like the ships, so the flames use the same timeline.
        private void MoveFlames()
        {
            float behind = Time.time - Time.fixedTime - Time.fixedDeltaTime;
            int moved = 0;
            for (int i = 0; i < missiles.Count; i++)
            {
                MissileTrack track = missiles[i];
                bool burning = track.Age < track.Profile.BurnTime;
                if (!flames.TryGetValue(track.Id, out ParticleSystem flame))
                {
                    // Missiles launched out of range get their flame once they come close.
                    if (!burning || !IsNear(track.Position) || !StartFlame(track, out flame)) continue;
                }
                moved++;
                if (!burning || flame == null)
                {
                    StopFlame(track.Id);
                    continue;
                }
                Vector3 direction = track.Velocity.sqrMagnitude > 0.01f ? track.Velocity.normalized : Vector3.forward;
                Vector3 tail = track.Position + track.Velocity * behind - direction * (track.Profile.Length * 0.5f);
                flame.transform.SetPositionAndRotation(tail, Quaternion.LookRotation(-direction));
            }
            if (moved < flames.Count) DropStaleFlames();
        }

        // MissileSystem.Clear removes missiles without events; their flames would otherwise burn on.
        private void DropStaleFlames()
        {
            liveIds.Clear();
            for (int i = 0; i < missiles.Count; i++) liveIds.Add(missiles[i].Id);
            staleIds.Clear();
            foreach (int id in flames.Keys)
                if (!liveIds.Contains(id)) staleIds.Add(id);
            foreach (int id in staleIds) StopFlame(id);
        }

        private void StopFlame(int id)
        {
            if (!flames.TryGetValue(id, out ParticleSystem flame)) return;
            flames.Remove(id);
            if (flame != null) flame.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }

        /// <summary>True when small effects at the point are close enough to the camera to be worth playing.</summary>
        public bool IsNear(Vector3 point) => IsNear(point, out _);

        internal bool IsNear(Vector3 point, out float distanceSquared)
        {
            distanceSquared = view == null ? 0f : (view.position - point).sqrMagnitude;
            return distanceSquared <= cullDistance * cullDistance;
        }

        public void Hit(Vector3 point, Vector3 normal, bool shield)
        {
            if (shield) ShieldImpact(null, point, normal, default, 1f);
            else
            {
                soundPlayer?.Play(sounds.Hull, point);
                Play(hullHit, point, Rotation(normal), 1f, cullDistance);
            }
        }

        internal void ShieldImpact(Transform model, Vector3 point, Vector3 normal, Color tint, float scale)
        {
            soundPlayer?.Play(sounds.Shield, point);
            ParticleSystem flash = Play(shieldHit, point, Rotation(normal), scale, cullDistance);
            if (flash == null) return;
            if (model != null) flash.transform.SetParent(model, true);
            var main = flash.main;
            main.startColor = model != null ? Color.Lerp(tint, Color.white, 0.18f) : shieldHit.main.startColor;
            if (flash.transform.childCount == 0 || !flash.transform.GetChild(0).TryGetComponent(out ParticleSystem sparks)) return;
            main = sparks.main;
            if (model != null) main.startColor = Color.Lerp(tint, Color.white, 0.52f);
            else if (shieldHit.transform.GetChild(0).TryGetComponent(out ParticleSystem source)) main.startColor = source.main.startColor;
        }

        public void Explosion(Vector3 point, float scale, bool ship)
        {
            soundPlayer?.Play(ship ? sounds.Ship : sounds.Warhead, point);
            Detonate(ship ? shipExplosion : missileExplosion, point, scale, Quaternion.identity, Vector3.zero, null);
        }

        internal bool CanSeeExplosion(Vector3 point) =>
            view == null || (view.position - point).sqrMagnitude <= explosionCullDistance * explosionCullDistance;

        internal void Blast(Vector3 point, Vector3 normal, float scale, Vector3 velocity)
        {
            soundPlayer?.Play(sounds.Airburst, point);
            Detonate(missileExplosion, point, scale, Rotation(normal), velocity, null);
        }

        internal void Rupture(Vector3 point, Vector3 normal, float scale, Vector3 velocity)
        {
            soundPlayer?.Play(sounds.Rupture, point);
            Detonate(driveRupture != null ? driveRupture : missileExplosion, point, scale, Rotation(normal), velocity, null);
        }

        internal void Reactor(Vector3 point, Quaternion rotation, float scale, Vector3 velocity)
        {
            soundPlayer?.Play(sounds.Reactor, point);
            Detonate(reactorRupture != null ? reactorRupture : shipExplosion, point, scale, rotation, velocity, null);
        }

        internal void Vent(Vector3 point, Vector3 normal, float scale, Vector3 velocity)
        {
            ParticleSystem jet = Play(breachVent, point, Rotation(normal), scale, cullDistance);
            if (jet != null && jet.TryGetComponent(out ExplosionBurst effect))
                effect.Ignite(null, velocity, scale, 0f);
        }

        internal void BreakUp(SpaceShip ship, Transform model, Mesh hull)
        {
            Transform pose = model != null ? model : ship.transform;
            soundPlayer?.Play(sounds.Ship, pose.position);
            Detonate(shipExplosion, pose.position, Mathf.Max(ship.Radius * 1.8f, 4f), pose.rotation, ship.Velocity, hull);
        }

        private void Detonate(ParticleSystem prefab, Vector3 point, float scale, Quaternion rotation, Vector3 velocity, Mesh hull)
        {
            ParticleSystem burst = Play(prefab, point, rotation, scale, explosionCullDistance);
            if (burst == null || !burst.TryGetComponent(out ExplosionBurst effect)) return;
            float distanceSquared = view != null ? (view.position - point).sqrMagnitude : 0f;
            effect.Ignite(hull, velocity, scale, distanceSquared);
        }

        private void OnFired(WeaponProfile weapon, SpaceShip owner, Vector3 origin, Vector3 direction,
            ProjectileSystem.ShotVisual visual)
        {
            soundPlayer?.Play(sounds.Shot(weapon.Kind, visual.Turret), origin);
            if (owner != null && !owner.VisualEffects) return;
            if (visual.Muzzle != null && visual.Flash != null)
            {
                bool rapid = visual.Turret == TurretRole.PointDefense;
                ParticleSystem burst = Play(visual.Flash, origin, visual.LocalAim, rapid ? 0.7f : 1f,
                    cullDistance, anchor: visual.Muzzle);
                if (burst != null && burst.TryGetComponent(out TurretFlash pulse))
                    pulse.Ignite(rapid, view != null ? (view.position - origin).sqrMagnitude : 0f);
                return;
            }
            ParticleSystem flash = Play(muzzleFlash, origin, Rotation(direction), 1f, cullDistance);
            if (flash == null) return;
            // The flash is shorter than a frame or two of flight, but it still has to ride with the ship.
            if (owner != null) flash.transform.SetParent(owner.transform, true);
            ParticleSystem.MainModule main = flash.main;
            main.startColor = weapon.TracerColor;
        }

        private void OnImpact(HitInfo hit)
        {
            // Ships show their own hits, split by shield and hull; this covers rocks and other colliders.
            if (hit.Ship != null) return;
            soundPlayer?.Play(sounds.Surface, hit.Point);
            Play(surfaceHit, hit.Point, Rotation(hit.Normal), 1f, cullDistance);
        }

        private void OnBurst(WeaponProfile weapon, Vector3 point) =>
            Blast(point, Vector3.zero, Mathf.Max(weapon.BlastRadius * 0.25f, 1f), Vector3.zero);

        private void OnMissileLaunched(MissileTrack track)
        {
            soundPlayer?.Play(sounds.Launch, track.Position);
            if (missileFlame != null) StartFlame(track, out _);
        }

        private bool StartFlame(MissileTrack track, out ParticleSystem flame)
        {
            // Flames outlive the small-effect pool limit: each one is held for the whole burn.
            flame = Play(missileFlame, track.Position, Rotation(-track.Velocity), track.Profile.Width,
                cullDistance, maxPerEffect * 4);
            if (flame == null) return false;
            // The pool may hand back a flame still held by an older missile when it is full.
            int stolen = 0;
            foreach (KeyValuePair<int, ParticleSystem> pair in flames)
                if (pair.Value == flame) stolen = pair.Key;
            if (stolen != 0) flames.Remove(stolen);
            Color color = track.Profile.FlameColor;
            ParticleSystem.MainModule main = flame.main;
            main.startColor = Color.Lerp(color, Color.white, 0.3f);
            if (flame.transform.childCount > 0 && flame.transform.GetChild(0).TryGetComponent(out ParticleSystem glow))
            {
                main = glow.main;
                main.startColor = new Color(color.r, color.g, color.b, 0.6f);
            }
            flames[track.Id] = flame;
            return true;
        }

        private void OnMissileDetonated(MissileTrack track, Vector3 point)
        {
            StopFlame(track.Id);
            Explosion(point, Mathf.Max(track.Profile.BlastRadius * 0.24f, 1f), false);
        }

        // Fuel out, hit before arming or shot down: a small pop instead of the warhead.
        private void OnMissileExpired(MissileTrack track)
        {
            StopFlame(track.Id);
            Blast(track.Position, Vector3.zero, Mathf.Max(track.Profile.Width * 2f, 0.6f), Vector3.zero);
        }

        private static Quaternion Rotation(Vector3 forward) =>
            forward.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(forward) : Quaternion.identity;

        private Pool GetPool(ParticleSystem prefab)
        {
            if (!pools.TryGetValue(prefab, out Pool pool)) pools[prefab] = pool = new Pool(prefab, transform);
            return pool;
        }

        private ParticleSystem Play(ParticleSystem prefab, Vector3 point, Quaternion rotation, float scale, float distance,
            int max = 0, Transform anchor = null)
        {
            if (prefab == null) return null;
            if (view != null && (view.position - point).sqrMagnitude > distance * distance) return null;
            Pool pool = GetPool(prefab);
            ParticleSystem effect = pool.Take(max > 0 ? max : maxPerEffect);
            Transform t = effect.transform;
            effect.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            Transform parent = anchor != null ? anchor : transform;
            if (t.parent != parent) t.SetParent(parent, false);
            if (anchor != null) t.SetLocalPositionAndRotation(Vector3.zero, rotation);
            else t.SetPositionAndRotation(point, rotation);
            t.localScale = pool.Scale * scale;
            if (!effect.gameObject.activeSelf) effect.gameObject.SetActive(true);
            effect.Play(true);
            return effect;
        }

        private void OnOriginShifted(Vector3 offset)
        {
            foreach (Pool pool in pools.Values)
                foreach (ParticleSystem effect in pool.Items)
                {
                    if (effect == null || effect.transform.parent != transform || !effect.IsAlive(true)) continue;
                    effect.transform.position -= offset;
                    foreach (ParticleSystem system in effect.GetComponentsInChildren<ParticleSystem>())
                        ShiftParticles(system, offset);
                }
        }

        private void ShiftParticles(ParticleSystem system, Vector3 offset)
        {
            if (system.main.simulationSpace != ParticleSystemSimulationSpace.World || system.particleCount == 0) return;
            if (shiftBuffer.Length < system.particleCount) shiftBuffer = new ParticleSystem.Particle[system.main.maxParticles];
            int count = system.GetParticles(shiftBuffer);
            for (int i = 0; i < count; i++) shiftBuffer[i].position -= offset;
            system.SetParticles(shiftBuffer, count);
        }

        private sealed class Pool
        {
            public readonly List<ParticleSystem> Items = new List<ParticleSystem>();
            public readonly Vector3 Scale;
            private readonly ParticleSystem prefab;
            private readonly Transform parent;
            private int next;

            public Pool(ParticleSystem prefab, Transform parent)
            {
                this.prefab = prefab;
                this.parent = parent;
                Scale = prefab.transform.localScale;
            }

            private ParticleSystem Create()
            {
                ParticleSystem created = Object.Instantiate(prefab, parent);
                created.name = prefab.name;
                Items.Add(created);
                return created;
            }

            public void ReserveOne(int count)
            {
                if (Items.Count >= count) return;
                ParticleSystem copy = Create();
                copy.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                copy.gameObject.SetActive(false);
            }

            public ParticleSystem Take(int max)
            {
                Items.RemoveAll(item => item == null);
                for (int i = 0; i < Items.Count; i++)
                {
                    ParticleSystem item = Items[(next + i) % Items.Count];
                    if (item.IsAlive(true) && item.gameObject.activeInHierarchy) continue;
                    next = (next + i + 1) % Items.Count;
                    return item;
                }
                if (Items.Count < max) return Create();
                // All busy: reuse the one after the last handed out, which is the oldest.
                ParticleSystem oldest = Items[next];
                next = (next + 1) % Items.Count;
                return oldest;
            }
        }
    }
}

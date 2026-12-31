using UnityEngine;
using UnityEngine.Rendering;

namespace SpaceAI2
{
    /// <summary>
    /// Drives the exhaust, shield ripples and the ship's hit and death effects. A destroyed subsystem
    /// explodes and stays charred until restored. <see cref="SpaceShip"/> adds this if missing.
    /// </summary>
    [DisallowMultipleComponent, RequireComponent(typeof(SpaceShip))]
    public class ShipEffects : MonoBehaviour
    {
        [Tooltip("Nozzle positions in the model's local space. The defaults fit Vigil.")]
        [SerializeField] private Vector3[] nozzles = { new Vector3(-3.74f, -0.273f, -7.045f), new Vector3(3.74f, -0.273f, -7.045f) };
        [Tooltip("Particle prefab for this hull. Empty uses the scene's Engine Exhaust.")]
        [SerializeField] private ParticleSystem exhaustPrefab;
        [Tooltip("Optional prefab per nozzle, in Nozzles order. Empty slots use the hull exhaust.")]
        [SerializeField] private ParticleSystem[] nozzlePrefabs;
        [Tooltip("Engine driving each nozzle. Leave empty on ships without individual engines.")]
        [SerializeField] private Subsystem[] nozzleEngines;
        [Tooltip("Size of the exhaust; the effect is made for a fighter's nozzles.")]
        [SerializeField, Min(0.1f)] private float exhaustScale = 1f;
        [Tooltip("Exhaust length at idle, as a share of full throttle.")]
        [SerializeField, Range(0f, 1f)] private float idle = 0.35f;
        [SerializeField, Min(1f)] private float boost = 1.6f;
        [Tooltip("Size of the shield ellipsoid in the model's local space. The default fits Vigil.")]
        [SerializeField] private Vector3 shieldSize = new Vector3(19f, 6f, 20f);

        [Header("Capital ship destruction")]
        [SerializeField] private Mesh fracturedHull;
        [SerializeField] private Material wreckMaterial;
        [SerializeField, Min(0.3f)] private float overloadTime = 1.45f;
        [SerializeField, Min(0.5f)] private float debrisLifetime = 2.4f;

        private const float ShieldFade = 1.25f;
        private static readonly int HitsId = Shader.PropertyToID("_Hits");
        private static readonly int EnergyId = Shader.PropertyToID("_Energy");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
        private static readonly int BurnsId = Shader.PropertyToID("_Burns");
        private static readonly Color CharColor = new Color(0.12f, 0.1f, 0.09f);
        private MaterialPropertyBlock charProperties;
        private System.Collections.Generic.List<MeshRenderer> partRenderers;
        private static readonly Color[] ShieldColors = { new Color(0.08f, 0.5f, 1f), new Color(1f, 0.18f, 0.08f) };

        private SpaceShip ship;
        private ShipHealth health;
        private CombatEffects effects;
        private readonly struct Exhaust
        {
            public readonly ParticleSystem Jet;
            public readonly Subsystem Engine;
            private readonly ExhaustPlume plume;
            private readonly float lifetime;

            public Exhaust(ParticleSystem jet, Subsystem engine)
            {
                Jet = jet;
                Engine = engine;
                plume = jet.GetComponentInChildren<ExhaustPlume>();
                lifetime = jet.main.startLifetimeMultiplier;
            }

            public void SetThrust(float thrust, float distanceSquared)
            {
                ParticleSystem.MainModule main = Jet.main;
                main.startLifetimeMultiplier = lifetime * thrust;
                if (plume != null) plume.SetThrust(thrust, distanceSquared);
            }
        }

        private Exhaust[] exhausts;
        private CapitalBreakup breakup;
        private MeshRenderer[] hullLevels;
        private MaterialPropertyBlock scorch;
        private Vector4[] burns;
        private Vector3 breachPoint;
        private float nextVent;
        private int ventIndex;
        public Transform Wreck => breakup != null && breakup.gameObject.activeSelf ? breakup.transform : null;
        private float thrust;
        private Transform model;
        private Mesh hull;
        // xyz: hit direction on the unit shield, w: hit time. The shader animates the last four.
        private readonly Vector4[] shieldHits = new Vector4[4];
        private Vector4 shieldEnergy;
        private float lastShieldHit = -100f;
        private MaterialPropertyBlock shieldProperties;

        public Vector3[] Nozzles
        {
            get => nozzles;
            set => nozzles = value;
        }

        public float ExhaustScale
        {
            get => exhaustScale;
            set => exhaustScale = Mathf.Max(0.1f, value);
        }

        private void Awake()
        {
            ship = GetComponent<SpaceShip>();
            if (!ship.VisualEffects)
            {
                enabled = false;
                return;
            }
            health = ship.Health;
        }

        private void Start()
        {
            foreach (Subsystem part in ship.Subsystems)
            {
                part.Destroyed += OnSubsystemDestroyed;
                part.Restored += OnSubsystemRestored;
            }
            var bank = GetComponent<ShipBank>();
            model = bank != null && bank.Visual != null ? bank.Visual : transform;
            if (model.TryGetComponent(out MeshFilter filter)) hull = filter.sharedMesh;
            if (nozzleEngines != null && nozzleEngines.Length > 0 && model.TryGetComponent(out LODGroup group))
            {
                var levels = group.GetLODs();
                hullLevels = new MeshRenderer[levels.Length];
                for (int i = 0; i < levels.Length; i++)
                    if (levels[i].renderers.Length > 0) hullLevels[i] = levels[i].renderers[0] as MeshRenderer;
                burns = new Vector4[3];
                scorch = new MaterialPropertyBlock();
                UpdateBurns();
            }
            if (!CombatEffects.TryGet(out effects)) return;
            if (fracturedHull != null || (ship.Subsystems.Count > 0 && ship.Radius >= 15f))
                breakup = CapitalBreakup.Prepare(ship, model, effects, fracturedHull, wreckMaterial, overloadTime, debrisLifetime, nozzles);
            ParticleSystem fallback = exhaustPrefab != null ? exhaustPrefab : effects.EngineExhaust;
            exhausts = new Exhaust[nozzles.Length];
            int count = 0;
            for (int i = 0; i < nozzles.Length; i++)
            {
                ParticleSystem prefab = nozzlePrefabs != null && i < nozzlePrefabs.Length ? nozzlePrefabs[i] : null;
                if (prefab == null) prefab = fallback;
                if (prefab == null) continue;
                // The prefab emits along its +Z, so it faces backwards out of the nozzle.
                ParticleSystem jet = Instantiate(prefab, model.TransformPoint(nozzles[i]), model.rotation * Quaternion.Euler(0f, 180f, 0f), model);
                jet.name = prefab.name;
                if (!Mathf.Approximately(exhaustScale, 1f)) ScaleExhaust(jet);
                exhausts[count++] = new Exhaust(jet, EngineAt(i));
            }
            if (count == 0)
            {
                exhausts = null;
                return;
            }
            if (count != exhausts.Length) System.Array.Resize(ref exhausts, count);
            thrust = idle;
            // Test scenes give ships a debug trail from the hull centre; the exhaust replaces it.
            if (TryGetComponent(out TrailRenderer trail)) trail.enabled = false;
        }

        private void OnEnable()
        {
            if (health == null) return;
            lastShieldHit = -100f;
            for (int i = 0; i < shieldHits.Length; i++) shieldHits[i] = new Vector4(0f, 0f, 1f, -100f);
            health.Damaged += OnDamaged;
            health.Destroyed += OnDestroyed;
        }

        private void OnDisable()
        {
            if (health == null) return;
            health.Damaged -= OnDamaged;
            health.Destroyed -= OnDestroyed;
        }

        private void ScaleExhaust(ParticleSystem exhaust)
        {
            exhaust.transform.localScale = Vector3.one * exhaustScale;
            foreach (ParticleSystem system in exhaust.GetComponentsInChildren<ParticleSystem>(true))
            {
                ParticleSystem.MainModule main = system.main;
                main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            }
        }

        private void LateUpdate()
        {
            DrawShield();
            if (breakup != null && Time.time >= nextVent) VentDamage();
            if (effects == null || (exhausts == null && effects.Sounds == null)) return;
            // Far ships stop simulating their exhaust: in big battles it is most of the particles on screen.
            ShipInput input = ship.Motor.Input;
            float target = input.Boost ? boost : Mathf.Lerp(idle, 1f, (input.Throttle + 1f) * 0.5f);
            thrust = Mathf.Lerp(thrust, target * ship.Motor.Power, 1f - Mathf.Exp(-Time.deltaTime * 12f));
            Vector3 position = ship.Position;
            bool on = effects.IsNear(position, out float distanceSquared) && thrust > 0.01f;
            if (thrust > 0.01f) effects.Engine(position, distanceSquared, thrust);
            if (exhausts == null) return;
            foreach (Exhaust exhaust in exhausts)
            {
                bool burning = on && (exhaust.Engine == null || !exhaust.Engine.IsDestroyed);
                if (exhaust.Jet.gameObject.activeSelf != burning) exhaust.Jet.gameObject.SetActive(burning);
                if (burning) exhaust.SetThrust(thrust, distanceSquared);
            }
        }

        private void OnDamaged(ShipHealth source, HitInfo hit)
        {
            if (effects == null) return;
            if (source.LastShieldDamage > 0f && model != null) AddShieldHit(hit, source.LastShieldDamage);
            // A hit that breaks through the shield also marks the hull.
            if (hit.Damage <= source.LastShieldDamage) return;
            effects.Hit(hit.Point, hit.Normal, false);
            if (breakup != null && source.Hull < source.MaxHull * 0.3f)
                breachPoint = model.InverseTransformPoint(hit.Point);
        }

        private Color ShieldColor => ship.Faction != null ? ship.Faction.Color : ShieldColors[ship.Team == 0 ? 0 : 1];

        private Vector3 ShieldWorldSize => Vector3.Scale(shieldSize, model.lossyScale);

        private void AddShieldHit(HitInfo hit, float absorbed)
        {
            // Trace back from the hull to the entry point in unit-sphere space. Blasts have no shot direction.
            Vector3 size = ShieldWorldSize;
            Vector3 inverse = new Vector3(2f / Mathf.Max(0.01f, size.x), 2f / Mathf.Max(0.01f, size.y),
                2f / Mathf.Max(0.01f, size.z));
            Quaternion toLocal = Quaternion.Inverse(model.rotation);
            Vector3 p = Vector3.Scale(toLocal * (hit.Point - model.position), inverse);
            Vector3 d = Vector3.Scale(toLocal * -hit.Direction, inverse).normalized;
            float b = Vector3.Dot(p, d);
            float discriminant = b * b + 1f - p.sqrMagnitude;
            Vector3 local = discriminant > 0f ? p + d * (Mathf.Sqrt(discriminant) - b) : p;
            if (local.sqrMagnitude < 0.0001f) local = Vector3.Scale(toLocal * hit.Normal, inverse);
            local.Normalize();
            if (local.sqrMagnitude < 0.01f) local = Vector3.forward;

            // Simultaneous hits in one patch share a wave, leaving room for impacts elsewhere.
            int slot = 0;
            float energy = Mathf.Clamp01(Mathf.Sqrt(absorbed / 24f));
            for (int i = 0; i < shieldHits.Length; i++)
            {
                if (Time.time - shieldHits[i].w < 0.075f && Vector3.Dot(local, shieldHits[i]) > 0.985f)
                {
                    slot = i;
                    energy = Mathf.Min(1f, Mathf.Max(energy, shieldEnergy[i]) + 0.12f);
                    break;
                }
                if (shieldHits[i].w < shieldHits[slot].w) slot = i;
            }
            shieldHits[slot] = new Vector4(local.x, local.y, local.z, Time.time);
            shieldEnergy[slot] = energy;
            lastShieldHit = Time.time;
            Vector3 point = model.position + model.rotation * Vector3.Scale(local, size) * 0.5f;
            Vector3 normal = model.rotation * Vector3.Scale(local, inverse).normalized;
            effects.ShieldImpact(model, point, normal, ShieldColor, 0.52f + 0.55f * energy);
        }

        private void DrawShield()
        {
            if (Time.time - lastShieldHit > ShieldFade || effects == null || effects.ShieldMaterial == null ||
                !effects.IsNear(ship.Position)) return;
            shieldProperties ??= new MaterialPropertyBlock();
            shieldProperties.SetVectorArray(HitsId, shieldHits);
            shieldProperties.SetVector(EnergyId, shieldEnergy);
            shieldProperties.SetColor(ColorId, ShieldColor);
            Graphics.DrawMesh(effects.ShieldMesh, Matrix4x4.TRS(model.position, model.rotation, ShieldWorldSize), effects.ShieldMaterial,
                gameObject.layer, null, 0, shieldProperties, ShadowCastingMode.Off, false);
        }

        private void OnSubsystemDestroyed(Subsystem part, HitInfo hit)
        {
            bool engine = part.Kind == SubsystemKind.Engine;
            if (engine) UpdateBurns();
            if (effects != null)
            {
                Vector3 point = part.AimPoint;
                Vector3 normal = part.transform.up;
                if (engine)
                {
                    for (int i = 0; i < nozzles.Length; i++)
                        if (EngineAt(i) == part) point = model.TransformPoint(nozzles[i]);
                    normal = -model.forward;
                }
                float size = engine ? exhaustScale * model.lossyScale.x : Mathf.Clamp(part.Radius, 1.2f, 4f);
                if (engine) effects.Rupture(point, normal, size * 1.55f, ship.Velocity);
                else effects.Blast(point, normal, size * 1.6f, ship.Velocity);
                effects.Vent(point, normal, size, ship.Velocity);
            }
            Char(part, true);
        }

        private void OnSubsystemRestored(Subsystem part)
        {
            Char(part, false);
            if (part.Kind == SubsystemKind.Engine) UpdateBurns();
        }

        private Subsystem EngineAt(int index) =>
            nozzleEngines != null && index < nozzleEngines.Length ? nozzleEngines[index] : null;

        private void UpdateBurns()
        {
            if (burns == null) return;
            for (int i = 0; i < burns.Length && i < nozzles.Length; i++)
            {
                Subsystem engine = EngineAt(i);
                Vector3 p = nozzles[i];
                float failure = 0f;
                if (engine != null && engine.IsDestroyed)
                    failure = burns[i].w > 0f ? burns[i].w : Time.time + 1f;
                burns[i] = new Vector4(p.x, p.y, p.z, failure);
            }
            foreach (MeshRenderer level in hullLevels)
            {
                if (level == null) continue;
                level.GetPropertyBlock(scorch);
                scorch.SetVectorArray(BurnsId, burns);
                level.SetPropertyBlock(scorch);
            }
        }

        private void VentDamage()
        {
            nextVent = Time.time + 0.42f;
            if (!effects.IsNear(model.position)) return;
            bool critical = health != null && health.Hull < health.MaxHull * 0.3f;
            if (critical)
            {
                nextVent = Time.time + 0.22f;
                effects.Vent(model.TransformPoint(breachPoint), model.TransformDirection(breachPoint.normalized),
                    ship.Radius * 0.085f, ship.Velocity);
            }
            // Stagger the leaks even when one blast knocks out a whole bank of engines.
            for (int i = 0; i < nozzles.Length; i++)
            {
                ventIndex = (ventIndex + 1) % nozzles.Length;
                Subsystem engine = EngineAt(ventIndex);
                if (engine == null || !engine.IsDestroyed) continue;
                effects.Vent(model.TransformPoint(nozzles[ventIndex]), -model.forward,
                    exhaustScale * model.lossyScale.x * 0.63f, ship.Velocity);
                break;
            }
        }

        private void Char(Subsystem part, bool charred)
        {
            if (part.Kind == SubsystemKind.Engine && burns != null) return;
            partRenderers ??= new System.Collections.Generic.List<MeshRenderer>();
            charProperties ??= new MaterialPropertyBlock();
            charProperties.SetColor(ColorId, CharColor);
            charProperties.SetColor(EmissionId, Color.black);
            part.GetComponentsInChildren(true, partRenderers);
            foreach (MeshRenderer renderer in partRenderers)
            {
                // A pooled flash can be borrowed by another ship on the next shot.
                if (renderer.GetComponentInParent<TurretFlash>() == null)
                    renderer.SetPropertyBlock(charred ? charProperties : null);
            }
        }

        private void OnDestroy()
        {
            if (breakup != null) breakup.Release();
            if (ship == null) return;
            foreach (Subsystem part in ship.Subsystems)
            {
                part.Destroyed -= OnSubsystemDestroyed;
                part.Restored -= OnSubsystemRestored;
            }
        }

        private void OnDestroyed(ShipHealth source, HitInfo hit)
        {
            if (breakup != null)
                breakup.Ignite(hit);
            else if (effects != null)
                effects.BreakUp(ship, model, hull);
        }
    }
}

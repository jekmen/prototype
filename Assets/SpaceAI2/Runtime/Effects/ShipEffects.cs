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
        [Tooltip("Size of the exhaust; the effect is made for a fighter's nozzles.")]
        [SerializeField, Min(0.1f)] private float exhaustScale = 1f;
        [Tooltip("Exhaust length at idle, as a share of full throttle.")]
        [SerializeField, Range(0f, 1f)] private float idle = 0.35f;
        [SerializeField, Min(1f)] private float boost = 1.6f;
        [Tooltip("Size of the shield ellipsoid in the model's local space. The default fits Vigil.")]
        [SerializeField] private Vector3 shieldSize = new Vector3(19f, 6f, 20f);

        private const float ShieldFade = 1.25f;
        private static readonly int HitsId = Shader.PropertyToID("_Hits");
        private static readonly int EnergyId = Shader.PropertyToID("_Energy");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly Color CharColor = new Color(0.12f, 0.1f, 0.09f);
        private static MaterialPropertyBlock charProperties;
        private static readonly Color[] ShieldColors = { new Color(0.08f, 0.5f, 1f), new Color(1f, 0.18f, 0.08f) };

        private SpaceShip ship;
        private ShipHealth health;
        private CombatEffects effects;
        private ParticleSystem[] exhausts;
        private ExhaustPlume[] plumes;
        private bool exhaustOn = true;
        private float baseLifetime, thrust;
        private Transform model;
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
            if (!CombatEffects.TryGet(out effects)) return;
            var bank = GetComponent<ShipBank>();
            model = bank != null && bank.Visual != null ? bank.Visual : transform;
            ParticleSystem prefab = exhaustPrefab != null ? exhaustPrefab : effects.EngineExhaust;
            if (prefab == null) return;
            exhausts = new ParticleSystem[nozzles.Length];
            plumes = new ExhaustPlume[nozzles.Length];
            for (int i = 0; i < nozzles.Length; i++)
            {
                // The prefab emits along its +Z, so it faces backwards out of the nozzle.
                exhausts[i] = Instantiate(prefab, model.TransformPoint(nozzles[i]), model.rotation * Quaternion.Euler(0f, 180f, 0f), model);
                exhausts[i].name = prefab.name;
                plumes[i] = exhausts[i].GetComponentInChildren<ExhaustPlume>();
                if (!Mathf.Approximately(exhaustScale, 1f)) ScaleExhaust(exhausts[i]);
            }
            baseLifetime = prefab.main.startLifetimeMultiplier;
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
            if (exhausts == null) return;
            // Far ships stop simulating their exhaust: in big battles it is most of the particles on screen.
            ShipInput input = ship.Motor.Input;
            float target = input.Boost ? boost : Mathf.Lerp(idle, 1f, (input.Throttle + 1f) * 0.5f);
            thrust = Mathf.Lerp(thrust, target * ship.Motor.Power, 1f - Mathf.Exp(-Time.deltaTime * 12f));
            bool on = effects.IsNear(ship.Position, out float distanceSquared) && thrust > 0.01f;
            if (on != exhaustOn)
            {
                exhaustOn = on;
                foreach (ParticleSystem exhaust in exhausts) exhaust.gameObject.SetActive(on);
            }
            if (!on) return;
            for (int i = 0; i < exhausts.Length; i++)
            {
                ParticleSystem.MainModule main = exhausts[i].main;
                main.startLifetimeMultiplier = baseLifetime * thrust;
                if (plumes[i] != null) plumes[i].SetThrust(thrust, distanceSquared);
            }
        }

        private void OnDamaged(ShipHealth source, HitInfo hit)
        {
            if (effects == null) return;
            if (source.LastShieldDamage > 0f && model != null) AddShieldHit(hit, source.LastShieldDamage);
            // A hit that breaks through the shield also marks the hull.
            if (hit.Damage > source.LastShieldDamage) effects.Hit(hit.Point, hit.Normal, false);
        }

        private Color ShieldColor => ship.Faction != null ? ship.Faction.Color : ShieldColors[ship.Team == 0 ? 0 : 1];

        private void AddShieldHit(HitInfo hit, float absorbed)
        {
            // Trace back from the hull to the entry point in unit-sphere space. Blasts have no shot direction.
            Vector3 inverse = new Vector3(2f / Mathf.Max(0.01f, shieldSize.x), 2f / Mathf.Max(0.01f, shieldSize.y),
                2f / Mathf.Max(0.01f, shieldSize.z));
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
            Vector3 point = model.position + model.rotation * Vector3.Scale(local, shieldSize) * 0.5f;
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
            Graphics.DrawMesh(effects.ShieldMesh, Matrix4x4.TRS(model.position, model.rotation, shieldSize), effects.ShieldMaterial,
                gameObject.layer, null, 0, shieldProperties, ShadowCastingMode.Off, false);
        }

        private void OnSubsystemDestroyed(Subsystem part, HitInfo hit)
        {
            if (effects != null) effects.Explosion(part.AimPoint, Mathf.Max(part.Radius * 1.5f, 3f), true);
            Char(part, true);
        }

        private void OnSubsystemRestored(Subsystem part) => Char(part, false);

        private static void Char(Subsystem part, bool charred)
        {
            charProperties ??= new MaterialPropertyBlock();
            charProperties.SetColor(ColorId, CharColor);
            foreach (Renderer renderer in part.GetComponentsInChildren<Renderer>(true))
            {
                // A pooled flash can be borrowed by another ship on the next shot.
                if (renderer.GetComponentInParent<TurretFlash>() == null)
                    renderer.SetPropertyBlock(charred ? charProperties : null);
            }
        }

        private void OnDestroy()
        {
            foreach (Subsystem part in ship.Subsystems)
            {
                part.Destroyed -= OnSubsystemDestroyed;
                part.Restored -= OnSubsystemRestored;
            }
        }

        private void OnDestroyed(ShipHealth source, HitInfo hit)
        {
            if (effects != null)
                effects.Explosion(ship.Position, Mathf.Max(ship.Radius * 1.8f, 4f), true);
        }
    }
}

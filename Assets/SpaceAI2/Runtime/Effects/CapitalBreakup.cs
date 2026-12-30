using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SpaceAI2
{
    /// <summary>
    /// A reusable visual stand-in. The live ship can leave the registry and respawn independently.
    /// Snapshot one exterior LOD, including the actual gun poses, then reveal the baked sections.
    /// </summary>
    internal sealed class CapitalBreakup : MonoBehaviour
    {
        private struct Part
        {
            public MeshRenderer Source;
            public Mesh Mesh;
            public Material Material;
            public MaterialPropertyBlock State;
            public Matrix4x4 Pose;
            public int Mount;
        }

        private struct Mount
        {
            public Vector3 Pivot, Outward;
            public float Delay;
            public Matrix4x4 Flight;
        }

        private static readonly int Age = Shader.PropertyToID("_Age");
        private static readonly int Variation = Shader.PropertyToID("_Variation");
        private static readonly int Emission = Shader.PropertyToID("_EmissionColor");
        private static readonly int Overload = Shader.PropertyToID("_Overload");
        private MaterialPropertyBlock debris;
        private MeshRenderer hullRenderer;
        private readonly List<Part> parts = new List<Part>();
        private readonly List<Mount> mounts = new List<Mount>();
        private Transform model;
        private SpaceShip ship;
        private CombatEffects effects;
        private Mesh fracture;
        private Material metal;
        private Vector3 origin, velocity, axis, breach;
        private Vector3[] nozzles;
        private Quaternion orientation;
        private float roll, radius, overload, lifetime, start, seed;
        private int stage, leaks;
        private int ignitionFrame;
        private bool orphan;
        private bool detailed;
        public float Pullback => Mathf.SmoothStep(0f, 1f, (Time.time - start) / (overload + lifetime * 0.5f));

        public static CapitalBreakup Prepare(SpaceShip owner, Transform hull, CombatEffects director,
            Mesh wreck, Material material, float delay, float lifetime, Vector3[] nozzles)
        {
            var root = new GameObject(owner.name + " Breakup");
            root.SetActive(false);
            root.transform.SetParent(director.transform, false);
            var sequence = root.AddComponent<CapitalBreakup>();
            sequence.debris = new MaterialPropertyBlock();
            sequence.ship = owner;
            sequence.model = hull;
            sequence.effects = director;
            sequence.fracture = wreck;
            sequence.metal = material;
            sequence.overload = delay;
            sequence.lifetime = lifetime;
            sequence.radius = owner.Radius;
            sequence.nozzles = nozzles;
            sequence.CacheExterior();
            return sequence;
        }

        private void CacheExterior()
        {
            var selected = new HashSet<Renderer>();
            foreach (var group in ship.GetComponentsInChildren<LODGroup>(true))
            {
                LOD[] levels = group.GetLODs();
                if (levels.Length == 0) continue;
                Renderer[] renderers = levels[Mathf.Min(1, levels.Length - 1)].renderers;
                selected.UnionWith(renderers);
                if (group.transform == model && renderers.Length > 0)
                    hullRenderer = renderers[0] as MeshRenderer;
            }
            var guns = new Dictionary<ShipTurret, int>();
            foreach (var renderer in ship.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (renderer.GetComponentInParent<LODGroup>() != null && !selected.Contains(renderer)) continue;
                if (renderer.GetComponentInParent<ParticleSystem>() != null || renderer.sharedMaterial == null) continue;
                if (!renderer.TryGetComponent(out MeshFilter filter) || filter.sharedMesh == null) continue;
                var gun = renderer.GetComponentInParent<ShipTurret>();
                int index = -1;
                if (gun != null && !guns.TryGetValue(gun, out index))
                {
                    index = mounts.Count;
                    guns.Add(gun, index);
                    Vector3 pivot = model.InverseTransformPoint(gun.transform.position);
                    mounts.Add(new Mount
                    {
                        Pivot = pivot,
                        Outward = (model.InverseTransformDirection(gun.transform.up) + pivot.normalized * 0.62f).normalized,
                        Delay = 0.035f + 0.32f * Mathf.Repeat((index + 1) * 0.618034f, 1f)
                    });
                }
                parts.Add(new Part { Source = renderer, Mesh = filter.sharedMesh, Material = renderer.sharedMaterial,
                    State = new MaterialPropertyBlock(), Mount = index });
            }
        }

        public void Ignite(in HitInfo hit)
        {
            origin = model.position;
            if (!effects.CanSeeExplosion(origin)) return;
            detailed = effects.IsNear(origin);
            orientation = model.rotation;
            velocity = ship.Velocity;
            Vector3 spin = ship.Motor.Body.angularVelocity;
            axis = (spin + model.forward * 0.28f + model.right * 0.12f).normalized;
            roll = Mathf.Clamp(spin.magnitude * Mathf.Rad2Deg + 9f, 9f, 30f);
            breach = Vector3.ClampMagnitude(model.InverseTransformPoint(hit.Point), radius / model.lossyScale.x);
            seed = Mathf.Repeat(Time.time * 2.73f, 1f);
            start = Time.time;
            stage = 0;
            leaks = 0;
            transform.SetPositionAndRotation(origin, orientation);
            transform.localScale = model.lossyScale;
            // Snapshot the damage once. The live ship can be repaired while its sections still fly.
            if (hullRenderer != null) hullRenderer.GetPropertyBlock(debris);
            for (int i = 0; i < parts.Count; i++)
            {
                Part part = parts[i];
                part.Pose = model.worldToLocalMatrix * part.Source.localToWorldMatrix;
                part.Source.GetPropertyBlock(part.State);
                part.State.SetColor(Emission, Color.black);
                parts[i] = part;
            }
            gameObject.SetActive(true);
            // The killing blow can arrive after LateUpdate. Submit the first pose immediately.
            ignitionFrame = Time.frameCount;
            DrawExterior(transform.localToWorldMatrix, 0f);
            Erupt(breach, 0.23f);
        }

        public void Release()
        {
            orphan = true;
            if (!gameObject.activeSelf) Destroy(gameObject);
        }

        private void OnEnable() => SpaceAI.OriginShifted += OnShift;
        private void OnDisable() => SpaceAI.OriginShifted -= OnShift;
        private void OnShift(Vector3 offset) => origin -= offset;

        private void Erupt(Vector3 point, float size)
        {
            Vector3 location = transform.TransformPoint(point);
            Vector3 outward = transform.TransformDirection(point.normalized);
            effects.Rupture(location, outward, radius * size, velocity);
            if (detailed) effects.Vent(location, outward, radius * size * 0.74f, velocity);
        }

        private void LateUpdate()
        {
            if (Time.frameCount == ignitionFrame) return;
            float t = Mathf.Max(0f, Time.time - start);
            float flight = t - overload;
            if (flight >= lifetime)
            {
                gameObject.SetActive(false);
                if (orphan) Destroy(gameObject);
                return;
            }
            transform.SetPositionAndRotation(origin + velocity * t,
                Quaternion.AngleAxis(roll * (Mathf.Min(t, overload) + Mathf.Max(0f, flight) * 0.32f), axis) * orientation);

            float u = t / overload;
            float side = breach.x > 0f ? -1f : 1f;
            float unit = radius / transform.localScale.x;
            if (stage == 0 && u >= 0.18f)
            {
                Vector3 vent = new Vector3(side * 0.26f, .1f, -.75f) * unit;
                if (nozzles.Length > 0)
                {
                    vent = nozzles[0];
                    for (int i = 1; i < nozzles.Length; i++)
                        if (side * nozzles[i].x > side * vent.x) vent = nozzles[i];
                }
                effects.Rupture(transform.TransformPoint(vent), -transform.forward, radius * .25f, velocity);
                stage++;
            }
            if (stage == 1 && u >= 0.43f)
            {
                Erupt(new Vector3(-side * 0.32f, 0.17f, 0.29f) * unit, 0.29f);
                stage++;
            }
            if (stage == 2 && u >= 0.69f)
            {
                Erupt(new Vector3(side * 0.27f, 0.21f, -0.24f) * unit, 0.35f);
                if (detailed) effects.Vent(transform.TransformPoint(new Vector3(-side * .21f, -.13f, -.39f) * unit),
                    -transform.up, radius * .14f, velocity);
                stage++;
            }
            if (stage == 3 && flight >= 0f)
            {
                effects.Reactor(transform.position, transform.rotation, radius, velocity);
                stage++;
            }

            Matrix4x4 pose = transform.localToWorldMatrix;
            if (flight < 0f)
            {
                DrawExterior(pose, u);
                return;
            }
            if (fracture != null && metal != null)
            {
                debris.SetFloat(Age, flight / lifetime);
                debris.SetFloat(Variation, seed);
                Draw(fracture, pose, metal, debris);
            }
            if (!detailed) return;
            ScatterGuns(flight);
            // Small jets trail the ejected mounts as the main fireball opens up.
            if (leaks < mounts.Count && flight > 0.21f + leaks * 0.09f && flight < lifetime * 0.62f)
            {
                Mount gun = mounts[leaks++];
                Vector3 point = transform.TransformPoint(gun.Flight.MultiplyPoint3x4(gun.Pivot));
                Vector3 direction = transform.TransformDirection(gun.Outward);
                float size = radius * Mathf.Lerp(0.13f, 0.07f, flight / lifetime);
                effects.Vent(point, -direction, size, velocity + direction * (9f + 17f * gun.Delay) * transform.localScale.x);
            }
            foreach (Part piece in parts)
                if (piece.Mount >= 0)
                    Draw(piece.Mesh, pose * mounts[piece.Mount].Flight * piece.Pose, piece.Material, piece.State);
        }

        private void DrawExterior(Matrix4x4 pose, float heat)
        {
            foreach (Part piece in parts)
            {
                if (piece.Mount < 0) piece.State.SetFloat(Overload, heat);
                Draw(piece.Mesh, pose * piece.Pose, piece.Material, piece.State);
            }
        }

        private void ScatterGuns(float t)
        {
            for (int i = 0; i < mounts.Count; i++)
            {
                Mount gun = mounts[i];
                float age = Mathf.Max(0f, t - gun.Delay);
                Vector3 travel = gun.Outward * ((9f + 17f * gun.Delay) * age);
                Quaternion tumble = Quaternion.AngleAxis(age * (88f + gun.Delay * 350f), Vector3.Cross(gun.Outward, Vector3.forward));
                float size = 1f - Mathf.SmoothStep(0f, 1f, (t / lifetime - 0.66f) * 3f);
                gun.Flight = Matrix4x4.TRS(gun.Pivot + travel, tumble, Vector3.one * size) * Matrix4x4.Translate(-gun.Pivot);
                mounts[i] = gun;
            }
        }

        private void Draw(Mesh mesh, Matrix4x4 pose, Material material, MaterialPropertyBlock state) =>
            Graphics.DrawMesh(mesh, pose, material, gameObject.layer, null, 0, state, ShadowCastingMode.Off, false);
    }
}

using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using static SpaceAI2.Demo.InstrumentGraphics;

namespace SpaceAI2.Demo
{
    /// <summary>Flight instruments for one occupied fighter seat.</summary>
    [DefaultExecutionOrder(60)]
    public sealed class CockpitDisplays : MonoBehaviour
    {
        [SerializeField] private bool pirate;
        [SerializeField] private MeshRenderer frame;
        [SerializeField] private MeshRenderer glass;
        [SerializeField, Min(1)] private float radarRange = 2500f;

        private SpaceShip ship;
        private ShipGun gun;
        private MissileLauncher launcher;
        private PlayerPilot pilot;
        private InstrumentGraphics g;
        private readonly List<SpaceShip> nearby = new List<SpaceShip>(24);
        private MaterialPropertyBlock block;
        private static readonly int FireId = Shader.PropertyToID("_Fire");
        private static readonly Color32 White = new Color32(222, 250, 255, 255);
        private static readonly Color32 Alert = new Color32(255, 83, 59, 255);
        private static readonly Color32 Gold = new Color32(255, 198, 83, 255);
        private static readonly Color32 Friend = new Color32(78, 238, 224, 255);
        private Color32 ink, dim, sight;
        private float fire, nextText;
        private string speed, range, ammo, hullText, shieldText, bearing, scale;
        private static readonly string[] Compass = { "N", "E", "S", "W" };

        private void Awake()
        {
            ship = GetComponentInParent<SpaceShip>();
            if (ship == null || glass == null || frame == null)
            {
                enabled = false;
                return;
            }

            block = new MaterialPropertyBlock();
            gun = ship.GetComponent<ShipGun>();
            launcher = ship.GetComponent<MissileLauncher>();
            g = new InstrumentGraphics(glass.GetComponent<MeshFilter>(), glass);
            ink = pirate ? new Color32(255, 157, 71, 255) : new Color32(77, 219, 255, 255);
            dim = pirate ? new Color32(156, 79, 45, 205) : new Color32(44, 115, 145, 215);
            sight = pirate ? new Color32(255, 173, 90, 215) : new Color32(112, 233, 255, 209);
            scale = (radarRange * .001f).ToString("0.#", CultureInfo.InvariantCulture) + " KM";
        }

        private void OnEnable()
        {
            nextText = 0f;
            fire = 0f;
            if (gun != null) gun.Fired += Fired;
        }

        private void OnDisable()
        {
            if (gun != null) gun.Fired -= Fired;
        }

        private void OnDestroy() => g?.Dispose();

        private void Fired(ShipGun _) => fire = 1f;

        private void LateUpdate()
        {
            if (ship == null || !ship.isActiveAndEnabled) return;
            ShipHealth health = ship.Health;
            float shield = health != null && health.MaxShield > 0f ? health.Shield / health.MaxShield : 0f;
            float hull = health != null && health.MaxHull > 0f ? health.Hull / health.MaxHull : 0f;
            SpaceShip target = launcher != null ? launcher.LockTarget : null;
            if (target != null && !target.isActiveAndEnabled) target = null;
            bool locked = target != null && launcher.IsLocked;

            nearby.Clear();
            if (SpaceAIWorld.TryGet(out SpaceAIWorld world))
                world.Registry.Query(ship.Position, radarRange * 1.5f, nearby);

            Vector3 forward = ship.Forward;
            float heading = Mathf.Repeat(Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg, 360f);
            if (Time.unscaledTime >= nextText)
            {
                nextText = Time.unscaledTime + .08f;
                speed = ship.Motor.Speed.ToString("000", CultureInfo.InvariantCulture);
                bearing = (Mathf.RoundToInt(heading) % 360).ToString("000");
                shieldText = Mathf.RoundToInt(shield * 100f).ToString();
                hullText = Mathf.RoundToInt(hull * 100f).ToString();
                ammo = launcher == null || launcher.Missile == null ? "--" : launcher.Ammo < 0 ? "INF" : launcher.Ammo.ToString("00");
                range = ContactRange(target);
                if (pilot == null) ship.TryGetComponent(out pilot);
            }

            g.Begin();
            DrawReflections(shield, locked);
            DrawScope(target, locked);
            DrawStatus(shield, hull);
            DrawWeapons(target, locked);
            DrawSight(heading, locked);
            g.Submit();
            block.SetFloat(FireId, fire * fire);
            frame.SetPropertyBlock(block);
            fire = Mathf.Max(0, fire - Time.deltaTime * 12f);
        }

        private string ContactRange(SpaceShip target)
        {
            float distance = float.PositiveInfinity;
            if (target != null) return Vector3.Distance(ship.Position, launcher.LockPoint).ToString("0", CultureInfo.InvariantCulture) + " M";
            foreach (SpaceShip other in nearby)
            {
                if (other == null || !other.isActiveAndEnabled || !ship.IsEnemy(other)) continue;
                distance = Mathf.Min(distance, Vector3.Distance(ship.Position, other.Position));
            }
            return float.IsInfinity(distance) ? "--" : distance.ToString("0", CultureInfo.InvariantCulture) + " M";
        }

        private void DrawReflections(float shield, bool locked)
        {
            // The projected panel reflections sit behind the opaque canopy frame.
            g.Panel(0, 0, .93f);
            for (int side = -1; side <= 1; side += 2)
            {
                float x = side * (pirate ? 541 : 557);
                g.Glow(x, 92, 82, 214, -side * 114, Fade(ink, 6));
                g.Glow(x, 92, 47, 165, -side * 67, Fade(ink, 5));
                g.Glow(side * 342, -331, 184, 33, side * 51, Fade(ink, 4));
                g.Glow(side * 464, 170, 197, 92, -side * 28, Fade(ink, (byte)(6 + 25 * fire * fire)));
                for (int i = 0; i < 6; i++)
                {
                    bool lit = side < 0 ? i < 6 * shield : locked || i < 3;
                    g.Glow(side * (333 + i * 19), 131 - i * 6, 12, 6, -side * 4, Fade(ink, lit ? (byte)18 : (byte)4));
                }
            }
        }

        private void DrawScope(SpaceShip target, bool locked)
        {
            g.Panel(0, pirate ? 286 : 303, .78f);
            float radius = pirate ? 43 : 64;
            if (!pirate) g.Box(-89, -79, 178, 158, new Color32(2, 20, 33, 215));
            Color32 face = pirate ? new Color32(96, 27, 8, 24) : new Color32(9, 69, 92, 33);
            g.Disc(radius, face);

            for (int i = 1; i <= 3; i++)
                g.Arc(0, 0, radius * i / 3, 0, 360, 1, dim);

            for (int i = 0; i < 48; i++)
            {
                Vector2 d = Polar(i * 7.5f);
                bool major = i % 4 == 0;
                g.Line(d * (radius + 1), d * (radius + (major ? 6 : 3)), major ? 2 : 1, major ? ink : dim);
                if (major) g.Line(d * 10, d * (radius - 2), .65f, Fade(dim, 110));
            }
            for (int i = 0; i < 16; i++)
            {
                Vector2 d = Polar(Time.time * 105f - i * 2f);
                g.Line(Vector2.zero, d * radius, 2, Fade(ink, (byte)(56 - 3 * i)));
            }
            g.Line(-4, 5, 0, -4, 2, White);
            g.Line(4, 5, 0, -4, 2, White);
            if (pirate) g.Label(-57, 39, scale, 7, ink, .78f);
            else g.Label(0, radius + 12, scale, 8, ink);
            if (!pirate) g.Label(0, -75, "TACTICAL", 8, ink, 1.18f);

            Quaternion inv = Quaternion.Inverse(ship.transform.rotation);
            foreach (SpaceShip other in nearby)
            {
                if (other == null || other == ship || !other.isActiveAndEnabled) continue;
                Vector3 p = inv * (other.Position - ship.Position);
                Vector2 dot = Vector2.ClampMagnitude(new Vector2(p.x, -p.z) / radarRange, 1) * (radius - 2);
                bool hostile = ship.IsEnemy(other);
                Color32 col = other == target ? Gold : hostile ? Alert : Friend;
                if (other == target) g.Arc(dot.x, dot.y, 6, 0, 360, 1.5f, locked ? Alert : White);
                if (hostile)
                {
                    g.Line(dot.x - 3, dot.y + 2, dot.x, dot.y - 2, 2.2f, col);
                    g.Line(dot.x + 3, dot.y + 2, dot.x, dot.y - 2, 2.2f, col);
                }
                else g.Box(dot.x - 1.5f, dot.y - 1.5f, 3, 3, col);
            }
        }

        private void Meter(float x, float y, float width, float level, Color32 color)
        {
            const int count = 16;
            for (int i = 0; i < count; i++)
                g.Box(x + i * width / count, y, width / count - 1.7f, 6, i < level * count ? color : dim);
        }

        private void DrawStatus(float shield, float hull)
        {
            g.Panel(pirate ? -171 : -226, pirate ? 306 : 319, pirate ? .685f : .755f);
            if (!pirate)
            {
                g.Label(0, -53, "VIGIL  /  SYS", 10, ink, 1);
                g.Line(-72, -40, 72, -40, 1, dim);
            }
            for (int i = 0; i < 2; i++)
            {
                float value = i == 0 ? shield : hull;
                float width = pirate ? 88 : 138;
                float y = pirate ? -17 + i * 28 : -19 + i * 43;
                Color32 color = value < .25f ? Alert : i == 0 ? ink : White;
                g.Label(18 - width / 2, y, i == 0 ? "SHD" : "HULL", pirate ? 9 : 11, color);
                g.Label(width / 2 - 18, y, i == 0 ? shieldText : hullText, pirate ? 11 : 15, White);
                Meter(-width / 2, y + 10, width, value, color);
            }
        }

        private void DrawWeapons(SpaceShip target, bool locked)
        {
            bool seeking = target != null;
            Color32 status = locked ? Alert : seeking ? Gold : ink;
            string state = locked ? "LOCKED" : seeking ? "SEEK" : "SCAN";
            g.Panel(pirate ? 171 : 226, pirate ? 306 : 319, pirate ? .685f : .755f);
            if (pirate)
            {
                g.Label(0, -16, range, 13, White, .81f);
                g.Line(-42, -4, 42, -4, 1, dim);
                g.Label(-21, 12, "MSL", 10, ink);
                g.Label(21, 12, ammo, 13, Gold);
                g.Panel(0, 434, .67f);
                g.Label(0, 0, "UMBRA", 11, ink, 1.18f);
                g.Panel(0, 189, .78f);
                g.Label(0, 0, state, 12, status, 1.1f);
                Meter(-53, 8, 106, seeking ? launcher.LockProgress : 0, status);
            }
            else
            {
                g.Label(0, -53, seeking ? "TARGET" : "NEAREST", 10, ink, 1.08f);
                g.Line(-72, -40, 72, -40, 1, dim);
                g.Label(0, -20, range, 19, White);
                g.Label(-40, 6, state, 10, status);
                Meter(-4, 3, 72, seeking ? launcher.LockProgress : 0, status);
                g.Line(-70, 21, 70, 21, 1, dim);
                g.Label(-43, 40, "MSL", 12, ink);
                g.Label(42, 40, ammo, 16, Gold);
                g.Panel(0, 173, .691f);
                ShipInput input = ship.Motor.Input;
                string mode = input.Boost ? "BOOST" : input.Throttle > .1f ? "THRUST" : input.Throttle < -.1f ? "BRAKE" : "CRUISE";
                g.Label(0, 0, mode, 10, ink, 1.13f);
            }
        }

        private static Color32 Fade(Color32 c, byte alpha) => new Color32(c.r, c.g, c.b, alpha);

        private void DrawSight(float heading, bool locked)
        {
            // The camera leans with the bank animation. Guns still fire along the rigidbody nose.
            Vector3 direction = transform.InverseTransformDirection(gun != null ? gun.FireDirection : ship.Forward);
            float projection = FocalLength / Mathf.Max(.1f, direction.z);
            g.Panel(direction.x * projection, -direction.y * projection, .42f);
            Color32 aim = locked ? Gold : sight;
            float radius = (pirate ? 21 : 18) + fire * 5;
            if (pirate)
            {
                for (int i = 0; i < 4; i++)
                {
                    Vector2 tip = Polar(i * 90f) * radius;
                    g.Line(tip, Polar(i * 90f + 32) * radius * .75f, 1.65f, aim);
                    g.Line(tip, Polar(i * 90f - 32) * radius * .75f, 1.65f, aim);
                }
            }
            else
            {
                for (int i = 0; i < 4; i++)
                    g.Arc(0, 0, radius, 14 + i * 90, 62, 1.55f, aim);
            }
            g.Glow(0, 0, 42, 42, 0, Fade(aim, 5));
            g.Line(-44, 0, -radius - 6, 0, 1.5f, aim);
            g.Line(44, 0, radius + 6, 0, 1.5f, aim);
            g.Box(-1.5f, -1.5f, 3, 3, White);

            g.Panel(0, 0, .38f);
            Color32 ticks = Fade(sight, 157);
            float bank = Mathf.Atan2(transform.right.y, transform.up.y) * Mathf.Rad2Deg;
            float pitch = Mathf.Asin(Mathf.Clamp(transform.forward.y, -1, 1)) * Mathf.Rad2Deg;
            Vector2 up = Polar(bank);
            Vector2 right = new Vector2(-up.y, up.x);
            for (int i = -2; i <= 2; i++)
            {
                float angle = Mathf.Round(pitch / 5f) * 5 + i * 5;
                if (Mathf.Abs(angle) >= 90f) continue;
                float offset = (angle - pitch) * 8;
                Color32 color = Fade(sight, (byte)Mathf.Lerp(187, 0, Mathf.Abs(offset) / 95));
                for (int side = -1; side <= 1; side += 2)
                {
                    Vector2 end = up * offset + right * (side * 117);
                    g.Line(up * offset + right * (side * (angle == 0 ? 62 : 83)), end, 1.2f, color);
                    g.Line(end, end + up * (angle < 0 ? 5 : -5), 1.2f, color);
                }
            }

            // Heading tape and gun-light annunciators.
            const float top = -279;
            int first = Mathf.RoundToInt(heading / 5f);
            for (int i = first - 8; i <= first + 8; i++)
            {
                float x = (i * 5f - heading) * 4.5f;
                g.Line(x, top, x, top - (i % 3 == 0 ? 11 : 5), 1.5f, ticks);
                if (i % 18 == 0) g.Label(x, top - 23, Compass[(i + 72) % 72 / 18], 11, sight);
            }
            g.Line(-5, top + 8, 0, top + 3, 2, sight);
            g.Line(5, top + 8, 0, top + 3, 2, sight);
            g.Label(0, top + 21, bearing, 12, sight, 1);
            g.Label(-258, 0, speed, 19, White);
            g.Label(-258, 21, pirate && ship.Motor.Input.Boost ? "BOOST" : "M/S", 9, sight, 1.12f);
            g.Label(258, 0, "GUN", 13, fire > .1f ? White : sight);
            for (int i = 0; i < 5; i++)
                g.Box(239 + i * 8, 16, 5, 4, fire * 5 > i ? White : ticks);
            for (int side = -1; side <= 1; side += 2)
            {
                for (int i = -5; i <= 5; i++)
                    g.Line(side * 210, i * 16, side * (i == 0 ? 225 : i % 5 == 0 ? 220 : 215),
                        i * 16, i == 0 ? 2 : 1, i == 0 ? sight : ticks);
            }
            if (pilot == null || !pilot.isActiveAndEnabled)
                g.Label(0, 124, "AUTO", 9, sight, 1.26f);
        }
    }
}

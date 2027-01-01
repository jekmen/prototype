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
        [Tooltip("How far the pilot leans under acceleration. Set to zero for a fixed eye point.")]
        [SerializeField, Range(0, 1)] private float instrumentSway = .75f;

        private SpaceShip ship;
        private FighterCockpit seat;
        private bool IntegratedDeck => seat != null && seat.FlightDeck != null;
        private ShipGun gun;
        private MissileLauncher launcher;
        private PlayerPilot pilot;
        private InstrumentGraphics g;
        private readonly List<SpaceShip> nearby = new List<SpaceShip>(24);
        private MaterialPropertyBlock block;
        private static readonly int EyeId = Shader.PropertyToID("_PilotEye");
        private static readonly int FireId = Shader.PropertyToID("_Fire");
        private static readonly int ImpactId = Shader.PropertyToID("_Impact");
        private static readonly Color32 White = new Color32(222, 250, 255, 255);
        private static readonly Color32 Alert = new Color32(255, 83, 59, 255);
        private static readonly Color32 Gold = new Color32(255, 198, 83, 255);
        private static readonly Color32 Friend = new Color32(78, 238, 224, 255);
        private Color32 ink, dim, sight;
        private float fire, nextText, impact;
        private float lastShield, lastHull;
        private Vector3 headOffset;
        private Vector3 headVelocity;
        private static readonly Vector3 RestEye = new Vector3(0, 0, -.05f);
        private string speed, range, ammo, hullText, shieldText, bearing, scale, requestedSpeed;
        private int displayedAmmo, displayedCommand;
        private const int NoLauncher = int.MinValue;
        private static readonly string[] Compass = { "N", "E", "S", "W" };

        private void Awake()
        {
            ship = GetComponentInParent<SpaceShip>();
            seat = GetComponentInParent<FighterCockpit>();
            if (IntegratedDeck) frame = seat.FlightDeck;
            if (ship == null || glass == null || frame == null)
            {
                enabled = false;
                return;
            }

            block = new MaterialPropertyBlock();
            gun = ship.GetComponent<ShipGun>();
            launcher = ship.GetComponent<MissileLauncher>();
            if (!glass.TryGetComponent(out MeshFilter filter)) filter = glass.gameObject.AddComponent<MeshFilter>();
            g = new InstrumentGraphics(filter);
            ink = pirate ? new Color32(255, 142, 65, 255) : new Color32(82, 214, 255, 255);
            dim = pirate ? new Color32(199, 110, 67, 193) : new Color32(62, 146, 180, 203);
            sight = pirate ? new Color32(255, 173, 90, 215) : new Color32(112, 233, 255, 209);
            scale = (radarRange * .001f).ToString("0.#", CultureInfo.InvariantCulture) + " KM";
        }

        private void OnEnable()
        {
            if (IntegratedDeck && seat.StaticDisplays != null) seat.StaticDisplays.enabled = false;
            nextText = 0f;
            fire = impact = 0f;
            lastShield = lastHull = 0f;
            headVelocity = headOffset = Vector3.zero;
            if (gun != null) gun.Fired += Fired;
        }

        private void OnDisable()
        {
            if (IntegratedDeck)
            {
                if (seat.StaticDisplays != null) seat.StaticDisplays.enabled = true;
                frame.SetPropertyBlock(null);
            }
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
            bool hit = shield < lastShield || hull < lastHull;
            if (hit) impact = 1f;
            lastShield = shield;
            lastHull = hull;
            SpaceShip target = launcher != null ? launcher.LockTarget : null;
            if (target != null && !target.isActiveAndEnabled) target = null;
            bool locked = target != null && launcher.IsLocked;

            nearby.Clear();
            if (SpaceAIWorld.TryGet(out SpaceAIWorld world))
                world.Registry.Query(ship.Position, radarRange * 1.5f, nearby);

            Vector3 forward = ship.Forward;
            float heading = Mathf.Repeat(Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg, 360f);
            int rounds = launcher != null && launcher.Missile != null ? launcher.Ammo : NoLauncher;
            if (ammo == null || rounds != displayedAmmo)
            {
                displayedAmmo = rounds;
                ammo = rounds == NoLauncher ? "--" : rounds < 0 ? "INF" : rounds.ToString("00");
            }

            int command = ship.Motor.Profile != null ? Mathf.RoundToInt(ship.Motor.TargetSpeed) : -1;
            if (requestedSpeed == null || command != displayedCommand)
            {
                displayedCommand = command;
                requestedSpeed = command >= 0 ? command.ToString("000", CultureInfo.InvariantCulture) : "---";
            }

            if (hit || Time.unscaledTime >= nextText)
            {
                nextText = Time.unscaledTime + .08f;
                speed = ship.Motor.Speed.ToString("000", CultureInfo.InvariantCulture);
                bearing = (Mathf.RoundToInt(heading) % 360).ToString("000");
                shieldText = Mathf.RoundToInt(shield * 100f).ToString();
                hullText = Mathf.RoundToInt(hull * 100f).ToString();
                range = ContactRange(target);
                if (pilot == null) ship.TryGetComponent(out pilot);
            }

            g.Begin();
            DrawReflections();
            DrawScope(target, locked);
            DrawStatus(shield, hull);
            DrawWeapons(target, locked);
            DrawAuxiliary(locked);
            // Only the collimated HUD follows the eye. The displays stay bolted to the ship.
            Vector3 eye = RestEye + headOffset;
            g.SightOrigin = eye;
            DrawSight(heading, locked);
            g.Submit();
            block.SetVector(EyeId, new Vector4(eye.x, eye.y, eye.z, 1f));
            block.SetFloat(FireId, fire * fire);
            block.SetFloat(ImpactId, impact * impact);
            frame.SetPropertyBlock(block);
            glass.SetPropertyBlock(block);
            impact = Mathf.Max(0, impact - Time.deltaTime * 4f);
            fire = Mathf.Max(0, fire - Time.deltaTime * 12f);
        }

        // Called by ChaseCamera after the airframe has banked. All displacements are local to the seat.
        internal Vector3 UpdateHead(float dt)
        {
            if (ship == null || instrumentSway <= 0f)
            {
                headVelocity = headOffset = Vector3.zero;
                return RestEye;
            }

            if (dt <= 0f) return RestEye + headOffset;
            Vector3 a = transform.InverseTransformDirection(ship.Motor.Acceleration);
            Vector3 turn = ship.Motor.Profile != null ? ship.Motor.NormalizedTurn : Vector3.zero;
            Vector3 lean = new Vector3(
                Mathf.Clamp(-a.x * .00068f - turn.z * .021f, -.052f, .052f),
                Mathf.Clamp(-a.y * .00035f, -.023f, .023f),
                Mathf.Clamp(-a.z * .00072f, -.034f, .023f));
            headOffset = Vector3.SmoothDamp(headOffset, lean * instrumentSway, ref headVelocity,
                .16f, Mathf.Infinity, dt);
            return RestEye + headOffset;
        }

        private string ContactRange(SpaceShip target)
        {
            float distance = float.PositiveInfinity;
            if (target != null) return Vector3.Distance(ship.Position, launcher.LockPoint).ToString("0", CultureInfo.InvariantCulture);
            foreach (SpaceShip other in nearby)
            {
                if (other == null || !other.isActiveAndEnabled || !ship.IsEnemy(other)) continue;
                distance = Mathf.Min(distance, Vector3.Distance(ship.Position, other.Position));
            }
            return float.IsInfinity(distance) ? "--" : distance.ToString("0", CultureInfo.InvariantCulture);
        }

        private void DrawReflections()
        {
            // The canopy film sits behind the opaque hardware.
            g.Panel(0, 0, 1.18f);
            g.Canopy(Fade(ink, 114));
            for (int side = -1; side <= 1; side += 2)
            {
                float x = side * (pirate ? 592 : 653);
                g.Glow(x, -94, 81, 264, -side * 154, Fade(ink, 4));
                g.Glow(side * 451, 161, 206, 117, -side * 38, Fade(ink, (byte)(3 + 22 * fire * fire)));
                g.Glow(side * 319, -354, 185, 27, side * 48, Fade(ink, 6));
                for (int i = 0; i < 4; i++)
                    g.Glow(side * (371 + i * 19), 157 - i * 5, 10, 4, -side * 3, Fade(ink, 10));
                if (impact > 0)
                    g.Glow(side * 562, 54, 392, 410, side * 64, Fade(Friend, (byte)(23 * impact * impact)));
            }
        }

        private void DrawScope(SpaceShip target, bool locked)
        {
            const float radius = 72;
            g.Console(0, 320, pirate ? .631f : .641f);
            g.Glow(0, 0, 99, 99, 0, Fade(ink, 6));
            g.Scope(radius, ink);
            g.Arc(0, 0, radius * .5f, 0, 360, 1, Fade(dim, 131));
            g.Arc(0, 0, radius * .707107f, 0, 360, 1, Fade(dim, 145));
            g.Arc(0, 0, radius, 0, 360, 1, ink);
            for (int i = 0; i < 60; i++)
            {
                Vector2 d = Polar(i * 6f);
                bool major = i % 5 == 0;
                g.Line(d * (radius + 2), d * (radius + (major ? 7 : 4)), major ? 1.6f : 1, major ? ink : dim);
                if (major) g.Line(d * 10, d * (radius - 2), .82f, Fade(dim, 87));
            }
            g.Triangle(new Vector2(0, -6), new Vector2(4, 4), new Vector2(-4, 4), White);
            g.Label(0, -88, "RADAR", 9, ink, 1.24f);
            g.Label(0, 89, scale, 9, White);
            Vector2 mark = default;
            bool selected = false;
            Quaternion inv = Quaternion.Inverse(ship.transform.rotation);
            foreach (SpaceShip other in nearby)
            {
                if (other == null || other == ship || !other.isActiveAndEnabled) continue;
                Vector3 p = inv * (other.Position - ship.Position);
                Vector2 offset = new Vector2(p.x, -p.z) / radarRange;
                // Expand close contacts so a fighter on final approach stays clear of the ownship icon.
                float distance = offset.magnitude;
                Vector2 dot = distance > .0001f
                    ? offset * (Mathf.Min(radius - 4, radius * Mathf.Sqrt(distance)) / distance)
                    : Vector2.zero;
                if (other == target)
                {
                    mark = dot;
                    selected = true;
                }
                bool hostile = ship.IsEnemy(other);
                Color32 col = other == target ? Gold : hostile ? Alert : Friend;
                g.Glow(dot.x, dot.y, 8, 8, 0, Fade(col, 35));
                if (hostile)
                {
                    g.Line(dot.x - 3, dot.y + 2, dot.x, dot.y - 2, 1.8f, col);
                    g.Line(dot.x + 3, dot.y + 2, dot.x, dot.y - 2, 1.8f, col);
                }
                else g.Box(dot.x - 1.6f, dot.y - 1.6f, 3.2f, 3.2f, col);
            }
            if (selected) g.Arc(mark.x, mark.y, 7, 0, 360, 1.6f, locked ? Alert : White);
        }

        private void Meter(float x, float y, float width, float level, Color32 color)
        {
            level = Mathf.Clamp01(level);
            g.Line(x, y, x + width, y, 3, Fade(dim, 96));
            if (level > 0)
            {
                float end = x + width * level;
                g.Glow(end, y, 17, 7, 0, Fade(color, 26));
                g.Line(x, y, end, y, 3, color);
                g.Box(end - 1, y - 3, 2, 6, White);
            }
            for (int i = 1; i < 5; i++)
            {
                float tick = x + i * width / 5;
                g.Line(tick, y + 3, tick, y + 5.5f, 1, dim);
            }
        }

        private void Heading(string label, float width, float y, Color32 color)
        {
            g.Line(-width, y + 12, width, y + 12, 1, Fade(dim, 156));
            g.Line(-width, y + 12, -width + 35, y + 12, 2, color);
            g.Label(-width + (label.Length - 1) * 5.6f + 4, y, label, 10, color, 1.12f);
            for (int i = 0; i < 3; i++)
                g.Line(width - 18 + i * 6, y + 4, width - 14 + i * 6, y - 4, 2, i == 2 ? color : dim);
        }

        private void DrawStatus(float shield, float hull)
        {
            float width = pirate ? 75 : 89;
            g.Console(pirate ? -221 : -209, pirate ? 334 : 325, pirate ? .632f : .641f);
            Heading("DEFENCE", width, pirate ? -51 : -65, impact > 0 ? Alert : ink);
            if (!pirate) g.Line(106, -76, 106, 71, 1, Fade(dim, 110));
            for (int i = 0; i < 2; i++)
            {
                float value = i == 0 ? shield : hull;
                float y = (pirate ? -13 : -18) + i * (pirate ? 45 : 55);
                Color32 color = value < .25f ? Alert : i == 0 ? ink : White;
                if (impact > 0 && (i == 0 || shield == 0))
                    g.Glow(0, y, width, 38, 0, Fade(Alert, (byte)(76 * impact)));
                DrawStatusIcon(-width + 8, y, i == 0, color);
                g.Label(-width + (i == 0 ? 51 : 43), y, i == 0 ? "SHIELD" : "HULL", 10, color, .99f);
                g.Label(width - (pirate ? 36 : 42), y, i == 0 ? shieldText : hullText, pirate ? 15.5f : 19, White, .97f);
                g.Label(width - 5, y + 1, "%", 10, color);
                Meter(-width, y + (pirate ? 13 : 17), width * 2, value, color);
            }
        }

        private void DrawStatusIcon(float x, float y, bool shield, Color32 color)
        {
            if (shield)
                g.Line(x - 8, y - 6, x + 8, y - 6, 1.6f, color);
            else
                g.Triangle(new Vector2(x, y - 7), new Vector2(x - 3, y + 6), new Vector2(x + 3, y + 6), color);

            for (int s = -1; s <= 1; s += 2)
            {
                if (shield)
                {
                    g.Line(x + s * 8, y - 6, x + s * 8, y - 2, 1.6f, color);
                    g.Line(x + s * 8, y - 2, x + s * 5, y + 4, 1.6f, color);
                    g.Line(x + s * 5, y + 4, x, y + 7, 1.6f, color);
                }
                else g.Line(x + s * 8, y + 4, x, y - 4, 1.6f, color);
            }
        }

        private void DrawWeapons(SpaceShip target, bool locked)
        {
            bool seeking = target != null;
            Color32 status = locked ? Alert : seeking ? Gold : ink;
            string state = locked ? "LOCKED" : seeking ? "SEEK" : "SCAN";
            float progress = seeking ? launcher.LockProgress : 0;
            float w = pirate ? 74 : 89;
            g.Console(pirate ? 221 : 209, pirate ? 334 : 325, pirate ? .632f : .641f);
            if (!pirate) g.Line(-106, -76, -106, 71, 1, Fade(dim, 110));
            Heading(seeking ? "TARGET" : "NEAREST", w, pirate ? -51 : -65, ink);
            g.Label(-w + (range.Length - 1) * 11.1f + 10, pirate ? -13 : -24, range, 22, White, 1.01f);
            g.Label(Mathf.Min(w - 6, -w + range.Length * 22 + 13), pirate ? -10 : -20, "M", 11, ink);
            if (!pirate)
            {
                g.Label(-w + 31, 5, state, 10, status);
                Meter(-13, 5, w + 13, progress, status);
            }
            float y = pirate ? 34 : 50;
            g.Line(-w, y - 23, w, y - 23, 1, Fade(dim, 143));
            g.Label(-w + 15, y, "MSL", 11, ink, 1.1f);
            g.Label(w - 20, y, ammo, 17, displayedAmmo == 0 ? Alert : White);
            for (int i = 0; i < 4; i++)
            {
                float x = -w + 52 + i * 11;
                Color32 color = displayedAmmo != NoLauncher && (displayedAmmo < 0 || displayedAmmo > i) ? Gold : dim;
                g.Line(x - 3, y + 6, x + 3, y - 6, 4, color);
            }

            g.Panel(0, pirate ? 184 : 182, .671f);
            if (pirate)
            {
                g.Label(-41, 0, state, 11, status, 1.04f);
                Meter(4, 0, 71, progress, status);
            }
            else
            {
                g.Label(0, 0, Mode(), 12, ink, 1.18f);
                for (int side = -1; side <= 1; side += 2)
                    for (int j = 0; j < 3; j++)
                        g.Line(side * (52 + 8 * j), 5, side * (56 + 8 * j), -5, 3, j < 2 ? ink : dim);
            }
        }

        private string Mode()
        {
            ShipMotor motor = ship.Motor;
            if (motor.Input.Boost) return "BOOST";
            if (motor.Profile == null) return "IDLE";
            float speed = motor.Speed;
            float target = motor.TargetSpeed;
            if (speed < 0.5f && target < 0.5f) return "STOP";
            return target > speed + 1f ? "THRUST" : target < speed - 1f ? "BRAKE" : "CRUISE";
        }

        private void DrawAuxiliary(bool locked)
        {
            bool manual = pilot != null && pilot.isActiveAndEnabled;
            if (!pirate)
            {
                g.Panel(0, 118, .786f);
                g.Label(0, 0, manual ? "MANUAL" : "AUTO", 10, manual ? White : sight, 1.18f);
            }

            g.EnginePanel();
            g.Label(-49, -10, "DRIVE", 10, ink, 1.12f);
            g.Label(43, -10, Mode(), 12, White, 1.06f);
            var motor = ship.Motor;
            Meter(-79, 10, 158, motor.Profile != null ? motor.Speed / Mathf.Max(1f, motor.Profile.BoostSpeed) : 0, ink);

            if (!IntegratedDeck)
            {
                g.Brow();
                g.Label(0, 0, pirate ? "UMBRA" : "VIGIL", 11, White, 1.46f);
            }

            if (IntegratedDeck) g.SidePanel(-1);
            else g.SwitchBank(-702, 351, .389f, .19f);
            g.Label(-46, -4, Mode(), 9.5f, ink, 1.06f);
            g.Label(25, -4, requestedSpeed, 14, White, 1.02f);
            g.Label(63, -3, "M/S", 8, ink, 1.05f);
            var profile = ship.Motor.Profile;
            Meter(-74, 10, 148, profile != null ? ship.Motor.TargetSpeed / Mathf.Max(1f, profile.BoostSpeed) : 0, ink);

            if (IntegratedDeck) g.SidePanel(1);
            else g.SwitchBank(702, 351, .389f, -.19f);
            g.Label(-41, -4, locked ? "LOCKED" : "MISSILE", 9, locked ? Alert : ink, 1.08f);
            g.Label(48, -4, ammo, 14, Gold);
            Meter(-74, 10, 148, launcher != null && launcher.IsReady ? 1 : 0, Gold);
        }

        private static Color32 Fade(Color32 c, byte alpha) => new Color32(c.r, c.g, c.b, alpha);

        private void DrawSight(float heading, bool locked)
        {
            // Cancel camera bank and lean in the same interpolated pose as the cockpit.
            Vector3 direction = transform.InverseTransformDirection(gun != null ? gun.SightDirection : ship.Forward);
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
            g.Glow(0, 0, 42, 42, 0, Fade(aim, 6));
            g.Glow(0, 0, 6, 6, 0, Fade(aim, 82));
            g.Line(-44, 0, -radius - 6, 0, 1.5f, aim);
            g.Line(44, 0, radius + 6, 0, 1.5f, aim);
            g.Box(-1.5f, -1.5f, 3, 3, White);

            // Let the coaming occlude attitude ticks as the airframe rolls.
            g.Panel(0, 0, 1.14f);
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
            const float top = -274;
            g.Glow(0, top, 237, 56, 0, new Color32(2, 9, 17, 132));
            g.Glow(0, top, 110, 31, 0, Fade(ink, 5));
            int first = Mathf.RoundToInt(heading / 5f);
            for (int i = first - 8; i <= first + 8; i++)
            {
                float x = (i * 5f - heading) * 4.5f;
                g.Line(x, top, x, top - (i % 3 == 0 ? 11 : 5), 1.5f, ticks);
                if (i % 18 == 0) g.Label(x, top - 23, Compass[(i + 72) % 72 / 18], 11, sight);
            }
            g.Line(-5, top + 8, 0, top + 3, 2, sight);
            g.Line(5, top + 8, 0, top + 3, 2, sight);
            g.Label(0, top + 22, bearing, 13, White, 1.09f);
            for (int side = -1; side <= 1; side += 2)
            {
                float x = side * 258;
                g.Glow(x, 6, 67, 55, 0, new Color32(1, 5, 12, 144));
                g.Glow(x, 2, 61, 43, 0, Fade(ink, 4));
                g.Line(x - 34, -22, x + 34, -22, .9f, ticks);
                g.Line(x - 34, 33, x + 34, 33, .9f, ticks);
                g.Line(x + 34 * side, -22, x + 40 * side, -16, 1.4f, sight);
                g.Line(x + 34 * side, 33, x + 40 * side, 27, 1.4f, sight);
            }
            g.Label(-258, -1, speed, 19, White, 1.06f);
            g.Label(-258, 21, pirate && ship.Motor.Input.Boost ? "BOOST" : "M/S", 9, sight, 1.12f);
            g.Label(258, -1, "GUN", 15, fire > .1f ? White : sight);
            for (int i = 0; i < 5; i++)
                g.Box(239 + i * 8, 16, 5, 4, fire * 5 > i ? White : ticks);
            for (int side = -1; side <= 1; side += 2)
            {
                for (int i = -5; i <= 5; i++)
                    g.Line(side * 210, i * 16, side * (i == 0 ? 225 : i % 5 == 0 ? 220 : 215),
                        i * 16, i == 0 ? 2 : 1, i == 0 ? sight : ticks);
            }
            if (pirate && (pilot == null || !pilot.isActiveAndEnabled))
                g.Label(0, 103, "AUTO", 10, sight, 1.18f);
        }
    }
}

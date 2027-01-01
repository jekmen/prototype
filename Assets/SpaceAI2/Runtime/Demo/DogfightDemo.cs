using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace SpaceAI2.Demo
{
    /// <summary>Team dogfight with respawns and stats that show whether pilots get stuck in one behavior.</summary>
    public class DogfightDemo : MonoBehaviour
    {
        [SerializeField] private CombatBrain[] brains;
        [SerializeField] private Transform[] spawns;
        [SerializeField] private ChaseCamera chaseCamera;
        [SerializeField] private FlightHud hud;
        [Tooltip("Optional ship flown by the player; the camera stays on it and Tab is off.")]
        [SerializeField] private SpaceShip player;
        [Tooltip("Large ships that come back where they started, with their subsystems repaired.")]
        [SerializeField] private SpaceShip[] capitalShips = new SpaceShip[0];
        [SerializeField, Min(0f)] private float respawnDelay = 4f;
        [SerializeField, Min(0f)] private float spawnSpread = 150f;
        [Tooltip("Optional flights in the spectator scene. G cycles automatic flights, pairs, regroup and free combat.")]
        [SerializeField] private Formation[] flights = System.Array.Empty<Formation>();
        private int flightMode;

        public IReadOnlyList<Formation> Flights => flights;

        public void CycleFlights()
        {
            if (flights.Length == 0) return;
            flightMode = (flightMode + 1) % 4;
            SpaceAIWorld.Instance.AutomaticFormations = flightMode == 0;
            foreach (Formation flight in flights)
            {
                if (flight == null) continue;
                flight.enabled = flightMode == 1 || flightMode == 2;
                if (flightMode == 1) flight.SplitPairs();
                else if (flightMode == 2) flight.Regroup();
                else flight.Return();
            }
            readout = null;
        }

        private readonly int[] kills = new int[2];
        private int view;
        private PlayerPilot manualPilot;
        private float elapsed;
        private int switches;
        private int shots;
        private int hits;
        private int obstacleContacts;
        private readonly HashSet<SpaceShip> fighters = new HashSet<SpaceShip>();
        private float longestBehavior;
        private string longestBehaviorName = "-";
        private float longestDryChase;
        private GUIStyle style;
        private readonly StringBuilder text = new StringBuilder(800);
        private const float RefreshInterval = 0.2f;
        private string readout;
        private float refreshAt;
        private Pose[] capitalPoses;

        public void Setup(CombatBrain[] shipBrains, Transform[] teamSpawns, ChaseCamera cameraRig, FlightHud flightHud)
        {
            brains = shipBrains;
            spawns = teamSpawns;
            chaseCamera = cameraRig;
            hud = flightHud;
        }

        private void Start()
        {
            foreach (CombatBrain brain in brains)
            {
                brain.BehaviorChanged += OnBehaviorChanged;
                brain.GetComponent<ShipHealth>().Destroyed += OnDestroyed;
                fighters.Add(brain.Ship);
                brain.GetComponent<ShipGun>().Fired += OnFired;
                brain.Ship.Collided += OnCollision;
            }
            ProjectileSystem.Instance.Impact += OnImpact;
            if (player != null) player.GetComponent<ShipHealth>().Destroyed += OnDestroyed;
            capitalPoses = new Pose[capitalShips.Length];
            for (int i = 0; i < capitalShips.Length; i++)
            {
                capitalPoses[i] = new Pose(capitalShips[i].transform.position, capitalShips[i].transform.rotation);
                capitalShips[i].Health.Destroyed += OnDestroyed;
            }
            chaseCamera.StabilizeRoll = player == null;
            ShowView(0);
        }

        private void OnDestroy()
        {
            foreach (CombatBrain brain in brains)
            {
                if (brain == null) continue;
                brain.GetComponent<ShipGun>().Fired -= OnFired;
                brain.Ship.Collided -= OnCollision;
                brain.BehaviorChanged -= OnBehaviorChanged;
                brain.GetComponent<ShipHealth>().Destroyed -= OnDestroyed;
            }
            if (ProjectileSystem.TryGet(out ProjectileSystem system)) system.Impact -= OnImpact;
            if (player != null) player.GetComponent<ShipHealth>().Destroyed -= OnDestroyed;
            foreach (SpaceShip capital in capitalShips)
                if (capital != null) capital.Health.Destroyed -= OnDestroyed;
        }

        private void OnFired(ShipGun gun) => shots++;

        private void OnImpact(HitInfo hit)
        {
            // The shot counter only includes guns on the demo fighters.
            if (hit.Weapon != null && hit.Ship != null && fighters.Contains(hit.Source) && hit.Source.IsEnemy(hit.Ship))
                hits++;
        }

        private void OnCollision(SpaceShip ship, Collision collision)
        {
            if (collision.rigidbody == null) obstacleContacts++;
        }

        private void OnBehaviorChanged(CombatBrain brain, CombatBehavior from, CombatBehavior to)
        {
            if (from != null) switches++;
        }

        private void OnDestroyed(ShipHealth health, HitInfo hit)
        {
            if (hit.Source != null && hit.Source.Team >= 0 && hit.Source.Team < kills.Length) kills[hit.Source.Team]++;
            StartCoroutine(Respawn(health));
        }

        private IEnumerator Respawn(ShipHealth health)
        {
            yield return new WaitForSeconds(respawnDelay);
            var ship = health.GetComponent<SpaceShip>();
            Transform spawn = spawns[Mathf.Clamp(ship.Team, 0, spawns.Length - 1)];
            Vector3 position;
            Quaternion rotation = spawn.rotation;
            int capital = System.Array.IndexOf(capitalShips, ship);
            if (capital >= 0)
            {
                position = capitalPoses[capital].position;
                rotation = capitalPoses[capital].rotation;
                ship.RestoreSubsystems();
            }
            else
            {
                // Spawn clear of other ships and leave room for the first turn at cruise speed.
                float radius = ship.Radius * 3f;
                Vector3 ahead = rotation * Vector3.forward * ship.Motor.Profile.CruiseSpeed;
                int attempts = 0;
                float spread = spawnSpread;
                do
                {
                    if (++attempts > 12)
                    {
                        // A blocked spawn point (even with zero spread) must not trap a dead ship forever.
                        yield return new WaitForSeconds(0.25f);
                        spread += radius * 2f;
                        attempts = 1;
                    }
                    position = spawn.position + Random.insideUnitSphere * spread;
                } while (Physics.CheckCapsule(position, position + ahead, radius, Physics.DefaultRaycastLayers,
                             QueryTriggerInteraction.Ignore));
            }

            health.Restore();
            if (ship.TryGetComponent(out MissileLauncher launcher)) launcher.Rearm();
            ship.transform.SetPositionAndRotation(position, rotation);
            Rigidbody body = ship.Motor.Body;
            if (body != null)
            {
                body.position = position;
                body.rotation = rotation;
            }
            ship.gameObject.SetActive(true);
            TrailRenderer trail = ship.GetComponentInChildren<TrailRenderer>();
            if (trail != null) trail.Clear();
        }

        private void Update()
        {
            elapsed += Time.deltaTime;
            if (player == null)
            {
                if (FlightInput.GetKeyDown(KeyCode.G)) CycleFlights();
                if (FlightInput.GetKeyDown(KeyCode.F)) TogglePilot();
                if (manualPilot == null && FlightInput.GetKeyDown(KeyCode.Tab))
                {
                    bool otherTeam = FlightInput.GetKey(KeyCode.LeftShift) || FlightInput.GetKey(KeyCode.RightShift);
                    ShowView(NextView(otherTeam));
                }
            }
            if (FlightInput.GetKeyDown(KeyCode.R)) ResetStats();

            foreach (CombatBrain brain in brains)
            {
                if (!brain.isActiveAndEnabled || brain.Current == null) continue;
                CombatContext context = brain.Context;
                if (!(brain.Current is PatrolBehavior) && context.TimeInBehavior > longestBehavior)
                {
                    longestBehavior = context.TimeInBehavior;
                    longestBehaviorName = brain.Current.Name;
                }
                longestDryChase = Mathf.Max(longestDryChase, context.TimeSinceFiringChance);
            }
        }

        private int NextView(bool otherTeam)
        {
            for (int step = 1; step <= brains.Length; step++)
            {
                int next = (view + step) % brains.Length;
                if (!otherTeam || (brains[next].isActiveAndEnabled && brains[next].Ship.Team != brains[view].Ship.Team))
                    return next;
            }
            return view;
        }

        // In the spectator scene a pilot can take either seat without changing factions or respawn slots.
        private void TogglePilot()
        {
            CombatBrain brain = brains[view];
            SpaceShip ship = brain.Ship;
            if (!ship.TryGetComponent(out AIPilot ai)) return;
            if (manualPilot != null)
            {
                manualPilot.enabled = false;
                manualPilot = null;
                brain.enabled = true;
                ai.enabled = true;
            }
            else
            {
                if (!ship.isActiveAndEnabled || !ai.enabled || !brain.enabled) return;
                ai.enabled = false;
                brain.enabled = false;
                ShipGun gun = ship.GetComponent<ShipGun>();
                gun.AimDirection = Vector3.zero;
                gun.ConvergeDistance = 0f;
                gun.FuseTime = 0f;
                if (ship.TryGetComponent(out MissileLauncher launcher)) launcher.Lock(null, null);
                if (!ship.TryGetComponent(out manualPilot))
                    manualPilot = ship.gameObject.AddComponent<PlayerPilot>();
                manualPilot.enabled = true;
                chaseCamera.SetCockpitView(true);
            }
            readout = null;
            chaseCamera.StabilizeRoll = manualPilot == null;
            hud.Bind(ship.Motor, manualPilot);
        }

        private void ShowView(int index)
        {
            readout = null;
            view = index;
            if (player != null)
            {
                chaseCamera.Target = player.transform;
                hud.Bind(player.Motor, player.GetComponent<PlayerPilot>());
                return;
            }
            SpaceShip ship = brains[view].Ship;
            chaseCamera.Target = ship.transform;
            hud.Bind(ship.Motor, null);
        }

        private void ResetStats()
        {
            readout = null;
            elapsed = 0f;
            switches = 0;
            shots = 0;
            hits = 0;
            obstacleContacts = 0;
            kills[0] = kills[1] = 0;
            longestBehavior = 0f;
            longestBehaviorName = "-";
            longestDryChase = 0f;
        }

        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || (chaseCamera != null && chaseCamera.HasInstruments)) return;
            style ??= new GUIStyle(GUI.skin.label) { fontSize = 16 };
            bool watching = player == null && manualPilot == null;
            if (readout == null || Time.unscaledTime >= refreshAt)
            {
                readout = FormatReadout(watching);
                refreshAt = Time.unscaledTime + RefreshInterval;
            }
            Rect area = watching ? new Rect(16, Screen.height - 150, 1400, 140) : new Rect(16, Screen.height - 70, 1400, 60);
            GUI.Label(area, readout, style);
        }

        private string FormatReadout(bool watching)
        {
            text.Clear();
            float minutes = Mathf.Max(elapsed / 60f, 0.01f);
            int total = brains.Length + (player != null ? 1 : 0);
            int alive = player != null && player.isActiveAndEnabled ? 1 : 0;
            foreach (CombatBrain brain in brains)
                if (brain.Ship.isActiveAndEnabled) alive++;

            text.Append($"Dogfight {total / 2}v{total / 2} · {elapsed:0} s · kills blue {kills[0]} / red {kills[1]} · alive {alive} · obstacle contacts {obstacleContacts}\n");
            double aiMs = SpaceAIWorld.TryGet(out SpaceAIWorld world) ? world.LastUpdateMs : 0f;
            int projectiles = ProjectileSystem.TryGet(out ProjectileSystem system) ? system.Count : 0;
            float accuracy = shots > 0 ? 100f * hits / shots : 0f;
            text.Append($"AI {aiMs:0.00} ms · projectiles {projectiles} · shots/s per ship {shots / Mathf.Max(elapsed, 0.01f) / brains.Length:0.0}, gun accuracy {accuracy:0}% · switches/min per ship {switches / minutes / brains.Length:0.0} · " +
                        $"longest behavior {longestBehavior:0.0} s ({longestBehaviorName}) · longest dry chase {longestDryChase:0.0} s\n");

            if (!watching) return text.ToString();

            CombatBrain viewed = brains[view];
            CombatContext c = viewed.Context;
            var health = viewed.GetComponent<ShipHealth>();
            string target = c.Target != null ? $"{c.Target.name} {c.Distance:0} m, off {c.AngleOff:0}°, aspect {c.Aspect:0}°" : "none";
            string threat = c.Threat != null ? $"{c.Threat.name} {c.ThreatLevel:0.00}" : "none";
            text.Append($"View {viewed.name}: {(viewed.Current != null ? viewed.Current.Name : "-")} {c.TimeInBehavior:0.0} s · " +
                        $"hull {health.Hull:0}/{health.MaxHull:0} shield {health.Shield:0} · target {target} · threat {threat}");
            Formation flight = viewed.AutomaticFlight;
            if (flight != null && flight.Leader != null)
            {
                text.Append(" · ").Append(flight.Leader.name).Append(" flight");
                if (flight.Leader == viewed.Ship) text.Append(" · lead");
                else text.Append(" · wing ").Append(viewed.Slot + 1);
            }
            text.Append("\nScores:");
            foreach (CombatBehavior behavior in viewed.Behaviors) text.Append($" {behavior.Name} {behavior.LastScore:0.00} ·");
            text.Append("\nTab next · Shift+Tab other team · C cockpit · F take/release controls · R reset stats");
            if (flights.Length != 0 && world != null)
                text.Append(flightMode == 1 ? " · G pairs → regroup" : flightMode == 2 ? " · G regroup → free" :
                    flightMode == 3 ? " · G free → auto" : $" · G auto ({world.AutomaticFlightCount}) → pairs");
            return text.ToString();
        }
    }
}

using UnityEngine;

namespace SpaceAI2.Demo
{
    /// <summary>A flight drill. All station keeping, steering and separation run on the production pilots.</summary>
    [RequireComponent(typeof(Camera), typeof(ChaseCamera))]
    public sealed class FormationDemo : MonoBehaviour
    {
        [SerializeField] private Formation[] flights;
        [SerializeField, Min(5f)] private float changeInterval = 10f;
        [SerializeField] private bool cycle = true;

        private static readonly FormationShape[] Shapes =
        {
            FormationShape.Wedge, FormationShape.Diamond, FormationShape.LineAbreast, FormationShape.Column,
            FormationShape.Box, FormationShape.Echelon, FormationShape.Pairs, FormationShape.Escort
        };
        private static readonly string[] Names =
        {
            "WEDGE", "DIAMOND", "LINE ABREAST", "COLUMN", "BOX", "ECHELON", "PAIRS", "ESCORT"
        };

        private ChaseCamera chase;
        private Camera view;
        private int shape, selected, seat = -1;
        private float switchAt, yaw = -9f, pitch = 48f, zoom = 1f, distance;
        private bool hints = true, wide;
        private Vector3 centreOffset;
        private Quaternion heading;
        private CombatBrain[] leaders;
        private Vector3[] track;
        private GUIStyle label, keys;
        private readonly GUIContent status = new GUIContent();
        private int lastSelection = -1;
        private FormationShape lastShape;
        private bool lastCycle, lastMoving, lastWide, lastSplit;

        private void Start()
        {
            view = GetComponent<Camera>();
            chase = GetComponent<ChaseCamera>();
            chase.enabled = false;
            chase.StabilizeRoll = true;
            heading = flights[0].Leader.transform.rotation;
            switchAt = Time.time + changeInterval;
            leaders = new CombatBrain[flights.Length];
            track = new Vector3[flights.Length];
            for (int i = 0; i < flights.Length; i++)
            {
                leaders[i] = flights[i].Leader.GetComponent<CombatBrain>();
                track[i] = flights[i].Leader.Position;
            }
            GuideLeaders();
        }

        public void SetShape(FormationShape next)
        {
            int index = System.Array.IndexOf(Shapes, next);
            if (index < 0) return;
            shape = index;
            foreach (Formation flight in flights)
            {
                flight.Return();
                flight.SetShape(next);
            }
            switchAt = Time.time + changeInterval;
        }

        public void SplitPairs()
        {
            cycle = false;
            foreach (Formation flight in flights) flight.SplitPairs();
        }

        public void Regroup()
        {
            foreach (Formation flight in flights) flight.Regroup();
        }

        private void GuideLeaders()
        {
            // Lead both formations through the same long, shallow banking turns.
            float t = Time.timeSinceLevelLoad;
            Vector3 ahead = new Vector3(280f * Mathf.Sin(t * 0.18f), 105f * Mathf.Sin(t * 0.23f), 850f);
            for (int i = 0; i < flights.Length; i++)
            {
                SpaceShip lead = flights[i].Leader;
                if (lead == null) continue;
                if (leaders[i] == null || leaders[i].Ship != lead) leaders[i] = lead.GetComponent<CombatBrain>();
                Vector3 point = track[i] + ahead - SpaceAI.OriginOffset;
                point.z = lead.Position.z + ahead.z;
                leaders[i].MoveTo(point);
            }
        }

        private void Update()
        {
            GuideLeaders();
            if (cycle && Time.time >= switchAt) SetShape(Shapes[(shape + 1) % Shapes.Length]);
            for (int i = 0; i < Shapes.Length; i++)
                if (FlightInput.GetKeyDown(KeyCode.Alpha1 + i))
                {
                    cycle = false;
                    SetShape(Shapes[i]);
                }
            if (FlightInput.GetKeyDown(KeyCode.Space))
            {
                cycle = !cycle;
                switchAt = Time.time + changeInterval;
            }
            if (FlightInput.GetKeyDown(KeyCode.P)) SplitPairs();
            if (FlightInput.GetKeyDown(KeyCode.R)) Regroup();
            if (FlightInput.GetKeyDown(KeyCode.H)) hints = !hints;
            if (FlightInput.GetKeyDown(KeyCode.V))
            {
                selected = (selected + 1) % flights.Length;
                seat = -1;
                wide = false;
                distance = 0f;
            }
            Formation flight = flights[selected];
            if (FlightInput.GetKeyDown(KeyCode.B))
            {
                wide = !wide;
                seat = -1;
            }
            if (FlightInput.GetKeyDown(KeyCode.Tab))
            {
                seat = seat >= flight.Members.Count ? -1 : seat + 1;
                wide = false;
            }
            if (seat >= 0)
            {
                if (seat > flight.Members.Count) seat = 0;
                // Follow the same airframe when a new formation assigns it a different slot.
                SpaceShip target = seat == 0 ? flight.Leader : flight.Members[seat - 1].Ship;
                if (target != null) chase.Target = target.transform;
                if (!chase.enabled) chase.enabled = true;
                return;
            }
            if (chase.enabled)
            {
                chase.SetCockpitView(false);
                chase.enabled = false;
            }
            if (FlightInput.GetKey(KeyCode.Mouse0))
            {
                Vector2 drag = FlightInput.MouseDelta;
                yaw += drag.x * 4f;
                pitch = Mathf.Clamp(pitch - drag.y * 3f, -80f, 85f);
            }
            zoom = Mathf.Clamp(zoom * Mathf.Exp(-FlightInput.Scroll * 0.12f), 0.25f, 3f);
        }

        private void LateUpdate()
        {
            if (chase.enabled) return;
            SpaceShip leader = flights[selected].Leader;
            if (leader == null) return;
            float blend = 1f - Mathf.Exp(-3f * Time.deltaTime);
            Quaternion level = Quaternion.LookRotation(leader.Forward, Vector3.up);
            heading = Quaternion.Slerp(heading, level, blend);
            Quaternion orbit = heading * Quaternion.Euler(pitch, yaw, 0f);
            Quaternion inverse = Quaternion.Inverse(orbit);
            Vector3 anchor = leader.Position;
            Bounds bounds = new Bounds(Vector3.zero, Vector3.zero);
            foreach (Formation flight in flights)
            {
                if ((!wide && flight != flights[selected]) || flight.Leader == null) continue;
                bounds.Encapsulate(inverse * (flight.Leader.Position - anchor));
                var members = flight.Members;
                for (int i = 0; i < members.Count; i++)
                    bounds.Encapsulate(inverse * (members[i].Ship.Position - anchor));
            }

            // Smooth only the framing relative to the leader. Absolute camera lag would cause jitter.
            Vector3 half = bounds.extents + Vector3.one * 10f;
            float fit = Mathf.Max(half.x / view.aspect, half.y) / Mathf.Tan(0.5f * view.fieldOfView * Mathf.Deg2Rad);
            float desired = (fit * 1.12f + half.z) * zoom;
            if (distance == 0f) blend = 1f;
            distance = Mathf.Lerp(distance, desired, blend);
            centreOffset = Vector3.Lerp(centreOffset, orbit * bounds.center, blend);
            transform.SetPositionAndRotation(anchor + centreOffset - orbit * Vector3.forward * distance, orbit);
        }

        private void OnGUI()
        {
            if (!hints || chase.InCockpit || Event.current.type != EventType.Repaint) return;
            Formation flight = flights[selected];
            bool split = flight.Order == SquadOrder.SplitPairs;
            if (lastShape != flight.Shape || lastSelection != selected || cycle != lastCycle ||
                lastMoving != flight.IsChanging || lastWide != wide || lastSplit != split)
            {
                string focus = wide ? "BOTH FLIGHTS" : flight.name.ToUpperInvariant();
                int current = System.Array.IndexOf(Shapes, flight.Shape);
                string mode = split ? "SPLIT PAIRS" : current < 0 ? "CUSTOM" : Names[current];
                string state = flight.IsChanging ? "Changing formation" : cycle ? "Auto" : "Manual";
                status.text = $"<color=#74DCF9>{focus}</color>     /     {mode}     <color=#ABBCD0>{state}</color>";
                lastShape = flight.Shape;
                lastSelection = selected;
                lastCycle = cycle;
                lastMoving = flight.IsChanging;
                lastWide = wide;
                lastSplit = split;
            }
            label ??= new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, fontSize = 17, richText = true };
            keys ??= new GUIStyle(GUI.skin.label) { fontSize = 13, alignment = TextAnchor.MiddleCenter };
            GUI.Label(new Rect(20, 14, Screen.width - 30, 30), status, label);
            const string line1 = "1  Wedge     2  Diamond     3  Line     4  Column     5  Box     6  Echelon     7  Pairs     8  Escort";
            const string line2 = "Space  Auto     P  Split     R  Regroup     B  Both     V  Flight     Tab  Ship     C  Cockpit     H  Hide";
            GUI.Label(new Rect(0, Screen.height - 60, Screen.width, 44), line1 + "\n" + line2, keys);
        }
    }
}

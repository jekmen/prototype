using UnityEngine;

namespace SpaceAI2.Demo
{
    // ShipBank poses the eye in LateUpdate.
    [DefaultExecutionOrder(50)]
    public class ChaseCamera : MonoBehaviour
    {
        [SerializeField] private Transform target;
        [SerializeField] private Vector3 offset = new Vector3(0f, 4f, -16f);
        [SerializeField, Min(0.01f)] private float rotationSharpness = 6f;
        [SerializeField] private float lookAhead = 30f;

        [Header("Cockpit")]
        [SerializeField] private Transform cockpit;
        [SerializeField] private bool inCockpit;
        [SerializeField] private KeyCode toggleView = KeyCode.C;
        [SerializeField, Min(0.01f)] private float cockpitNearClip = 0.05f;
        [SerializeField, Range(30f, 110f)] private float cockpitFieldOfView = 70f;

        private Quaternion smoothedRotation = Quaternion.identity;
        private Transform smoothedFor;
        private CapitalBreakup breakup;
        private Camera view;
        private Transform boundTarget;
        private FighterCockpit seat;
        private CockpitDisplays instruments;
        private float chaseNearClip;
        private float chaseFieldOfView;

        public Transform Target
        {
            get => target;
            set => target = value;
        }

        public Vector3 Offset
        {
            get => offset;
            set => offset = value;
        }

        /// <summary>The tracked airframe supplies its own eye point. Other targets use the assigned eye.</summary>
        public Transform Cockpit
        {
            get => seat != null ? seat.Eye : cockpit;
            set => cockpit = value;
        }

        public bool InCockpit => inCockpit && Cockpit != null && Cockpit.gameObject.activeInHierarchy;
        public bool HasInstruments => instruments != null && instruments.isActiveAndEnabled;
        public bool StabilizeRoll { get; set; }

        public void SetCockpitView(bool enabled) => inCockpit = enabled;

        private void OnDisable()
        {
            if (instruments != null) instruments.gameObject.SetActive(false);
            if (view == null) return;
            view.nearClipPlane = chaseNearClip;
            view.fieldOfView = chaseFieldOfView;
        }

        private void OnDestroy()
        {
            if (instruments != null) Destroy(instruments.gameObject);
        }

        private void UpdateSeat()
        {
            if (boundTarget != target)
            {
                if (instruments != null)
                {
                    instruments.gameObject.SetActive(false);
                    Destroy(instruments.gameObject);
                    instruments = null;
                }
                boundTarget = target;
                seat = target != null ? target.GetComponent<FighterCockpit>() : null;
            }

            if (InCockpit && seat != null && seat.Interior != null && instruments == null)
                instruments = Instantiate(seat.Interior, seat.Eye, false);
            if (instruments != null && instruments.gameObject.activeSelf != InCockpit)
                instruments.gameObject.SetActive(InCockpit);
        }

        private void Awake()
        {
            view = GetComponent<Camera>();
            if (view == null) return;
            chaseNearClip = view.nearClipPlane;
            chaseFieldOfView = view.fieldOfView;
        }

        private void LateUpdate()
        {
            if (UnityEngine.Input.GetKeyDown(toggleView)) inCockpit = !inCockpit;
            UpdateSeat();
            if (view != null)
            {
                view.nearClipPlane = InCockpit ? cockpitNearClip : chaseNearClip;
                if (HasInstruments) view.nearClipPlane *= instruments.transform.localScale.z;
                view.fieldOfView = InCockpit ? cockpitFieldOfView : chaseFieldOfView;
            }
            if (InCockpit)
            {
                smoothedFor = null;
                // The interior prefab is fitted to the space available inside each hull.
                Transform eye = HasInstruments ? instruments.transform : Cockpit;
                Vector3 head = HasInstruments ? instruments.UpdateHead(Time.deltaTime) : Vector3.zero;
                transform.SetPositionAndRotation(eye.TransformPoint(head), eye.rotation);
                return;
            }
            if (target == null) return;
            if (smoothedFor != target)
            {
                smoothedFor = target;
                breakup = target.GetComponent<CapitalBreakup>();
                smoothedRotation = target.rotation;
            }

            // Position is derived from the target every frame; smoothing world position lags by v * dt and jitters with uneven frame times.
            float follow = 1f - Mathf.Exp(-rotationSharpness * Time.deltaTime);
            if (StabilizeRoll)
            {
                // Transport the camera through vertical loops without a world-up singularity.
                // A gentle restoring torque lets the fighter roll past the camera.
                Quaternion swing = Quaternion.FromToRotation(smoothedRotation * Vector3.forward, target.forward);
                Vector3 right = swing * (smoothedRotation * Vector3.right);
                float tilt = -Vector3.Dot(right, target.up) * 35f * Time.deltaTime;
                smoothedRotation = Quaternion.Slerp(Quaternion.identity, swing, follow) * smoothedRotation
                                   * Quaternion.AngleAxis(tilt, Vector3.forward);
            }
            else smoothedRotation = Quaternion.Slerp(smoothedRotation, target.rotation, follow);
            float pullback = breakup != null ? breakup.Pullback : 0f;
            transform.position = target.position + smoothedRotation * (offset * (1f + pullback * 0.85f));

            Vector3 focus = target.position + target.forward * (lookAhead * (1f - pullback));
            transform.rotation = Quaternion.LookRotation(focus - transform.position, smoothedRotation * Vector3.up);
        }
    }
}

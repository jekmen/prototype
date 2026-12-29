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
                view.fieldOfView = InCockpit ? cockpitFieldOfView : chaseFieldOfView;
            }
            if (InCockpit)
            {
                smoothedFor = null;
                Transform eye = Cockpit;
                Vector3 head = HasInstruments ? instruments.UpdateHead(Time.deltaTime) : Vector3.zero;
                transform.SetPositionAndRotation(eye.TransformPoint(head), eye.rotation);
                return;
            }
            if (target == null) return;
            if (smoothedFor != target)
            {
                smoothedFor = target;
                smoothedRotation = target.rotation;
            }

            // Position is derived from the target every frame; smoothing world position lags by v * dt and jitters with uneven frame times.
            smoothedRotation = Quaternion.Slerp(smoothedRotation, target.rotation, 1f - Mathf.Exp(-rotationSharpness * Time.deltaTime));
            transform.position = target.position + smoothedRotation * offset;

            Vector3 focus = target.position + target.forward * lookAhead;
            transform.rotation = Quaternion.LookRotation(focus - transform.position, smoothedRotation * Vector3.up);
        }
    }
}

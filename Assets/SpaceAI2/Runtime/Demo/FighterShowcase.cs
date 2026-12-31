using UnityEngine;

namespace SpaceAI2.Demo
{
    /// <summary>Orbit both parked fighters or inspect a single cockpit with the flight camera.</summary>
    [RequireComponent(typeof(Camera), typeof(ChaseCamera))]
    public sealed class FighterShowcase : MonoBehaviour
    {
        [SerializeField] private Transform vigil;
        [SerializeField] private Transform umbra;
        private Camera view;
        private ChaseCamera pilot;
        private ShipGun vigilGuns, umbraGuns;
        private int selection;
        private float yaw, pitch, distance;
        private Vector3 centre;
        private bool rotating;
        private float hintUntil;

        private void Start()
        {
            view = GetComponent<Camera>();
            pilot = GetComponent<ChaseCamera>();
            vigilGuns = vigil.GetComponent<ShipGun>();
            umbraGuns = umbra.GetComponent<ShipGun>();
            Select(0);
            hintUntil = Time.unscaledTime + 7f;
        }

        private void Select(int index)
        {
            selection = index;
            pilot.enabled = false;
            pilot.SetCockpitView(false);
            vigil.gameObject.SetActive(index != 2);
            umbra.gameObject.SetActive(index != 1);
            pilot.Target = index == 2 ? umbra : vigil;
            centre = index == 0 ? (vigil.position + umbra.position) * .5f : pilot.Target.position;
            distance = index == 0 ? 46 : index == 1 ? 27.5f : 24.5f;
            yaw = index == 0 ? 32 : 35;
            pitch = index == 0 ? 31 : 28;
            rotating = false;
            Orbit();
        }

        private void Update()
        {
            if (FlightInput.GetKeyDown(KeyCode.Alpha1)) Select(1);
            if (FlightInput.GetKeyDown(KeyCode.Alpha2)) Select(2);
            if (FlightInput.GetKeyDown(KeyCode.Alpha3)) Select(0);
            if (FlightInput.GetKeyDown(KeyCode.H))
                hintUntil = Time.unscaledTime < hintUntil ? 0f : float.PositiveInfinity;
            if (FlightInput.GetKeyDown(KeyCode.C))
            {
                if (selection == 0) Select(1);
                pilot.enabled = !pilot.enabled;
                pilot.SetCockpitView(pilot.enabled);
            }
            Fire(FlightInput.GetKey(KeyCode.F));
            if (pilot.enabled) return;

            if (FlightInput.GetKeyDown(KeyCode.Space)) rotating = !rotating;
            if (FlightInput.GetKey(KeyCode.Mouse0))
            {
                rotating = false;
                Vector2 mouse = FlightInput.MouseDelta;
                yaw += mouse.x * 4f;
                pitch = Mathf.Clamp(pitch - mouse.y * 3f, -89, 89);
            }
            if (rotating) yaw += 9 * Time.unscaledDeltaTime;
            distance = Mathf.Clamp(distance * Mathf.Exp(-.12f * FlightInput.Scroll), 3f, 160f);
            Orbit();
        }

        private void Fire(bool pressed)
        {
            vigilGuns.Trigger = pressed && selection != 2;
            umbraGuns.Trigger = pressed && selection != 1;
        }

        private void Orbit()
        {
            // Reserve enough horizontal space for both wingtips in narrow game views.
            float scale = Mathf.Max(1f, 16f / (9f * view.aspect));
            var rotation = Quaternion.Euler(pitch, yaw + 180, 0);
            transform.SetPositionAndRotation(centre - rotation * Vector3.forward * (distance * scale), rotation);
        }

        private void OnDisable()
        {
            if (vigilGuns != null) vigilGuns.Trigger = false;
            if (umbraGuns != null) umbraGuns.Trigger = false;
            if (pilot == null || !gameObject.scene.isLoaded) return;
            pilot.enabled = false;
            if (vigil != null) vigil.gameObject.SetActive(true);
            if (umbra != null) umbra.gameObject.SetActive(true);
        }

        private void OnGUI()
        {
            if (Time.unscaledTime >= hintUntil || pilot.enabled) return;
            const string ships = "1  Vigil     2  Umbra     3  Both     C  Cockpit     F  Fire";
            const string orbit = "Drag  Orbit     Wheel  Zoom     Space  Spin     H  Help";
            string keys = Screen.width < 720 ? ships + "\n" + orbit : ships + "      /      " + orbit;
            var size = GUI.skin.box.CalcSize(new GUIContent(keys));
            GUI.Box(new Rect((Screen.width - size.x) * .5f - 10, Screen.height - size.y - 22,
                size.x + 20, size.y + 6), keys);
        }
    }
}

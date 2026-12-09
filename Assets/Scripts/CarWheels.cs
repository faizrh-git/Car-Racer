using UnityEngine;

/// <summary>
/// Spins the car's wheels to match its speed, and turns the front wheels
/// when steering. Put it on the car next to CarAutoDrive and drag the wheel
/// objects from the model into the Front Wheels / Rear Wheels lists.
///
/// Works with imported models whose axes are odd (Blender / Sketchfab), and
/// with wheels whose pivot isn't in the middle: it spins each wheel around
/// the centre of its mesh, not around its pivot.
/// </summary>
[RequireComponent(typeof(CarAutoDrive))]
public class CarWheels : MonoBehaviour
{
    [Tooltip("Front wheels: these spin AND turn left/right when steering.")]
    [SerializeField] private Transform[] frontWheels;

    [Tooltip("Rear wheels: these only spin.")]
    [SerializeField] private Transform[] rearWheels;

    [Tooltip("How far the front wheels turn when steering fully (degrees).")]
    [SerializeField] private float maxWheelTurn = 25f;

    [Tooltip("Tick if the wheels spin backwards.")]
    [SerializeField] private bool reverseSpin = false;

    private class Wheel
    {
        public Transform transform;
        public bool steers;
        public Vector3 centerInCar;      // wheel centre, in the car's local space
        public Vector3 pivotFromCenter;  // where the pivot sits relative to the centre (world, at start)
        public Quaternion startRotation; // wheel world rotation at start
        public float radius;
        public float spin;               // current roll angle, degrees
    }

    private CarAutoDrive car;
    private Wheel[] wheels;
    private Quaternion carStartRotation;
    private Vector3 axle;    // wheel spin axis (car's right) at start

    private void Start()
    {
        car = GetComponent<CarAutoDrive>();
        carStartRotation = transform.rotation;
        axle = Vector3.Cross(Vector3.up, car.DriveDirection).normalized;

        int count = (frontWheels?.Length ?? 0) + (rearWheels?.Length ?? 0);
        wheels = new Wheel[count];
        int i = 0;
        if (frontWheels != null) foreach (Transform t in frontWheels) wheels[i++] = Setup(t, true);
        if (rearWheels != null) foreach (Transform t in rearWheels) wheels[i++] = Setup(t, false);
    }

    private Wheel Setup(Transform t, bool steers)
    {
        if (t == null) return null;

        Bounds bounds = new Bounds(t.position, Vector3.zero);
        Renderer[] renderers = t.GetComponentsInChildren<Renderer>();
        if (renderers.Length > 0)
        {
            bounds = renderers[0].bounds;
            foreach (Renderer r in renderers) bounds.Encapsulate(r.bounds);
        }

        return new Wheel
        {
            transform = t,
            steers = steers,
            centerInCar = transform.InverseTransformPoint(bounds.center),
            pivotFromCenter = t.position - bounds.center,
            startRotation = t.rotation,
            radius = Mathf.Max(0.05f, bounds.extents.y),
        };
    }

    private void LateUpdate()
    {
        if (wheels == null) return;

        // Car's own turn since start (it only turns around the world up axis).
        Quaternion carTurn = transform.rotation * Quaternion.Inverse(carStartRotation);
        float steerAngle = car.CurrentSteer * maxWheelTurn;
        float direction = reverseSpin ? -1f : 1f;

        foreach (Wheel w in wheels)
        {
            if (w == null) continue;

            // Rolling: distance travelled / radius = how far the wheel turns.
            w.spin = (w.spin + car.CurrentSpeed * Time.deltaTime / w.radius * Mathf.Rad2Deg) % 360f;

            Quaternion local = Quaternion.AngleAxis(w.spin * direction, axle);
            if (w.steers) local = Quaternion.AngleAxis(steerAngle, Vector3.up) * local;

            Quaternion total = carTurn * local;
            w.transform.rotation = total * w.startRotation;
            w.transform.position = transform.TransformPoint(w.centerInCar) + total * w.pivotFromCenter;
        }
    }
}

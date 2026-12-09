using UnityEngine;

/// <summary>
/// Follows the car. Finds the car by itself, so it works with whichever
/// vehicle is spawned. Rotation stays as you set it.
///
/// The camera always lines up straight behind the MIDDLE of the car (its
/// visible body, not its pivot, since imported models often have odd pivots).
/// Height and distance behind come from where you placed the camera in the
/// Scene view, or from Offset if Use Scene Offset is unticked.
/// </summary>
public class CameraFollow : MonoBehaviour
{
    [Tooltip("The car to follow. Leave empty: it finds the car in the scene by itself.")]
    [SerializeField] private Transform target;

    [Tooltip("Higher = snappier, lower = smoother. 0 = no smoothing.")]
    [SerializeField] private float smoothing = 10f;

    [Tooltip("Follow the car left/right too (useful once you add steering).")]
    [SerializeField] private bool followSideways = true;

    [Tooltip("Ticked: keep the height and distance the camera has to the car when the game starts. Unticked: use Offset below.")]
    [SerializeField] private bool useSceneOffset = true;

    [Tooltip("Height (Y) and distance behind (Z, negative) compared to the car, when Use Scene Offset is off. X is ignored: the camera stays centred.")]
    [SerializeField] private Vector3 offset = new Vector3(0f, 4f, -8f);

    [Tooltip("Keep the same side-to-side view on every screen: tall phones zoom out a little so the road never gets cut off.")]
    [SerializeField] private bool keepRoadWidth = true;

    private const float DesignAspect = 9f / 16f;
    private Camera cam;
    private float designFov;

    private Vector3 centerInCar;   // middle of the car's body, in the car's local space
    private bool started;

    private void Start()
    {
        cam = GetComponent<Camera>();
        if (cam != null) designFov = cam.fieldOfView;

        if (target == null)
        {
            CarAutoDrive car = FindFirstObjectByType<CarAutoDrive>();
            if (car != null) target = car.transform;
        }

        if (target == null)
        {
            Debug.LogError("CameraFollow: no car found in the scene.", this);
            enabled = false;
            return;
        }

        MeasureCar();
        if (useSceneOffset) offset = transform.position - CarCenter();
        offset.x = 0f;                                     // always straight behind
        transform.position = CarCenter() + offset;         // start in place, no swoop
        started = true;
    }

    /// <summary>Follow a different car (e.g. after the player picks one).</summary>
    public void SetTarget(Transform newTarget)
    {
        target = newTarget;
        enabled = target != null || !started;
        if (started && target != null)
        {
            MeasureCar();
            transform.position = CarCenter() + offset;
        }
    }

    private void LateUpdate()
    {
        FitScreen();
        if (target == null) return;
        Vector3 desired = CarCenter() + offset;
        if (!followSideways) desired.x = transform.position.x;

        // Smooth up/down and sideways, but lock forward distance exactly
        // so the camera never falls behind a fast car.
        Vector3 pos = smoothing > 0f
            ? Vector3.Lerp(transform.position, desired, 1f - Mathf.Exp(-smoothing * Time.deltaTime))
            : desired;
        pos.z = desired.z;
        transform.position = pos;
    }

    /// <summary>On screens narrower than 9:16, widen the view so you see as much road sideways as on a 9:16 phone.</summary>
    private void FitScreen()
    {
        if (!keepRoadWidth || cam == null || cam.aspect <= 0f) return;
        if (cam.aspect >= DesignAspect) { cam.fieldOfView = designFov; return; }

        float halfTan = Mathf.Tan(designFov * 0.5f * Mathf.Deg2Rad) * DesignAspect / cam.aspect;
        cam.fieldOfView = 2f * Mathf.Atan(halfTan) * Mathf.Rad2Deg;
    }

    private Vector3 CarCenter() => target.TransformPoint(centerInCar);

    private void MeasureCar()
    {
        centerInCar = Vector3.zero;
        Renderer[] renderers = target.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0) return;

        Bounds b = renderers[0].bounds;
        foreach (Renderer r in renderers) b.Encapsulate(r.bounds);
        centerInCar = target.InverseTransformPoint(b.center);
    }
}

using UnityEngine;

/// <summary>
/// Makes the car drive forward on its own.
///
/// The car is moved directly (kinematic), not pushed by physics. That way
/// bumps and joins between road pieces can never tip it over or stop it,
/// which is how most endless runners do it. Its collider still works for
/// detecting obstacles later (use triggers on the obstacles).
///
/// Because physics gravity is off for a kinematic body, this script does its
/// own simple gravity: if there's no road under the car it falls, and when it
/// reaches the road it sits on top of it.
///
/// Steering: another script (e.g. TapSteering) sets SteerInput. The car slides
/// sideways and can't leave the road.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class CarAutoDrive : MonoBehaviour
{
    [Header("Speed")]
    [Tooltip("Speed the car starts at (units per second).")]
    [SerializeField] private float startSpeed = 10f;

    [Tooltip("Top speed the car will reach (units per second).")]
    [SerializeField] private float maxSpeed = 30f;

    [Tooltip("How quickly the car speeds up (units per second, per second). Set to 0 for constant speed.")]
    [SerializeField] private float acceleration = 0.5f;

    [Header("Direction")]
    [Tooltip("World direction the road runs in. Leave as (0, 0, 1) if the road goes along the blue Z axis.")]
    [SerializeField] private Vector3 driveDirection = Vector3.forward;

    [Header("Steering")]
    [Tooltip("How fast the car moves sideways when steering (units per second).")]
    [SerializeField] private float steerSpeed = 8f;

    [Tooltip("How quickly steering reacts. Lower = softer, more floaty steering.")]
    [SerializeField] private float steerResponsiveness = 6f;

    [Tooltip("How much the car turns its nose when steering (degrees). Just for looks.")]
    [SerializeField] private float steerTurnAngle = 15f;

    [Tooltip("Extra space kept between the car and the edge of the road.")]
    [SerializeField] private float roadEdgeMargin = 0.3f;

    [Header("Falling")]
    [Tooltip("How strongly the car falls when there's no road under it. Uses the project's gravity when 0.")]
    [SerializeField] private float gravity = 0f;

    private Rigidbody rb;
    private Collider[] ownColliders;
    private float bottomOffset;      // distance from the car's pivot down to the bottom of its collider
    private float fallSpeed;
    private readonly RaycastHit[] hits = new RaycastHit[8];

    private Vector3 sideDirection;   // the car's "right" relative to the road
    private Quaternion baseRotation;
    private float carHalfWidth;
    private float steer;             // smoothed steering, -1..1
    private Bounds roadBounds;
    private bool hasRoadBounds;

    /// <summary>Set by an input script: -1 = steer left, 0 = straight, 1 = steer right.</summary>
    public float SteerInput { get; set; }

    /// <summary>World direction the car drives in.</summary>
    public Vector3 DriveDirection => driveDirection;

    /// <summary>Smoothed steering actually being used, -1..1 (for wheels, effects).</summary>
    public float CurrentSteer => steer;

    /// <summary>Current forward speed. Other scripts (score, UI) can read this.</summary>
    public float CurrentSpeed { get; private set; }

    /// <summary>True while the car is sitting on the road.</summary>
    public bool IsGrounded { get; private set; }

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
        rb.isKinematic = true;                                   // we move it ourselves
        rb.interpolation = RigidbodyInterpolation.Interpolate;   // smooth on screen

        Physics.SyncTransforms();                                // make sure collider bounds are up to date
        ownColliders = GetComponentsInChildren<Collider>();

        // Measure the car: use its colliders, or its visible meshes if it has no collider.
        Bounds size = new Bounds(transform.position, Vector3.zero);
        bool measured = false;
        foreach (Collider c in ownColliders)
        {
            if (!measured) { size = c.bounds; measured = true; } else size.Encapsulate(c.bounds);
        }
        if (!measured)
        {
            foreach (Renderer r in GetComponentsInChildren<Renderer>())
            {
                if (!measured) { size = r.bounds; measured = true; } else size.Encapsulate(r.bounds);
            }
        }
        bottomOffset = transform.position.y - size.min.y;
        carHalfWidth = size.extents.x;

        if (gravity <= 0f) gravity = -Physics.gravity.y;

        CurrentSpeed = startSpeed;
        driveDirection = driveDirection.normalized;
        sideDirection = Vector3.Cross(Vector3.up, driveDirection).normalized;
        baseRotation = transform.rotation;
    }

    private void FixedUpdate()
    {
        float dt = Time.fixedDeltaTime;
        CurrentSpeed = Mathf.MoveTowards(CurrentSpeed, maxSpeed, acceleration * dt);

        // Smooth the steering so taps feel gentle, not jerky.
        float target = Mathf.Clamp(SteerInput, -1f, 1f);
        steer = Mathf.Lerp(steer, target, 1f - Mathf.Exp(-steerResponsiveness * dt));

        Vector3 next = rb.position
                     + driveDirection * (CurrentSpeed * dt)
                     + sideDirection * (steer * steerSpeed * dt);
        next = KeepOnRoad(next);

        // Look for road below the car (starting a bit above its bottom so it also
        // pops back up if it was placed slightly inside the road).
        fallSpeed += gravity * dt;
        float bottom = next.y - bottomOffset;
        const float lookAbove = 1f;
        float rayLength = lookAbove + fallSpeed * dt + 0.05f;

        if (TryFindGround(new Vector3(next.x, bottom + lookAbove, next.z), rayLength, out float groundY))
        {
            next.y = groundY + bottomOffset;
            fallSpeed = 0f;
            IsGrounded = true;
        }
        else
        {
            next.y -= fallSpeed * dt;
            IsGrounded = false;
        }

        rb.MovePosition(next);
        // Turn around the WORLD up axis, so imported models with odd axes
        // (e.g. from Blender/Sketchfab) still turn like a car instead of rolling.
        rb.MoveRotation(Quaternion.AngleAxis(steer * steerTurnAngle, Vector3.up) * baseRotation);
    }

    /// <summary>Stops the car from steering off the sides of the road piece it's on.</summary>
    private Vector3 KeepOnRoad(Vector3 position)
    {
        if (!hasRoadBounds) return position;

        float roadCenter = Vector3.Dot(roadBounds.center, sideDirection);
        float roadHalfWidth = Mathf.Abs(Vector3.Dot(roadBounds.extents, sideDirection));
        float limit = Mathf.Max(0f, roadHalfWidth - carHalfWidth - roadEdgeMargin);

        float side = Vector3.Dot(position, sideDirection);
        float clamped = Mathf.Clamp(side, roadCenter - limit, roadCenter + limit);
        return position + sideDirection * (clamped - side);
    }

    private bool TryFindGround(Vector3 origin, float distance, out float groundY)
    {
        groundY = float.MinValue;
        int count = Physics.RaycastNonAlloc(origin, Vector3.down, hits, distance, ~0, QueryTriggerInteraction.Ignore);

        bool found = false;
        for (int i = 0; i < count; i++)
        {
            if (IsOwnCollider(hits[i].collider)) continue;
            if (hits[i].point.y > groundY)
            {
                groundY = hits[i].point.y;
                roadBounds = hits[i].collider.bounds;   // remember how wide the road is
                hasRoadBounds = true;
                found = true;
            }
        }
        return found;
    }

    private bool IsOwnCollider(Collider c)
    {
        foreach (Collider own in ownColliders)
            if (own == c) return true;
        return false;
    }
}

using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Endless road. Keeps a fixed number of road pieces in front of the car.
/// When a piece is far enough behind the car, it is moved to the front
/// (recycled), so no new objects are created while playing. Good for mobile.
///
/// Put this on the "Road" parent object. Any road pieces already under it
/// are reused, so you don't need to delete them.
/// </summary>
public class RoadSpawner : MonoBehaviour
{
    [Tooltip("The car. Leave empty: it finds the car in the scene by itself.")]
    [SerializeField] private Transform player;

    [Tooltip("The straightRoad prefab from the Project window.")]
    [SerializeField] private GameObject roadPrefab;

    [Tooltip("How many road pieces exist at once.")]
    [SerializeField] private int segmentCount = 8;

    [Tooltip("How many pieces to keep behind the car before recycling them.")]
    [SerializeField] private int segmentsBehind = 1;

    [Tooltip("Length of one road piece along Z. Leave at 0 to measure it automatically.")]
    [SerializeField] private float segmentLength = 0f;

    /// <summary>Called whenever a road piece is placed or moved to the front (for scenery etc.).</summary>
    public event System.Action<Transform> SegmentPlaced;

    /// <summary>Length of one road piece.</summary>
    public float SegmentLength => segmentLength;

    /// <summary>How many road pieces exist at once.</summary>
    public int SegmentCount => segmentCount;

    private readonly Queue<Transform> segments = new Queue<Transform>();
    private Vector3 nextSpawnPosition;
    private Quaternion spawnRotation;

    private void Start()
    {
        if (player == null)
        {
            CarAutoDrive car = FindFirstObjectByType<CarAutoDrive>();
            if (car != null) player = car.transform;
        }

        if (player == null || roadPrefab == null)
        {
            Debug.LogError("RoadSpawner: no car found in the scene, or Road Prefab is empty.", this);
            enabled = false;
            return;
        }

        // Reuse road pieces already placed under this object, ordered front to back.
        var existing = new List<Transform>();
        foreach (Transform child in transform) existing.Add(child);
        existing.Sort((a, b) => a.position.z.CompareTo(b.position.z));

        if (segmentLength <= 0f)
        {
            segmentLength = existing.Count > 0 ? MeasureLength(existing[0].gameObject) : MeasurePrefabLength();
        }

        spawnRotation = existing.Count > 0 ? existing[0].rotation : roadPrefab.transform.rotation;

        if (existing.Count > 0)
        {
            foreach (Transform t in existing) segments.Enqueue(t);
            nextSpawnPosition = existing[existing.Count - 1].position + Vector3.forward * segmentLength;
        }
        else
        {
            nextSpawnPosition = new Vector3(transform.position.x, transform.position.y, player.position.z - segmentLength);
        }

        while (segments.Count < segmentCount)
        {
            GameObject piece = Instantiate(roadPrefab, nextSpawnPosition, spawnRotation, transform);
            segments.Enqueue(piece.transform);
            nextSpawnPosition += Vector3.forward * segmentLength;
        }

        foreach (Transform t in segments) SegmentPlaced?.Invoke(t);
    }

    /// <summary>Point the road at a different car (e.g. after the player picks one).</summary>
    public void SetPlayer(Transform newPlayer) => player = newPlayer;

    private void Update()
    {
        // Recycle the oldest piece once it is far enough behind the car.
        Transform oldest = segments.Peek();
        while (player.position.z - oldest.position.z > segmentLength * (segmentsBehind + 1))
        {
            segments.Dequeue();
            oldest.position = nextSpawnPosition;
            nextSpawnPosition += Vector3.forward * segmentLength;
            segments.Enqueue(oldest);
            SegmentPlaced?.Invoke(oldest);
            oldest = segments.Peek();
        }
    }

    private float MeasurePrefabLength()
    {
        GameObject temp = Instantiate(roadPrefab);
        float length = MeasureLength(temp);
        Destroy(temp);
        return length;
    }

    private static float MeasureLength(GameObject obj)
    {
        Renderer[] renderers = obj.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0)
        {
            Debug.LogWarning("RoadSpawner: couldn't measure road length, using 10. Set Segment Length by hand.");
            return 10f;
        }

        Bounds bounds = renderers[0].bounds;
        foreach (Renderer r in renderers) bounds.Encapsulate(r.bounds);
        return bounds.size.z;
    }
}

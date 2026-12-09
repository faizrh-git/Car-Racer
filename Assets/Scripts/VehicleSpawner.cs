using UnityEngine;

/// <summary>
/// Puts the player's chosen vehicle into the scene when the game starts and
/// connects it to the camera and the road, so you never drag references by hand.
///
/// Setup: create an empty object called "VehicleSpawner" where the car should
/// start, add this script, and drag your vehicle prefabs into the Vehicles list.
///
/// If a car (anything with CarAutoDrive) is already in the scene, that one is
/// used instead, which is handy for testing a single car.
///
/// The home screen saves the player's pick with VehicleSpawner.SaveChoice; the
/// choice is remembered by the vehicle's name, so list order doesn't matter.
/// </summary>
[DefaultExecutionOrder(-100)]   // run before the camera and road look for the car
public class VehicleSpawner : MonoBehaviour
{
    private const string ChoiceKey = "SelectedVehicle";
    private const string ChoiceNameKey = "SelectedVehicleName";

    [Tooltip("All vehicles the player can pick from. Order = the order in the menu.")]
    [SerializeField] private GameObject[] vehicles;

    [Tooltip("Used when the player hasn't picked a car yet.")]
    [SerializeField] private int defaultVehicle = 0;

    [Tooltip("Line the car up with the middle of the road under the spawner, so the spawner doesn't have to be placed exactly.")]
    [SerializeField] private bool centerOnRoad = true;

    /// <summary>The car currently in play. Other scripts can use this.</summary>
    public static CarAutoDrive CurrentCar { get; private set; }

    /// <summary>Remember which vehicle the player picked (call this from the menu).</summary>
    public static void SaveChoice(int index, string vehicleName = null)
    {
        PlayerPrefs.SetInt(ChoiceKey, index);
        PlayerPrefs.SetString(ChoiceNameKey, vehicleName ?? "");
        PlayerPrefs.Save();
    }

    /// <summary>Name of the vehicle the player picked last time ("" if none).</summary>
    public static string LoadChoiceName() => PlayerPrefs.GetString(ChoiceNameKey, "");

    /// <summary>Which vehicle the player picked last time.</summary>
    public static int LoadChoice(int fallback = 0) => PlayerPrefs.GetInt(ChoiceKey, fallback);

    private void Awake()
    {
        CarAutoDrive car = FindFirstObjectByType<CarAutoDrive>();

        if (car == null)
        {
            if (vehicles == null || vehicles.Length == 0)
            {
                Debug.LogError("VehicleSpawner: add your vehicle prefabs to the Vehicles list.", this);
                return;
            }

            int index = Mathf.Clamp(LoadChoice(defaultVehicle), 0, vehicles.Length - 1);
            string savedName = LoadChoiceName();
            for (int i = 0; i < vehicles.Length; i++)
                if (vehicles[i] != null && vehicles[i].name == savedName) index = i;
            GameObject prefab = vehicles[index];
            GameObject spawned = Instantiate(prefab, transform.position, transform.rotation * prefab.transform.rotation);
            spawned.name = prefab.name;
            if (centerOnRoad) CenterOnRoad(spawned);
            car = Prepare(spawned);
        }

        CurrentCar = car;
        Connect(car.transform);
    }

    /// <summary>Slides the car sideways so the middle of its body is over the middle of the road.</summary>
    private void CenterOnRoad(GameObject vehicle)
    {
        // Find the road piece under the spawner (ignoring the car itself).
        RaycastHit[] hits = Physics.RaycastAll(transform.position + Vector3.up * 5f, Vector3.down, 50f, ~0, QueryTriggerInteraction.Ignore);
        Collider road = null;
        float highest = float.MinValue;
        foreach (RaycastHit hit in hits)
        {
            if (hit.collider.transform.IsChildOf(vehicle.transform)) continue;
            if (hit.point.y > highest) { highest = hit.point.y; road = hit.collider; }
        }
        if (road == null) return;

        // Middle of the car's visible body (model pivots are often off-centre).
        Renderer[] renderers = vehicle.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0) return;
        Bounds body = renderers[0].bounds;
        foreach (Renderer r in renderers) body.Encapsulate(r.bounds);

        Vector3 pos = vehicle.transform.position;
        pos.x += road.bounds.center.x - body.center.x;
        vehicle.transform.position = pos;

        Rigidbody rb = vehicle.GetComponent<Rigidbody>();
        if (rb != null) rb.position = pos;
    }

    /// <summary>Makes sure the vehicle has the scripts it needs to drive and steer.</summary>
    private static CarAutoDrive Prepare(GameObject vehicle)
    {
        CarAutoDrive car = vehicle.GetComponent<CarAutoDrive>();
        if (car == null) car = vehicle.AddComponent<CarAutoDrive>();
        if (vehicle.GetComponent<TapSteering>() == null) vehicle.AddComponent<TapSteering>();
        return car;
    }

    /// <summary>Tells the camera and the road which car to use.</summary>
    private static void Connect(Transform car)
    {
        foreach (CameraFollow cam in FindObjectsByType<CameraFollow>(FindObjectsSortMode.None)) cam.SetTarget(car);
        foreach (RoadSpawner road in FindObjectsByType<RoadSpawner>(FindObjectsSortMode.None)) road.SetPlayer(car);
    }
}

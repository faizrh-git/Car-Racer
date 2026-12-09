using UnityEngine;

/// <summary>
/// Put this on a vehicle prefab to pick the world it drives through.
/// When the player chooses this vehicle, HappyScenery builds that theme.
/// Vehicles without it get HappyScenery's Default Theme.
/// </summary>
public class VehicleTheme : MonoBehaviour
{
    [SerializeField] private SceneryTheme theme = SceneryTheme.Desert;

    public SceneryTheme Theme => theme;
}

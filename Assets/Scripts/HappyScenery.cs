using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Colourful low-poly world for the endless road, made entirely in code:
/// green grass on both sides, trees, bushes, flowers, rocks, rolling hills
/// and fluffy clouds, plus a brighter sky, warm sunlight and soft fog.
///
/// Put it on the Road object (next to RoadSpawner). Every road piece gets its
/// own scenery, and when the piece is recycled to the front the scenery is
/// shuffled, so the world never repeats and nothing new is created while
/// playing (good for phones).
/// </summary>
public enum SceneryTheme { Meadow, Desert, City }

[RequireComponent(typeof(RoadSpawner))]
public class HappyScenery : MonoBehaviour
{
    [Header("Theme")]
    [Tooltip("Used when the chosen vehicle doesn't ask for a theme (see VehicleTheme).")]
    [SerializeField] private SceneryTheme defaultTheme = SceneryTheme.Meadow;

    [Header("Material")]
    [Tooltip("Optional. Any URP Lit material; it's copied and recoloured. Leave empty to use URP Lit.")]
    [SerializeField] private Material baseMaterial;

    [Header("Ground")]
    [SerializeField] private Color grassColor = new Color(0.47f, 0.82f, 0.33f);
    [Tooltip("How far the grass reaches out on each side of the road.")]
    [SerializeField] private float grassWidth = 150f;

    [Header("Decorations")]
    [Tooltip("Trees, bushes, rocks and flowers on EACH side, per 10 units of road.")]
    [SerializeField] private float propsPer10Units = 3f;
    [Tooltip("Gap between the road edge and the nearest decoration.")]
    [SerializeField] private float roadsideGap = 1.5f;
    [Tooltip("How far out from the road decorations go.")]
    [SerializeField] private float decorationWidth = 28f;
    [SerializeField] private int hillsPerSide = 1;
    [SerializeField] private int cloudsPerPiece = 1;
    [Tooltip("Desert only: chance (0-1) that a roadside building appears on each side of a road piece.")]
    [Range(0f, 1f)] [SerializeField] private float buildingChance = 0.3f;

    [Header("Sky & Light")]
    [SerializeField] private bool styleSkyAndLight = true;
    [SerializeField] private Color skyColor = new Color(0.45f, 0.75f, 1f);
    [SerializeField] private Color horizonColor = new Color(0.8f, 0.93f, 1f);
    [SerializeField] private Color sunColor = new Color(1f, 0.96f, 0.85f);
    [Tooltip("Soft haze in the distance. Hides road pieces popping in.")]
    [SerializeField] private bool fog = true;

    // ---------- internals ----------
    private class Prop
    {
        public Mesh mesh;
        public Material[] materials;
        public float minScale, maxScale;
        public float weight;
        public Facing facing = Facing.Random;
        public float minOffset = -1f, maxOffset = -1f;   // distance from road edge; -1 = whole decoration area
    }

    private enum Facing { Random, Road, Traffic }

    private class PieceScenery
    {
        public Transform root;
        public List<MeshRenderer> props = new List<MeshRenderer>();
        public List<MeshRenderer> hills = new List<MeshRenderer>();
        public List<MeshRenderer> clouds = new List<MeshRenderer>();
        public List<MeshRenderer> buildings = new List<MeshRenderer>();
        public Transform grassLeft, grassRight;
    }

    /// <summary>The theme actually in use this run.</summary>
    public SceneryTheme Theme { get; private set; }

    private RoadSpawner road;
    private Transform sceneryRoot;
    private readonly Dictionary<Transform, PieceScenery> pieces = new Dictionary<Transform, PieceScenery>();
    private readonly List<Prop> props = new List<Prop>();
    private readonly List<Prop> hills = new List<Prop>();
    private readonly List<Prop> clouds = new List<Prop>();
    private readonly List<Prop> buildings = new List<Prop>();
    private float totalWeight;
    private Mesh cubeMesh;
    private Material grassMaterial;
    private bool measured;
    private float roadHalfWidth, roadCenterX, surfaceOffset;

    private void Awake()
    {
        road = GetComponent<RoadSpawner>();
        road.SegmentPlaced += OnSegmentPlaced;   // RoadSpawner tells us whenever a piece moves

        sceneryRoot = new GameObject("Scenery").transform;

        // The vehicle is already spawned (VehicleSpawner runs first). Does it want a theme?
        VehicleTheme wanted = FindFirstObjectByType<VehicleTheme>();
        Theme = wanted != null ? wanted.Theme : defaultTheme;
        if (Theme == SceneryTheme.Desert) UseDesertColors();
        if (Theme == SceneryTheme.City) UseCityColors();

        BuildLibrary();
    }

    private void Start()
    {
        if (styleSkyAndLight) StyleSkyAndLight();
    }

    // Lets you tick/untick Fog on this component while playing.
    private void OnValidate()
    {
        if (Application.isPlaying && measured) ApplyFog();
    }

    private void OnDestroy()
    {
        if (road != null) road.SegmentPlaced -= OnSegmentPlaced;
    }

    // ---------------------------------------------------------------- scenery

    private void OnSegmentPlaced(Transform segment)
    {
        Bounds b = MeasureSegment(segment);
        if (!measured)
        {
            roadHalfWidth = b.extents.x;
            roadCenterX = b.center.x;
            surfaceOffset = FindSurface(segment, b) - b.center.y;
            measured = true;
            ApplyFog();   // road length is known now
        }

        if (!pieces.TryGetValue(segment, out PieceScenery piece))
        {
            piece = CreatePiece(segment);
            pieces[segment] = piece;
        }

        piece.root.position = new Vector3(roadCenterX, b.center.y + surfaceOffset, b.center.z);
        Shuffle(piece, Mathf.Max(1f, road.SegmentLength));
    }

    private PieceScenery CreatePiece(Transform segment)
    {
        var piece = new PieceScenery { root = new GameObject("Scenery_" + segment.name).transform };
        piece.root.SetParent(sceneryRoot, false);

        piece.grassLeft = MakeObject("Grass", cubeMesh, new[] { grassMaterial }, piece.root).transform;
        piece.grassRight = MakeObject("Grass", cubeMesh, new[] { grassMaterial }, piece.root).transform;

        int count = Mathf.CeilToInt(propsPer10Units * Mathf.Max(1f, road.SegmentLength) / 10f) * 2;
        for (int i = 0; i < count; i++) piece.props.Add(MakeObject("Prop", null, null, piece.root));
        for (int i = 0; i < hillsPerSide * 2; i++) piece.hills.Add(MakeObject("Hill", null, null, piece.root));
        for (int i = 0; i < cloudsPerPiece; i++) piece.clouds.Add(MakeObject("Cloud", null, null, piece.root));
        if (buildings.Count > 0)
            for (int i = 0; i < 2; i++) piece.buildings.Add(MakeObject("Building", null, null, piece.root));
        return piece;
    }

    private void Shuffle(PieceScenery piece, float length)
    {
        float half = length * 0.5f;
        float edge = roadHalfWidth;

        // Grass: a strip on each side, a hair below the road so the road stays on top.
        float overlap = 0.05f;
        Vector3 grassSize = new Vector3(grassWidth, 0.2f, length + overlap);
        piece.grassLeft.localScale = grassSize;
        piece.grassRight.localScale = grassSize;
        piece.grassLeft.localPosition = new Vector3(-(edge + grassWidth * 0.5f) + overlap, -0.12f, 0f);
        piece.grassRight.localPosition = new Vector3(edge + grassWidth * 0.5f - overlap, -0.12f, 0f);

        // Trees, bushes, rocks, flowers: half on each side.
        for (int i = 0; i < piece.props.Count; i++)
        {
            float side = i % 2 == 0 ? -1f : 1f;
            Prop prop = PickProp();
            float min = prop.minOffset >= 0f ? prop.minOffset : 0f;
            float max = prop.maxOffset >= 0f ? prop.maxOffset : decorationWidth;
            float x = side * (edge + roadsideGap + Random.Range(min, max));
            Place(piece.props[i], prop, new Vector3(x, 0f, Random.Range(-half, half)), side);
        }

        // Roadside buildings now and then (one slot per side).
        for (int i = 0; i < piece.buildings.Count; i++)
        {
            MeshRenderer slot = piece.buildings[i];
            bool show = Random.value < buildingChance;
            slot.gameObject.SetActive(show);
            if (!show) continue;

            float side = i % 2 == 0 ? -1f : 1f;
            Prop b = buildings[Random.Range(0, buildings.Count)];
            float x = side * (edge + roadsideGap + Random.Range(b.minOffset, b.maxOffset));
            float z = Theme == SceneryTheme.City ? 0f : Random.Range(-half * 0.5f, half * 0.5f);   // city: neat rows, one building per piece
            Place(slot, b, new Vector3(x, 0f, z), side);
        }

        // Big hills further out.
        for (int i = 0; i < piece.hills.Count; i++)
        {
            float side = i % 2 == 0 ? -1f : 1f;
            float x = side * (edge + roadsideGap + decorationWidth + Random.Range(8f, 25f));
            Place(piece.hills[i], hills[Random.Range(0, hills.Count)], new Vector3(x, -0.5f, Random.Range(-half, half)), side);
        }

        // Clouds up in the sky.
        foreach (MeshRenderer cloud in piece.clouds)
        {
            Vector3 pos = new Vector3(Random.Range(-60f, 60f), Random.Range(18f, 32f), Random.Range(-half, half));
            Place(cloud, clouds[Random.Range(0, clouds.Count)], pos, 1f);
        }
    }

    /// <param name="side">-1 = left of the road, 1 = right.</param>
    private static void Place(MeshRenderer r, Prop prop, Vector3 localPos, float side)
    {
        r.GetComponent<MeshFilter>().sharedMesh = prop.mesh;
        r.sharedMaterials = prop.materials;
        Transform t = r.transform;
        t.localPosition = localPos;

        // Models are built with their front facing +Z.
        float yaw;
        switch (prop.facing)
        {
            case Facing.Road: yaw = side < 0f ? 90f : -90f; break;              // front faces the road
            case Facing.Traffic: yaw = side < 0f ? 150f : 210f; break;          // angled towards the oncoming car
            default: yaw = Random.Range(0f, 360f); break;
        }
        t.localRotation = Quaternion.Euler(0f, yaw, 0f);
        t.localScale = Vector3.one * Random.Range(prop.minScale, prop.maxScale);
    }

    private Prop PickProp()
    {
        float pick = Random.value * totalWeight;
        foreach (Prop p in props)
        {
            pick -= p.weight;
            if (pick <= 0f) return p;
        }
        return props[props.Count - 1];
    }

    private static MeshRenderer MakeObject(string name, Mesh mesh, Material[] mats, Transform parent)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.AddComponent<MeshRenderer>();
        if (mats != null) r.sharedMaterials = mats;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;   // cheaper on phones
        return r;
    }

    // ---------------------------------------------------------------- road measuring

    private static Bounds MeasureSegment(Transform segment)
    {
        Renderer[] rs = segment.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return new Bounds(segment.position, new Vector3(8f, 0.2f, 10f));
        Bounds b = rs[0].bounds;
        foreach (Renderer r in rs) b.Encapsulate(r.bounds);
        return b;
    }

    /// <summary>Height of the road surface in the middle of the piece (ignores the car and anything else).</summary>
    private static float FindSurface(Transform segment, Bounds b)
    {
        Vector3 from = new Vector3(b.center.x, b.max.y + 2f, b.center.z);
        float best = float.MinValue;
        foreach (RaycastHit hit in Physics.RaycastAll(from, Vector3.down, b.size.y + 5f, ~0, QueryTriggerInteraction.Ignore))
            if (hit.collider.transform.IsChildOf(segment) && hit.point.y > best) best = hit.point.y;
        return best > float.MinValue ? best : b.max.y;
    }

    // ---------------------------------------------------------------- the low-poly "asset library"

    private Material Mat(Color c)
    {
        Material m = baseMaterial != null ? new Material(baseMaterial) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
        m.SetColor("_BaseColor", c);
        m.color = c;
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.1f);   // soft, matte, toy-like
        return m;
    }

    private void BuildLibrary()
    {
        var rng = new System.Random(12345);
        grassMaterial = Mat(grassColor);

        if (Theme == SceneryTheme.Desert) BuildDesert(rng);
        else if (Theme == SceneryTheme.City) BuildCity(rng);
        else BuildMeadow(rng);

        BuildClouds(rng);
        foreach (Prop p in props) totalWeight += p.weight;

        // Ground strips use a simple box.
        GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
        cubeMesh = cube.GetComponent<MeshFilter>().sharedMesh;
        Destroy(cube);
    }

    private void BuildMeadow(System.Random rng)
    {
        Material trunk = Mat(new Color(0.55f, 0.35f, 0.2f));
        Material[] leaves =
        {
            Mat(new Color(0.3f, 0.72f, 0.28f)), Mat(new Color(0.45f, 0.85f, 0.3f)),
            Mat(new Color(1f, 0.62f, 0.78f)),  Mat(new Color(1f, 0.65f, 0.2f)),
        };
        Material pine = Mat(new Color(0.18f, 0.6f, 0.35f));
        Material rock = Mat(new Color(0.78f, 0.75f, 0.7f));
        Material stem = Mat(new Color(0.3f, 0.65f, 0.25f));
        Material[] petals =
        {
            Mat(new Color(1f, 0.3f, 0.3f)), Mat(new Color(1f, 0.85f, 0.2f)), Mat(new Color(0.75f, 0.45f, 1f)),
            Mat(new Color(1f, 1f, 1f)),     Mat(new Color(1f, 0.5f, 0.8f)),
        };
        Material[] hillColors = { Mat(new Color(0.4f, 0.76f, 0.35f)), Mat(new Color(0.52f, 0.84f, 0.4f)) };

        // Round trees (several leaf colours).
        for (int v = 0; v < 3; v++)
        {
            var mb = new LowPolyMeshBuilder(2);
            mb.Cylinder(0, Vector3.zero, 0.2f, 1.6f, 6);
            mb.Blob(1, new Vector3(0f, 2.3f, 0f), new Vector3(1.2f, 1.1f, 1.2f), 0.18f, rng);
            Mesh m = mb.Build("RoundTree");
            foreach (Material leaf in leaves) Add(props, m, new[] { trunk, leaf }, 0.8f, 1.4f, 1f);
        }

        // Pine trees.
        for (int v = 0; v < 2; v++)
        {
            var mb = new LowPolyMeshBuilder(2);
            mb.Cylinder(0, Vector3.zero, 0.18f, 0.8f, 6);
            mb.Cone(1, new Vector3(0f, 0.7f, 0f), 1.2f, 1.8f, 7);
            mb.Cone(1, new Vector3(0f, 1.7f, 0f), 0.9f, 1.6f, 7);
            mb.Cone(1, new Vector3(0f, 2.6f, 0f), 0.6f, 1.3f, 7);
            Add(props, mb.Build("Pine"), new[] { trunk, pine }, 0.9f, 1.6f, 3f);
        }

        // Bushes.
        for (int v = 0; v < 3; v++)
        {
            var mb = new LowPolyMeshBuilder(1);
            mb.Blob(0, new Vector3(0f, 0.4f, 0f), new Vector3(0.8f, 0.55f, 0.8f), 0.2f, rng);
            Add(props, mb.Build("Bush"), new[] { leaves[v % 2] }, 0.7f, 1.3f, 2f);
        }

        // Rocks.
        for (int v = 0; v < 3; v++)
        {
            var mb = new LowPolyMeshBuilder(1);
            mb.Blob(0, new Vector3(0f, 0.15f, 0f), new Vector3(0.6f, 0.4f, 0.5f), 0.3f, rng);
            Add(props, mb.Build("Rock"), new[] { rock }, 0.5f, 1.3f, 1.5f);
        }

        // Flower patches (a little cluster of flowers in one mesh).
        foreach (Material petal in petals)
        {
            var mb = new LowPolyMeshBuilder(2);
            for (int i = 0; i < 6; i++)
            {
                var p = new Vector3((float)rng.NextDouble() * 1.6f - 0.8f, 0f, (float)rng.NextDouble() * 1.6f - 0.8f);
                mb.Cylinder(0, p, 0.03f, 0.35f, 4);
                mb.Blob(1, p + Vector3.up * 0.42f, Vector3.one * 0.12f, 0.1f, rng);
            }
            Add(props, mb.Build("Flowers"), new[] { stem, petal }, 0.9f, 1.3f, 1.2f);
        }

        // Hills.
        for (int v = 0; v < 3; v++)
        {
            var mb = new LowPolyMeshBuilder(1);
            mb.Blob(0, Vector3.zero, new Vector3(10f, 5f, 10f), 0.15f, rng);
            foreach (Material hc in hillColors) Add(hills, mb.Build("Hill"), new[] { hc }, 0.8f, 1.8f, 1f);
        }
    }

    private void BuildClouds(System.Random rng)
    {
        Material cloud = Mat(Color.white);
        for (int v = 0; v < 3; v++)
        {
            var mb = new LowPolyMeshBuilder(1);
            int puffs = 3 + rng.Next(3);
            for (int i = 0; i < puffs; i++)
            {
                var c = new Vector3(i * 1.6f - puffs * 0.8f, (float)rng.NextDouble() * 0.6f, (float)rng.NextDouble() * 1.2f - 0.6f);
                float s = 1.2f + (float)rng.NextDouble() * 0.8f;
                mb.Blob(0, c, new Vector3(s, s * 0.75f, s), 0.12f, rng);
            }
            Add(clouds, mb.Build("Cloud"), new[] { cloud }, 1.5f, 3f, 1f);
        }
    }

    // ---------------------------------------------------------------- desert highway theme

    private void UseDesertColors()
    {
        grassColor = new Color(0.93f, 0.76f, 0.5f);     // warm sand
        skyColor = new Color(0.4f, 0.68f, 1f);          // clear blue
        horizonColor = new Color(1f, 0.85f, 0.65f);     // golden haze
        sunColor = new Color(1f, 0.88f, 0.7f);          // late-afternoon sun
        cloudsPerPiece = Mathf.Min(cloudsPerPiece, 1);
    }

    private void BuildDesert(System.Random rng)
    {
        Material cactus = Mat(new Color(0.3f, 0.62f, 0.3f));
        Material cactusLight = Mat(new Color(0.45f, 0.72f, 0.35f));
        Material bloom = Mat(new Color(1f, 0.45f, 0.65f));
        Material shrub = Mat(new Color(0.62f, 0.66f, 0.35f));
        Material[] rocks = { Mat(new Color(0.85f, 0.45f, 0.25f)), Mat(new Color(0.78f, 0.55f, 0.35f)), Mat(new Color(0.9f, 0.62f, 0.4f)) };
        Material[] butteColors = { Mat(new Color(0.83f, 0.4f, 0.22f)), Mat(new Color(0.9f, 0.52f, 0.28f)), Mat(new Color(0.75f, 0.35f, 0.25f)) };
        Material butteTop = Mat(new Color(0.95f, 0.7f, 0.45f));

        // Tall cactus with arms.
        for (int v = 0; v < 3; v++)
        {
            var mb = new LowPolyMeshBuilder(1);
            float h = 2.6f + (float)rng.NextDouble() * 1.2f;
            mb.Cylinder(0, Vector3.zero, 0.28f, h, 8);
            mb.Blob(0, new Vector3(0f, h, 0f), new Vector3(0.28f, 0.22f, 0.28f), 0.05f, rng);
            int arms = 1 + v % 2;
            for (int a = 0; a < arms; a++)
            {
                float side = a == 0 ? 1f : -1f;
                float y = 1f + (float)rng.NextDouble() * 0.8f;
                Vector3 elbow = new Vector3(side * 0.6f, y, 0f);
                mb.Blob(0, new Vector3(side * 0.35f, y, 0f), new Vector3(0.35f, 0.2f, 0.2f), 0.05f, rng);  // joint
                mb.Cylinder(0, elbow, 0.2f, 0.9f, 7);                                                          // arm going up
                mb.Blob(0, elbow + Vector3.up * 0.9f, new Vector3(0.2f, 0.16f, 0.2f), 0.05f, rng);             // rounded tip
            }
            Add(props, mb.Build("Cactus"), new[] { v == 1 ? cactusLight : cactus }, 0.8f, 1.3f, 2.5f);
        }

        // Round cactus with a flower on top.
        for (int v = 0; v < 2; v++)
        {
            var mb = new LowPolyMeshBuilder(2);
            mb.Blob(0, new Vector3(0f, 0.35f, 0f), new Vector3(0.45f, 0.4f, 0.45f), 0.08f, rng);
            mb.Blob(1, new Vector3(0f, 0.78f, 0f), new Vector3(0.14f, 0.08f, 0.14f), 0.1f, rng);
            Add(props, mb.Build("RoundCactus"), new[] { cactus, bloom }, 0.8f, 1.4f, 1.5f);
        }

        // Dry desert shrubs.
        for (int v = 0; v < 3; v++)
        {
            var mb = new LowPolyMeshBuilder(1);
            mb.Blob(0, new Vector3(0f, 0.3f, 0f), new Vector3(0.7f, 0.35f, 0.7f), 0.3f, rng);
            Add(props, mb.Build("Shrub"), new[] { shrub }, 0.6f, 1.2f, 2f);
        }

        // Red and orange rocks / boulder piles.
        for (int v = 0; v < 3; v++)
        {
            var mb = new LowPolyMeshBuilder(1);
            int stones = 1 + rng.Next(3);
            for (int i = 0; i < stones; i++)
            {
                var c = new Vector3(i * 0.7f - stones * 0.35f, 0.25f, (float)rng.NextDouble() * 0.6f - 0.3f);
                mb.Blob(0, c, new Vector3(0.55f, 0.45f, 0.5f) * (0.7f + (float)rng.NextDouble() * 0.6f), 0.3f, rng);
            }
            foreach (Material r in rocks) Add(props, mb.Build("Rocks"), new[] { r }, 0.6f, 1.6f, 0.8f);
        }

        BuildRoadside(rng);
        BuildTown();

        // Big flat-topped red rock buttes in the distance (stacked layers).
        for (int v = 0; v < 3; v++)
        {
            var mb = new LowPolyMeshBuilder(2);
            float radius = 7f + (float)rng.NextDouble() * 4f;
            float height = 9f + (float)rng.NextDouble() * 7f;
            mb.Cylinder(0, new Vector3(0f, -1f, 0f), radius * 1.25f, height * 0.3f, 9);   // wide base
            mb.Cylinder(0, new Vector3(0f, height * 0.25f, 0f), radius, height * 0.75f, 7); // tall middle
            mb.Cylinder(1, new Vector3(0f, height - 0.05f, 0f), radius * 1.02f, 0.4f, 7);   // light cap
            foreach (Material bc in butteColors) Add(hills, mb.Build("Butte"), new[] { bc, butteTop }, 0.7f, 1.4f, 1f);
        }
    }

    private static void Add(List<Prop> list, Mesh mesh, Material[] mats, float minScale, float maxScale, float weight)
    {
        list.Add(new Prop { mesh = mesh, materials = mats, minScale = minScale, maxScale = maxScale, weight = weight });
    }

    // ---------------------------------------------------------------- sky, sun, fog

    private void StyleSkyAndLight()
    {
        // Brighter, friendlier sky (works with Unity's default procedural sky).
        Material sky = RenderSettings.skybox;
        if (sky != null && sky.HasProperty("_SkyTint"))
        {
            sky = new Material(sky);
            sky.SetColor("_SkyTint", skyColor);
            if (sky.HasProperty("_GroundColor")) sky.SetColor("_GroundColor", grassColor);
            if (sky.HasProperty("_AtmosphereThickness")) sky.SetFloat("_AtmosphereThickness", 0.7f);
            if (sky.HasProperty("_Exposure")) sky.SetFloat("_Exposure", 1.3f);
            RenderSettings.skybox = sky;
        }
        else
        {
            foreach (Camera cam in Camera.allCameras)
            {
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = skyColor;
            }
        }

        // Cheerful, even lighting so shadows aren't dark and gloomy.
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = skyColor * 0.9f;
        RenderSettings.ambientEquatorColor = horizonColor * 0.8f;
        RenderSettings.ambientGroundColor = grassColor * 0.6f;

        // Warm sunshine.
        foreach (Light l in FindObjectsByType<Light>(FindObjectsSortMode.None))
            if (l.type == LightType.Directional) l.color = sunColor;
    }

    /// <summary>Soft haze in the distance, matched to how far the road reaches.</summary>
    private void ApplyFog()
    {
        RenderSettings.fog = fog && styleSkyAndLight;
        if (!RenderSettings.fog) return;

        float visible = road.SegmentLength * Mathf.Max(2, road.SegmentCount - 2);
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = horizonColor;
        RenderSettings.fogStartDistance = visible * 0.45f;
        RenderSettings.fogEndDistance = visible * 1.05f;
    }

    // ---------------------------------------------------------------- old-highway roadside (desert)

    private static Prop With(Prop p, Facing facing, float minOffset, float maxOffset)
    {
        p.facing = facing; p.minOffset = minOffset; p.maxOffset = maxOffset;
        return p;
    }

    private void AddRoadside(Mesh mesh, Material[] mats, float weight, Facing facing, float minOffset, float maxOffset, float minScale = 0.9f, float maxScale = 1.1f)
    {
        props.Add(With(new Prop { mesh = mesh, materials = mats, minScale = minScale, maxScale = maxScale, weight = weight }, facing, minOffset, maxOffset));
    }

    private void BuildRoadside(System.Random rng)
    {
        Material wood = Mat(new Color(0.5f, 0.33f, 0.2f));
        Material metal = Mat(new Color(0.6f, 0.62f, 0.65f));
        Material orange = Mat(new Color(1f, 0.45f, 0.1f));
        Material white = Mat(new Color(0.97f, 0.97f, 0.95f));
        Material yellow = Mat(new Color(1f, 0.82f, 0.15f));
        Material dark = Mat(new Color(0.2f, 0.2f, 0.25f));
        Material[] boards = { Mat(new Color(1f, 0.3f, 0.35f)), Mat(new Color(0.25f, 0.6f, 1f)), Mat(new Color(1f, 0.75f, 0.2f)), Mat(new Color(0.55f, 0.85f, 0.35f)) };

        // Billboards: two posts, a dark frame and a bright board with a stripe.
        {
            var mb = new LowPolyMeshBuilder(3);
            mb.Cylinder(0, new Vector3(-1.4f, 0f, 0f), 0.12f, 3f, 6);
            mb.Cylinder(0, new Vector3(1.4f, 0f, 0f), 0.12f, 3f, 6);
            mb.Box(1, new Vector3(0f, 3.8f, 0f), new Vector3(4.4f, 2.2f, 0.15f));
            mb.Box(2, new Vector3(0f, 3.8f, 0.06f), new Vector3(4.1f, 1.9f, 0.1f));
            Mesh m = mb.Build("Billboard");
            foreach (Material b in boards) AddRoadside(m, new[] { wood, dark, b }, 0.25f, Facing.Traffic, 3f, 9f);
        }

        // Telephone poles with a crossbar.
        {
            var mb = new LowPolyMeshBuilder(1);
            mb.Cylinder(0, Vector3.zero, 0.13f, 6f, 6);
            mb.Box(0, new Vector3(0f, 5.5f, 0f), new Vector3(1.8f, 0.14f, 0.14f));
            mb.Box(0, new Vector3(0f, 5f, 0f), new Vector3(1.2f, 0.12f, 0.12f));
            AddRoadside(mb.Build("TelephonePole"), new[] { wood }, 2f, Facing.Traffic, 1f, 2.5f);
        }

        // Traffic cones (orange with a white band).
        {
            var mb = new LowPolyMeshBuilder(2);
            mb.Box(0, new Vector3(0f, 0.03f, 0f), new Vector3(0.5f, 0.06f, 0.5f));
            mb.Cone(0, new Vector3(0f, 0.06f, 0f), 0.2f, 0.7f, 8);
            mb.Cylinder(1, new Vector3(0f, 0.3f, 0f), 0.13f, 0.1f, 8);
            AddRoadside(mb.Build("Cone"), new[] { orange, white }, 0.5f, Facing.Random, 0f, 1f, 0.9f, 1.2f);
        }

        // Road signs: metal pole with a yellow board.
        {
            var mb = new LowPolyMeshBuilder(2);
            mb.Cylinder(0, Vector3.zero, 0.05f, 2.2f, 6);
            mb.Box(1, new Vector3(0f, 2.3f, 0.05f), new Vector3(0.75f, 0.75f, 0.05f));
            AddRoadside(mb.Build("Sign"), new[] { metal, yellow }, 0.4f, Facing.Traffic, 0.5f, 2f);
        }
    }

    /// <summary>Original little old-highway buildings. Their fronts face +Z (towards the road once placed).</summary>
    private void BuildTown()
    {
        Material glass = Mat(new Color(0.35f, 0.6f, 0.85f));
        Material white = Mat(new Color(0.97f, 0.95f, 0.9f));
        Material red = Mat(new Color(0.95f, 0.3f, 0.3f));
        Material teal = Mat(new Color(0.35f, 0.8f, 0.75f));
        Material peach = Mat(new Color(1f, 0.78f, 0.6f));
        Material yellow = Mat(new Color(1f, 0.82f, 0.2f));
        Material blue = Mat(new Color(0.3f, 0.5f, 0.95f));
        Material pink = Mat(new Color(1f, 0.55f, 0.75f));
        Material metal = Mat(new Color(0.65f, 0.67f, 0.7f));
        Material wood = Mat(new Color(0.55f, 0.37f, 0.22f));

        // Gas station: small shop + big canopy over two pumps.
        {
            var mb = new LowPolyMeshBuilder(4);
            mb.Box(0, new Vector3(0f, 1.25f, -2.5f), new Vector3(4f, 2.5f, 3f));            // shop
            mb.Box(1, new Vector3(0f, 2.65f, -2.5f), new Vector3(4.3f, 0.3f, 3.3f));        // shop roof trim
            mb.Box(2, new Vector3(0f, 1.3f, -0.98f), new Vector3(2.6f, 1.2f, 0.05f));       // shop window
            mb.Box(1, new Vector3(0f, 3.3f, 1.5f), new Vector3(5f, 0.4f, 3.6f));            // canopy
            foreach (float x in new[] { -2.1f, 2.1f })
                foreach (float z in new[] { 0.1f, 2.9f })
                    mb.Cylinder(0, new Vector3(x, 0f, z), 0.12f, 3.1f, 6);                  // canopy posts
            mb.Box(3, new Vector3(-0.9f, 0.6f, 1.5f), new Vector3(0.5f, 1.2f, 0.45f));      // pumps
            mb.Box(3, new Vector3(0.9f, 0.6f, 1.5f), new Vector3(0.5f, 1.2f, 0.45f));
            Mesh m = mb.Build("GasStation");
            AddBuilding(m, new[] { white, red, glass, yellow });
            AddBuilding(m, new[] { white, blue, glass, red });
        }

        // Diner: long building, stripe, wide windows and a sign on the roof.
        {
            var mb = new LowPolyMeshBuilder(4);
            mb.Box(0, new Vector3(0f, 1.2f, 0f), new Vector3(7f, 2.4f, 3.5f));              // building
            mb.Box(1, new Vector3(0f, 0.35f, 1.77f), new Vector3(7.02f, 0.3f, 0.05f));      // bottom stripe
            mb.Box(2, new Vector3(0f, 1.4f, 1.77f), new Vector3(5.2f, 0.9f, 0.05f));        // windows
            mb.Box(1, new Vector3(0f, 2.5f, 0f), new Vector3(7.4f, 0.25f, 3.9f));           // roof
            mb.Cylinder(0, new Vector3(-1.2f, 2.6f, 0.6f), 0.08f, 0.8f, 5);                 // sign posts
            mb.Cylinder(0, new Vector3(1.2f, 2.6f, 0.6f), 0.08f, 0.8f, 5);
            mb.Box(3, new Vector3(0f, 3.8f, 0.6f), new Vector3(3.6f, 1.1f, 0.2f));          // roof sign
            Mesh m = mb.Build("Diner");
            AddBuilding(m, new[] { teal, red, glass, yellow });
            AddBuilding(m, new[] { pink, white, glass, teal });
        }

        // Motel: long low row of rooms with coloured doors and a tall sign.
        {
            var mb = new LowPolyMeshBuilder(4);
            mb.Box(0, new Vector3(0f, 1.1f, -1f), new Vector3(9f, 2.2f, 3f));               // rooms
            mb.Box(1, new Vector3(0f, 2.3f, -0.6f), new Vector3(9.4f, 0.2f, 4f));           // roof / walkway cover
            for (int i = 0; i < 5; i++)
                mb.Box(2, new Vector3(-3.6f + i * 1.8f, 0.9f, 0.52f), new Vector3(0.7f, 1.6f, 0.05f)); // doors
            mb.Cylinder(1, new Vector3(5.6f, 0f, 1.5f), 0.15f, 4.5f, 6);                   // sign pole
            mb.Box(3, new Vector3(5.6f, 5.2f, 1.5f), new Vector3(2.4f, 1.5f, 0.25f));      // sign board
            mb.Box(1, new Vector3(5.6f, 5.2f, 1.5f), new Vector3(2.7f, 1.8f, 0.15f));      // sign frame
            Mesh m = mb.Build("Motel");
            AddBuilding(m, new[] { peach, white, teal, red });
            AddBuilding(m, new[] { white, red, blue, yellow });
        }

        // Little shop with a pointy roof and an awning.
        {
            var mb = new LowPolyMeshBuilder(3);
            mb.Box(0, new Vector3(0f, 1.2f, 0f), new Vector3(3.5f, 2.4f, 3.5f));
            mb.Cone(1, new Vector3(0f, 2.4f, 0f), 2.9f, 1.6f, 4);                         // pyramid roof
            mb.Box(2, new Vector3(0f, 2f, 2.1f), new Vector3(3.2f, 0.12f, 0.9f));          // awning
            mb.Box(2, new Vector3(0f, 0.9f, 1.77f), new Vector3(1f, 1.8f, 0.05f));         // door
            Mesh m = mb.Build("Shop");
            AddBuilding(m, new[] { yellow, red, teal });
            AddBuilding(m, new[] { blue, white, yellow });
            AddBuilding(m, new[] { pink, teal, white });
        }

        // Water tower on stilts.
        {
            var mb = new LowPolyMeshBuilder(2);
            foreach (float x in new[] { -1.2f, 1.2f })
                foreach (float z in new[] { -1.2f, 1.2f })
                    mb.Cylinder(0, new Vector3(x, 0f, z), 0.12f, 5f, 5);
            mb.Cylinder(1, new Vector3(0f, 5f, 0f), 1.8f, 2.4f, 10);
            mb.Cone(1, new Vector3(0f, 7.4f, 0f), 2f, 1f, 10);
            AddBuilding(mb.Build("WaterTower"), new[] { wood, metal });
        }
    }

    private void AddBuilding(Mesh mesh, Material[] mats)
    {
        buildings.Add(With(new Prop { mesh = mesh, materials = mats, minScale = 1f, maxScale = 1.15f, weight = 1f }, Facing.Road, 4f, 8f));
    }

    // ---------------------------------------------------------------- bright cartoon city theme

    private void UseCityColors()
    {
        grassColor = new Color(0.86f, 0.84f, 0.8f);     // light warm sidewalk
        skyColor = new Color(0.4f, 0.7f, 1f);
        horizonColor = new Color(0.82f, 0.9f, 1f);
        sunColor = new Color(1f, 0.97f, 0.9f);
        buildingChance = Mathf.Max(buildingChance, 0.9f);   // a city is full of buildings
        hillsPerSide = Mathf.Max(hillsPerSide, 2);          // more skyscrapers in the distance
    }

    private void BuildCity(System.Random rng)
    {
        // ----- palette -----
        Material[] walls =
        {
            Mat(new Color(1f, 0.6f, 0.55f)), Mat(new Color(0.55f, 0.8f, 1f)), Mat(new Color(1f, 0.85f, 0.45f)),
            Mat(new Color(0.65f, 0.9f, 0.6f)), Mat(new Color(0.8f, 0.65f, 1f)), Mat(new Color(1f, 0.72f, 0.45f)),
            Mat(new Color(0.95f, 0.93f, 0.88f)),
        };
        Material white = Mat(new Color(0.97f, 0.97f, 0.95f));
        Material glass = Mat(new Color(0.4f, 0.65f, 0.9f));
        Material darkGlass = Mat(new Color(0.25f, 0.45f, 0.7f));
        Material door = Mat(new Color(0.5f, 0.32f, 0.2f));
        Material[] awnings = { Mat(new Color(0.95f, 0.3f, 0.35f)), Mat(new Color(0.2f, 0.65f, 0.55f)), Mat(new Color(1f, 0.7f, 0.15f)), Mat(new Color(0.3f, 0.45f, 0.95f)) };
        Material fireRed = Mat(new Color(0.9f, 0.18f, 0.15f));
        Material garage = Mat(new Color(0.85f, 0.85f, 0.88f));
        Material sign = Mat(new Color(1f, 0.85f, 0.2f));
        Material metal = Mat(new Color(0.3f, 0.32f, 0.36f));
        Material lampLight = Mat(new Color(1f, 0.92f, 0.6f));
        Material planter = Mat(new Color(0.7f, 0.68f, 0.65f));
        Material leaves = Mat(new Color(0.35f, 0.75f, 0.3f));
        Material trunk = Mat(new Color(0.5f, 0.33f, 0.2f));
        Material wood = Mat(new Color(0.75f, 0.5f, 0.3f));
        Material postBlue = Mat(new Color(0.2f, 0.4f, 0.9f));
        Material red = Mat(new Color(1f, 0.25f, 0.2f)), amber = Mat(new Color(1f, 0.75f, 0.1f)), green = Mat(new Color(0.2f, 0.9f, 0.35f));

        // ----- apartment blocks (front = +Z faces the road) -----
        for (int v = 0; v < 4; v++)
        {
            int floors = 3 + v;                    // 3 to 6 floors
            float w = 6f, d = 5f, h = floors * 2.4f;
            var mb = new LowPolyMeshBuilder(4);
            mb.Box(0, new Vector3(0f, h * 0.5f, 0f), new Vector3(w, h, d));
            mb.Box(1, new Vector3(0f, h + 0.15f, 0f), new Vector3(w + 0.3f, 0.3f, d + 0.3f));       // roof trim
            mb.Box(1, new Vector3(1.5f, h + 0.8f, -0.8f), new Vector3(1.4f, 1.2f, 1.4f));            // rooftop box
            for (int f = 1; f < floors; f++)
                for (int c = -1; c <= 1; c++)
                {
                    mb.Box(2, new Vector3(c * 1.8f, f * 2.4f + 1.1f, d * 0.5f + 0.03f), new Vector3(1.1f, 1.3f, 0.06f));  // window
                    mb.Box(1, new Vector3(c * 1.8f, f * 2.4f + 0.42f, d * 0.5f + 0.1f), new Vector3(1.3f, 0.12f, 0.2f)); // sill
                }
            mb.Box(3, new Vector3(0f, 1.05f, d * 0.5f + 0.03f), new Vector3(1.3f, 2.1f, 0.06f));      // front door
            mb.Box(2, new Vector3(-1.9f, 1.2f, d * 0.5f + 0.03f), new Vector3(1.4f, 1.3f, 0.06f));    // ground floor windows
            mb.Box(2, new Vector3(1.9f, 1.2f, d * 0.5f + 0.03f), new Vector3(1.4f, 1.3f, 0.06f));
            Mesh m = mb.Build("Apartment");
            for (int i = 0; i < 3; i++) AddCityBuilding(m, new[] { walls[(v + i * 2) % walls.Length], white, glass, door });
        }

        // ----- shops with striped awnings -----
        foreach (Material awning in awnings)
        {
            var mb = new LowPolyMeshBuilder(4);
            float w = 6.5f, d = 4.5f, h = 4.6f;
            mb.Box(0, new Vector3(0f, h * 0.5f, 0f), new Vector3(w, h, d));
            mb.Box(1, new Vector3(0f, h + 0.15f, 0f), new Vector3(w + 0.3f, 0.3f, d + 0.3f));
            mb.Box(2, new Vector3(-1.4f, 1.3f, d * 0.5f + 0.03f), new Vector3(3f, 1.8f, 0.06f));     // big shop window
            mb.Box(1, new Vector3(1.9f, 1.1f, d * 0.5f + 0.03f), new Vector3(1.2f, 2.2f, 0.06f));    // door
            for (int i = 0; i < 6; i++)                                                              // striped awning
                mb.Box(i % 2 == 0 ? 3 : 1, new Vector3(-2.7f + i * 1.08f, 2.75f, d * 0.5f + 0.6f), new Vector3(1.08f, 0.2f, 1.2f));
            mb.Box(3, new Vector3(0f, 3.8f, d * 0.5f + 0.08f), new Vector3(4f, 0.8f, 0.15f));        // shop sign board
            mb.Box(2, new Vector3(0f, 3.8f, d * 0.5f + 0.17f), new Vector3(3.4f, 0.4f, 0.05f));      // sign "lettering" strip
            AddCityBuilding(mb.Build("Shop"), new[] { walls[rng.Next(walls.Length)], white, glass, awning });
        }

        // ----- fire station: red, two big garage doors, a small tower -----
        {
            var mb = new LowPolyMeshBuilder(5);
            float w = 9f, d = 6f, h = 5f;
            mb.Box(0, new Vector3(0f, h * 0.5f, 0f), new Vector3(w, h, d));
            mb.Box(1, new Vector3(0f, h + 0.2f, 0f), new Vector3(w + 0.4f, 0.4f, d + 0.4f));
            foreach (float x in new[] { -2.2f, 2.2f })
            {
                mb.Box(2, new Vector3(x, 1.7f, d * 0.5f + 0.03f), new Vector3(3.2f, 3.4f, 0.06f));        // garage door
                for (int i = 1; i < 5; i++)
                    mb.Box(1, new Vector3(x, i * 0.68f, d * 0.5f + 0.07f), new Vector3(3.2f, 0.06f, 0.04f)); // door panel lines
            }
            mb.Box(3, new Vector3(0f, 4.2f, d * 0.5f + 0.1f), new Vector3(5.5f, 0.9f, 0.15f));            // sign board
            mb.Box(0, new Vector3(-3.5f, h + 1.8f, -1.5f), new Vector3(2f, 3.6f, 2f));                    // tower
            mb.Box(1, new Vector3(-3.5f, h + 3.75f, -1.5f), new Vector3(2.4f, 0.3f, 2.4f));
            mb.Box(4, new Vector3(-3.5f, h + 2.4f, -0.48f), new Vector3(1f, 1f, 0.06f));                  // tower window
            Mesh m = mb.Build("FireStation");
            AddCityBuilding(m, new[] { fireRed, white, garage, sign, glass });
            AddCityBuilding(m, new[] { fireRed, white, garage, sign, glass });   // listed twice: shows up a bit more often
        }

        // ----- skyscrapers in the distance (glass bands all round) -----
        for (int v = 0; v < 4; v++)
        {
            var mb = new LowPolyMeshBuilder(2);
            float w = 6f + (float)rng.NextDouble() * 3f, h = 18f + v * 6f;
            mb.Box(0, new Vector3(0f, h * 0.5f, 0f), new Vector3(w, h, w));
            for (float y = 2f; y < h - 1f; y += 2.6f)
                mb.Box(1, new Vector3(0f, y, 0f), new Vector3(w + 0.06f, 1.1f, w + 0.06f));
            mb.Box(0, new Vector3(0f, h + 0.6f, 0f), new Vector3(w * 0.5f, 1.2f, w * 0.5f));
            Mesh m = mb.Build("Skyscraper");
            foreach (int c in new[] { 1, 4, 6 })
                hills.Add(new Prop { mesh = m, materials = new[] { walls[c], darkGlass }, minScale = 0.9f, maxScale = 1.2f, weight = 1f });
        }

        // ----- street details on the sidewalk -----
        {   // street lamp (arm reaches over towards the road)
            var mb = new LowPolyMeshBuilder(2);
            mb.Cylinder(0, Vector3.zero, 0.09f, 4.6f, 6);
            mb.Box(0, new Vector3(0f, 4.5f, 0.55f), new Vector3(0.1f, 0.1f, 1.1f));
            mb.Box(1, new Vector3(0f, 4.35f, 1.05f), new Vector3(0.45f, 0.2f, 0.55f));
            AddRoadside(mb.Build("StreetLamp"), new[] { metal, lampLight }, 2.5f, Facing.Road, 0.4f, 0.8f);
        }
        {   // fire hydrant
            var mb = new LowPolyMeshBuilder(1);
            mb.Cylinder(0, Vector3.zero, 0.16f, 0.6f, 8);
            mb.Blob(0, new Vector3(0f, 0.62f, 0f), new Vector3(0.17f, 0.12f, 0.17f), 0.02f, rng);
            mb.Box(0, new Vector3(0f, 0.4f, 0f), new Vector3(0.5f, 0.12f, 0.12f));
            mb.Box(0, new Vector3(0f, 0.05f, 0f), new Vector3(0.4f, 0.1f, 0.4f));
            AddRoadside(mb.Build("Hydrant"), new[] { fireRed }, 1.5f, Facing.Road, 0.3f, 1.2f, 1f, 1.2f);
        }
        {   // tree in a planter
            var mb = new LowPolyMeshBuilder(3);
            mb.Box(0, new Vector3(0f, 0.25f, 0f), new Vector3(1.1f, 0.5f, 1.1f));
            mb.Cylinder(1, new Vector3(0f, 0.5f, 0f), 0.13f, 1.4f, 6);
            mb.Blob(2, new Vector3(0f, 2.4f, 0f), new Vector3(1f, 0.95f, 1f), 0.15f, rng);
            AddRoadside(mb.Build("StreetTree"), new[] { planter, trunk, leaves }, 1.8f, Facing.Random, 1f, 2.2f);
        }
        {   // bench (faces the road)
            var mb = new LowPolyMeshBuilder(2);
            mb.Box(0, new Vector3(0f, 0.45f, 0f), new Vector3(1.6f, 0.1f, 0.5f));
            mb.Box(0, new Vector3(0f, 0.8f, -0.22f), new Vector3(1.6f, 0.4f, 0.08f));
            foreach (float x in new[] { -0.65f, 0.65f }) mb.Box(1, new Vector3(x, 0.22f, 0f), new Vector3(0.1f, 0.45f, 0.45f));
            AddRoadside(mb.Build("Bench"), new[] { wood, metal }, 0.8f, Facing.Road, 1.6f, 2.4f);
        }
        {   // traffic light, facing the oncoming car
            var mb = new LowPolyMeshBuilder(4);
            mb.Cylinder(0, Vector3.zero, 0.08f, 3f, 6);
            mb.Box(0, new Vector3(0f, 3.5f, 0f), new Vector3(0.45f, 1.2f, 0.35f));
            mb.Blob(1, new Vector3(0f, 3.88f, 0.18f), Vector3.one * 0.13f, 0.02f, rng);
            mb.Blob(2, new Vector3(0f, 3.5f, 0.18f), Vector3.one * 0.13f, 0.02f, rng);
            mb.Blob(3, new Vector3(0f, 3.12f, 0.18f), Vector3.one * 0.13f, 0.02f, rng);
            AddRoadside(mb.Build("TrafficLight"), new[] { metal, red, amber, green }, 0.5f, Facing.Traffic, 0.3f, 0.8f);
        }
        {   // bus stop shelter
            var mb = new LowPolyMeshBuilder(3);
            mb.Box(0, new Vector3(0f, 2.3f, 0f), new Vector3(2.6f, 0.12f, 1.3f));          // roof
            mb.Box(1, new Vector3(0f, 1.3f, -0.6f), new Vector3(2.4f, 1.8f, 0.05f));       // glass back
            foreach (float x in new[] { -1.2f, 1.2f }) mb.Box(0, new Vector3(x, 1.15f, -0.55f), new Vector3(0.08f, 2.3f, 0.08f));
            mb.Box(2, new Vector3(0f, 0.45f, -0.3f), new Vector3(1.8f, 0.08f, 0.4f));      // seat
            AddRoadside(mb.Build("BusStop"), new[] { awnings[3], glass, wood }, 0.4f, Facing.Road, 1.4f, 2f);
        }
        {   // post box
            var mb = new LowPolyMeshBuilder(1);
            mb.Box(0, new Vector3(0f, 0.55f, 0f), new Vector3(0.5f, 1.1f, 0.45f));
            mb.Cylinder(0, new Vector3(0f, 1.1f, 0f), 0.25f, 0.08f, 10);
            AddRoadside(mb.Build("PostBox"), new[] { postBlue }, 0.6f, Facing.Road, 0.6f, 1.6f);
        }
        {   // flower box
            var mb = new LowPolyMeshBuilder(2);
            mb.Box(0, new Vector3(0f, 0.2f, 0f), new Vector3(1.4f, 0.4f, 0.5f));
            for (int i = 0; i < 4; i++) mb.Blob(1, new Vector3(-0.5f + i * 0.33f, 0.5f, 0f), Vector3.one * 0.18f, 0.15f, rng);
            AddRoadside(mb.Build("FlowerBox"), new[] { planter, awnings[rng.Next(awnings.Length)] }, 0.7f, Facing.Road, 1.8f, 2.6f);
        }
    }

    /// <summary>City buildings sit right behind the sidewalk, fronts to the road.</summary>
    private void AddCityBuilding(Mesh mesh, Material[] mats)
    {
        buildings.Add(With(new Prop { mesh = mesh, materials = mats, minScale = 1f, maxScale = 1.1f, weight = 1f }, Facing.Road, 6f, 6.5f));
    }
}

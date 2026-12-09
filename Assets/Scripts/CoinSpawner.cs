using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Puts coins on the endless road and counts the ones the car collects.
///
/// Put it on the Road object (next to RoadSpawner) and drag your Coin prefab
/// into Coin Prefab. Every road piece gets its own coins, laid out in fun
/// patterns (straight lines or zig-zags across the lanes). When a piece is
/// reused at the front, its coins come back in a new pattern, so nothing new
/// is created while playing.
///
/// It also builds the coin counter in the top-left corner.
/// </summary>
[RequireComponent(typeof(RoadSpawner))]
public class CoinSpawner : MonoBehaviour
{
    [Header("Coin")]
    [SerializeField] private GameObject coinPrefab;
    [Tooltip("Size of the coin in the world (its widest side). 0 = keep the prefab's size.")]
    [SerializeField] private float coinSize = 0.8f;
    [Tooltip("How high the middle of the coin floats above the road.")]
    [SerializeField] private float hoverHeight = 0.8f;
    [SerializeField] private float bobHeight = 0.25f;
    [SerializeField] private float bobSpeed = 2.5f;
    [SerializeField] private float spinSpeed = 120f;

    [Header("Sound")]
    [Tooltip("Drag your coin collect sound here. Plays every time a coin is collected.")]
    [SerializeField] private AudioClip collectSound;
    [Range(0f, 1f)] [SerializeField] private float collectVolume = 0.8f;
    [Tooltip("Small random pitch change so quick coin rows don't sound robotic. 0 = always the same.")]
    [Range(0f, 0.3f)] [SerializeField] private float pitchVariation = 0.08f;

    [Header("Layout")]
    [Tooltip("Chance (0-1) that a road piece has coins on it.")]
    [Range(0f, 1f)] [SerializeField] private float chancePerPiece = 0.6f;
    [Tooltip("Distance between coins in a row.")]
    [SerializeField] private float spacing = 2.5f;
    [Tooltip("Extra space between the outer coins and the furthest the car can steer. Coins always stay where the car can reach them.")]
    [SerializeField] private float coinEdgeMargin = 0.2f;
    [Tooltip("How close (sideways and forwards) the car must get to collect a coin.")]
    [SerializeField] private float pickupRadius = 1.1f;

    /// <summary>Coins collected this run.</summary>
    public static int RunCoins { get; private set; }

    /// <summary>All coins ever collected (saved on the phone, for a shop later).</summary>
    public static int TotalCoins => PlayerPrefs.GetInt("TotalCoins", 0);

    private class Coin
    {
        public Transform root;    // moved / bobbed / spun
        public Renderer[] renderers;
        public float baseY, phase;
        public float lane;        // -1 = left edge the car can reach, 0 = middle, 1 = right edge
        public bool active;
        public int version;       // changes every time the coin is placed or collected
    }

    private RoadSpawner road;
    private Transform coinRoot;
    private readonly Dictionary<Transform, List<Coin>> coinsByPiece = new Dictionary<Transform, List<Coin>>();
    private readonly List<Coin> allCoins = new List<Coin>();
    private bool measured;
    private float roadCenterX, roadHalfWidth, surfaceOffset;
    private bool lanesReady;
    private float laneCenterX, laneHalfWidth;   // where the car's middle can actually go
    private Vector3 prefabScale = Vector3.one;

    private AudioSource audioSource;

    // counter UI
    private Text counterText;
    private RectTransform counterPill;

    private void Awake()
    {
        RunCoins = 0;
        road = GetComponent<RoadSpawner>();
        road.SegmentPlaced += OnSegmentPlaced;
        coinRoot = new GameObject("Coins").transform;

        if (coinPrefab == null) Debug.LogError("CoinSpawner: drag your Coin prefab into Coin Prefab.", this);
        BuildCounter();

        // 2D sound, so it's equally loud wherever the coin was.
        audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        audioSource.spatialBlend = 0f;
    }

    private void OnDestroy()
    {
        if (road != null) road.SegmentPlaced -= OnSegmentPlaced;
        PlayerPrefs.Save();
    }

    // ================================================================= placing coins

    private void OnSegmentPlaced(Transform segment)
    {
        if (coinPrefab == null) return;

        Bounds b = MeasureSegment(segment);
        if (!measured)
        {
            // Use the same road surface the car drives on (not the barriers or kerbs).
            Collider surfaceCol;
            surfaceOffset = FindSurface(segment, b, out surfaceCol) - b.center.y;
            Bounds rb = surfaceCol != null ? surfaceCol.bounds : b;
            roadCenterX = rb.center.x;
            roadHalfWidth = rb.extents.x;
            laneCenterX = roadCenterX;
            laneHalfWidth = Mathf.Max(0f, roadHalfWidth - 1.5f);   // safe guess until the car is measured
            measured = true;
        }

        float length = Mathf.Max(1f, road.SegmentLength);
        int perPiece = Mathf.Max(1, Mathf.FloorToInt(length / spacing));

        if (!coinsByPiece.TryGetValue(segment, out List<Coin> coins))
        {
            coins = new List<Coin>();
            for (int i = 0; i < perPiece; i++) coins.Add(MakeCoin());
            coinsByPiece[segment] = coins;
        }

        // Pick a pattern for this piece.
        bool hasCoins = Random.value < chancePerPiece && !IsNearCarStart(b);
        float surface = b.center.y + surfaceOffset;
        float startLane = Random.Range(-1, 2);                 // -1 left, 0 middle, 1 right
        float endLane = Random.value < 0.35f ? Random.Range(-1, 2) : startLane;   // sometimes zig-zag across

        for (int i = 0; i < coins.Count; i++)
        {
            Coin c = coins[i];
            c.version++;
            c.active = hasCoins;
            c.root.gameObject.SetActive(hasCoins);
            if (!hasCoins) continue;
            SetVisible(c, true);

            float t = coins.Count > 1 ? i / (coins.Count - 1f) : 0f;
            c.lane = Mathf.Lerp(startLane, endLane, Mathf.SmoothStep(0f, 1f, t));
            float z = b.min.z + spacing * 0.5f + i * spacing;

            c.baseY = surface + hoverHeight;
            c.phase = z * 0.7f;                               // neighbours bob in a wave
            c.root.position = new Vector3(LaneX(c.lane), c.baseY, z);
            c.root.localScale = Vector3.one;
        }
    }

    private Coin MakeCoin()
    {
        // A wrapper spins around world-up, so it works whatever way the model was made.
        var root = new GameObject("Coin").transform;
        root.SetParent(coinRoot, false);
        GameObject model = Instantiate(coinPrefab, root);
        model.transform.localPosition = Vector3.zero;

        // Coins must not block the car's "find the road" check.
        foreach (Collider col in model.GetComponentsInChildren<Collider>(true)) col.enabled = false;
        foreach (Rigidbody rb in model.GetComponentsInChildren<Rigidbody>(true)) rb.isKinematic = true;
        // Small spinning coins don't need shadows (saves a lot on phones).
        foreach (Renderer r in model.GetComponentsInChildren<Renderer>(true))
        {
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        // Size it and centre it on the wrapper.
        Bounds mb = RendererBounds(model);
        float widest = Mathf.Max(mb.size.x, Mathf.Max(mb.size.y, mb.size.z));
        if (coinSize > 0f && widest > 0.001f) model.transform.localScale *= coinSize / widest;
        mb = RendererBounds(model);
        model.transform.position += root.position - mb.center;

        // An Animator/Animation on the coin model could fight the collect effect.
        foreach (Animator a in model.GetComponentsInChildren<Animator>(true)) a.enabled = false;
        foreach (Animation a in model.GetComponentsInChildren<Animation>(true)) a.enabled = false;

        var coin = new Coin { root = root, renderers = model.GetComponentsInChildren<Renderer>(true) };
        allCoins.Add(coin);
        return coin;
    }

    private static bool IsNearCarStart(Bounds piece)
    {
        CarAutoDrive car = VehicleSpawner.CurrentCar;
        return car != null && Time.timeSinceLevelLoad < 0.5f && piece.Contains(new Vector3(piece.center.x, piece.center.y, car.transform.position.z));
    }

    // ================================================================= animate + collect

    private void Update()
    {
        CarAutoDrive car = VehicleSpawner.CurrentCar;
        Vector3 carPos = car != null ? CarCenter(car) : new Vector3(float.MaxValue, 0f, float.MaxValue);
        if (car != null && measured && !lanesReady) MeasureLanes(car);
        float time = Time.time;

        foreach (Coin c in allCoins)
        {
            if (!c.active) continue;

            Vector3 p = c.root.position;
            p.x = LaneX(c.lane);
            p.y = c.baseY + Mathf.Sin(time * bobSpeed + c.phase) * bobHeight;
            c.root.position = p;
            c.root.Rotate(0f, spinSpeed * Time.deltaTime, 0f, Space.World);

            if (Mathf.Abs(p.z - carPos.z) < pickupRadius && Mathf.Abs(p.x - carPos.x) < pickupRadius)
                Collect(c);
        }
    }

    private float LaneX(float lane) => laneCenterX + lane * laneHalfWidth;

    /// <summary>
    /// Works out how far left and right the car's middle can actually go (same rule
    /// as CarAutoDrive), so coins are never put on the barriers out of reach.
    /// </summary>
    private void MeasureLanes(CarAutoDrive car)
    {
        lanesReady = true;
        Bounds size = new Bounds(car.transform.position, Vector3.zero);
        bool found = false;
        foreach (Collider col in car.GetComponentsInChildren<Collider>())
        {
            if (!found) { size = col.bounds; found = true; } else size.Encapsulate(col.bounds);
        }
        if (!found) size = RendererBounds(car.gameObject);

        const float carRoadEdgeMargin = 0.3f;              // CarAutoDrive's Road Edge Margin
        float pivotLimit = Mathf.Max(0f, roadHalfWidth - size.extents.x - carRoadEdgeMargin);
        float centreOffset = CarCenter(car).x - car.transform.position.x;   // model's middle vs its pivot

        laneCenterX = roadCenterX + centreOffset;
        laneHalfWidth = Mathf.Max(0f, pivotLimit - coinEdgeMargin);
    }

    private static void SetVisible(Coin c, bool visible)
    {
        foreach (Renderer r in c.renderers) if (r != null) r.enabled = visible;
    }

    private CarAutoDrive measuredCar;
    private Vector3 carCenterLocal;

    /// <summary>Middle of the car's body (models often have their pivot off-centre).</summary>
    private Vector3 CarCenter(CarAutoDrive car)
    {
        if (car != measuredCar)
        {
            measuredCar = car;
            Bounds b = RendererBounds(car.gameObject);
            carCenterLocal = car.transform.InverseTransformPoint(b.center);
        }
        return car.transform.TransformPoint(carCenterLocal);
    }

    private void Collect(Coin c)
    {
        c.active = false;
        c.version++;
        RunCoins++;
        PlayerPrefs.SetInt("TotalCoins", TotalCoins + 1);
        UpdateCounter();
        PlayCollectSound();
        StartCoroutine(CollectEffect(c));
    }

    private void PlayCollectSound()
    {
        if (collectSound == null || audioSource == null) return;
        audioSource.pitch = 1f + Random.Range(-pitchVariation, pitchVariation);
        audioSource.PlayOneShot(collectSound, collectVolume);
    }

    /// <summary>The coin zips up, spins fast and shrinks away.</summary>
    private IEnumerator CollectEffect(Coin c)
    {
        int version = c.version;
        Vector3 start = c.root.position;
        for (float t = 0f; t < 0.25f; t += Time.deltaTime)
        {
            if (c.version != version) yield break;         // the coin was reused meanwhile
            float k = t / 0.25f;
            c.root.position = start + Vector3.up * (k * 1.5f);
            c.root.Rotate(0f, 900f * Time.deltaTime, 0f, Space.World);
            c.root.localScale = Vector3.one * (1f + k * 0.3f) * (1f - k * k);
            yield return null;
        }
        if (c.version != version) yield break;
        // Make sure it's really gone.
        SetVisible(c, false);
        c.root.gameObject.SetActive(false);
        c.root.localScale = Vector3.one;
    }

    // ================================================================= counter UI (top-left)

    private void BuildCounter()
    {
        var canvasGO = new GameObject("CoinCounterUI", typeof(Canvas), typeof(CanvasScaler));
        var canvas = canvasGO.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 5;                       // under the pause menu
        var scaler = canvasGO.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1080f, 1920f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

        RectTransform safe = NewRect("SafeArea", canvasGO.transform);
        safe.anchorMin = Vector2.zero; safe.anchorMax = Vector2.one; safe.offsetMin = safe.offsetMax = Vector2.zero;
        safe.gameObject.AddComponent<MenuSafeArea>();

        Sprite pillSprite = MakeRoundedSprite(128, 64);
        Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        var outline = new Color(0.12f, 0.2f, 0.45f);

        // White pill with a shadow, same as the home screen.
        counterPill = NewRect("CoinPill", safe);
        Place(counterPill, new Vector2(0f, 1f), new Vector2(200f, -110f), new Vector2(300f, 130f));
        var pill = counterPill.gameObject.AddComponent<Image>();
        pill.sprite = pillSprite; pill.type = Image.Type.Sliced; pill.color = new Color(1f, 1f, 1f, 0.92f);
        pill.raycastTarget = false;
        var sh = counterPill.gameObject.AddComponent<Shadow>();
        sh.effectColor = new Color(0f, 0f, 0f, 0.3f); sh.effectDistance = new Vector2(0f, -12f);

        // Coin icon: gold circle with a darker rim.
        RectTransform rim = NewRect("CoinIcon", counterPill);
        Place(rim, new Vector2(0f, 0.5f), new Vector2(70f, 0f), new Vector2(96f, 96f));
        var rimImg = rim.gameObject.AddComponent<Image>();
        rimImg.sprite = pillSprite; rimImg.color = new Color(0.95f, 0.6f, 0.05f); rimImg.raycastTarget = false;
        RectTransform face = NewRect("Face", rim);
        Place(face, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(72f, 72f));
        var faceImg = face.gameObject.AddComponent<Image>();
        faceImg.sprite = pillSprite; faceImg.color = new Color(1f, 0.85f, 0.2f); faceImg.raycastTarget = false;

        RectTransform textRT = NewRect("Count", counterPill);
        textRT.anchorMin = new Vector2(0f, 0f); textRT.anchorMax = new Vector2(1f, 1f);
        textRT.offsetMin = new Vector2(125f, 0f); textRT.offsetMax = new Vector2(-20f, 0f);
        counterText = textRT.gameObject.AddComponent<Text>();
        counterText.font = font; counterText.fontSize = 80; counterText.fontStyle = FontStyle.Bold;
        counterText.color = outline; counterText.alignment = TextAnchor.MiddleLeft;
        counterText.horizontalOverflow = HorizontalWrapMode.Overflow;
        counterText.raycastTarget = false;

        UpdateCounter();
    }

    private void UpdateCounter()
    {
        if (counterText == null) return;
        counterText.text = RunCoins.ToString();

        // Grow the pill for big numbers, and give it a little bounce.
        float width = 220f + counterText.preferredWidth;
        counterPill.sizeDelta = new Vector2(Mathf.Max(300f, width), 130f);
        counterPill.anchoredPosition = new Vector2(30f + counterPill.sizeDelta.x * 0.5f, -110f);
        if (RunCoins > 0) StartCoroutine(Bump(counterPill));
    }

    private static IEnumerator Bump(Transform t)
    {
        for (float e = 0f; e < 0.2f; e += Time.unscaledDeltaTime)
        {
            float s = 1f + Mathf.Sin(e / 0.2f * Mathf.PI) * 0.15f;
            t.localScale = new Vector3(s, s, 1f);
            yield return null;
        }
        t.localScale = Vector3.one;
    }

    // ================================================================= helpers

    private static Bounds MeasureSegment(Transform segment)
    {
        Renderer[] rs = segment.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return new Bounds(segment.position, new Vector3(8f, 0.2f, 10f));
        Bounds b = rs[0].bounds;
        foreach (Renderer r in rs) b.Encapsulate(r.bounds);
        return b;
    }

    private static float FindSurface(Transform segment, Bounds b, out Collider surface)
    {
        Vector3 from = new Vector3(b.center.x, b.max.y + 2f, b.center.z);
        float best = float.MinValue;
        surface = null;
        foreach (RaycastHit hit in Physics.RaycastAll(from, Vector3.down, b.size.y + 5f, ~0, QueryTriggerInteraction.Ignore))
            if (hit.collider.transform.IsChildOf(segment) && hit.point.y > best) { best = hit.point.y; surface = hit.collider; }
        return best > float.MinValue ? best : b.max.y;
    }

    private static Bounds RendererBounds(GameObject go)
    {
        Renderer[] rs = go.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.one);
        Bounds b = rs[0].bounds;
        foreach (Renderer r in rs) b.Encapsulate(r.bounds);
        return b;
    }

    private static RectTransform NewRect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    private static void Place(RectTransform rt, Vector2 anchor, Vector2 position, Vector2 size)
    {
        rt.anchorMin = anchor; rt.anchorMax = anchor; rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = position; rt.sizeDelta = size;
    }

    private static Sprite MakeRoundedSprite(int size, int radius)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float cx = Mathf.Clamp(x + 0.5f, radius, size - radius);
                float cy = Mathf.Clamp(y + 0.5f, radius, size - radius);
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(cx, cy));
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(radius - d + 0.5f)));
            }
        tex.Apply();
        var border = new Vector4(radius, radius, radius, radius);
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, border);
    }
}

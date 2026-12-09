using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// The home screen, built entirely in code (no UI to assemble by hand).
///
/// 1. Title screen: game name, a bouncing PLAY button, and the car spinning on a stand.
/// 2. Press PLAY: vehicle select. Arrows browse the cars, GO! starts the game.
///
/// Setup: in the Home scene, create an empty object, add this script, and drag
/// your vehicle prefabs into Vehicles. Press Play.
/// </summary>
public class HomeMenu : MonoBehaviour
{
    [Header("Game")]
    [SerializeField] private string gameTitle = "Car Racer";
    [SerializeField] private string subtitle = "Ready, set, drive!";
    [Tooltip("Name of the scene to load after picking a car.")]
    [SerializeField] private string gameScene = "Game";

    [Header("Vehicles")]
    [Tooltip("The same vehicle prefabs as on the VehicleSpawner (order doesn't matter).")]
    [SerializeField] private GameObject[] vehicles;
    [Tooltip("Optional nicer names to show, in the same order. Leave empty to use the prefab names.")]
    [SerializeField] private string[] displayNames;
    [Tooltip("How fast the car spins on its stand (degrees per second).")]
    [SerializeField] private float spinSpeed = 35f;

    [Header("Colours")]
    [SerializeField] private Color backgroundColor = new Color(0.45f, 0.78f, 1f);
    [SerializeField] private Color titleColor = new Color(1f, 0.82f, 0.15f);
    [SerializeField] private Color outlineColor = new Color(0.12f, 0.2f, 0.45f);
    [SerializeField] private Color playColor = new Color(1f, 0.78f, 0.1f);
    [SerializeField] private Color goColor = new Color(0.35f, 0.85f, 0.35f);
    [SerializeField] private Color arrowColor = new Color(1f, 0.45f, 0.55f);
    [SerializeField] private Color standColor = new Color(1f, 1f, 1f);

    private const float DesignAspect = 9f / 16f;   // the screen shape the layout was designed for
    private Camera cam;
    private Vector3 camLookAt, camDesignPosition;
    private float lastAspect;

    private Font font;
    private Sprite rounded, circle;
    private CanvasGroup titleScreen, selectScreen;
    private Text carNameLabel;
    private Transform turntable;
    private GameObject[] previews;
    private int current;
    private bool loading;

    // ================================================================= startup

    private void Awake()
    {
        font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        rounded = MakeRoundedSprite(128, 48);
        circle = MakeRoundedSprite(128, 64);

        BuildStage();
        BuildUI();

        if (vehicles != null && vehicles.Length > 0)
        {
            current = Mathf.Clamp(VehicleSpawner.LoadChoice(), 0, vehicles.Length - 1);
            string saved = VehicleSpawner.LoadChoiceName();
            for (int i = 0; i < vehicles.Length; i++)
                if (vehicles[i] != null && vehicles[i].name == saved) current = i;
            ShowCar(current);
        }
        else
        {
            Debug.LogWarning("HomeMenu: drag your vehicle prefabs into the Vehicles list.", this);
        }

        SetScreen(titleScreen, true, instant: true);
        SetScreen(selectScreen, false, instant: true);
    }

    private void Update()
    {
        if (turntable != null) turntable.Rotate(0f, spinSpeed * Time.deltaTime, 0f, Space.World);
        if (cam != null && !Mathf.Approximately(cam.aspect, lastAspect)) FitCamera();
    }

    /// <summary>
    /// On screens narrower than 9:16 (tall phones) the camera steps back so the car
    /// doesn't get cut off. On 9:16 and wider (most phones, tablets) it looks exactly as designed.
    /// </summary>
    private void FitCamera()
    {
        lastAspect = cam.aspect;
        float stepBack = Mathf.Max(1f, DesignAspect / cam.aspect);
        cam.transform.position = camLookAt + (camDesignPosition - camLookAt) * stepBack;
        cam.transform.LookAt(camLookAt);
    }

    // ================================================================= buttons

    private void OnPlay()
    {
        StartCoroutine(SwapScreens(titleScreen, selectScreen));
    }

    private void OnBack()
    {
        StartCoroutine(SwapScreens(selectScreen, titleScreen));
    }

    private void OnArrow(int step)
    {
        if (vehicles == null || vehicles.Length == 0) return;
        current = (current + step + vehicles.Length) % vehicles.Length;
        ShowCar(current);
    }

    private void OnGo()
    {
        if (loading || vehicles == null || vehicles.Length == 0) return;

        if (!Application.CanStreamedLevelBeLoaded(gameScene))
        {
            Debug.LogError($"HomeMenu: the scene \"{gameScene}\" isn't in the build. Use Tools > Car Racer > Add Scenes To Build.", this);
            return;
        }

        loading = true;
        VehicleSpawner.SaveChoice(current, vehicles[current].name);
        StartCoroutine(FadeOutAndLoad());
    }

    private IEnumerator FadeOutAndLoad()
    {
        yield return Fade(selectScreen, 1f, 0f, 0.2f);
        SceneManager.LoadScene(gameScene);
    }

    // ================================================================= 3D stage (car on a spinning stand)

    private void BuildStage()
    {
        cam = Camera.main;
        if (cam == null) cam = new GameObject("Main Camera", typeof(Camera)).GetComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = backgroundColor;
        cam.fieldOfView = 40f;
        camDesignPosition = new Vector3(0f, 2.8f, -9f);
        camLookAt = new Vector3(0f, 0.7f, 0f);
        FitCamera();

        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.75f, 0.85f, 1f);
        RenderSettings.ambientEquatorColor = new Color(0.8f, 0.85f, 0.9f);
        RenderSettings.ambientGroundColor = new Color(0.5f, 0.55f, 0.6f);
        RenderSettings.fog = false;

        // A round, chunky stand: white top with a coloured rim.
        var mb = new LowPolyMeshBuilder(2);
        mb.Cylinder(1, new Vector3(0f, -0.35f, 0f), 1.75f, 0.25f, 28);
        mb.Cylinder(0, new Vector3(0f, -0.12f, 0f), 1.6f, 0.12f, 28);
        var stand = new GameObject("Stand");
        stand.AddComponent<MeshFilter>().sharedMesh = mb.Build("Stand");
        stand.AddComponent<MeshRenderer>().sharedMaterials = new[] { Mat(standColor), Mat(arrowColor) };

        turntable = new GameObject("Turntable").transform;
        turntable.position = Vector3.zero;

        // A few soft clouds floating behind.
        var rng = new System.Random(7);
        Material cloud = Mat(Color.white);
        for (int i = 0; i < 4; i++)
        {
            var c = new LowPolyMeshBuilder(1);
            for (int p = 0; p < 4; p++)
            {
                float s = 0.8f + (float)rng.NextDouble() * 0.6f;
                c.Blob(0, new Vector3(p * 1.1f - 1.6f, (float)rng.NextDouble() * 0.4f, 0f), new Vector3(s, s * 0.75f, s), 0.12f, rng);
            }
            var go = new GameObject("Cloud");
            go.AddComponent<MeshFilter>().sharedMesh = c.Build("Cloud");
            go.AddComponent<MeshRenderer>().sharedMaterial = cloud;
            go.transform.position = new Vector3(i % 2 == 0 ? -4.5f : 4.5f, 4.5f + i * 1.6f, 12f + i * 2f);
            go.AddComponent<MenuFloat>();
        }

        // Build one preview per vehicle (hidden until chosen).
        int count = vehicles != null ? vehicles.Length : 0;
        previews = new GameObject[count];
        for (int i = 0; i < count; i++)
            if (vehicles[i] != null) previews[i] = MakePreview(vehicles[i]);
    }

    /// <summary>A display-only copy of the vehicle: no driving scripts, sized to fit the stand.</summary>
    private GameObject MakePreview(GameObject prefab)
    {
        var holder = new GameObject("Preview_" + prefab.name);
        holder.SetActive(false);                       // stops the car's scripts from starting
        holder.transform.SetParent(turntable, false);

        GameObject car = Instantiate(prefab, holder.transform);
        car.transform.localPosition = Vector3.zero;

        // Remove gameplay scripts (driving, steering, wheels, theme). Dependent ones first.
        foreach (MonoBehaviour mb in car.GetComponentsInChildren<MonoBehaviour>(true))
            if (!(mb is CarAutoDrive) && !(mb is SirenFlasher)) DestroyImmediate(mb);   // keep sirens flashing on the menu
        foreach (CarAutoDrive d in car.GetComponentsInChildren<CarAutoDrive>(true)) DestroyImmediate(d);
        foreach (Rigidbody rb in car.GetComponentsInChildren<Rigidbody>(true)) rb.isKinematic = true;

        holder.SetActive(true);

        // Scale to fit the stand, then sit it in the middle, on top.
        Bounds b = RendererBounds(holder);
        float size = Mathf.Max(b.size.x, b.size.z);
        if (size > 0.01f) holder.transform.localScale = Vector3.one * (2.8f / size);
        b = RendererBounds(holder);
        Vector3 target = turntable.position;
        holder.transform.position += new Vector3(target.x - b.center.x, target.y - b.min.y, target.z - b.center.z);

        holder.SetActive(false);
        return holder;
    }

    private void ShowCar(int index)
    {
        for (int i = 0; i < previews.Length; i++)
            if (previews[i] != null) previews[i].SetActive(i == index);

        if (carNameLabel != null) carNameLabel.text = NiceName(index);
    }

    private string NiceName(int index)
    {
        if (displayNames != null && index < displayNames.Length && !string.IsNullOrEmpty(displayNames[index]))
            return displayNames[index];
        string n = vehicles[index] != null ? vehicles[index].name : "?";
        return n.Length > 0 ? char.ToUpper(n[0]) + n.Substring(1) : n;
    }

    // ================================================================= UI

    private void BuildUI()
    {
        if (FindFirstObjectByType<EventSystem>() == null)
        {
            var es = new GameObject("EventSystem", typeof(EventSystem));
            es.AddComponent<InputSystemUIInputModule>();   // works with the new Input System (touch + mouse)
        }

        var canvasGO = new GameObject("HomeUI", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        var canvas = canvasGO.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        var scaler = canvasGO.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1080f, 1920f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;   // the whole 1080x1920 layout always fits, on tall phones and wide tablets

        // Keep everything inside the phone's safe area (notches, rounded corners).
        RectTransform safe = NewRect("SafeArea", canvasGO.transform);
        Stretch(safe);
        safe.gameObject.AddComponent<MenuSafeArea>();

        // ---------- title screen ----------
        titleScreen = NewScreen("TitleScreen", safe);
        Text title = Label(titleScreen.transform, gameTitle, 170, titleColor, TextAnchor.MiddleCenter);
        Place(title.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -280f), new Vector2(1040f, 300f));
        Outlined(title, 8f);
        title.gameObject.AddComponent<MenuWobble>();

        Text sub = Label(titleScreen.transform, subtitle, 60, Color.white, TextAnchor.MiddleCenter);
        Place(sub.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -470f), new Vector2(1000f, 100f));
        Outlined(sub, 4f);

        Button play = BigButton(titleScreen.transform, "PLAY", playColor, outlineColor, rounded, 120);
        Place((RectTransform)play.transform, new Vector2(0.5f, 0f), new Vector2(0f, 360f), new Vector2(640f, 240f));
        play.gameObject.AddComponent<MenuPulse>();
        play.onClick.AddListener(OnPlay);

        // ---------- vehicle select ----------
        selectScreen = NewScreen("SelectScreen", safe);
        Text header = Label(selectScreen.transform, "Choose your ride!", 110, titleColor, TextAnchor.MiddleCenter);
        Place(header.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -300f), new Vector2(1040f, 200f));
        Outlined(header, 7f);

        // Car name in a pill under the car.
        Image pill = NewImage("NamePill", selectScreen.transform, rounded, new Color(1f, 1f, 1f, 0.9f));
        Place(pill.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 640f), new Vector2(700f, 150f));
        carNameLabel = Label(pill.transform, "", 80, outlineColor, TextAnchor.MiddleCenter);
        Stretch(carNameLabel.rectTransform);

        Button left = BigButton(selectScreen.transform, "<", arrowColor, outlineColor, circle, 120);
        Place((RectTransform)left.transform, new Vector2(0f, 0.5f), new Vector2(140f, -40f), new Vector2(190f, 190f));
        left.onClick.AddListener(() => OnArrow(-1));

        Button right = BigButton(selectScreen.transform, ">", arrowColor, outlineColor, circle, 120);
        Place((RectTransform)right.transform, new Vector2(1f, 0.5f), new Vector2(-140f, -40f), new Vector2(190f, 190f));
        right.onClick.AddListener(() => OnArrow(1));

        Button go = BigButton(selectScreen.transform, "GO!", goColor, outlineColor, rounded, 120);
        Place((RectTransform)go.transform, new Vector2(0.5f, 0f), new Vector2(0f, 360f), new Vector2(640f, 240f));
        go.gameObject.AddComponent<MenuPulse>();
        go.onClick.AddListener(OnGo);

        Button back = BigButton(selectScreen.transform, "BACK", Color.white, outlineColor, rounded, 55);
        Place((RectTransform)back.transform, new Vector2(0f, 1f), new Vector2(150f, -110f), new Vector2(240f, 120f));
        back.onClick.AddListener(OnBack);
    }

    // ---------- screen switching ----------

    private IEnumerator SwapScreens(CanvasGroup from, CanvasGroup to)
    {
        SetScreen(from, false, instant: false);
        yield return Fade(from, 1f, 0f, 0.18f);
        SetScreen(to, true, instant: false);
        yield return Fade(to, 0f, 1f, 0.18f);
    }

    private static void SetScreen(CanvasGroup g, bool on, bool instant)
    {
        g.interactable = on;
        g.blocksRaycasts = on;
        if (instant) g.alpha = on ? 1f : 0f;
    }

    private static IEnumerator Fade(CanvasGroup g, float from, float to, float time)
    {
        for (float t = 0f; t < time; t += Time.unscaledDeltaTime)
        {
            g.alpha = Mathf.Lerp(from, to, t / time);
            yield return null;
        }
        g.alpha = to;
    }

    // ---------- UI building helpers ----------

    private CanvasGroup NewScreen(string name, Transform parent)
    {
        RectTransform rt = NewRect(name, parent);
        Stretch(rt);
        return rt.gameObject.AddComponent<CanvasGroup>();
    }

    private Button BigButton(Transform parent, string text, Color color, Color textColor, Sprite sprite, int fontSize)
    {
        Image img = NewImage(text + "Button", parent, sprite, color);
        var shadow = img.gameObject.AddComponent<Shadow>();          // chunky "3D" bottom edge
        shadow.effectColor = new Color(0f, 0f, 0f, 0.3f);
        shadow.effectDistance = new Vector2(0f, -14f);

        var button = img.gameObject.AddComponent<Button>();
        ColorBlock colors = button.colors;
        colors.highlightedColor = new Color(1f, 1f, 1f, 1f);
        colors.pressedColor = new Color(0.85f, 0.85f, 0.85f, 1f);
        button.colors = colors;
        img.gameObject.AddComponent<MenuPressBounce>();

        Text label = Label(img.transform, text, fontSize, textColor, TextAnchor.MiddleCenter);
        Stretch(label.rectTransform);
        return button;
    }

    private Image NewImage(string name, Transform parent, Sprite sprite, Color color)
    {
        RectTransform rt = NewRect(name, parent);
        var img = rt.gameObject.AddComponent<Image>();
        img.sprite = sprite;
        img.color = color;
        img.type = sprite == rounded ? Image.Type.Sliced : Image.Type.Simple;
        return img;
    }

    private Text Label(Transform parent, string text, int size, Color color, TextAnchor anchor)
    {
        RectTransform rt = NewRect("Text", parent);
        var t = rt.gameObject.AddComponent<Text>();
        t.font = font;
        t.text = text;
        t.fontSize = size;
        t.fontStyle = FontStyle.Bold;
        t.color = color;
        t.alignment = anchor;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.raycastTarget = false;
        return t;
    }

    private void Outlined(Text t, float thickness)
    {
        var o = t.gameObject.AddComponent<Outline>();
        o.effectColor = outlineColor;
        o.effectDistance = new Vector2(thickness, -thickness);
        var s = t.gameObject.AddComponent<Shadow>();
        s.effectColor = new Color(0f, 0f, 0f, 0.25f);
        s.effectDistance = new Vector2(0f, -thickness * 2f);
    }

    private static RectTransform NewRect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    private static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }

    private static void Place(RectTransform rt, Vector2 anchor, Vector2 position, Vector2 size)
    {
        rt.anchorMin = anchor;
        rt.anchorMax = anchor;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = position;
        rt.sizeDelta = size;
    }

    /// <summary>A white rounded-rectangle sprite made in code (9-sliced so it stretches nicely).</summary>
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

    private static Bounds RendererBounds(GameObject go)
    {
        Renderer[] rs = go.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.zero);
        Bounds b = rs[0].bounds;
        foreach (Renderer r in rs) b.Encapsulate(r.bounds);
        return b;
    }

    private static Material Mat(Color c)
    {
        var m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        m.SetColor("_BaseColor", c);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.15f);
        return m;
    }
}

// ===================================================================== small UI effects

/// <summary>Gently grows and shrinks, to invite a tap.</summary>
public class MenuPulse : MonoBehaviour
{
    private void Update()
    {
        float s = 1f + Mathf.Sin(Time.unscaledTime * 3f) * 0.04f;
        transform.localScale = new Vector3(s, s, 1f);
    }
}

/// <summary>Slow playful tilt for the title.</summary>
public class MenuWobble : MonoBehaviour
{
    private void Update()
    {
        transform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(Time.unscaledTime * 1.5f) * 3f);
    }
}

/// <summary>Squashes a button a little while it's pressed.</summary>
public class MenuPressBounce : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
{
    private bool pressed;
    private MenuPulse pulse;

    public void OnPointerDown(PointerEventData e) { pressed = true; }
    public void OnPointerUp(PointerEventData e) { pressed = false; }

    private void LateUpdate()
    {
        if (pulse == null) pulse = GetComponent<MenuPulse>();
        float squash = pressed ? 0.92f : 1f;
        if (pulse != null) transform.localScale = Vector3.Scale(transform.localScale, new Vector3(squash, squash, 1f)); // MenuPulse resets scale each frame
        else transform.localScale = new Vector3(squash, squash, 1f);
    }
}

/// <summary>Drifts slowly up and down (for background clouds).</summary>
public class MenuFloat : MonoBehaviour
{
    private Vector3 start;
    private float offset;

    private void Start()
    {
        start = transform.position;
        offset = Random.value * 10f;
    }

    private void Update()
    {
        transform.position = start + new Vector3(Mathf.Sin(Time.time * 0.3f + offset) * 0.6f, Mathf.Sin(Time.time * 0.5f + offset) * 0.25f, 0f);
    }
}

/// <summary>Fits its RectTransform to the screen's safe area (avoids notches).</summary>
public class MenuSafeArea : MonoBehaviour
{
    private Rect last;

    private void Update()
    {
        Rect area = Screen.safeArea;
        if (area == last || Screen.width == 0 || Screen.height == 0) return;
        last = area;

        var rt = (RectTransform)transform;
        rt.anchorMin = new Vector2(area.xMin / Screen.width, area.yMin / Screen.height);
        rt.anchorMax = new Vector2(area.xMax / Screen.width, area.yMax / Screen.height);
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }
}

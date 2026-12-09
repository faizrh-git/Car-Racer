using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Pause button (top-right) and pause menu for the Game scene, built in code
/// in the same style as the home screen.
///
/// Pause: the game freezes. RESUME carries on, QUIT goes back to the home screen.
/// The phone's Back button (or Esc in the Editor) also pauses / resumes, and the
/// game pauses by itself if the player leaves the app.
///
/// Setup: in the Game scene, create an empty object, add this script. That's it.
/// </summary>
public class PauseMenu : MonoBehaviour
{
    [SerializeField] private string homeScene = "Home";

    [Header("Colours (same as the home screen)")]
    [SerializeField] private Color titleColor = new Color(1f, 0.82f, 0.15f);
    [SerializeField] private Color outlineColor = new Color(0.12f, 0.2f, 0.45f);
    [SerializeField] private Color pauseButtonColor = new Color(1f, 0.78f, 0.1f);
    [SerializeField] private Color panelColor = new Color(0.45f, 0.78f, 1f);
    [SerializeField] private Color resumeColor = new Color(0.35f, 0.85f, 0.35f);
    [SerializeField] private Color quitColor = new Color(1f, 0.45f, 0.55f);

    /// <summary>True while the game is paused.</summary>
    public static bool IsPaused { get; private set; }

    /// <summary>True while a finger/mouse is on the pause button, so it doesn't steer the car.</summary>
    public static bool PointerOnButton { get; internal set; }

    private Font font;
    private Sprite panelSprite, buttonSprite, circle;
    private CanvasGroup pauseScreen;
    private RectTransform panel;
    private GameObject pauseButton;

    // ================================================================= life cycle

    private void Awake()
    {
        IsPaused = false;
        PointerOnButton = false;
        Time.timeScale = 1f;

        font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        panelSprite = MakeRoundedSprite(128, 24);    // slightly rounded corners
        buttonSprite = MakeRoundedSprite(128, 48);   // same chunky buttons as the home screen
        circle = MakeRoundedSprite(128, 64);
        BuildUI();
        SetPauseScreen(false);
    }

    private void Update()
    {
        // Android Back button arrives as Escape.
        if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
        {
            if (IsPaused) Resume(); else Pause();
        }
    }

    private void OnApplicationPause(bool appInBackground)
    {
        if (appInBackground && !IsPaused) Pause();
    }

    private void OnDestroy()
    {
        // Never leave the game frozen when changing scenes.
        Time.timeScale = 1f;
        AudioListener.pause = false;
        IsPaused = false;
        PointerOnButton = false;
    }

    // ================================================================= actions

    public void Pause()
    {
        if (IsPaused) return;
        IsPaused = true;
        Time.timeScale = 0f;
        AudioListener.pause = true;
        pauseButton.SetActive(false);
        SetPauseScreen(true);
        StartCoroutine(Pop(panel, 0.3f));
        StartCoroutine(Fade(pauseScreen, 0f, 1f, 0.15f));
    }

    public void Resume()
    {
        if (!IsPaused) return;
        IsPaused = false;
        Time.timeScale = 1f;
        AudioListener.pause = false;
        SetPauseScreen(false);
        pauseButton.SetActive(true);
    }

    private void Quit()
    {
        Time.timeScale = 1f;
        AudioListener.pause = false;
        IsPaused = false;
        if (Application.CanStreamedLevelBeLoaded(homeScene)) SceneManager.LoadScene(homeScene);
        else Debug.LogError($"PauseMenu: the scene \"{homeScene}\" isn't in the build. Use Tools > Car Racer > Add Scenes To Build.", this);
    }

    private void SetPauseScreen(bool on)
    {
        pauseScreen.alpha = on ? pauseScreen.alpha : 0f;
        pauseScreen.interactable = on;
        pauseScreen.blocksRaycasts = on;
    }

    // ================================================================= UI

    private void BuildUI()
    {
        if (FindFirstObjectByType<EventSystem>() == null)
        {
            var es = new GameObject("EventSystem", typeof(EventSystem));
            es.AddComponent<InputSystemUIInputModule>();
        }

        var canvasGO = new GameObject("GameUI", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        var canvas = canvasGO.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 10;
        var scaler = canvasGO.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1080f, 1920f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

        // ---------- pause button (inside the safe area, top-right) ----------
        RectTransform safe = NewRect("SafeArea", canvasGO.transform);
        Stretch(safe);
        safe.gameObject.AddComponent<MenuSafeArea>();

        Button pause = ChunkyButton(safe, "", pauseButtonColor, circle, 0);
        Place((RectTransform)pause.transform, new Vector2(1f, 1f), new Vector2(-110f, -110f), new Vector2(150f, 150f));
        foreach (float x in new[] { -20f, 20f })   // the "||" pause icon
        {
            Image bar = NewImage("Bar", pause.transform, buttonSprite, outlineColor, sliced: true);
            Place(bar.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(x, 0f), new Vector2(26f, 70f));
            bar.pixelsPerUnitMultiplier = 4f;   // round the bar ends
            bar.raycastTarget = false;
        }
        pause.gameObject.AddComponent<PauseButtonGuard>();
        pause.onClick.AddListener(Pause);
        pauseButton = pause.gameObject;

        // ---------- pause screen ----------
        RectTransform screen = NewRect("PauseScreen", canvasGO.transform);
        Stretch(screen);
        pauseScreen = screen.gameObject.AddComponent<CanvasGroup>();

        Image dim = NewImage("Dim", screen, null, new Color(0.05f, 0.08f, 0.2f, 0.55f), sliced: false);
        Stretch(dim.rectTransform);   // darkens the frozen game and catches stray taps

        Image panelImg = NewImage("Panel", screen, panelSprite, panelColor, sliced: true);
        panel = panelImg.rectTransform;
        Place(panel, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(820f, 900f));
        var frame = panelImg.gameObject.AddComponent<Outline>();       // white border
        frame.effectColor = Color.white;
        frame.effectDistance = new Vector2(8f, -8f);
        var panelShadow = panelImg.gameObject.AddComponent<Shadow>();
        panelShadow.effectColor = new Color(0f, 0f, 0f, 0.3f);
        panelShadow.effectDistance = new Vector2(0f, -20f);

        Text title = Label(panel, "Paused", 140, titleColor);
        Place(title.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -170f), new Vector2(800f, 200f));
        Outlined(title, 8f);

        Button resume = ChunkyButton(panel, "RESUME", resumeColor, buttonSprite, 90);
        Place((RectTransform)resume.transform, new Vector2(0.5f, 0.5f), new Vector2(0f, -40f), new Vector2(600f, 200f));
        resume.onClick.AddListener(Resume);

        Button quit = ChunkyButton(panel, "QUIT", quitColor, buttonSprite, 90);
        Place((RectTransform)quit.transform, new Vector2(0.5f, 0f), new Vector2(0f, 170f), new Vector2(600f, 200f));
        quit.onClick.AddListener(Quit);
    }

    // ---------- helpers (same look as HomeMenu) ----------

    private Button ChunkyButton(Transform parent, string text, Color color, Sprite sprite, int fontSize)
    {
        Image img = NewImage(text + "Button", parent, sprite, color, sliced: sprite != circle);
        var shadow = img.gameObject.AddComponent<Shadow>();
        shadow.effectColor = new Color(0f, 0f, 0f, 0.3f);
        shadow.effectDistance = new Vector2(0f, -14f);

        var button = img.gameObject.AddComponent<Button>();
        ColorBlock colors = button.colors;
        colors.pressedColor = new Color(0.85f, 0.85f, 0.85f, 1f);
        button.colors = colors;
        img.gameObject.AddComponent<MenuPressBounce>();

        if (!string.IsNullOrEmpty(text))
        {
            Text label = Label(img.transform, text, fontSize, outlineColor);
            Stretch(label.rectTransform);
        }
        return button;
    }

    private static Image NewImage(string name, Transform parent, Sprite sprite, Color color, bool sliced)
    {
        RectTransform rt = NewRect(name, parent);
        var img = rt.gameObject.AddComponent<Image>();
        img.sprite = sprite;
        img.color = color;
        img.type = sliced ? Image.Type.Sliced : Image.Type.Simple;
        return img;
    }

    private Text Label(Transform parent, string text, int size, Color color)
    {
        RectTransform rt = NewRect("Text", parent);
        var t = rt.gameObject.AddComponent<Text>();
        t.font = font;
        t.text = text;
        t.fontSize = size;
        t.fontStyle = FontStyle.Bold;
        t.color = color;
        t.alignment = TextAnchor.MiddleCenter;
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

    // ---------- animations (unscaled time: they run while the game is frozen) ----------

    private static IEnumerator Pop(Transform t, float time)
    {
        for (float e = 0f; e < time; e += Time.unscaledDeltaTime)
        {
            float x = e / time;
            float s = 1f + Mathf.Sin(x * Mathf.PI) * 0.12f * (1f - x) - (1f - x) * (1f - x) * 0.3f;
            t.localScale = new Vector3(s, s, 1f);
            yield return null;
        }
        t.localScale = Vector3.one;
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
}

/// <summary>Tells the steering to ignore the finger that's pressing the pause button.</summary>
public class PauseButtonGuard : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
{
    public void OnPointerDown(PointerEventData e) { PauseMenu.PointerOnButton = true; }
    public void OnPointerUp(PointerEventData e) { PauseMenu.PointerOnButton = false; }
    private void OnDisable() { PauseMenu.PointerOnButton = false; }
}

using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// The in-game pause menu, built in code in the title screen's parchment-and-gold style. It creates itself in every level
// (any scene without a title screen), so nothing has to be added to a scene.
//
//   Esc / Start         pause, and resume again
//   RESUME              back to the game
//   SETTINGS            the shared settings screen (SettingsMenu: audio, video, gameplay)
//   RESTART             reload the level            (asks first)
//   MAIN MENU           back to the title screen    (asks first)
//   QUIT GAME           close the game              (asks first)
//
// While paused, time is stopped (Time.timeScale = 0), the game's audio is paused, and BlocksGameplayInput tells the player
// controller to ignore input, including on the frame the menu closes, so the button that resumes doesn't also jump.
public class PauseMenu : MonoBehaviour
{
    private enum Stage { Closed, List, Settings, Confirm, Leaving }

    private const int Resume = 0, Settings = 1, Restart = 2, MainMenu = 3, Quit = 4;
    private static readonly string[] Labels = { "RESUME", "SETTINGS", "RESTART", "MAIN MENU", "QUIT GAME" };
    private static readonly string[] Questions = { "", "", "RESTART THE LEVEL?", "RETURN TO THE MAIN MENU?", "QUIT THE GAME?" };
    private const float ItemTop = 95f, ItemStep = 86f;

    [Tooltip("Scene loaded by MAIN MENU. It must be in the Build Profiles scene list.")]
    [SerializeField] private string menuSceneName = "MainMenu";

    public static PauseMenu Instance { get; private set; }

    public static bool IsPaused => Instance != null && Instance.stage != Stage.Closed;

    // True while paused and on the frame the menu closes: gameplay scripts skip their input when this is set.
    public static bool BlocksGameplayInput => Instance != null && (Instance.stage != Stage.Closed || Time.frameCount <= Instance.closedFrame + 1);

    private Stage stage = Stage.Closed;
    private readonly MenuNav nav = new MenuNav();
    private SettingsMenu settings;

    private CanvasGroup group, listGroup, confirmGroup;
    private RectTransform content;
    private Text titleGlow;
    private Text[] items;
    private RectTransform markL, markR, underline;
    private Text confirmQuestion, yesLabel, noLabel;
    private Image yesBar, noBar, fade;

    private int sel, confirmFor, confirmSel = 1, closedFrame = -10;
    private float show, listShow, confirmShow, markX = 150f, markY, underlineW = 200f, time, lastHorizontal;
    private bool cursorWasVisible;
    private CursorLockMode cursorWasLocked;

    // ------------------------------------------------------------------ creating itself in every level

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        EnsureForLevel();
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (mode == LoadSceneMode.Single) EnsureForLevel();
    }

    private static void EnsureForLevel()
    {
        if (FindAnyObjectByType<TitleScreen>() != null || FindAnyObjectByType<global::MainMenu>() != null) return;
        Ensure(null);
    }

    public static PauseMenu Ensure(string menuScene)
    {
        if (Instance == null)
        {
            new GameObject("PauseMenu").AddComponent<PauseMenu>();
        }
        if (!string.IsNullOrEmpty(menuScene)) Instance.menuSceneName = menuScene;
        return Instance;
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        MenuUi.EnsureEventSystem();
        Build();
        SetGroup(group, 0f, false);
    }

    private void OnDestroy()
    {
        if (Instance != this) return;
        Instance = null;
        if (stage != Stage.Closed)
        {
            Time.timeScale = 1f;
            AudioListener.pause = false;
        }
    }

    // ------------------------------------------------------------------ building the UI

    private void Build()
    {
        Font body = MenuUi.BodyFont;
        Color gold = MenuUi.Gold, parchment = MenuUi.Parchment;

        RectTransform canvas = MenuUi.MakeCanvas(transform, "PauseCanvas", 500);
        var rootGo = new GameObject("Pause", typeof(RectTransform), typeof(CanvasGroup));
        var root = rootGo.GetComponent<RectTransform>();
        root.SetParent(canvas, false);
        MenuUi.Stretch(root, 0f);
        group = rootGo.GetComponent<CanvasGroup>();

        // the game behind, darkened and warmed, with a dim red glow behind the column
        Image dim = MenuUi.MakeImage("Dim", root, null, new Color(0.03f, 0f, 0.015f, 0.74f));
        MenuUi.Stretch(dim.rectTransform, 0f);
        dim.raycastTarget = true;
        Image glow = MenuUi.MakeImage("Glow", root, MenuUi.SoftSprite, new Color(0.5f, 0.06f, 0.07f, 0.3f));
        MenuUi.Place(glow.rectTransform, new Vector2(0f, 80f), new Vector2(1500f, 1000f));

        var contentGo = new GameObject("Content", typeof(RectTransform));
        content = contentGo.GetComponent<RectTransform>();
        content.SetParent(root, false);
        MenuUi.Stretch(content, 0f);

        // two tall gold rules framing the column, a diamond at each end
        for (int side = -1; side <= 1; side += 2)
        {
            Image rule = MenuUi.MakeImage("SideRule", content, MenuUi.LineSprite, new Color(gold.r, gold.g, gold.b, 0.35f));
            MenuUi.Place(rule.rectTransform, new Vector2(side * 520f, -40f), new Vector2(720f, 4f));
            rule.rectTransform.localEulerAngles = new Vector3(0f, 0f, 90f);
            for (int end = -1; end <= 1; end += 2)
            {
                Image d = MenuUi.MakeImage("SideDiamond", content, MenuUi.DiamondSprite, new Color(gold.r, gold.g, gold.b, 0.6f));
                MenuUi.Place(d.rectTransform, new Vector2(side * 520f, -40f + end * 330f), new Vector2(12f, 12f));
            }
        }

        // title
        titleGlow = MenuUi.MakeText("TitleGlow", content, "PAUSED", 124, MenuUi.TitleFont, TextAnchor.MiddleCenter, new Color(1f, 0.4f, 0.12f, 0.3f));
        MenuUi.Place(titleGlow.rectTransform, new Vector2(0f, 300f), new Vector2(1000f, 180f));
        var go = titleGlow.gameObject.AddComponent<Outline>();
        go.effectColor = new Color(1f, 0.35f, 0.1f, 0.18f);
        go.effectDistance = new Vector2(8f, 8f);
        Text title = MenuUi.MakeText("Title", content, "PAUSED", 124, MenuUi.TitleFont, TextAnchor.MiddleCenter, parchment);
        MenuUi.Place(title.rectTransform, new Vector2(0f, 300f), new Vector2(1000f, 180f));
        var o = title.gameObject.AddComponent<Outline>();
        o.effectColor = new Color(0.3f, 0.02f, 0.04f, 0.9f);
        o.effectDistance = new Vector2(3f, -3f);
        var sh = title.gameObject.AddComponent<Shadow>();
        sh.effectColor = new Color(0f, 0f, 0f, 0.85f);
        sh.effectDistance = new Vector2(0f, -7f);

        Image line = MenuUi.MakeImage("Rule", content, MenuUi.LineSprite, new Color(gold.r, gold.g, gold.b, 0.85f));
        MenuUi.Place(line.rectTransform, new Vector2(0f, 200f), new Vector2(760f, 6f));
        Image mid = MenuUi.MakeImage("RuleMid", content, MenuUi.DiamondSprite, gold);
        MenuUi.Place(mid.rectTransform, new Vector2(0f, 200f), new Vector2(24f, 24f));
        for (int end = -1; end <= 1; end += 2)
        {
            Image d = MenuUi.MakeImage("RuleEnd", content, MenuUi.DiamondSprite, new Color(gold.r, gold.g, gold.b, 0.7f));
            MenuUi.Place(d.rectTransform, new Vector2(end * 355f, 200f), new Vector2(12f, 12f));
        }

        // the list
        var listGo = new GameObject("List", typeof(RectTransform), typeof(CanvasGroup));
        var list = listGo.GetComponent<RectTransform>();
        list.SetParent(content, false);
        MenuUi.Stretch(list, 0f);
        listGroup = listGo.GetComponent<CanvasGroup>();

        underline = MenuUi.MakeImage("Underline", list, MenuUi.LineSprite, new Color(gold.r, gold.g, gold.b, 0.6f)).rectTransform;
        MenuUi.Place(underline, new Vector2(0f, ItemTop - 42f), new Vector2(300f, 4f));
        markL = MenuUi.MakeImage("MarkL", list, MenuUi.DiamondSprite, gold).rectTransform;
        MenuUi.Place(markL, Vector2.zero, new Vector2(20f, 20f));
        markR = MenuUi.MakeImage("MarkR", list, MenuUi.DiamondSprite, gold).rectTransform;
        MenuUi.Place(markR, Vector2.zero, new Vector2(20f, 20f));

        items = new Text[Labels.Length];
        for (int i = 0; i < Labels.Length; i++)
        {
            int index = i;
            Text t = MenuUi.MakeText("Item" + i, list, Labels[i], 58, body, TextAnchor.MiddleCenter, MenuUi.DimText);
            MenuUi.Place(t.rectTransform, new Vector2(0f, ItemTop - i * ItemStep), new Vector2(700f, 80f));
            t.raycastTarget = true;
            var s = t.gameObject.AddComponent<Shadow>();
            s.effectColor = new Color(0f, 0f, 0f, 0.9f);
            s.effectDistance = new Vector2(0f, -4f);
            MenuUi.AddEvent(t.gameObject, EventTriggerType.PointerEnter, d => { if (stage == Stage.List) sel = index; });
            MenuUi.AddEvent(t.gameObject, EventTriggerType.PointerClick, d => { if (stage == Stage.List) { sel = index; Activate(index); } });
            items[i] = t;
        }
        markY = items[0].rectTransform.anchoredPosition.y;

        Text hint = MenuUi.MakeText("Hint", list, "W S / D-Pad: Select      Enter / A: Confirm      Esc / Start: Resume", 24, body, TextAnchor.MiddleCenter,
                                    new Color(parchment.r, parchment.g, parchment.b, 0.4f));
        MenuUi.Place(hint.rectTransform, new Vector2(0f, -455f), new Vector2(1400f, 40f));

        BuildConfirm(content);

        // the settings screen draws its own dim and frame over everything above
        settings = new SettingsMenu(root, false);

        fade = MenuUi.MakeImage("Fade", root, null, new Color(0f, 0f, 0f, 0f));
        MenuUi.Stretch(fade.rectTransform, 0f);
    }

    private void BuildConfirm(RectTransform parent)
    {
        Font body = MenuUi.BodyFont;
        Color gold = MenuUi.Gold;

        var go = new GameObject("Confirm", typeof(RectTransform), typeof(CanvasGroup));
        var rt = go.GetComponent<RectTransform>();
        rt.SetParent(parent, false);
        MenuUi.Stretch(rt, 0f);
        confirmGroup = go.GetComponent<CanvasGroup>();

        var frame = new GameObject("Frame", typeof(RectTransform)).GetComponent<RectTransform>();
        frame.SetParent(rt, false);
        MenuUi.Place(frame, new Vector2(0f, -80f), new Vector2(980f, 340f));
        MenuUi.MakeFrame(frame, new Vector2(980f, 340f));

        confirmQuestion = MenuUi.MakeText("Question", frame, "", 48, body, TextAnchor.MiddleCenter, MenuUi.Parchment);
        MenuUi.Place(confirmQuestion.rectTransform, new Vector2(0f, 70f), new Vector2(900f, 70f));
        Text sub = MenuUi.MakeText("Sub", frame, "Progress in this level will be lost.", 30, body, TextAnchor.MiddleCenter, MenuUi.DimText);
        MenuUi.Place(sub.rectTransform, new Vector2(0f, 12f), new Vector2(900f, 50f));

        yesBar = MenuUi.MakeImage("YesBar", frame, null, new Color(gold.r, gold.g, gold.b, 0f));
        MenuUi.Place(yesBar.rectTransform, new Vector2(-170f, -80f), new Vector2(260f, 70f));
        yesBar.raycastTarget = true;
        yesLabel = MenuUi.MakeText("Yes", frame, "YES", 50, body, TextAnchor.MiddleCenter, MenuUi.DimText);
        MenuUi.Place(yesLabel.rectTransform, new Vector2(-170f, -80f), new Vector2(260f, 70f));
        MenuUi.AddEvent(yesBar.gameObject, EventTriggerType.PointerEnter, d => { if (stage == Stage.Confirm) confirmSel = 0; });
        MenuUi.AddEvent(yesBar.gameObject, EventTriggerType.PointerClick, d => { if (stage == Stage.Confirm) { confirmSel = 0; ConfirmChoice(); } });

        noBar = MenuUi.MakeImage("NoBar", frame, null, new Color(gold.r, gold.g, gold.b, 0f));
        MenuUi.Place(noBar.rectTransform, new Vector2(170f, -80f), new Vector2(260f, 70f));
        noBar.raycastTarget = true;
        noLabel = MenuUi.MakeText("No", frame, "NO", 50, body, TextAnchor.MiddleCenter, MenuUi.DimText);
        MenuUi.Place(noLabel.rectTransform, new Vector2(170f, -80f), new Vector2(260f, 70f));
        MenuUi.AddEvent(noBar.gameObject, EventTriggerType.PointerEnter, d => { if (stage == Stage.Confirm) confirmSel = 1; });
        MenuUi.AddEvent(noBar.gameObject, EventTriggerType.PointerClick, d => { if (stage == Stage.Confirm) { confirmSel = 1; ConfirmChoice(); } });

        SetGroup(confirmGroup, 0f, false);
    }

    // ------------------------------------------------------------------ open / close

    public void Open()
    {
        if (stage != Stage.Closed) return;
        stage = Stage.List;
        sel = Resume;
        lastHorizontal = 1f;
        Time.timeScale = 0f;
        AudioListener.pause = true;
        cursorWasVisible = Cursor.visible;
        cursorWasLocked = Cursor.lockState;
        Cursor.visible = true;
        Cursor.lockState = CursorLockMode.None;
        if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
    }

    public void Close()
    {
        if (stage == Stage.Closed || stage == Stage.Leaving) return;
        if (stage == Stage.Settings) settings.Hide();
        stage = Stage.Closed;
        closedFrame = Time.frameCount;
        Time.timeScale = 1f;
        AudioListener.pause = false;
        Cursor.visible = cursorWasVisible;
        Cursor.lockState = cursorWasLocked;
        GameSettings.Save();
    }

#if !UNITY_EDITOR
    // alt-tabbing out of the game pauses it
    private void OnApplicationFocus(bool focused)
    {
        if (!focused && stage == Stage.Closed) Open();
    }
#endif

    // ------------------------------------------------------------------ update

    private void Update()
    {
        float dt = Time.unscaledDeltaTime;
        time += dt;

        switch (stage)
        {
            case Stage.Closed:
                if (PausePressed()) Open();
                break;
            case Stage.List:
                UpdateList();
                break;
            case Stage.Settings:
                settings.Tick(dt);
                if (settings.CloseRequested)
                {
                    settings.Hide();
                    GameSettings.Save();
                    stage = Stage.List;
                }
                break;
            case Stage.Confirm:
                UpdateConfirm();
                break;
        }

        Animate(dt);
    }

    private void UpdateList()
    {
        int ny = nav.Y();
        if (ny != 0) sel = (sel + ny + items.Length) % items.Length;

        if (MenuNav.Submit()) Activate(sel);
        else if (MenuNav.Back() || StartPressed()) Close();
    }

    private void Activate(int index)
    {
        switch (index)
        {
            case Resume:
                Close();
                break;
            case Settings:
                stage = Stage.Settings;
                settings.Open();
                break;
            default:
                confirmFor = index;
                confirmSel = 1;   // default to NO
                lastHorizontal = 1f;
                confirmQuestion.text = Questions[index];
                stage = Stage.Confirm;
                break;
        }
    }

    private void UpdateConfirm()
    {
        float h = MenuNav.Horizontal();
        int dir = h > 0.5f ? 1 : (h < -0.5f ? -1 : 0);
        if (dir != 0 && lastHorizontal == 0f) confirmSel = dir < 0 ? 0 : 1;
        lastHorizontal = dir;
        if (nav.Y() != 0) confirmSel = 1 - confirmSel;

        if (MenuNav.Submit()) ConfirmChoice();
        else if (MenuNav.Back()) stage = Stage.List;
    }

    private void ConfirmChoice()
    {
        if (confirmSel != 0)
        {
            stage = Stage.List;
            return;
        }

        switch (confirmFor)
        {
            case Restart:
                StartCoroutine(Leave(SceneManager.GetActiveScene().name));
                break;
            case MainMenu:
                StartCoroutine(Leave(menuSceneName));
                break;
            case Quit:
                GameSettings.Save();
                PlayerPrefs.Save();
#if UNITY_EDITOR
                UnityEditor.EditorApplication.isPlaying = false;
#else
                Application.Quit();
#endif
                break;
        }
    }

    private IEnumerator Leave(string sceneName)
    {
        if (!Application.CanStreamedLevelBeLoaded(sceneName))
        {
            Debug.LogError("PauseMenu: scene '" + sceneName + "' can't be loaded. Add it to the Build Profiles scene list.");
            stage = Stage.List;
            yield break;
        }

        stage = Stage.Leaving;
        GameSettings.Save();
        float t = 0f;
        while (t < 1f)
        {
            t += Time.unscaledDeltaTime / 0.45f;
            fade.color = new Color(0f, 0f, 0f, Mathf.SmoothStep(0f, 1f, t));
            yield return null;
        }

        Time.timeScale = 1f;
        AudioListener.pause = false;
        SceneManager.LoadSceneAsync(sceneName);
    }

    // ------------------------------------------------------------------ visuals

    private void Animate(float dt)
    {
        bool open = stage != Stage.Closed;
        show = Mathf.MoveTowards(show, open ? 1f : 0f, dt * (open ? 6f : 8f));
        float s = Mathf.SmoothStep(0f, 1f, show);
        SetGroup(group, s, open);
        content.anchoredPosition = new Vector2(0f, (1f - s) * -24f);

        listShow = Mathf.MoveTowards(listShow, stage == Stage.Settings ? 0f : (stage == Stage.Confirm ? 0.25f : 1f), dt * 8f);
        SetGroup(listGroup, listShow, stage == Stage.List);
        confirmShow = Mathf.MoveTowards(confirmShow, stage == Stage.Confirm ? 1f : 0f, dt * 9f);
        SetGroup(confirmGroup, confirmShow, stage == Stage.Confirm);
        if (show <= 0f) return;

        float k = Mathf.Clamp01(dt * 14f);
        Color gold = MenuUi.Gold;
        for (int i = 0; i < items.Length; i++)
        {
            bool selected = i == sel;
            items[i].color = Color.Lerp(items[i].color, selected ? gold : MenuUi.DimText, k);
            float sc = Mathf.Lerp(items[i].rectTransform.localScale.x, selected ? 1.1f : 1f, k);
            items[i].rectTransform.localScale = new Vector3(sc, sc, 1f);
        }

        Text cur = items[sel];
        markY = Mathf.Lerp(markY, cur.rectTransform.anchoredPosition.y, k);
        markX = Mathf.Lerp(markX, cur.preferredWidth * 0.55f + 46f, k);
        underlineW = Mathf.Lerp(underlineW, cur.preferredWidth * 1.1f + 110f, k);
        float bob = Mathf.Sin(time * 3f) * 3f;
        markL.anchoredPosition = new Vector2(-markX - bob, markY);
        markR.anchoredPosition = new Vector2(markX + bob, markY);
        underline.anchoredPosition = new Vector2(0f, markY - 42f);
        underline.sizeDelta = new Vector2(underlineW, 4f);

        Color g = titleGlow.color;
        g.a = 0.26f + 0.12f * Mathf.Sin(time * 1.3f);
        titleGlow.color = g;

        bool yes = confirmSel == 0;
        yesLabel.color = Color.Lerp(yesLabel.color, yes ? gold : MenuUi.DimText, k);
        noLabel.color = Color.Lerp(noLabel.color, yes ? MenuUi.DimText : gold, k);
        Color yb = yesBar.color; yb.a = Mathf.Lerp(yb.a, yes ? 0.12f : 0f, k); yesBar.color = yb;
        Color nb = noBar.color; nb.a = Mathf.Lerp(nb.a, yes ? 0f : 0.12f, k); noBar.color = nb;
    }

    private static void SetGroup(CanvasGroup g, float alpha, bool interactive)
    {
        g.alpha = alpha;
        g.blocksRaycasts = interactive && alpha > 0.5f;
        g.interactable = interactive && alpha > 0.5f;
    }

    // ------------------------------------------------------------------ input

    private static bool PausePressed()
    {
        var kb = Keyboard.current;
        if (kb != null && kb.escapeKey.wasPressedThisFrame) return true;
        return StartPressed();
    }

    private static bool StartPressed()
    {
        var pad = Gamepad.current;
        return pad != null && pad.startButton.wasPressedThisFrame;
    }
}

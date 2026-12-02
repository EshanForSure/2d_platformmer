using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// The title screen. Everything on screen is built in code from a few sprites (Resources/TitleBackdropArt) and the two
// Blasphemous fonts already in the project, so the scene only needs this one component.
//
//   Backdrop  dusk over the Sacred City, watched from a hilltop graveyard where the knight stands (see BuildBackdrop)
//
//   Intro   fade up from black, the title appears, embers start to drift
//   Prompt  "PRESS ANY BUTTON"
//   Main    PLAY / OPTIONS / QUIT      (mouse, W S / arrows / Enter, gamepad D-pad / stick / A / B)
//   Options the settings screen (see SettingsMenu: audio, video, gameplay); Esc / B goes back
//   Loading fade to black, spinner, then the level is loaded
public class TitleScreen : MonoBehaviour
{
    private const string FontDir = "BlasphemousHUD/";

    private enum Stage { Intro, Prompt, Main, Options, Loading }

    [Header("Game")]
    [SerializeField] private string gameTitle = "HERO KNIGHT";
    [Tooltip("Scene loaded by PLAY. It must be in the Build Profiles scene list.")]
    [SerializeField] private string levelSceneName = "IntroCoffin";

    [Header("Art")]
    [Tooltip("Fallback sky, only used if Resources/TitleBackdropArt is missing. The backdrop's art lives in that asset.")]
    [SerializeField] private Sprite skyFar;
    [Tooltip("Frames of the loading icon. Without them a simple spinning diamond is shown.")]
    [SerializeField] private Sprite[] spinnerFrames;

    [Header("Look")]
    [SerializeField] private Color skyTint = new Color(0.9f, 0.72f, 0.72f, 1f);
    [SerializeField] private int emberCount = 70;
    [Tooltip("How far the layers shift with the mouse (pixels at the screen edge, for the far layer).")]
    [SerializeField] private float parallaxPixels = 26f;

    private static readonly Color Parchment = new Color(0.93f, 0.88f, 0.76f, 1f);
    private static readonly Color Gold = new Color(1f, 0.86f, 0.52f, 1f);
    private static readonly Color DimText = new Color(0.93f, 0.88f, 0.76f, 0.5f);
    private static readonly Color BloodRed = new Color(0.85f, 0.25f, 0.17f, 1f);

    private Font bodyFont, titleFont;
    private const float Px = 3f;   // reference pixels per art texel for everything generated in code
    private const float KnightX = -650f;
    private static readonly Vector2 SunPos = new Vector2(150f, -150f);

    private Sprite soft, vignette, line, diamond, disc, raySprite;

    private RectTransform root;
    private Image fade;
    private CanvasGroup mainGroup, loadingGroup;
    private RectTransform mainRoot;

    // backdrop
    private struct BackLayer { public RectTransform rt; public Vector2 basePos; public float depth, drift; }
    private readonly List<BackLayer> layers = new List<BackLayer>();
    private TitleBackdropArt art;
    private Vector2 parallax;
    private RectTransform fogA, fogB;
    private Image sunGlow, sunDisc, knight, crow;
    private Image[] rays, birdImg;
    private float[] rayAngle, birdSpeed, birdPhase, birdScale;
    private Vector2[] birdPos;
    private Sprite[] knightFrames, crowFrames, birdFrames;

    // embers
    private RectTransform[] emberRt;
    private Image[] emberImg;
    private Vector2[] emberPos;
    private float[] emberSpeed, emberSway, emberPhase, emberLife, emberAge, emberSize;

    // title
    private Text titleText, glowText, promptText;
    private RectTransform titleRoot;

    // main menu
    private string[] mainLabels = { "PLAY", "OPTIONS", "QUIT" };
    private Text[] mainItems;
    private RectTransform markL, markR, underline;
    private int mainSel;
    private static readonly string[] selectLabels = { "STARTING - INTRO LEVEL", "RADAMES - SAMPLE LEVEL", "EVITERNO - SECOND BOSS HALLWAY", "BACK" };
    private bool selecting;
    private int itemCount = 3;
    private string targetScene;

    // options (the shared settings screen)
    private SettingsMenu settings;
    private float stickY;
    private float menuMusicBase = 1f;

    // loading
    private Image spinner;
    private AudioSource menuMusic;

    private Stage stage = Stage.Intro;
    private float time;
    private float menuShow;       // 0..1, how far the main menu has faded in
    private float markX;          // smoothed marker half-spread
    private float markY;          // smoothed y of the marker / underline
    private float underlineW;

    // ------------------------------------------------------------------ setup

    private void Awake()
    {
        Time.timeScale = 1f;
        Cursor.visible = true;
        Cursor.lockState = CursorLockMode.None;
        GameSettings.SetTitleContext(true);   // the music follows Music Volume; Effects Volume only applies in the level

        Font builtin = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        bodyFont = Resources.Load<Font>(FontDir + "CompassPro");
        if (bodyFont == null) bodyFont = builtin;
        titleFont = Resources.Load<Font>(FontDir + "Blasphemy");
        if (titleFont == null) titleFont = bodyFont;

        soft = MakeSoftSprite(64, 1.7f);
        vignette = MakeVignetteSprite();
        line = MakeLineSprite();
        diamond = MakeDiamondSprite();
        disc = MakeSoftSprite(64, 0.18f);
        raySprite = MakeRaySprite();

        GameObject music = GameObject.Find("MenuMusic");
        if (music != null) menuMusic = music.GetComponent<AudioSource>();
        if (menuMusic != null) menuMusicBase = menuMusic.volume;
        ApplyMusicVolume();
        GameSettings.Changed += ApplyMusicVolume;

        EnsureEventSystem();
        BuildCanvas();
        BuildBackdrop();
        BuildEmbers();
        BuildVignette();
        BuildTitle();
        BuildMainMenu();
        BuildOptions();
        BuildLoading();
        BuildFade();

        SetGroup(mainGroup, 0f);
        SetGroup(loadingGroup, 0f);
        UpdateMainVisuals(1f);
    }

    private static void EnsureEventSystem()
    {
        if (EventSystem.current != null) return;
        var go = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
        go.transform.SetParent(null);
    }

    private void BuildCanvas()
    {
        var go = new GameObject("TitleCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        go.transform.SetParent(transform, false);
        var canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 10;
        var scaler = go.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        root = go.GetComponent<RectTransform>();

        var black = MakeImage("Black", root, null, Color.black);
        Stretch(black.rectTransform, 0f);
    }

    // The backdrop is one scene seen from a hilltop graveyard at dusk, back to front:
    //   sky -> setting sun (haze, glow, rays, disc) -> far skyline -> birds -> the Sacred City -> mist -> hills -> mist
    //   -> the hilltop (ridge, calvary cross with a crow, graves, the knight keeping watch) -> a soft shade behind the menu
    // Every layer is a BackLayer, so the mouse parallax and the idle drift treat them all the same way.
    private void BuildBackdrop()
    {
        art = Resources.Load<TitleBackdropArt>("TitleBackdropArt");
        var holder = NewRect("Backdrop", root);
        Stretch(holder, 0f);

        // sky
        Sprite skySprite = art != null && art.sky != null ? art.sky : skyFar;
        RectTransform sky = NewRect("Sky", holder);
        Image skyImg = MakeImage("SkyImage", sky, skySprite,
                                 skySprite == null ? new Color(0.45f, 0.12f, 0.12f, 1f) : (art != null && art.sky != null ? Color.white : skyTint));
        float skyW = 2300f;
        float skyH = skySprite != null ? Mathf.Max(1300f, skyW * skySprite.rect.height / skySprite.rect.width) : 1300f;
        Place(skyImg.rectTransform, Vector2.zero, new Vector2(skyW, skyH));
        AddLayer(sky, new Vector2(0f, 90f), 1f, 10f);

        // the setting sun, low behind the city: a wide horizon haze, a glow, slow rays and the disc
        RectTransform sun = NewRect("Sun", holder);
        Image haze = MakeImage("Haze", sun, soft, new Color(1f, 0.5f, 0.35f, 0.3f));
        Place(haze.rectTransform, new Vector2(0f, -10f), new Vector2(2700f, 720f));
        sunGlow = MakeImage("Glow", sun, soft, new Color(1f, 0.62f, 0.38f, 0.5f));
        Place(sunGlow.rectTransform, Vector2.zero, new Vector2(1150f, 950f));
        rays = new Image[7];
        rayAngle = new float[rays.Length];
        for (int i = 0; i < rays.Length; i++)
        {
            rays[i] = MakeImage("Ray" + i, sun, raySprite, new Color(1f, 0.82f, 0.58f, 0.05f));
            RectTransform rt = rays[i].rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(Random.Range(1150f, 1550f), Random.Range(50f, 140f));
            rayAngle[i] = 22f + i * (136f / (rays.Length - 1)) + Random.Range(-6f, 6f);
        }
        sunDisc = MakeImage("Disc", sun, disc, new Color(1f, 0.93f, 0.78f, 0.95f));
        Place(sunDisc.rectTransform, Vector2.zero, new Vector2(170f, 170f));
        AddLayer(sun, SunPos, 1.2f, 6f);

        // far skyline: three copies, the middle one mirrored, so the seams match and it spans the horizon
        if (art != null && art.farCity != null)
        {
            RectTransform far = NewRect("FarCity", holder);
            float w = art.farCity.rect.width * 2.4f, h = art.farCity.rect.height * 2.4f;
            for (int i = 0; i < 3; i++)
            {
                Image f = MakeImage("Skyline" + i, far, art.farCity, new Color(0.96f, 0.7f, 0.66f, 1f));
                Place(f.rectTransform, new Vector2((i - 1) * (w - 3f), 0f), new Vector2(w, h));
                if (i == 1) f.rectTransform.localScale = new Vector3(-1f, 1f, 1f);
            }
            AddLayer(far, new Vector2(-160f, -340f + h * 0.5f), 1.6f, 14f);
        }

        BuildBirds(holder);

        // the Sacred City: domes and bell towers, the sun sinking behind them, their feet lost in the mist
        if (art != null && art.midCity != null)
        {
            RectTransform city = NewRect("City", holder);
            float w = art.midCity.rect.width * 2.4f, h = art.midCity.rect.height * 2.4f;
            Image c = MakeImage("CityImage", city, art.midCity, new Color(0.78f, 0.54f, 0.58f, 1f));
            Place(c.rectTransform, Vector2.zero, new Vector2(w, h));
            AddLayer(city, new Vector2(300f, -560f + h * 0.5f), 2.2f, 20f);
        }

        Image fa = MakeImage("FogA", holder, soft, new Color(0.88f, 0.44f, 0.42f, 0.4f));
        fogA = fa.rectTransform;
        Place(fogA, new Vector2(0f, -330f), new Vector2(2800f, 380f));

        // rolling hills between the city and the hilltop
        RectTransform hills = NewRect("Hills", holder);
        AddRidge(hills, "HillsImage", HillY, 860, 110, -620f, new Color32(64, 21, 27, 255), new Color32(165, 70, 56, 255), 11, false);
        AddLayer(hills, Vector2.zero, 3f, 26f);

        Image fb = MakeImage("FogB", holder, soft, new Color(0.5f, 0.13f, 0.16f, 0.32f));
        fogB = fb.rectTransform;
        Place(fogB, new Vector2(300f, -430f), new Vector2(2400f, 300f));

        BuildHilltop(holder);

        // keeps the menu readable over the bright mist
        Image shade = MakeImage("MenuShade", holder, soft, new Color(0.04f, 0.01f, 0.02f, 0.5f));
        Place(shade.rectTransform, new Vector2(0f, -70f), new Vector2(1100f, 560f));
    }

    // The hilltop the scene is watched from: a dark ridge, backlit by the sun, with a flat outcrop on the left. The knight
    // stands on the outcrop looking out at the city, beside a tall calvary cross with a crow on it; graves dot the slope.
    private void BuildHilltop(RectTransform parent)
    {
        RectTransform fore = NewRect("Hilltop", parent);
        var body = new Color32(17, 7, 11, 255);
        var rim = new Color32(128, 44, 32, 255);
        AddRidge(fore, "Ridge", GroundY, 840, 140, -620f, body, rim, 23, true);

        Sprite grave = MakeCrossSprite(11, 24, 15, 3, body, rim);
        Sprite smallGrave = MakeCrossSprite(9, 17, 11, 2, body, rim);
        Sprite calvary = MakeCrossSprite(25, 96, 66, 5, body, rim);

        // (x, sprite, scale, tilt)
        PlaceOnGround(fore, grave, -515f, 1f, 7f, 8f);
        PlaceOnGround(fore, smallGrave, -335f, 1f, 12f, 6f);
        PlaceOnGround(fore, smallGrave, 205f, 2f / 3f, -6f, 4f);
        PlaceOnGround(fore, grave, 365f, 1f, 4f, 8f);
        PlaceOnGround(fore, smallGrave, 545f, 1f, -9f, 6f);
        PlaceOnGround(fore, smallGrave, 770f, 2f / 3f, 8f, 4f);
        PlaceOnGround(fore, grave, 915f, 1f, -3f, 8f);

        RectTransform cross = PlaceOnGround(fore, calvary, -805f, 1f, 3f, 12f);

        // the crow sits on top of the calvary cross
        if (art != null && art.crowIdle != null && art.crowIdle.Length > 0)
        {
            crowFrames = art.crowIdle;
            crow = MakeImage("Crow", fore, crowFrames[0], new Color(0.05f, 0.02f, 0.03f, 1f));
            RectTransform rt = crow.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0f);
            Vector3 top = Quaternion.Euler(0f, 0f, cross.localEulerAngles.z) * new Vector3(0f, cross.sizeDelta.y - 2f, 0f);
            rt.anchoredPosition = cross.anchoredPosition + new Vector2(top.x, top.y);
            SetFrame(crow, crowFrames[0], 2f, false);
        }

        // the knight: the player's idle animation, drawn as a silhouette against the sunset
        knightFrames = art != null ? MakeSilhouettes(art.knightIdle) : null;
        if (knightFrames != null)
        {
            knight = MakeImage("Knight", fore, knightFrames[0], new Color(0.045f, 0.018f, 0.028f, 1f));
            RectTransform rt = knight.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(KnightX, GroundY(KnightX) - 6f);
            SetFrame(knight, knightFrames[0], Px, true);
        }

        AddLayer(fore, Vector2.zero, 5f, 0f);
    }

    private void BuildBirds(RectTransform parent)
    {
        RectTransform holder = NewRect("Birds", parent);
        birdFrames = new[]
        {
            MakePixelSprite(new[] { "X.....X", ".X...X.", "..XXX.." }),
            MakePixelSprite(new[] { "..XXX..", ".X.X.X.", "X.....X" }),
        };

        const int n = 9;
        birdImg = new Image[n];
        birdPos = new Vector2[n];
        birdSpeed = new float[n];
        birdPhase = new float[n];
        birdScale = new float[n];
        for (int i = 0; i < n; i++)
        {
            birdImg[i] = MakeImage("Bird" + i, holder, birdFrames[0], new Color(0.17f, 0.04f, 0.06f, 0.85f));
            RectTransform rt = birdImg[i].rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            ResetBird(i, true);
        }
        AddLayer(holder, Vector2.zero, 1.8f, 0f);
    }

    private void ResetBird(int i, bool scatter)
    {
        birdPos[i] = new Vector2(scatter ? Random.Range(-1100f, 1100f) : Random.Range(-1300f, -1150f), Random.Range(-60f, 230f));
        birdSpeed[i] = Random.Range(35f, 75f);
        birdPhase[i] = Random.Range(0f, 1f);
        birdScale[i] = Random.value < 0.4f ? 1f : 2f / 3f;   // a few closer, most farther away
        birdImg[i].rectTransform.sizeDelta = new Vector2(7f, 3f) * Px * birdScale[i];
    }

    private void AddLayer(RectTransform rt, Vector2 basePos, float depth, float drift)
    {
        rt.anchoredPosition = basePos;
        layers.Add(new BackLayer { rt = rt, basePos = basePos, depth = depth, drift = drift });
    }

    private void AddRidge(RectTransform parent, string name, System.Func<float, float> surface, int w, int h, float bottomY,
                          Color32 body, Color32 rim, int seed, bool tufts)
    {
        Image img = MakeImage(name, parent, MakeRidgeSprite(surface, w, h, bottomY, body, rim, seed, tufts), Color.white);
        Place(img.rectTransform, new Vector2(0f, bottomY + h * Px * 0.5f), new Vector2(w * Px, h * Px));
    }

    // a sprite standing on the hilltop at x, leaning a little with the slope
    private static RectTransform PlaceOnGround(RectTransform parent, Sprite s, float x, float scale, float tilt, float sink)
    {
        Image img = MakeImage("Cross", parent, s, Color.white);
        RectTransform rt = img.rectTransform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0f);
        rt.sizeDelta = new Vector2(s.rect.width, s.rect.height) * Px * scale;
        float slope = Mathf.Atan2(GroundY(x + 12f) - GroundY(x - 12f), 24f) * Mathf.Rad2Deg;
        rt.anchoredPosition = new Vector2(x, GroundY(x) - sink);
        rt.localEulerAngles = new Vector3(0f, 0f, slope * 0.5f + tilt);
        return rt;
    }

    // show one frame of an animation: the rect follows the frame's size and (optionally) its pivot
    private static void SetFrame(Image img, Sprite s, float scale, bool usePivot)
    {
        if (img.sprite != s) img.sprite = s;
        RectTransform rt = img.rectTransform;
        rt.sizeDelta = s.rect.size * scale;
        if (usePivot) rt.pivot = new Vector2(s.pivot.x / s.rect.width, s.pivot.y / s.rect.height);
    }

    private static RectTransform NewRect(string name, Transform parent)
    {
        var rt = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = Vector2.zero;
        return rt;
    }

    // the hilltop's surface (reference pixels): a flat outcrop on the left that falls away towards the city
    private static float GroundY(float x)
    {
        float y = Mathf.Lerp(-262f, -470f, Smooth((x + 470f) / 330f));
        y += 55f * Smooth((x - 620f) / 420f);
        y += 7f * Mathf.Sin(x * 0.012f) + 4f * Mathf.Sin(x * 0.033f + 1.3f) + 2f * Mathf.Sin(x * 0.09f + 0.4f);
        return y;
    }

    private static float HillY(float x)
    {
        return -385f + 32f * Mathf.Sin(x * 0.0041f + 0.6f) + 14f * Mathf.Sin(x * 0.011f + 2f) + 5f * Mathf.Sin(x * 0.029f);
    }

    private static float Smooth(float t)
    {
        t = Mathf.Clamp01(t);
        return t * t * (3f - 2f * t);
    }

    private void BuildEmbers()
    {
        var holder = new GameObject("Embers", typeof(RectTransform)).GetComponent<RectTransform>();
        holder.SetParent(root, false);
        Stretch(holder, 0f);

        int n = Mathf.Max(0, emberCount);
        emberRt = new RectTransform[n];
        emberImg = new Image[n];
        emberPos = new Vector2[n];
        emberSpeed = new float[n];
        emberSway = new float[n];
        emberPhase = new float[n];
        emberLife = new float[n];
        emberAge = new float[n];
        emberSize = new float[n];

        for (int i = 0; i < n; i++)
        {
            Image img = MakeImage("Ember", holder, soft, Color.white);
            emberImg[i] = img;
            emberRt[i] = img.rectTransform;
            ResetEmber(i, true);
        }
    }

    private void ResetEmber(int i, bool scatter)
    {
        emberPos[i] = new Vector2(Random.Range(-1000f, 1000f), scatter ? Random.Range(-560f, 560f) : Random.Range(-620f, -540f));
        emberSpeed[i] = Random.Range(40f, 150f);
        emberSway[i] = Random.Range(15f, 70f);
        emberPhase[i] = Random.Range(0f, 6.28f);
        emberLife[i] = Random.Range(6f, 14f);
        emberAge[i] = scatter ? Random.Range(0f, emberLife[i]) : 0f;
        emberSize[i] = Random.Range(5f, 16f);
        var rt = emberRt[i];
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = Vector2.one * emberSize[i];
    }

    private void BuildVignette()
    {
        Image v = MakeImage("Vignette", root, vignette, new Color(0f, 0f, 0f, 1f));
        Stretch(v.rectTransform, 40f);
    }

    private void BuildTitle()
    {
        titleRoot = new GameObject("Title", typeof(RectTransform)).GetComponent<RectTransform>();
        titleRoot.SetParent(root, false);
        Place(titleRoot, new Vector2(0f, 270f), new Vector2(1600f, 300f));

        glowText = MakeText("Glow", titleRoot, gameTitle, 150, titleFont, TextAnchor.MiddleCenter, new Color(1f, 0.4f, 0.12f, 0.3f));
        Place(glowText.rectTransform, Vector2.zero, new Vector2(1600f, 300f));
        var glowOutline = glowText.gameObject.AddComponent<Outline>();
        glowOutline.effectColor = new Color(1f, 0.35f, 0.1f, 0.18f);
        glowOutline.effectDistance = new Vector2(9f, 9f);

        titleText = MakeText("TitleText", titleRoot, gameTitle, 150, titleFont, TextAnchor.MiddleCenter, Parchment);
        Place(titleText.rectTransform, Vector2.zero, new Vector2(1600f, 300f));
        var outline = titleText.gameObject.AddComponent<Outline>();
        outline.effectColor = new Color(0.3f, 0.02f, 0.04f, 0.9f);
        outline.effectDistance = new Vector2(3f, -3f);
        var shadow = titleText.gameObject.AddComponent<Shadow>();
        shadow.effectColor = new Color(0f, 0f, 0f, 0.85f);
        shadow.effectDistance = new Vector2(0f, -8f);

        // ornament under the title: a fading line with a diamond in the middle and one at each end
        Image rule = MakeImage("Rule", root, line, new Color(Gold.r, Gold.g, Gold.b, 0.85f));
        Place(rule.rectTransform, new Vector2(0f, 150f), new Vector2(900f, 6f));
        Image mid = MakeImage("RuleMid", root, diamond, Gold);
        Place(mid.rectTransform, new Vector2(0f, 150f), new Vector2(26f, 26f));
        Image endL = MakeImage("RuleL", root, diamond, new Color(Gold.r, Gold.g, Gold.b, 0.7f));
        Place(endL.rectTransform, new Vector2(-420f, 150f), new Vector2(12f, 12f));
        Image endR = MakeImage("RuleR", root, diamond, new Color(Gold.r, Gold.g, Gold.b, 0.7f));
        Place(endR.rectTransform, new Vector2(420f, 150f), new Vector2(12f, 12f));

        promptText = MakeText("Prompt", root, "PRESS ANY BUTTON", 36, bodyFont, TextAnchor.MiddleCenter, Parchment);
        Place(promptText.rectTransform, new Vector2(0f, -90f), new Vector2(900f, 80f));
        var ps = promptText.gameObject.AddComponent<Shadow>();
        ps.effectColor = new Color(0f, 0f, 0f, 0.9f);
        ps.effectDistance = new Vector2(0f, -3f);

        Text help = MakeText("Help", root, "W S / D-Pad: Select      Enter / A: Confirm      Esc / B: Back", 24, bodyFont, TextAnchor.MiddleCenter, new Color(Parchment.r, Parchment.g, Parchment.b, 0.4f));
        Place(help.rectTransform, new Vector2(0f, -480f), new Vector2(1400f, 40f));
    }

    private void BuildMainMenu()
    {
        mainRoot = new GameObject("MainMenu", typeof(RectTransform), typeof(CanvasGroup)).GetComponent<RectTransform>();
        mainRoot.SetParent(root, false);
        Stretch(mainRoot, 0f);
        mainGroup = mainRoot.GetComponent<CanvasGroup>();

        underline = MakeImage("Underline", mainRoot, line, new Color(Gold.r, Gold.g, Gold.b, 0.6f)).rectTransform;
        Place(underline, new Vector2(0f, -40f), new Vector2(300f, 4f));
        markL = MakeImage("MarkL", mainRoot, diamond, Gold).rectTransform;
        Place(markL, Vector2.zero, new Vector2(20f, 20f));
        markR = MakeImage("MarkR", mainRoot, diamond, Gold).rectTransform;
        Place(markR, Vector2.zero, new Vector2(20f, 20f));

        mainItems = new Text[4];   // 3 main entries + BACK (only shown in the level-select)
        for (int i = 0; i < 4; i++)
        {
            int index = i;
            string lab = i < mainLabels.Length ? mainLabels[i] : "BACK";
            Text t = MakeText("Item" + lab, mainRoot, lab, 62, bodyFont, TextAnchor.MiddleCenter, DimText);
            Place(t.rectTransform, new Vector2(0f, 30f - i * 96f), new Vector2(700f, 90f));
            t.raycastTarget = true;
            var shadow = t.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.9f);
            shadow.effectDistance = new Vector2(0f, -4f);
            AddEvent(t.gameObject, EventTriggerType.PointerEnter, d => { if (stage == Stage.Main) mainSel = index; });
            AddEvent(t.gameObject, EventTriggerType.PointerClick, d => { if (stage == Stage.Main) { mainSel = index; ActivateMain(index); } });
            mainItems[i] = t;
        }

        // start the marker on the first item
        markY = mainItems[0].rectTransform.anchoredPosition.y;
        markX = 150f;
        underlineW = 200f;
        SetMenuMode(false);
    }

    // false: PLAY / OPTIONS / QUIT.  true: the level-select shown after PLAY.
    private void SetMenuMode(bool select)
    {
        selecting = select;
        mainSel = 0;
        itemCount = select ? 4 : 3;
        for (int i = 0; i < mainItems.Length; i++)
        {
            bool on = i < itemCount;
            mainItems[i].gameObject.SetActive(on);
            if (!on) continue;
            mainItems[i].text = select ? selectLabels[i] : mainLabels[i];
            mainItems[i].fontSize = select ? 44 : 62;
            Place(mainItems[i].rectTransform, new Vector2(0f, select ? 100f - i * 90f : 30f - i * 96f), new Vector2(select ? 1400f : 700f, 90f));
        }
        markY = mainItems[0].rectTransform.anchoredPosition.y;
    }

    private void BuildOptions()
    {
        settings = new SettingsMenu(root, true);
    }

    private void BuildLoading()
    {
        var rt = new GameObject("Loading", typeof(RectTransform), typeof(CanvasGroup)).GetComponent<RectTransform>();
        rt.SetParent(root, false);
        Stretch(rt, 0f);
        loadingGroup = rt.GetComponent<CanvasGroup>();

        spinner = MakeImage("Spinner", rt, spinnerFrames != null && spinnerFrames.Length > 0 ? spinnerFrames[0] : diamond, Parchment);
        Place(spinner.rectTransform, new Vector2(800f, -440f), new Vector2(110f, 110f));

        Text label = MakeText("LoadingLabel", rt, "LOADING", 40, bodyFont, TextAnchor.MiddleRight, new Color(Parchment.r, Parchment.g, Parchment.b, 0.85f));
        Place(label.rectTransform, new Vector2(630f, -440f), new Vector2(400f, 60f));
    }

    private void BuildFade()
    {
        fade = MakeImage("Fade", root, null, Color.black);
        Stretch(fade.rectTransform, 0f);
        fade.raycastTarget = false;
        // the fade object has to stay above everything except the loading label, so loading is re-parented on top of it
        loadingGroup.transform.SetAsLastSibling();
    }

    // ------------------------------------------------------------------ update

    private void Update()
    {
        float dt = Time.unscaledDeltaTime;
        time += dt;

        AnimateBackdrop(dt);
        AnimateEmbers(dt);

        switch (stage)
        {
            case Stage.Intro:
                UpdateIntro();
                break;
            case Stage.Prompt:
                UpdatePrompt(dt);
                break;
            case Stage.Main:
                UpdateMain(dt);
                break;
            case Stage.Options:
                UpdateOptions(dt);
                break;
        }

        AnimateTitle();
    }

    private void UpdateIntro()
    {
        SetFade(1f - Mathf.SmoothStep(0f, 1f, time / 1.6f));
        float titleA = Mathf.SmoothStep(0f, 1f, (time - 0.5f) / 1.6f);
        SetTitleAlpha(titleA);
        promptText.color = new Color(Parchment.r, Parchment.g, Parchment.b, 0f);

        if (AnyPress() && time > 0.3f)
        {
            time = Mathf.Max(time, 2.4f);
        }
        if (time >= 2.4f)
        {
            SetFade(0f);
            SetTitleAlpha(1f);
            stage = Stage.Prompt;
        }
    }

    private void UpdatePrompt(float dt)
    {
        float pulse = 0.55f + 0.45f * Mathf.Sin(time * 2.4f);
        promptText.color = new Color(Parchment.r, Parchment.g, Parchment.b, pulse);

        if (AnyPress())
        {
            stage = Stage.Main;
            mainSel = 0;
        }
    }

    private void UpdateMain(float dt)
    {
        menuShow = Mathf.MoveTowards(menuShow, 1f, dt * 2.2f);
        SetGroup(mainGroup, Mathf.SmoothStep(0f, 1f, menuShow));
        mainRoot.anchoredPosition = new Vector2(0f, (1f - menuShow) * -24f);
        promptText.color = new Color(Parchment.r, Parchment.g, Parchment.b, Mathf.Lerp(promptText.color.a, 0f, dt * 12f));

        int ny = NavY();
        if (ny != 0)
        {
            mainSel = (mainSel + ny + itemCount) % itemCount;
        }

        if (selecting && BackPressed())
        {
            SetMenuMode(false);
            return;
        }

        if (SubmitPressed())
        {
            ActivateMain(mainSel);
        }

        UpdateMainVisuals(dt);
    }

    private void ActivateSelect(int index)
    {
        switch (index)
        {
            case 0:   // the start of the game: intro level
                LevelSelect.Pending = LevelSelect.StartPoint.Normal;
                Play(levelSceneName);
                break;
            case 1:   // the Radames level from its normal start
                LevelSelect.Pending = LevelSelect.StartPoint.Normal;
                Play("SampleScene");
                break;
            case 2:   // the hallway before Eviterno's fight (inside the same level)
                LevelSelect.Pending = LevelSelect.StartPoint.Eviterno;
                Play("SampleScene");
                break;
            default:
                SetMenuMode(false);
                break;
        }
    }

    private void ActivateMain(int index)
    {
        if (selecting)
        {
            ActivateSelect(index);
            return;
        }
        switch (index)
        {
            case 0:
                SetMenuMode(true);
                break;
            case 1:
                OpenOptions();
                break;
            default:
                Quit();
                break;
        }
    }

    private void UpdateMainVisuals(float dt)
    {
        for (int i = 0; i < itemCount; i++)
        {
            bool sel = i == mainSel && stage != Stage.Loading;
            Color target = sel ? Gold : DimText;
            mainItems[i].color = Color.Lerp(mainItems[i].color, target, Mathf.Clamp01(dt * 14f));
            float s = Mathf.Lerp(mainItems[i].rectTransform.localScale.x, sel ? 1.1f : 1f, Mathf.Clamp01(dt * 14f));
            mainItems[i].rectTransform.localScale = new Vector3(s, s, 1f);
        }

        Text cur = mainItems[Mathf.Clamp(mainSel, 0, itemCount - 1)];
        float k = Mathf.Clamp01(dt * 14f);
        markY = Mathf.Lerp(markY, cur.rectTransform.anchoredPosition.y, k);
        float spread = cur.preferredWidth * 0.5f * 1.1f + 46f;
        markX = Mathf.Lerp(markX, spread, k);
        underlineW = Mathf.Lerp(underlineW, cur.preferredWidth * 1.1f + 110f, k);

        float bob = Mathf.Sin(time * 3f) * 3f;
        markL.anchoredPosition = new Vector2(-markX - bob, markY);
        markR.anchoredPosition = new Vector2(markX + bob, markY);
        underline.anchoredPosition = new Vector2(0f, markY - 44f);
        underline.sizeDelta = new Vector2(underlineW, 4f);
    }

    private void UpdateOptions(float dt)
    {
        settings.Tick(dt);
        if (settings.CloseRequested)
        {
            CloseOptions();
        }
    }

    // ------------------------------------------------------------- actions

    private void OpenOptions()
    {
        stage = Stage.Options;
        settings.Open();
    }

    private void CloseOptions()
    {
        settings.Hide();
        stage = Stage.Main;
        GameSettings.Save();
    }

    private void ApplyMusicVolume()
    {
        if (menuMusic != null && stage != Stage.Loading)
        {
            menuMusic.volume = menuMusicBase * GameSettings.MusicVolume;
        }
    }

    private void OnDestroy()
    {
        GameSettings.Changed -= ApplyMusicVolume;
    }

    private void Quit()
    {
        PlayerPrefs.Save();
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    private void Play(string scene)
    {
        if (stage == Stage.Loading) return;
        targetScene = scene;
        stage = Stage.Loading;
        StartCoroutine(LoadRoutine());
    }

    private IEnumerator LoadRoutine()
    {
        float startVolume = menuMusic != null ? menuMusic.volume : 0f;
        float t = 0f;
        while (t < 1f)
        {
            t += Time.unscaledDeltaTime / 0.9f;
            SetFade(Mathf.SmoothStep(0f, 1f, t));
            SetGroup(mainGroup, 1f - Mathf.Clamp01(t * 2f));
            if (menuMusic != null) menuMusic.volume = startVolume * (1f - Mathf.Clamp01(t));
            yield return null;
        }
        SetFade(1f);
        SetGroup(mainGroup, 0f);
        SetGroup(loadingGroup, 1f);

        if (!Application.CanStreamedLevelBeLoaded(targetScene))
        {
            Debug.LogError("TitleScreen: scene '" + targetScene + "' can't be loaded. Add it to the Build Profiles scene list.");
            SetGroup(loadingGroup, 0f);
            SetFade(0f);
            if (menuMusic != null) menuMusic.volume = startVolume;
            stage = Stage.Main;
            SetGroup(mainGroup, 1f);
            yield break;
        }

        AsyncOperation op = SceneManager.LoadSceneAsync(targetScene);
        op.allowSceneActivation = false;
        float shown = 0f;
        float spin = 0f;
        while (op.progress < 0.9f || shown < 1.2f)
        {
            shown += Time.unscaledDeltaTime;
            spin += Time.unscaledDeltaTime;
            AnimateSpinner(spin);
            yield return null;
        }
        op.allowSceneActivation = true;
    }

    private void AnimateSpinner(float spin)
    {
        if (spinnerFrames != null && spinnerFrames.Length > 0)
        {
            spinner.sprite = spinnerFrames[(int)(spin * 14f) % spinnerFrames.Length];
        }
        else
        {
            spinner.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -spin * 180f);
        }
    }

    // ------------------------------------------------------------ animation

    private void AnimateBackdrop(float dt)
    {
        Vector2 target = Vector2.zero;
        if (Mouse.current != null)
        {
            Vector2 m = Mouse.current.position.ReadValue();
            target = new Vector2(m.x / Mathf.Max(1f, Screen.width) - 0.5f, m.y / Mathf.Max(1f, Screen.height) - 0.5f);
        }
        parallax = Vector2.Lerp(parallax, target, Mathf.Clamp01(dt * 2.5f));

        // every layer shifts with the mouse by its depth, and drifts very slowly on its own
        float idle = Mathf.Sin(time * 0.09f);
        for (int i = 0; i < layers.Count; i++)
        {
            BackLayer l = layers[i];
            l.rt.anchoredPosition = l.basePos + new Vector2(-parallax.x * parallaxPixels * l.depth + idle * l.drift,
                                                            -parallax.y * parallaxPixels * l.depth * 0.4f);
        }
        if (layers.Count > 0)
        {
            float breathe = 1f + 0.012f * Mathf.Sin(time * 0.18f);
            layers[0].rt.localScale = new Vector3(breathe, breathe, 1f);
        }

        // the sun: a slow pulse and rays that sway
        if (sunGlow != null)
        {
            Color g = sunGlow.color;
            g.a = 0.46f + 0.07f * Mathf.Sin(time * 0.6f);
            sunGlow.color = g;
            for (int i = 0; i < rays.Length; i++)
            {
                rays[i].rectTransform.localEulerAngles = new Vector3(0f, 0f, rayAngle[i] + Mathf.Sin(time * 0.07f + i * 1.7f) * 4f);
                Color c = rays[i].color;
                c.a = 0.04f + 0.025f * Mathf.Sin(time * 0.45f + i * 2.1f);
                rays[i].color = c;
            }
        }

        if (fogA != null)
        {
            fogA.anchoredPosition = new Vector2(Mathf.Sin(time * 0.05f) * 260f - parallax.x * parallaxPixels * 2.6f, -330f + Mathf.Sin(time * 0.13f) * 12f);
            fogB.anchoredPosition = new Vector2(300f - Mathf.Sin(time * 0.04f + 1f) * 320f - parallax.x * parallaxPixels * 3.6f, -430f + Mathf.Sin(time * 0.11f) * 10f);
        }

        // birds flying towards the sun, flapping
        if (birdImg != null)
        {
            for (int i = 0; i < birdImg.Length; i++)
            {
                birdPos[i].x += birdSpeed[i] * dt;
                if (birdPos[i].x > 1200f) ResetBird(i, false);
                float bob = Mathf.Sin(time * 1.3f + birdPhase[i] * 6.28f) * 6f;
                birdImg[i].rectTransform.anchoredPosition = new Vector2(birdPos[i].x, birdPos[i].y + bob);
                bool up = Mathf.Repeat(time * 3.2f + birdPhase[i], 1f) < 0.5f;
                Sprite s = up ? birdFrames[0] : birdFrames[1];
                if (birdImg[i].sprite != s) birdImg[i].sprite = s;
            }
        }

        if (knight != null)
        {
            SetFrame(knight, knightFrames[(int)(time * 9f) % knightFrames.Length], Px, true);
        }

        // the crow looks about every few seconds and otherwise sits still
        if (crow != null)
        {
            int f = (int)(Mathf.Repeat(time + 2f, 6f) * 12f);
            SetFrame(crow, crowFrames[f < crowFrames.Length ? f : 0], 2f, false);
        }
    }

    private void AnimateEmbers(float dt)
    {
        for (int i = 0; i < emberRt.Length; i++)
        {
            emberAge[i] += dt;
            if (emberAge[i] >= emberLife[i] || emberPos[i].y > 620f)
            {
                ResetEmber(i, false);
            }

            emberPos[i].y += emberSpeed[i] * dt;
            float x = emberPos[i].x + Mathf.Sin(time * 0.8f + emberPhase[i]) * emberSway[i];
            emberRt[i].anchoredPosition = new Vector2(x - parallax.x * 40f, emberPos[i].y);

            float u = emberAge[i] / emberLife[i];
            float fadeIn = Mathf.Clamp01(u * 8f);
            float fadeOut = 1f - Mathf.Clamp01((u - 0.55f) / 0.45f);
            float flicker = 0.75f + 0.25f * Mathf.Sin(time * 9f + emberPhase[i] * 3f);
            Color c = Color.Lerp(new Color(1f, 0.72f, 0.28f), new Color(0.9f, 0.18f, 0.1f), u);
            c.a = fadeIn * fadeOut * flicker * 0.85f * Mathf.Clamp01(1f - fade.color.a);
            emberImg[i].color = c;
        }
    }

    private void AnimateTitle()
    {
        float pulse = 0.28f + 0.14f * Mathf.Sin(time * 1.3f);
        float a = titleText.color.a;
        glowText.color = new Color(1f, 0.4f, 0.12f, pulse * a);
        float scale = 1f + (1f - Mathf.SmoothStep(0f, 1f, time / 3f)) * 0.05f;
        titleRoot.localScale = new Vector3(scale, scale, 1f);
    }

    private void SetTitleAlpha(float a)
    {
        titleText.color = new Color(Parchment.r, Parchment.g, Parchment.b, a);
    }

    private void SetFade(float a)
    {
        fade.color = new Color(0f, 0f, 0f, Mathf.Clamp01(a));
    }

    private static void SetGroup(CanvasGroup g, float alpha)
    {
        g.alpha = alpha;
        g.blocksRaycasts = alpha > 0.5f;
        g.interactable = alpha > 0.5f;
    }

    // --------------------------------------------------------------- input

    private static bool AnyPress()
    {
        var kb = Keyboard.current;
        if (kb != null && kb.anyKey.wasPressedThisFrame) return true;
        var mouse = Mouse.current;
        if (mouse != null && (mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame)) return true;
        var pad = Gamepad.current;
        return pad != null && (pad.buttonSouth.wasPressedThisFrame || pad.buttonEast.wasPressedThisFrame ||
                               pad.buttonWest.wasPressedThisFrame || pad.buttonNorth.wasPressedThisFrame ||
                               pad.startButton.wasPressedThisFrame || pad.selectButton.wasPressedThisFrame);
    }

    // -1 = up pressed this frame, +1 = down pressed this frame
    private int NavY()
    {
        int v = 0;
        var kb = Keyboard.current;
        if (kb != null)
        {
            if (kb.upArrowKey.wasPressedThisFrame || kb.wKey.wasPressedThisFrame) v = -1;
            if (kb.downArrowKey.wasPressedThisFrame || kb.sKey.wasPressedThisFrame) v = 1;
        }

        var pad = Gamepad.current;
        if (pad != null)
        {
            if (pad.dpad.up.wasPressedThisFrame) v = -1;
            if (pad.dpad.down.wasPressedThisFrame) v = 1;
            float y = pad.leftStick.y.ReadValue();
            if (y > 0.6f && stickY <= 0.6f) v = -1;
            if (y < -0.6f && stickY >= -0.6f) v = 1;
            stickY = y;
        }
        return v;
    }

    private static float HorizontalValue()
    {
        float h = 0f;
        var kb = Keyboard.current;
        if (kb != null)
        {
            if (kb.leftArrowKey.isPressed || kb.aKey.isPressed) h -= 1f;
            if (kb.rightArrowKey.isPressed || kb.dKey.isPressed) h += 1f;
        }
        var pad = Gamepad.current;
        if (pad != null)
        {
            h += pad.dpad.x.ReadValue();
            float sx = pad.leftStick.x.ReadValue();
            if (Mathf.Abs(sx) > 0.6f) h += sx;
        }
        return Mathf.Clamp(h, -1f, 1f);
    }

    private static bool SubmitPressed()
    {
        var kb = Keyboard.current;
        if (kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame)) return true;
        var pad = Gamepad.current;
        return pad != null && (pad.buttonSouth.wasPressedThisFrame || pad.startButton.wasPressedThisFrame);
    }

    private static bool BackPressed()
    {
        var kb = Keyboard.current;
        if (kb != null && kb.escapeKey.wasPressedThisFrame) return true;
        var pad = Gamepad.current;
        return pad != null && pad.buttonEast.wasPressedThisFrame;
    }

    // ------------------------------------------------------------- builders

    private static Image MakeImage(string name, Transform parent, Sprite sprite, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        var img = go.GetComponent<Image>();
        img.sprite = sprite;
        img.color = color;
        img.raycastTarget = false;
        return img;
    }

    private static Text MakeText(string name, Transform parent, string text, int size, Font font, TextAnchor anchor, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        go.transform.SetParent(parent, false);
        var t = go.GetComponent<Text>();
        t.font = font;
        t.text = text;
        t.fontSize = size;
        t.alignment = anchor;
        t.color = color;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.raycastTarget = false;
        return t;
    }

    private static void Stretch(RectTransform rt, float inset)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(-inset, -inset);
        rt.offsetMax = new Vector2(inset, inset);
    }

    private static void Place(RectTransform rt, Vector2 position, Vector2 size)
    {
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = position;
        rt.sizeDelta = size;
    }

    private static void AddEvent(GameObject go, EventTriggerType type, System.Action<BaseEventData> callback)
    {
        var trigger = go.GetComponent<EventTrigger>();
        if (trigger == null) trigger = go.AddComponent<EventTrigger>();
        var entry = new EventTrigger.Entry { eventID = type };
        entry.callback.AddListener(d => callback(d));
        trigger.triggers.Add(entry);
    }

    // ------------------------------------------------------ generated sprites

    private static Sprite MakeSprite(Texture2D tex)
    {
        tex.Apply();
        return Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
    }

    // A ridge silhouette w x h texels: solid below `surface`, a warm rim along the top where the sun catches it, a few lighter
    // stones just under the edge and (optionally) tufts of grass poking up. Drawn at Px reference pixels per texel.
    private static Sprite MakeRidgeSprite(System.Func<float, float> surface, int w, int h, float bottomY, Color32 body, Color32 rim, int seed, bool tufts)
    {
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "TitleRidge" };
        var px = new Color32[w * h];
        var rng = new System.Random(seed);
        Color32 edge = Color32.Lerp(body, rim, 0.45f);
        Color32 stone = Color32.Lerp(body, rim, 0.22f);
        float left = -w * Px * 0.5f;
        for (int x = 0; x < w; x++)
        {
            float sy = surface(left + (x + 0.5f) * Px);
            int top = Mathf.Clamp(Mathf.FloorToInt((sy - bottomY) / Px), 0, h - 5);
            if (tufts && rng.NextDouble() < 0.1) top += rng.Next(1, 4);
            for (int y = 0; y <= top; y++)
            {
                int depth = top - y;
                Color32 c = body;
                if (depth == 0) c = rim;
                else if (depth == 1) c = edge;
                else if (depth < 9 && rng.NextDouble() < 0.06) c = stone;
                px[y * w + x] = c;
            }
        }
        tex.SetPixels32(px);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0f, 0f, w, h), new Vector2(0.5f, 0.5f), 100f);
    }

    // A cross w x h texels (beam texels thick, arm at armY), lit on its top and right edges. Pivot at the foot.
    private static Sprite MakeCrossSprite(int w, int h, int armY, int beam, Color32 body, Color32 rim)
    {
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "TitleCross" };
        var solid = new bool[w * h];
        int x0 = w / 2 - beam / 2;
        for (int y = 0; y < h; y++)
            for (int x = x0; x < x0 + beam; x++) solid[y * w + x] = true;
        for (int y = armY; y < Mathf.Min(h, armY + beam); y++)
            for (int x = 0; x < w; x++) solid[y * w + x] = true;

        var px = new Color32[w * h];
        Color32 side = Color32.Lerp(body, rim, 0.55f);
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                if (!solid[y * w + x]) continue;
                bool topEdge = y == h - 1 || !solid[(y + 1) * w + x];
                bool rightEdge = x == w - 1 || !solid[y * w + x + 1];
                px[y * w + x] = topEdge ? rim : (rightEdge ? side : body);
            }
        }
        tex.SetPixels32(px);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0f, 0f, w, h), new Vector2(0.5f, 0f), 100f);
    }

    // a tiny white pixel sprite from rows of 'X' (top row first)
    private static Sprite MakePixelSprite(string[] rows)
    {
        int h = rows.Length, w = rows[0].Length;
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "TitlePixels" };
        var px = new Color32[w * h];
        for (int r = 0; r < h; r++)
            for (int x = 0; x < w; x++)
                if (rows[r][x] == 'X') px[(h - 1 - r) * w + x] = new Color32(255, 255, 255, 255);
        tex.SetPixels32(px);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0f, 0f, w, h), new Vector2(0.5f, 0.5f), 100f);
    }

    // a soft beam of light: bright at its root (left), fading along its length and towards both sides
    private static Sprite MakeRaySprite()
    {
        const int w = 128, h = 32;
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, name = "TitleRay" };
        var px = new Color32[w * h];
        for (int y = 0; y < h; y++)
        {
            float v = 1f - Mathf.Abs((y + 0.5f) / h * 2f - 1f);
            for (int x = 0; x < w; x++)
            {
                float u = (x + 0.5f) / w;
                float a = Mathf.Pow(1f - u, 1.4f) * v * v * Mathf.Clamp01(u * 12f);
                px[y * w + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
        }
        tex.SetPixels32(px);
        tex.Apply();
        return MakeSprite(tex);
    }

    // The knight's frames are palette-indexed (black where empty), so they cannot be drawn as they are. This turns every
    // painted pixel white and everything else clear, keeping each frame's rect and pivot, so the knight can be tinted into
    // a silhouette. Works whether or not the sheet is readable.
    private static Sprite[] MakeSilhouettes(Sprite[] frames)
    {
        if (frames == null || frames.Length == 0 || frames[0] == null) return null;
        Texture2D src = frames[0].texture;
        int w = src.width, h = src.height;
        Color32[] read = ReadTexture(src);
        var px = new Color32[w * h];
        for (int i = 0; i < px.Length; i++)
        {
            Color32 c = read[i];
            bool painted = c.a > 8 && (c.r > 2 || c.g > 2 || c.b > 2);
            px[i] = painted ? new Color32(255, 255, 255, 255) : new Color32(0, 0, 0, 0);
        }
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "TitleKnight" };
        tex.SetPixels32(px);
        tex.Apply();

        var result = new Sprite[frames.Length];
        for (int i = 0; i < frames.Length; i++)
        {
            Sprite f = frames[i];
            result[i] = Sprite.Create(tex, f.rect, new Vector2(f.pivot.x / f.rect.width, f.pivot.y / f.rect.height), f.pixelsPerUnit);
        }
        return result;
    }

    private static Color32[] ReadTexture(Texture2D src)
    {
        if (src.isReadable)
        {
            return src.GetPixels32();
        }
        RenderTexture rt = RenderTexture.GetTemporary(src.width, src.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        RenderTexture prev = RenderTexture.active;
        Graphics.Blit(src, rt);
        RenderTexture.active = rt;
        var tmp = new Texture2D(src.width, src.height, TextureFormat.RGBA32, false);
        tmp.ReadPixels(new Rect(0f, 0f, src.width, src.height), 0, 0);
        tmp.Apply();
        RenderTexture.active = prev;
        RenderTexture.ReleaseTemporary(rt);
        Color32[] px = tmp.GetPixels32();
        Destroy(tmp);
        return px;
    }

    // a round soft blob: embers and fog
    private static Sprite MakeSoftSprite(int n, float power)
    {
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "TitleSoft" };
        var px = new Color32[n * n];
        for (int y = 0; y < n; y++)
        {
            for (int x = 0; x < n; x++)
            {
                float dx = (x + 0.5f) / n * 2f - 1f;
                float dy = (y + 0.5f) / n * 2f - 1f;
                float a = Mathf.Pow(Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy)), power);
                px[y * n + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
        }
        tex.SetPixels32(px);
        return MakeSprite(tex);
    }

    // black at the edges and corners, clear in the middle
    private static Sprite MakeVignetteSprite()
    {
        const int n = 128;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "TitleVignette" };
        var px = new Color32[n * n];
        for (int y = 0; y < n; y++)
        {
            for (int x = 0; x < n; x++)
            {
                float dx = (x + 0.5f) / n * 2f - 1f;
                float dy = (y + 0.5f) / n * 2f - 1f;
                float d = Mathf.Sqrt(dx * dx * 0.8f + dy * dy);
                float a = Mathf.Clamp01((d - 0.45f) / 0.85f);
                a = a * a * 0.92f;
                px[y * n + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
        }
        tex.SetPixels32(px);
        return MakeSprite(tex);
    }

    // a thin horizontal rule that fades out towards both ends
    private static Sprite MakeLineSprite()
    {
        const int w = 256, h = 8;
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "TitleLine" };
        var px = new Color32[w * h];
        for (int y = 0; y < h; y++)
        {
            float vy = 1f - Mathf.Abs((y + 0.5f) / h * 2f - 1f);
            for (int x = 0; x < w; x++)
            {
                float u = (x + 0.5f) / w;
                float a = Mathf.Pow(Mathf.Sin(u * Mathf.PI), 0.7f) * Mathf.Clamp01(vy * 3f);
                px[y * w + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
        }
        tex.SetPixels32(px);
        return MakeSprite(tex);
    }

    private static Sprite MakeDiamondSprite()
    {
        const int n = 48;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "TitleDiamond" };
        var px = new Color32[n * n];
        for (int y = 0; y < n; y++)
        {
            for (int x = 0; x < n; x++)
            {
                float dx = Mathf.Abs((x + 0.5f) / n * 2f - 1f);
                float dy = Mathf.Abs((y + 0.5f) / n * 2f - 1f);
                float a = Mathf.Clamp01((1f - (dx + dy)) * 7f);
                px[y * n + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
        }
        tex.SetPixels32(px);
        return MakeSprite(tex);
    }
}

using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// A banner that drops in from the top of the screen to tell the player about a new ability, holds for a few seconds,
/// then lifts away again. Built entirely in code (no prefab needed). Uses real time, so it also works while the game is slowed.
///
///   AbilityUnlockPopup.ShowDoubleJump();   // what CutsceneDirector calls once the first boss's cutscene is over
/// </summary>
public class AbilityUnlockPopup : MonoBehaviour
{
    private const float PanelWidth = 1000f;
    private const float PanelHeight = 236f;
    private const float RestY = -56f;                       // where the banner rests (pixels below the top of the screen)
    private const float HiddenY = PanelHeight + 20f;        // fully above the screen

    private static readonly Color Gold = new Color(0.92f, 0.78f, 0.45f, 1f);
    private static readonly Color GoldDim = new Color(0.66f, 0.58f, 0.44f, 1f);
    private static readonly Color Paper = new Color(0.92f, 0.89f, 0.83f, 1f);

    private string heading, title, line1, line2;
    private float delay, hold;

    public static void ShowDoubleJump(float delay = 0.6f)
    {
        Show("NEW ABILITY",
             "DOUBLE JUMP",
             "Press JUMP again while you are in the air.      SPACE   /   (A)",
             "Clinging to a metal wall gives you the jump back.",
             delay, 8f);
    }

    public static void Show(string heading, string title, string line1, string line2, float delay = 0.5f, float hold = 7f)
    {
        var go = new GameObject("AbilityUnlockPopup");
        var popup = go.AddComponent<AbilityUnlockPopup>();
        popup.heading = heading;
        popup.title = title;
        popup.line1 = line1;
        popup.line2 = line2;
        popup.delay = delay;
        popup.hold = hold;
    }

    private IEnumerator Start()
    {
        yield return Wait(delay);
        while (CutsceneDirector.IsPlaying) yield return null;

        CanvasGroup group;
        RectTransform panel = Build(out group);
        group.alpha = 0f;
        panel.anchoredPosition = new Vector2(0f, HiddenY);

        // drop in with a small overshoot, like a banner being let down
        float t = 0f, dropTime = 0.75f;
        while (t < dropTime)
        {
            t += Time.unscaledDeltaTime;
            float k = Mathf.Clamp01(t / dropTime);
            panel.anchoredPosition = new Vector2(0f, Mathf.LerpUnclamped(HiddenY, RestY, EaseOutBack(k)));
            group.alpha = Mathf.Clamp01(k * 2.5f);
            yield return null;
        }
        panel.anchoredPosition = new Vector2(0f, RestY);
        group.alpha = 1f;

        yield return Wait(hold);

        // lift away
        t = 0f;
        float liftTime = 0.6f;
        while (t < liftTime)
        {
            t += Time.unscaledDeltaTime;
            float k = Mathf.Clamp01(t / liftTime);
            float e = k * k * k;
            panel.anchoredPosition = new Vector2(0f, Mathf.Lerp(RestY, HiddenY, e));
            group.alpha = 1f - Mathf.Clamp01((k - 0.35f) / 0.65f);
            yield return null;
        }
        Destroy(gameObject);
    }

    private static IEnumerator Wait(float seconds)
    {
        float t = 0f;
        while (t < seconds)
        {
            t += Time.unscaledDeltaTime;
            yield return null;
        }
    }

    private static float EaseOutBack(float t)
    {
        const float c1 = 1.70158f, c3 = c1 + 1f;
        float u = t - 1f;
        return 1f + c3 * u * u * u + c1 * u * u;
    }

    // ------------------------------------------------------------------ building the banner
    private RectTransform Build(out CanvasGroup group)
    {
        Canvas canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 30500;   // above the HUD, below the cutscene (31000)
        CanvasScaler scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        GameObject panelObject = new GameObject("Banner", typeof(RectTransform), typeof(CanvasGroup));
        panelObject.transform.SetParent(transform, false);
        RectTransform panel = panelObject.GetComponent<RectTransform>();
        panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 1f);
        panel.pivot = new Vector2(0.5f, 1f);
        panel.sizeDelta = new Vector2(PanelWidth, PanelHeight);
        group = panelObject.GetComponent<CanvasGroup>();
        group.blocksRaycasts = false;
        group.interactable = false;

        // dark plate that fades out at the left and right edges (three stacked, ever-narrower layers)
        AddImage(panel, "PlateOuter", new Color(0.02f, 0.015f, 0.025f, 0.40f), 0f, 0f);
        AddImage(panel, "PlateMid", new Color(0.03f, 0.02f, 0.03f, 0.55f), 40f, 0f);
        AddImage(panel, "PlateCore", new Color(0.04f, 0.03f, 0.04f, 0.78f), 90f, 0f);

        // thin gold rules top and bottom
        AddRule(panel, "RuleTop", 0f);
        AddRule(panel, "RuleBottom", PanelHeight - 2f);

        AddText(panel, "Heading", heading, 22, GoldDim, MenuUi.BodyFont, 22f, 30f);
        AddText(panel, "Title", title, 60, Gold, MenuUi.TitleFont, 52f, 74f);
        AddText(panel, "Line1", line1, 27, Paper, MenuUi.BodyFont, 132f, 36f);
        AddText(panel, "Line2", line2, 22, GoldDim, MenuUi.BodyFont, 176f, 32f);
        return panel;
    }

    private static Image AddImage(RectTransform parent, string name, Color color, float insetX, float insetY)
    {
        GameObject o = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        o.transform.SetParent(parent, false);
        Image img = o.GetComponent<Image>();
        img.color = color;
        img.raycastTarget = false;
        RectTransform rt = img.rectTransform;
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(insetX, insetY);
        rt.offsetMax = new Vector2(-insetX, -insetY);
        return img;
    }

    private static void AddRule(RectTransform parent, string name, float fromTop)
    {
        Image img = AddImage(parent, name, new Color(0.78f, 0.65f, 0.35f, 0.85f), 140f, 0f);
        RectTransform rt = img.rectTransform;
        rt.anchorMin = new Vector2(0f, 1f);
        rt.anchorMax = new Vector2(1f, 1f);
        rt.pivot = new Vector2(0.5f, 1f);
        rt.anchoredPosition = new Vector2(0f, -fromTop);
        rt.sizeDelta = new Vector2(-280f, 2f);
    }

    private static void AddText(RectTransform parent, string name, string text, int size, Color color, Font font, float fromTop, float height)
    {
        GameObject o = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        o.transform.SetParent(parent, false);
        Text t = o.GetComponent<Text>();
        t.font = font;
        t.text = text;
        t.fontSize = size;
        t.color = color;
        t.alignment = TextAnchor.MiddleCenter;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.raycastTarget = false;
        RectTransform rt = t.rectTransform;
        rt.anchorMin = new Vector2(0f, 1f);
        rt.anchorMax = new Vector2(1f, 1f);
        rt.pivot = new Vector2(0.5f, 1f);
        rt.anchoredPosition = new Vector2(0f, -fromTop);
        rt.sizeDelta = new Vector2(-60f, height);
        Shadow shadow = o.AddComponent<Shadow>();
        shadow.effectColor = new Color(0f, 0f, 0f, 0.85f);
        shadow.effectDistance = new Vector2(2f, -2f);
    }
}

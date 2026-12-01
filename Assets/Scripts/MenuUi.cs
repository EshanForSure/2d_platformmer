using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

// Shared toolbox for the menus that are built in code (SettingsMenu and the in-game pause menu): palette, fonts, widget
// builders and keyboard / gamepad navigation. TitleScreen keeps its own private copies of the same helpers.
public static class MenuUi
{
    public static readonly Color Parchment = new Color(0.93f, 0.88f, 0.76f, 1f);
    public static readonly Color Gold = new Color(1f, 0.86f, 0.52f, 1f);
    public static readonly Color DimText = new Color(0.93f, 0.88f, 0.76f, 0.5f);
    public static readonly Color BloodRed = new Color(0.85f, 0.25f, 0.17f, 1f);

    private const string FontDir = "BlasphemousHUD/";
    private static Font bodyFont, titleFont;
    private static Sprite lineSprite, diamondSprite;

    public static Font BodyFont
    {
        get
        {
            if (bodyFont == null)
            {
                bodyFont = Resources.Load<Font>(FontDir + "CompassPro");
                if (bodyFont == null) bodyFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            }
            return bodyFont;
        }
    }

    public static Font TitleFont
    {
        get
        {
            if (titleFont == null)
            {
                titleFont = Resources.Load<Font>(FontDir + "Blasphemy");
                if (titleFont == null) titleFont = BodyFont;
            }
            return titleFont;
        }
    }

    public static Sprite LineSprite
    {
        get
        {
            if (lineSprite == null) lineSprite = MakeLineSprite();
            return lineSprite;
        }
    }

    private static Sprite softSprite;

    // a round soft blob, for glows and shading
    public static Sprite SoftSprite
    {
        get
        {
            if (softSprite == null) softSprite = MakeSoftSprite();
            return softSprite;
        }
    }

    public static Sprite DiamondSprite
    {
        get
        {
            if (diamondSprite == null) diamondSprite = MakeDiamondSprite();
            return diamondSprite;
        }
    }

    // ------------------------------------------------------------------ builders

    // A screen-space canvas (1920x1080 reference) that lives under `parent`.
    public static RectTransform MakeCanvas(Transform parent, string name, int sortingOrder)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        go.transform.SetParent(parent, false);
        var canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = sortingOrder;
        var scaler = go.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        return go.GetComponent<RectTransform>();
    }

    // The double frame used by the options panel: gold edge, dark fill, thin inner line.
    public static void MakeFrame(Transform parent, Vector2 size)
    {
        Image edge = MakeImage("FrameEdge", parent, null, new Color(Gold.r, Gold.g, Gold.b, 0.55f));
        Place(edge.rectTransform, Vector2.zero, size);
        Image fill = MakeImage("FrameFill", parent, null, new Color(0.05f, 0.02f, 0.03f, 0.96f));
        Place(fill.rectTransform, Vector2.zero, size - new Vector2(8f, 8f));
        Image inEdge = MakeImage("FrameInnerEdge", parent, null, new Color(Gold.r, Gold.g, Gold.b, 0.22f));
        Place(inEdge.rectTransform, Vector2.zero, size - new Vector2(40f, 40f));
        Image inFill = MakeImage("FrameInnerFill", parent, null, new Color(0.07f, 0.03f, 0.04f, 1f));
        Place(inFill.rectTransform, Vector2.zero, size - new Vector2(44f, 44f));
    }

    public static Image MakeImage(string name, Transform parent, Sprite sprite, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        var img = go.GetComponent<Image>();
        img.sprite = sprite;
        img.color = color;
        img.raycastTarget = false;
        return img;
    }

    public static Text MakeText(string name, Transform parent, string text, int size, Font font, TextAnchor anchor, Color color)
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

    public static void Stretch(RectTransform rt, float inset)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(-inset, -inset);
        rt.offsetMax = new Vector2(inset, inset);
    }

    public static void Place(RectTransform rt, Vector2 position, Vector2 size)
    {
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = position;
        rt.sizeDelta = size;
    }

    public static void AddEvent(GameObject go, EventTriggerType type, System.Action<BaseEventData> callback)
    {
        var trigger = go.GetComponent<EventTrigger>();
        if (trigger == null) trigger = go.AddComponent<EventTrigger>();
        var entry = new EventTrigger.Entry { eventID = type };
        entry.callback.AddListener(d => callback(d));
        trigger.triggers.Add(entry);
    }

    public static void EnsureEventSystem()
    {
        if (EventSystem.current != null) return;
        new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
    }

    // ------------------------------------------------------------------ generated sprites

    private static Sprite MakeSprite(Texture2D tex)
    {
        tex.Apply();
        return Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
    }

    // a thin horizontal rule that fades out towards both ends
    private static Sprite MakeLineSprite()
    {
        const int w = 256, h = 8;
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "MenuLine" };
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

    private static Sprite MakeSoftSprite()
    {
        const int n = 64;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "MenuSoft" };
        var px = new Color32[n * n];
        for (int y = 0; y < n; y++)
        {
            for (int x = 0; x < n; x++)
            {
                float dx = (x + 0.5f) / n * 2f - 1f;
                float dy = (y + 0.5f) / n * 2f - 1f;
                float a = Mathf.Pow(Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy)), 1.7f);
                px[y * n + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
        }
        tex.SetPixels32(px);
        return MakeSprite(tex);
    }

    private static Sprite MakeDiamondSprite()
    {
        const int n = 48;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "MenuDiamond" };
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

// Keyboard / gamepad navigation shared by the code-built menus.
public class MenuNav
{
    private float stickY;

    // -1 = up pressed this frame, +1 = down pressed this frame (call once per frame per menu: it tracks the stick edge)
    public int Y()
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

    // held left / right, -1..1
    public static float Horizontal()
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

    // Enter / Space / A. (Start is left out on purpose: in the pause menu it means "resume".)
    public static bool Submit()
    {
        var kb = Keyboard.current;
        if (kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame)) return true;
        var pad = Gamepad.current;
        return pad != null && pad.buttonSouth.wasPressedThisFrame;
    }

    // Esc / B
    public static bool Back()
    {
        var kb = Keyboard.current;
        if (kb != null && kb.escapeKey.wasPressedThisFrame) return true;
        var pad = Gamepad.current;
        return pad != null && pad.buttonEast.wasPressedThisFrame;
    }

    // -1 / +1: previous / next tab (Q E, or the gamepad shoulder buttons)
    public static int TabStep()
    {
        int v = 0;
        var kb = Keyboard.current;
        if (kb != null)
        {
            if (kb.qKey.wasPressedThisFrame) v = -1;
            if (kb.eKey.wasPressedThisFrame) v = 1;
        }
        var pad = Gamepad.current;
        if (pad != null)
        {
            if (pad.leftShoulder.wasPressedThisFrame) v = -1;
            if (pad.rightShoulder.wasPressedThisFrame) v = 1;
        }
        return v;
    }
}

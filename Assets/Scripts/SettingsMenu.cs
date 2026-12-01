using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// The settings screen: the title screen's OPTIONS and the pause menu's SETTINGS. Built in code in the title screen's
// parchment-and-gold style. A tab is a list of rows (sliders and choices), so a new setting is one line in BuildTabs.
//
//   W S / D-Pad   select a row          A D / Left Right   change it (hold to repeat on sliders)
//   Q E / LB RB   switch tab            Enter / A          confirm        Esc / B   back
//
// A row can be greyed out while it does not apply (Resolution while fullscreen, Frame Limit while V-Sync is on) and can be hidden
// in a context (Music Volume only exists on the title screen, where the music is).
//
// Usage: new SettingsMenu(parentRect, inTitle); Open(); call Tick(dt) every frame; when CloseRequested turns true, call Hide().
public class SettingsMenu
{
    private enum Kind { Slider, Choice }

    private class Row
    {
        public string label;
        public Kind kind;
        public Func<float> getF;
        public Action<float> setF;
        public Func<string[]> options;
        public Func<int> getI;
        public Action<int> setI;
        public Func<bool> visible;
        public Func<bool> enabled;
    }

    private class RowUi
    {
        public GameObject go;
        public Image bar;
        public Text label, value;
        public RectTransform slider, fill;
    }

    private const int MaxRows = 6;
    private const int TabCount = 3;
    private const float RowTop = 130f, RowStep = 72f;
    private const float SliderX = 130f, SliderInner = 380f;
    private static readonly string[] TabNames = { "AUDIO", "VIDEO", "GAMEPLAY" };
    private static readonly Color Disabled = new Color(0.93f, 0.88f, 0.76f, 0.22f);

    private readonly bool inTitle;
    private readonly List<Row>[] tabs = new List<Row>[TabCount];
    private readonly List<Row> shown = new List<Row>();
    private readonly RowUi[] ui = new RowUi[MaxRows];
    private readonly Text[] tabLabels = new Text[TabCount];
    private readonly MenuNav nav = new MenuNav();

    private CanvasGroup group;
    private RectTransform tabUnderline;
    private Image defaultsBar, backBar;
    private Text defaultsLabel, backLabel;

    private int tab, sel;
    private float show, holdTimer, lastHorizontal, underlineX, underlineW;

    public bool IsOpen { get; private set; }
    public bool CloseRequested { get; private set; }

    public SettingsMenu(RectTransform parent, bool inTitle)
    {
        this.inTitle = inTitle;
        BuildTabs();
        BuildUi(parent);
        SetGroup(0f);
    }

    // ------------------------------------------------------------------ the settings

    private void BuildTabs()
    {
        tabs[0] = new List<Row>
        {
            SliderRow("MASTER VOLUME", () => GameSettings.MasterVolume, GameSettings.SetMasterVolume),
            SliderRow("MUSIC VOLUME", () => GameSettings.MusicVolume, GameSettings.SetMusicVolume, () => inTitle),
            SliderRow("EFFECTS VOLUME", () => GameSettings.EffectsVolume, GameSettings.SetEffectsVolume),
        };

        tabs[1] = new List<Row>
        {
            ChoiceRow("DISPLAY MODE", () => GameSettings.DisplayModes, () => GameSettings.DisplayMode, GameSettings.SetDisplayMode),
            ChoiceRow("RESOLUTION", () => GameSettings.ResolutionLabels, () => GameSettings.ResolutionIndex, GameSettings.SetResolutionIndex,
                      null, () => GameSettings.DisplayMode == 1),
            ChoiceRow("VSYNC", () => GameSettings.OnOff, () => GameSettings.VSync ? 0 : 1, i => GameSettings.SetVSync(i == 0)),
            ChoiceRow("FRAME LIMIT", () => GameSettings.FrameCapLabels, () => GameSettings.FrameCapIndex, GameSettings.SetFrameCapIndex,
                      null, () => !GameSettings.VSync),
            ChoiceRow("GRAPHICS QUALITY", () => GameSettings.QualityNames, () => GameSettings.QualityLevel, GameSettings.SetQualityLevel),
            ChoiceRow("SHOW FPS", () => GameSettings.OnOff, () => GameSettings.ShowFps ? 0 : 1, i => GameSettings.SetShowFps(i == 0)),
        };

        tabs[2] = new List<Row>
        {
            ChoiceRow("DIFFICULTY", () => GameSettings.Difficulties, () => GameSettings.Difficulty, GameSettings.SetDifficulty),
            ChoiceRow("SCREEN SHAKE", () => GameSettings.ShakeLevels, () => GameSettings.ShakeLevel, GameSettings.SetShakeLevel),
            ChoiceRow("HIT STOP", () => GameSettings.OnOff, () => GameSettings.HitStop ? 0 : 1, i => GameSettings.SetHitStop(i == 0)),
            ChoiceRow("SCREEN FLASH", () => GameSettings.FlashLevels, () => GameSettings.FlashLevel, GameSettings.SetFlashLevel),
        };
    }

    private static Row SliderRow(string label, Func<float> get, Action<float> set, Func<bool> visible = null, Func<bool> enabled = null)
    {
        return new Row { label = label, kind = Kind.Slider, getF = get, setF = set, visible = visible, enabled = enabled };
    }

    private static Row ChoiceRow(string label, Func<string[]> options, Func<int> get, Action<int> set, Func<bool> visible = null, Func<bool> enabled = null)
    {
        return new Row { label = label, kind = Kind.Choice, options = options, getI = get, setI = set, visible = visible, enabled = enabled };
    }

    private static bool IsEnabled(Row r)
    {
        return r.enabled == null || r.enabled();
    }

    // ------------------------------------------------------------------ building the UI

    private void BuildUi(RectTransform parent)
    {
        Font body = MenuUi.BodyFont;
        Color gold = MenuUi.Gold, parchment = MenuUi.Parchment;

        var go = new GameObject("Settings", typeof(RectTransform), typeof(CanvasGroup));
        var root = go.GetComponent<RectTransform>();
        root.SetParent(parent, false);
        MenuUi.Stretch(root, 0f);
        group = go.GetComponent<CanvasGroup>();

        Image dim = MenuUi.MakeImage("Dim", root, null, new Color(0f, 0f, 0f, 0.62f));
        MenuUi.Stretch(dim.rectTransform, 0f);
        dim.raycastTarget = true;

        MenuUi.MakeFrame(root, new Vector2(1180f, 820f));

        Text title = MenuUi.MakeText("SettingsTitle", root, "SETTINGS", 84, MenuUi.TitleFont, TextAnchor.MiddleCenter, parchment);
        MenuUi.Place(title.rectTransform, new Vector2(0f, 335f), new Vector2(800f, 110f));

        // tabs: a faint rule under all of them, and a bright underline that slides to the selected one
        Image rule = MenuUi.MakeImage("TabRule", root, MenuUi.LineSprite, new Color(gold.r, gold.g, gold.b, 0.35f));
        MenuUi.Place(rule.rectTransform, new Vector2(0f, 212f), new Vector2(1000f, 5f));
        tabUnderline = MenuUi.MakeImage("TabUnderline", root, MenuUi.LineSprite, new Color(gold.r, gold.g, gold.b, 0.95f)).rectTransform;
        MenuUi.Place(tabUnderline, new Vector2(-300f, 212f), new Vector2(240f, 5f));
        for (int i = 0; i < TabCount; i++)
        {
            int index = i;
            Text t = MenuUi.MakeText("Tab" + i, root, TabNames[i], 50, body, TextAnchor.MiddleCenter, MenuUi.DimText);
            MenuUi.Place(t.rectTransform, new Vector2(-300f + i * 300f, 250f), new Vector2(280f, 64f));
            t.raycastTarget = true;
            MenuUi.AddEvent(t.gameObject, EventTriggerType.PointerClick, d => { if (IsOpen) SwitchTab(index); });
            tabLabels[i] = t;
        }

        // rows: every tab fits in MaxRows, unused ones are hidden
        for (int i = 0; i < MaxRows; i++)
        {
            int index = i;
            float y = RowTop - i * RowStep;

            var rowGo = new GameObject("Row" + i, typeof(RectTransform));
            var rowRt = rowGo.GetComponent<RectTransform>();
            rowRt.SetParent(root, false);
            MenuUi.Stretch(rowRt, 0f);
            var u = new RowUi { go = rowGo };

            u.bar = MenuUi.MakeImage("Bar", rowRt, null, new Color(gold.r, gold.g, gold.b, 0f));
            MenuUi.Place(u.bar.rectTransform, new Vector2(0f, y), new Vector2(1080f, 66f));
            u.bar.raycastTarget = true;
            MenuUi.AddEvent(u.bar.gameObject, EventTriggerType.PointerEnter, d => { if (IsOpen && index < shown.Count) sel = index; });
            MenuUi.AddEvent(u.bar.gameObject, EventTriggerType.PointerClick, d =>
            {
                if (IsOpen && index < shown.Count)
                {
                    sel = index;
                    if (shown[index].kind == Kind.Choice) Adjust(1);
                }
            });

            u.label = MenuUi.MakeText("Label", rowRt, "", 44, body, TextAnchor.MiddleLeft, MenuUi.DimText);
            MenuUi.Place(u.label.rectTransform, new Vector2(-280f, y), new Vector2(460f, 62f));
            u.value = MenuUi.MakeText("Value", rowRt, "", 44, body, TextAnchor.MiddleRight, parchment);
            MenuUi.Place(u.value.rectTransform, new Vector2(300f, y), new Vector2(440f, 62f));

            // slider (only shown on slider rows): gold edge, dark back, blood-red fill, ten ticks
            Image edge = MenuUi.MakeImage("SliderEdge", rowRt, null, new Color(gold.r, gold.g, gold.b, 0.5f));
            MenuUi.Place(edge.rectTransform, new Vector2(SliderX, y), new Vector2(384f, 30f));
            edge.raycastTarget = true;
            u.slider = edge.rectTransform;
            Image back = MenuUi.MakeImage("SliderBack", u.slider, null, new Color(0.13f, 0.03f, 0.05f, 1f));
            MenuUi.Stretch(back.rectTransform, -2f);
            Image fill = MenuUi.MakeImage("SliderFill", u.slider, null, MenuUi.BloodRed);
            u.fill = fill.rectTransform;
            u.fill.anchorMin = new Vector2(0f, 0f);
            u.fill.anchorMax = new Vector2(0f, 1f);
            u.fill.pivot = new Vector2(0f, 0.5f);
            u.fill.anchoredPosition = new Vector2(2f, 0f);
            u.fill.sizeDelta = new Vector2(SliderInner, -4f);
            for (int k = 1; k < 10; k++)
            {
                Image tick = MenuUi.MakeImage("Tick" + k, u.slider, null, new Color(0f, 0f, 0f, 0.55f));
                RectTransform trt = tick.rectTransform;
                trt.anchorMin = new Vector2(0f, 0f);
                trt.anchorMax = new Vector2(0f, 1f);
                trt.pivot = new Vector2(0.5f, 0.5f);
                trt.anchoredPosition = new Vector2(2f + SliderInner / 10f * k, 0f);
                trt.sizeDelta = new Vector2(2f, -4f);
            }
            MenuUi.AddEvent(edge.gameObject, EventTriggerType.PointerEnter, d => { if (IsOpen && index < shown.Count) sel = index; });
            MenuUi.AddEvent(edge.gameObject, EventTriggerType.PointerDown, d => SliderPointer(index, d));
            MenuUi.AddEvent(edge.gameObject, EventTriggerType.Drag, d => SliderPointer(index, d));

            ui[i] = u;
        }

        // bottom buttons
        defaultsBar = MenuUi.MakeImage("DefaultsBar", root, null, new Color(gold.r, gold.g, gold.b, 0f));
        MenuUi.Place(defaultsBar.rectTransform, new Vector2(-240f, -305f), new Vector2(440f, 66f));
        defaultsBar.raycastTarget = true;
        MenuUi.AddEvent(defaultsBar.gameObject, EventTriggerType.PointerEnter, d => { if (IsOpen) sel = shown.Count; });
        MenuUi.AddEvent(defaultsBar.gameObject, EventTriggerType.PointerClick, d => { if (IsOpen) { sel = shown.Count; Activate(); } });
        defaultsLabel = MenuUi.MakeText("DefaultsLabel", root, "RESET TO DEFAULTS", 42, body, TextAnchor.MiddleCenter, MenuUi.DimText);
        MenuUi.Place(defaultsLabel.rectTransform, new Vector2(-240f, -305f), new Vector2(440f, 62f));

        backBar = MenuUi.MakeImage("BackBar", root, null, new Color(gold.r, gold.g, gold.b, 0f));
        MenuUi.Place(backBar.rectTransform, new Vector2(240f, -305f), new Vector2(440f, 66f));
        backBar.raycastTarget = true;
        MenuUi.AddEvent(backBar.gameObject, EventTriggerType.PointerEnter, d => { if (IsOpen) sel = shown.Count + 1; });
        MenuUi.AddEvent(backBar.gameObject, EventTriggerType.PointerClick, d => { if (IsOpen) { sel = shown.Count + 1; Activate(); } });
        backLabel = MenuUi.MakeText("BackLabel", root, "BACK", 42, body, TextAnchor.MiddleCenter, MenuUi.DimText);
        MenuUi.Place(backLabel.rectTransform, new Vector2(240f, -305f), new Vector2(440f, 62f));

        Text hint = MenuUi.MakeText("SettingsHint", root, "W S / D-Pad: Select      A D: Change      Q E / LB RB: Tab      Esc / B: Back", 22, body, TextAnchor.MiddleCenter,
                                    new Color(parchment.r, parchment.g, parchment.b, 0.4f));
        MenuUi.Place(hint.rectTransform, new Vector2(0f, -365f), new Vector2(1100f, 36f));
    }

    // ------------------------------------------------------------------ open / close / update

    public void Open()
    {
        IsOpen = true;
        CloseRequested = false;
        tab = 0;
        sel = 0;
        show = 0f;
        holdTimer = 99f;
        lastHorizontal = 1f;   // ignore a direction that is still held from the menu behind until it is let go
        underlineX = tabLabels[0].rectTransform.anchoredPosition.x;
        underlineW = 200f;
        RefreshRows();
        SetGroup(0f);
    }

    public void Hide()
    {
        IsOpen = false;
        SetGroup(0f);
    }

    public void Tick(float dt)
    {
        if (!IsOpen)
        {
            return;
        }

        show = Mathf.MoveTowards(show, 1f, dt * 5f);
        SetGroup(Mathf.SmoothStep(0f, 1f, show));

        int ny = nav.Y();
        if (ny != 0)
        {
            sel = (sel + ny + shown.Count + 2) % (shown.Count + 2);
        }

        int tabStep = MenuNav.TabStep();
        if (tabStep != 0)
        {
            SwitchTab(tab + tabStep);
        }

        HandleHorizontal(dt);

        if (MenuNav.Submit())
        {
            Activate();
        }
        if (MenuNav.Back())
        {
            CloseRequested = true;
        }

        UpdateVisuals(dt);
    }

    private void SetGroup(float alpha)
    {
        group.alpha = alpha;
        group.blocksRaycasts = alpha > 0.5f;
        group.interactable = alpha > 0.5f;
    }

    private void SwitchTab(int t)
    {
        tab = (t + TabCount) % TabCount;
        sel = 0;
        RefreshRows();
    }

    // left / right: step the selected row (sliders repeat while held, choices step once per press)
    private void HandleHorizontal(float dt)
    {
        float h = MenuNav.Horizontal();
        int dir = h > 0.5f ? 1 : (h < -0.5f ? -1 : 0);
        if (dir == 0)
        {
            holdTimer = 0f;
            lastHorizontal = 0f;
            return;
        }

        if (lastHorizontal == 0f)
        {
            Adjust(dir);
            holdTimer = 0.4f;
        }
        else if (sel < shown.Count && shown[sel].kind == Kind.Slider)
        {
            holdTimer -= dt;
            if (holdTimer <= 0f)
            {
                Adjust(dir);
                holdTimer = 0.08f;
            }
        }
        lastHorizontal = dir;
    }

    private void Adjust(int dir)
    {
        if (sel >= shown.Count)
        {
            // on the two bottom buttons left / right just hops between them
            sel = sel == shown.Count ? shown.Count + 1 : shown.Count;
            return;
        }

        Row r = shown[sel];
        if (!IsEnabled(r))
        {
            return;
        }

        if (r.kind == Kind.Slider)
        {
            r.setF(Mathf.Clamp01(Mathf.Round((r.getF() + dir * 0.05f) * 20f) / 20f));
        }
        else
        {
            int n = r.options().Length;
            r.setI(((r.getI() + dir) % n + n) % n);
        }
        RefreshValues();
    }

    private void Activate()
    {
        if (sel == shown.Count)
        {
            GameSettings.ResetToDefaults();
            RefreshRows();
        }
        else if (sel == shown.Count + 1)
        {
            CloseRequested = true;
        }
        else if (sel < shown.Count && shown[sel].kind == Kind.Choice)
        {
            Adjust(1);
        }
    }

    private void SliderPointer(int index, BaseEventData data)
    {
        if (!IsOpen || index >= shown.Count)
        {
            return;
        }

        Row r = shown[index];
        var p = data as PointerEventData;
        if (r.kind != Kind.Slider || !IsEnabled(r) || p == null)
        {
            return;
        }

        sel = index;
        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(ui[index].slider, p.position, null, out Vector2 local))
        {
            Rect rect = ui[index].slider.rect;
            float v = Mathf.InverseLerp(rect.xMin + 2f, rect.xMax - 2f, local.x);
            r.setF(Mathf.Clamp01(Mathf.Round(v * 20f) / 20f));
            RefreshValues();
        }
    }

    // ------------------------------------------------------------------ showing the current values

    // rebuild the list of rows for the current tab (some may be hidden in this context)
    private void RefreshRows()
    {
        shown.Clear();
        foreach (Row r in tabs[tab])
        {
            if (r.visible == null || r.visible())
            {
                shown.Add(r);
            }
        }

        for (int i = 0; i < MaxRows; i++)
        {
            bool active = i < shown.Count;
            ui[i].go.SetActive(active);
            if (!active)
            {
                continue;
            }
            ui[i].label.text = shown[i].label;
            ui[i].slider.gameObject.SetActive(shown[i].kind == Kind.Slider);
        }

        sel = Mathf.Clamp(sel, 0, shown.Count + 1);
        RefreshValues();
    }

    private void RefreshValues()
    {
        for (int i = 0; i < shown.Count; i++)
        {
            Row r = shown[i];
            RowUi u = ui[i];
            if (r.kind == Kind.Slider)
            {
                float v = Mathf.Clamp01(r.getF());
                u.fill.sizeDelta = new Vector2(SliderInner * v, -4f);
                u.value.text = Mathf.RoundToInt(v * 100f) + "%";
            }
            else
            {
                string[] opts = r.options();
                u.value.text = opts[Mathf.Clamp(r.getI(), 0, opts.Length - 1)];
            }
        }
    }

    private void UpdateVisuals(float dt)
    {
        float k = Mathf.Clamp01(dt * 14f);
        Color gold = MenuUi.Gold;

        for (int i = 0; i < shown.Count; i++)
        {
            Row r = shown[i];
            RowUi u = ui[i];
            bool selected = sel == i;
            bool on = IsEnabled(r);

            u.label.color = Color.Lerp(u.label.color, on ? (selected ? gold : MenuUi.DimText) : Disabled, k);
            u.value.color = on ? (selected ? gold : MenuUi.Parchment) : Disabled;
            Color c = u.bar.color;
            c.a = Mathf.Lerp(c.a, selected ? 0.12f : 0f, k);
            u.bar.color = c;
        }

        bool onDefaults = sel == shown.Count, onBack = sel == shown.Count + 1;
        defaultsLabel.color = Color.Lerp(defaultsLabel.color, onDefaults ? gold : MenuUi.DimText, k);
        backLabel.color = Color.Lerp(backLabel.color, onBack ? gold : MenuUi.DimText, k);
        Color dc = defaultsBar.color; dc.a = Mathf.Lerp(dc.a, onDefaults ? 0.12f : 0f, k); defaultsBar.color = dc;
        Color bc = backBar.color; bc.a = Mathf.Lerp(bc.a, onBack ? 0.12f : 0f, k); backBar.color = bc;

        for (int i = 0; i < TabCount; i++)
        {
            tabLabels[i].color = Color.Lerp(tabLabels[i].color, i == tab ? gold : MenuUi.DimText, k);
        }
        underlineX = Mathf.Lerp(underlineX, tabLabels[tab].rectTransform.anchoredPosition.x, k);
        underlineW = Mathf.Lerp(underlineW, tabLabels[tab].preferredWidth + 70f, k);
        tabUnderline.anchoredPosition = new Vector2(underlineX, 212f);
        tabUnderline.sizeDelta = new Vector2(underlineW, 5f);
    }
}

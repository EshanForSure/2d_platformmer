using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// The player's heads-up display, built in code (no scene setup) and drawn with the Blasphemous 2 HUD art.
// It appears by itself in any scene that has a PlayerController and shows, top-left:
//   MEDALLION - the heavy-weapon (censer) medallion, like the weapon medallion in the game
//   HEALTH    - a long ornate gold bar that grows out from behind the medallion; the remaining health ends in a
//               slanted "\" edge, and a white "chip" marks what you just lost, then wipes away
//   FERVOR    - a long bar built the same way; every notch is one heal's worth. It glides to its value, and drains while ignite (Q) is on
//   FLASKS    - red flasks that fill up as fervor builds; a full flask is one heal you can use (R / left shoulder)
// plus a red flash when you are hit, a pulse at low health and a "YOU DIED" banner.
//
// The art is loaded from Resources/BlasphemousHUD (copied from the exported game by
// Tools > Blasphemous > Copy HUD Assets). Sprites are looked up by their number in the sheet.
public class GameHUD : MonoBehaviour
{
    // canvas units per art pixel (the canvas is 1920x1080, so 3 = the game's chunky pixel-art look)
    private const float S = 3f;
    private const string Dir = "BlasphemousHUD/";

    // How much longer than the original art the bars are, in art pixels (the frames are 43 and 31 wide).
    private const int HealthExtra = 37;
    private const int FervorExtra = 27;
    // How far the end of a bar leans, in art pixels, across its 4 rows. 0 = straight cut, 4 = 45 degrees.
    private const float Slant = 3f;

    // Player-HUD-v2 sheet ("HudV2")
    private const int Medallion = 49;     // censer medallion with the cherub
    private const int HealthFrame = 67;   // ornate gold bar frame (hollow)
    private const int HealthFill = 68;    // red bar
    private const int FervorFrame = 89;   // smaller frame (dark inside)
    private const int FervorFill = 71;    // pink bar
    private const int FervorBack = 72;    // dark purple bar behind it
    // player-HUD sheet ("HudV1")
    private const int FlaskFull = 5;      // red flask
    private const int FlaskEmpty = 23;    // dark flask
    private const int Banner = 62;        // wide dark banner with gold lines

    private static readonly Color Parchment = new Color(0.93f, 0.88f, 0.76f, 1f);
    private static readonly Color Chip = new Color(1f, 1f, 1f, 0.95f);   // the just-lost part of the health bar flashes white
    private static readonly Color IgniteTint = new Color(1f, 0.6f, 0.25f, 1f);
    private static readonly Color LowTint = new Color(1f, 0.55f, 0.45f, 1f);
    private static readonly Color ReadyTint = new Color(0.65f, 0.95f, 1f, 1f);
    private static readonly Color FlaskPart = new Color(0.62f, 0.62f, 0.62f, 1f);
    private static readonly Color HealthBack = new Color(0.13f, 0.03f, 0.05f, 0.95f);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        Ensure();
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    // The HUD lives across scene loads (respawn = reload of the level), and is rebuilt if something destroyed it.
    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        Ensure();
    }

    private static void Ensure()
    {
        if (FindFirstObjectByType<GameHUD>() != null) return;
        GameObject host = new GameObject("GameHUD");
        host.AddComponent<GameHUD>();
        DontDestroyOnLoad(host);
    }

    private PlayerController player;
    private Canvas canvas;
    private RectTransform root;
    private Font textFont, titleFont;
    private Dictionary<int, Sprite> v2, v1;

    private SlantedFill healthFill, healthChip, fervorFill;
    private Image damageFlash, healFlash, deathShade, banner;
    private RectTransform healthTicks, fervorTicks, flaskHolder;
    private Text deathText;
    private Image[] flaskFill;
    private Vector2 healthFillSize, fervorFillSize;

    private float chipHealth = -1f, chipVelocity;
    private float shownPower = -1f, powerVelocity;   // what the fervor bar currently shows (glides to the real value)
    private float shownHealth = -1f, shownVelocity, chipHoldUntil;   // shownHealth = what the red bar currently shows (glides to the real value)
    private float lastHealth = -1f;
    private float damageAlpha, healAlpha, deathAlpha;
    private int builtHealthSegments = -1, builtFlasks = -1;
    private float searchTimer;
    private bool hadPlayer;

    // ------------------------------------------------------------------ build

    private void Awake()
    {
        v2 = LoadSheet(Dir + "HudV2");
        v1 = LoadSheet(Dir + "HudV1");
        Font builtin = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        textFont = Resources.Load<Font>(Dir + "CompassPro") ?? builtin;
        titleFont = Resources.Load<Font>(Dir + "Blasphemy") ?? textFont;

        var go = new GameObject("HUDCanvas");
        go.transform.SetParent(transform, false);
        canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 100;
        var scaler = go.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        BuildScreenEffects(go.transform);

        root = NewRect("Panel", go.transform);
        root.anchorMin = root.anchorMax = root.pivot = new Vector2(0f, 1f);
        root.anchoredPosition = new Vector2(44f, -34f);
        root.sizeDelta = new Vector2(700f, 190f);

        // HEALTH: the long frame, a dark inside, the gold chip and the red fill. The frame's left tip starts behind the
        // medallion (drawn last) so the bar seems to grow out of it. Rows 5-8 of the 14-row frame are the inside.
        Vector2 hPos = new Vector2(122f, -22f);
        BuildLongFrame(root, Sp(v2, HealthFrame), 13, 29, HealthExtra, hPos);
        Vector2 hInnerPos = hPos + new Vector2(6f * S, -5f * S);
        healthFillSize = new Vector2((31 + HealthExtra) * S, 4f * S);
        var hBack = Place("HealthBack", root, null, hInnerPos, healthFillSize);
        hBack.color = HealthBack;
        Sprite redBar = Art(v2, HealthFill);
        healthChip = MakeSlanted("Chip", root, redBar, hInnerPos, healthFillSize);
        healthChip.Sprite = null;   // no art: a plain white block, so the lost part really shows up white
        healthChip.color = Chip;
        healthFill = MakeSlanted("HealthFill", root, redBar, hInnerPos, healthFillSize);
        healthTicks = NewRect("HealthTicks", root);
        PlaceRect(healthTicks, hInnerPos, healthFillSize);

        // FERVOR: same construction, a little shorter and further right
        Vector2 fPos = new Vector2(128f, -72f);
        BuildLongFrame(root, Sp(v2, FervorFrame), 9, 21, FervorExtra, fPos);
        Vector2 fInnerPos = fPos + new Vector2(3f * S, -5f * S);
        fervorFillSize = new Vector2((25 + FervorExtra) * S, 4f * S);
        Place("FervorBack", root, Art(v2, FervorBack), fInnerPos, fervorFillSize);
        fervorFill = MakeSlanted("FervorFill", root, Art(v2, FervorFill), fInnerPos, fervorFillSize);
        fervorTicks = NewRect("FervorTicks", root);
        PlaceRect(fervorTicks, fInnerPos, fervorFillSize);

        // FLASKS (built when the player is found, they depend on its settings)
        flaskHolder = NewRect("Flasks", root);
        flaskHolder.anchorMin = flaskHolder.anchorMax = flaskHolder.pivot = new Vector2(0f, 1f);
        flaskHolder.anchoredPosition = new Vector2(205f, -118f);

        // The medallion goes on top, so the bars appear to come out from behind it.
        Sprite medal = Sp(v2, Medallion);
        Place("Medallion", root, medal, Vector2.zero, SizeOf(medal));

        // Controls hint, bottom-left
        var hint = MakeText("Hint", go.transform, "Click: swing    Right click: power swing    Q: ignite    F: parry    Shift: dash (in air: teleport)    E: teleport    R: heal", 20, TextAnchor.LowerLeft, Vector2.zero, new Vector2(1300f, 30f), textFont);
        hint.rectTransform.anchorMin = hint.rectTransform.anchorMax = hint.rectTransform.pivot = new Vector2(0f, 0f);
        hint.rectTransform.anchoredPosition = new Vector2(44f, 22f);
        hint.color = new Color(Parchment.r, Parchment.g, Parchment.b, 0.55f);
        // the same controls on a controller, one line above
        var padHint = MakeText("PadHint", go.transform, "Pad:  X: swing    Y: power swing    RT: ignite    LT: parry    B: dash (in air: teleport)    RB: teleport    LB: heal    A: jump", 20, TextAnchor.LowerLeft, Vector2.zero, new Vector2(1500f, 30f), textFont);
        padHint.rectTransform.anchorMin = padHint.rectTransform.anchorMax = padHint.rectTransform.pivot = new Vector2(0f, 0f);
        padHint.rectTransform.anchoredPosition = new Vector2(44f, 52f);
        padHint.color = hint.color;
    }

    // Full-screen flashes and the death screen sit behind the panel but over the game.
    private void BuildScreenEffects(Transform parent)
    {
        damageFlash = MakeFullscreen("DamageFlash", parent, new Color(0.9f, 0.05f, 0.05f, 0f));
        healFlash = MakeFullscreen("HealFlash", parent, new Color(0.3f, 1f, 0.5f, 0f));
        damageFlash.sprite = VignetteSprite();   // flashes tint the screen edges, not the whole picture
        healFlash.sprite = VignetteSprite();
        deathShade = MakeFullscreen("DeathShade", parent, new Color(0f, 0f, 0f, 0f));

        // the death banner: the game's dark banner with gold lines, scaled up 4x, with the title over it
        Sprite b = Sp(v1, Banner);
        Vector2 size = b != null ? b.rect.size * 4f : new Vector2(1476f, 180f);
        var rt = NewRect("DeathBanner", parent);
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = Vector2.zero;
        rt.sizeDelta = size;
        banner = rt.gameObject.AddComponent<Image>();
        banner.sprite = b;
        banner.color = new Color(1f, 1f, 1f, 0f);
        banner.raycastTarget = false;

        deathText = MakeText("DeathText", parent, "YOU DIED", 110, TextAnchor.MiddleCenter, Vector2.zero, new Vector2(1200f, 200f), titleFont);
        var r = deathText.rectTransform;
        r.anchorMin = r.anchorMax = r.pivot = new Vector2(0.5f, 0.5f);
        r.anchoredPosition = Vector2.zero;
        deathText.color = new Color(0.8f, 0.1f, 0.12f, 0f);
    }

    private void BuildPlayerWidgets()
    {
        // one notch on the health bar for every point of health, or ten even notches once the pool is large
        int segments = player.MaxHealth <= 12 ? Mathf.Max(1, player.MaxHealth) : 10;
        if (segments != builtHealthSegments)
        {
            builtHealthSegments = segments;
            Clear(healthTicks);
            for (int i = 1; i < segments; i++)
            {
                MakeTick(healthTicks, healthFillSize.x * i / segments, healthFillSize.y, new Color(0f, 0f, 0f, 0.55f));
            }
        }

        int flasks = Mathf.Max(1, player.MaxHealCharges);
        if (flasks != builtFlasks)
        {
            builtFlasks = flasks;
            Clear(flaskHolder);

            Sprite full = Sp(v1, FlaskFull), empty = Sp(v1, FlaskEmpty);
            Vector2 size = SizeOf(full);
            float step = size.x + 3f * S;
            flaskHolder.sizeDelta = new Vector2(flasks * step, size.y);
            flaskFill = new Image[flasks];
            for (int i = 0; i < flasks; i++)
            {
                Place("Empty", flaskHolder, empty, new Vector2(i * step, 0f), size);
                var fill = Place("Fill", flaskHolder, full, new Vector2(i * step, 0f), size);
                fill.type = Image.Type.Filled;
                fill.fillMethod = Image.FillMethod.Vertical;
                fill.fillOrigin = (int)Image.OriginVertical.Bottom;
                fill.fillAmount = 0f;
                flaskFill[i] = fill;
            }

            // a notch on the fervor bar where each heal's worth ends
            Clear(fervorTicks);
            for (int i = 1; i <= flasks; i++)
            {
                float x = fervorFillSize.x * Mathf.Clamp01(player.HealCost * i / Mathf.Max(1f, player.MaxPower));
                if (x >= fervorFillSize.x - 2f) continue;
                MakeTick(fervorTicks, x, fervorFillSize.y, new Color(1f, 1f, 1f, 0.55f));
            }
        }
    }

    // Clear in the middle, solid at the edges.
    private static Sprite vignetteSprite;
    private static Sprite VignetteSprite()
    {
        if (vignetteSprite != null) return vignetteSprite;
        const int n = 128;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, name = "Vignette" };
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(n * 0.5f, n * 0.5f)) / (n * 0.5f);
                float a = Mathf.Clamp01((d - 0.72f) / 0.55f);
                a = a * a * (3f - 2f * a);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        tex.Apply();
        vignetteSprite = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f);
        return vignetteSprite;
    }

    // ----------------------------------------------------------------- update

    private void Update()
    {
        Refresh(Time.unscaledDeltaTime);
    }

    // Public so it can be driven by hand (tests).
    public void Refresh(float dt)
    {
        if (player == null)
        {
            if (hadPlayer)
            {
                hadPlayer = false;
                ResetForNewPlayer();   // the old player is gone (respawn / back to menu): start the bars fresh for the next one
            }
            searchTimer -= dt;
            if (searchTimer <= 0f)
            {
                searchTimer = 0.5f;
                player = FindFirstObjectByType<PlayerController>();
            }
            canvas.enabled = player != null;
            if (player == null) return;
        }
        hadPlayer = true;

        canvas.enabled = true;
        BuildPlayerWidgets();

        float max = Mathf.Max(1, player.MaxHealth);
        float hp = player.CurrentHealth;
        if (lastHealth < 0f) { lastHealth = hp; chipHealth = hp; shownHealth = hp; }

        if (hp < lastHealth) { damageAlpha = 0.5f; chipHoldUntil = Time.unscaledTime + 0.25f; }
        // heal no longer flashes the screen green: the red burst at the crush is the only heal effect
        lastHealth = hp;

        // the red bar glides to the real value (down when hurt, up when healed) instead of jumping a whole notch
        shownHealth = Mathf.SmoothDamp(shownHealth, hp, ref shownVelocity, 0.3f, Mathf.Infinity, dt);
        if (Mathf.Abs(shownHealth - hp) < 0.002f) shownHealth = hp;

        // the white chip marks what was just lost, waits a moment, then wipes away behind the red bar.
        // At zero health there is nothing left to wait for: it follows the red bar straight down, no hold.
        if (hp <= 0f)
        {
            chipHealth = shownHealth;
            chipVelocity = 0f;
        }
        else if (chipHealth > shownHealth)
        {
            if (Time.unscaledTime >= chipHoldUntil)
            {
                chipHealth = Mathf.SmoothDamp(chipHealth, shownHealth, ref chipVelocity, 0.16f, Mathf.Infinity, dt);
                if (chipHealth - shownHealth < 0.002f) chipHealth = shownHealth;
            }
        }
        else
        {
            chipHealth = shownHealth;
            chipVelocity = 0f;
        }

        float frac = Mathf.Clamp01(hp / max);
        healthFill.Fill = Mathf.Clamp01(shownHealth / max);
        healthChip.Fill = Mathf.Clamp01(chipHealth / max);
        bool low = frac <= 0.34f && hp > 0f;
        float pulse = low ? 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 6f) : 0f;
        healthFill.color = Color.Lerp(Color.white, LowTint, pulse);

        // fervor
        if (shownPower < 0f) shownPower = player.Power;
        shownPower = Mathf.SmoothDamp(shownPower, player.Power, ref powerVelocity, 0.25f, Mathf.Infinity, dt);
        if (Mathf.Abs(shownPower - player.Power) < 0.01f) shownPower = player.Power;
        fervorFill.Fill = Mathf.Clamp01(shownPower / Mathf.Max(1f, player.MaxPower));
        if (player.IsIgnited)
        {
            fervorFill.color = Color.Lerp(IgniteTint, Color.white, 0.3f * (0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 9f)));   // burning: the bar glows orange
        }
        else
        {
            fervorFill.color = player.HealCharges > 0 ? Color.Lerp(Color.white, ReadyTint, 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 4f)) : Color.white;
        }

        // flasks: each fills as fervor builds toward one heal; a full one is ready to use
        for (int i = 0; i < flaskFill.Length; i++)
        {
            float amount = Mathf.Clamp01(player.Power / Mathf.Max(1f, player.HealCost) - i);
            flaskFill[i].fillAmount = amount;
            flaskFill[i].color = amount >= 0.999f ? Color.white : FlaskPart;
        }

        // screen flashes
        damageAlpha = Mathf.MoveTowards(damageAlpha, 0f, dt * 0.9f);
        healAlpha = Mathf.MoveTowards(healAlpha, 0f, dt * 0.8f);
        float lowGlow = low && !player.IsHealing ? 0.18f + 0.14f * pulse : 0f;   // no border overlay during the heal
        SetAlpha(damageFlash, Mathf.Max(damageAlpha, lowGlow));
        SetAlpha(healFlash, healAlpha);

        // death screen
        deathAlpha = Mathf.MoveTowards(deathAlpha, player.IsDead ? 1f : 0f, dt * (player.IsDead ? 0.8f : 4f));
        SetAlpha(deathShade, deathAlpha * 0.6f);
        SetAlpha(banner, deathAlpha);
        deathText.color = new Color(0.8f, 0.1f, 0.12f, deathAlpha);
    }

    private void ResetForNewPlayer()
    {
        lastHealth = chipHealth = shownHealth = shownPower = -1f;
        chipVelocity = shownVelocity = powerVelocity = 0f;
        damageAlpha = healAlpha = deathAlpha = 0f;
        builtHealthSegments = builtFlasks = -1;
        SetAlpha(damageFlash, 0f);
        SetAlpha(healFlash, 0f);
        SetAlpha(deathShade, 0f);
        SetAlpha(banner, 0f);
        deathText.color = new Color(0.8f, 0.1f, 0.12f, 0f);
    }

    // ---------------------------------------------------------------- helpers

    // "Player-HUD-v2-spritesheet_49" -> 49
    private static Dictionary<int, Sprite> LoadSheet(string path)
    {
        var map = new Dictionary<int, Sprite>();
        foreach (Sprite s in Resources.LoadAll<Sprite>(path))
        {
            int u = s.name.LastIndexOf('_');
            int id;
            if (u >= 0 && int.TryParse(s.name.Substring(u + 1), out id))
            {
                map[id] = s;
            }
        }
        if (map.Count == 0)
        {
            Debug.LogError("GameHUD: no sprites found in Resources/" + path + " - run Tools > Blasphemous > Copy HUD Assets.");
        }
        return map;
    }

    private static Sprite Sp(Dictionary<int, Sprite> sheet, int id)
    {
        Sprite s;
        return sheet != null && sheet.TryGetValue(id, out s) ? s : null;
    }

    // A sprite cut down to its visible part: one transparent pixel is trimmed off every side (the bar sprites are 1px padded).
    private static Sprite Art(Dictionary<int, Sprite> sheet, int id)
    {
        Sprite s = Sp(sheet, id);
        if (s == null) return null;
        Rect r = s.rect;
        return Sprite.Create(s.texture, new Rect(r.x + 1f, r.y + 1f, r.width - 2f, r.height - 2f), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
    }

    // Builds a frame longer than its art. The sprite is cut in five: left end | one plain column (stretched) | centre
    // ornament | one plain column (stretched) | right end. Columns a and b are the plain ones; extraPx is how many art
    // pixels longer than the original the frame becomes (split between the two stretched columns).
    private static void BuildLongFrame(RectTransform parent, Sprite sheet, int a, int b, int extraPx, Vector2 pos)
    {
        if (sheet == null) return;
        int width = (int)sheet.rect.width;
        float half = extraPx * 0.5f * S;
        float x = pos.x;
        x = AddColumns(parent, sheet, 0, a, x, pos.y, 0f);                       // left end
        x = AddColumns(parent, sheet, a, 1, x, pos.y, half);                     // stretched plain column
        x = AddColumns(parent, sheet, a + 1, b - (a + 1), x, pos.y, 0f);         // centre ornament
        x = AddColumns(parent, sheet, b, 1, x, pos.y, half);                     // stretched plain column
        AddColumns(parent, sheet, b + 1, width - (b + 1), x, pos.y, 0f);         // right end
    }

    private static float AddColumns(RectTransform parent, Sprite sheet, int start, int count, float x, float y, float extraWidth)
    {
        Rect r = sheet.rect;
        Sprite piece = Sprite.Create(sheet.texture, new Rect(r.x + start, r.y, count, r.height), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
        float w = count * S + extraWidth;
        Place("Frame", parent, piece, new Vector2(x, y), new Vector2(w, r.height * S));
        return x + w;
    }

    private static SlantedFill MakeSlanted(string name, Transform parent, Sprite sprite, Vector2 pos, Vector2 size)
    {
        var rt = NewRect(name, parent);
        PlaceRect(rt, pos, size);
        var f = rt.gameObject.AddComponent<SlantedFill>();
        f.Sprite = sprite;
        f.Slant = Slant * S;
        f.Fill = 1f;
        f.raycastTarget = false;
        return f;
    }

    private static Vector2 SizeOf(Sprite s)
    {
        return s != null ? s.rect.size * S : new Vector2(32f, 32f);
    }

    private static void SetAlpha(Image image, float a)
    {
        var c = image.color;
        c.a = a;
        image.color = c;
    }

    private static void Clear(RectTransform holder)
    {
        for (int i = holder.childCount - 1; i >= 0; i--)
        {
            Destroy(holder.GetChild(i).gameObject);
        }
    }

    private static void PlaceRect(RectTransform rt, Vector2 pos, Vector2 size)
    {
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
    }

    private static void MakeTick(RectTransform holder, float x, float height, Color color)
    {
        var rt = NewRect("Tick", holder);
        PlaceRect(rt, new Vector2(x - 1f, 0f), new Vector2(2f, height));
        var img = rt.gameObject.AddComponent<Image>();
        img.color = color;
        img.raycastTarget = false;
    }

    private static RectTransform NewRect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    // A sprite placed top-left at a position / size inside its parent.
    private static Image Place(string name, Transform parent, Sprite sprite, Vector2 pos, Vector2 size)
    {
        var rt = NewRect(name, parent);
        PlaceRect(rt, pos, size);
        var img = rt.gameObject.AddComponent<Image>();
        img.sprite = sprite;
        img.raycastTarget = false;
        return img;
    }

    private Image MakeFullscreen(string name, Transform parent, Color color)
    {
        var rt = NewRect(name, parent);
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
        var img = rt.gameObject.AddComponent<Image>();
        img.color = color;
        img.raycastTarget = false;
        return img;
    }

    private Text MakeText(string name, Transform parent, string text, int size, TextAnchor anchor, Vector2 pos, Vector2 box, Font font)
    {
        var rt = NewRect(name, parent);
        PlaceRect(rt, pos, box);
        var t = rt.gameObject.AddComponent<Text>();
        t.font = font;
        t.fontSize = size;
        t.alignment = anchor;
        t.color = Parchment;
        t.text = text;
        t.supportRichText = true;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.raycastTarget = false;
        var shadow = rt.gameObject.AddComponent<Shadow>();
        shadow.effectColor = new Color(0f, 0f, 0f, 0.85f);
        shadow.effectDistance = new Vector2(1.5f, -1.5f);
        return t;
    }
}

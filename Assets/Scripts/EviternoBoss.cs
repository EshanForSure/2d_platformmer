using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// Eviterno (Blasphemous 2 boss BS10) built from the game's own sprite sheets.
// Phase 1 "First of the Penitents": the red-caped mage. Lobs blood orbs and a big bomb, calls blood lightning,
//   teleports and dashes through the player.
// Phase 2 "Last Desecrator": at half health he drops the cape, the arena turns into the blue-purple vortex and he
//   fights with the sword: combos with a huge crescent, lunges, converging floor waves, the Five Penances pillars,
//   teleport strikes and, when nearly beaten, the dark cage sequence.
[RequireComponent(typeof(Rigidbody2D))]
[RequireComponent(typeof(BoxCollider2D))]
[RequireComponent(typeof(SpriteRenderer))]
public class EviternoBoss : MonoBehaviour
{
    [Serializable]
    public class Clip
    {
        public string name;
        public Sprite[] frames;
    }

    public enum State { Dormant, Intro, Fighting, PhaseChange, Dead }
    public enum Atk { None, OrbVolley, BigBomb, Lightning, TeleDash, HitableOrb, Combo, Lunge, Waves, Penances, TeleCombo, RedChain, Cages }

    [Header("Identity")]
    public string phase1Name = "Eviterno, First of the Penitents";
    public string phase2Name = "Eviterno, Last Desecrator";

    [Header("Stats")]
    public int maxHealth = 160;
    public int health = 160;
    [Range(0.1f, 0.9f)] public float phaseTwoAt = 0.5f;
    [Range(0.05f, 0.6f)] public float cagesAt = 0.3f;

    [Header("Arena")]
    public EviternoArena arena;
    public float groundY = -2.25f;
    public float arenaMinX = -11.5f;
    public float arenaMaxX = 11.5f;
    public float ceilingY = 11f;
    public float wakeDistance = 15f;
    public float wakeDelay = 1.5f;
    [Tooltip("On = the intro and the fight only start when BeginFight() is called (the arena-door trigger of EviternoZone), never by distance or by a timer.")]
    public bool requireTrigger = false;
    [Tooltip("The sword sheets (phase 2 and the transition) are drawn facing LEFT.")]
    public bool spritesFaceLeft = true;
    [Tooltip("The mage sheets (phase 1, including the throne intro) are drawn facing RIGHT: he throws his orbs to the right. Off = faces right.")]
    public bool mageFacesLeft = false;
    [Tooltip("The throne he starts the fight sitting on. Found automatically (arena layer named Throne).")]
    public Transform throne;
    [Tooltip("Where the boss root sits relative to the throne so the seated frames land on the chair.")]
    public Vector2 seatOffset = new Vector2(0.64f, 0.27f);

    [Header("Pacing")]
    [Tooltip("Seconds he holds his ground after the intro cinematic, while the letterbox eases out and the health bar fades in, before the first attack.")]
    [Range(0f, 4f)] public float introSettle = 1.6f;
    [Range(0.3f, 1.2f)] public float tempo = 0.8f;
    [Range(0.3f, 3f)] public float attackGap = 1f;
    [Header("Reaction time (player-friendly pacing)")]
    [Tooltip("Multiplies the speed of every attack animation, wait and movement. Lower = longer wind-ups and more time to react. 1 = the old speed.")]
    [Range(0.4f, 1.2f)] public float reactionScale = 0.8f;
    [Tooltip("Multiplies the rest between attacks. Higher = longer breathing room.")]
    [Range(0.5f, 3f)] public float restScale = 1.25f;
    [Tooltip("Seconds he stands and glows before each attack starts, so the next move is announced. 0 = off.")]
    [Range(0f, 1.5f)] public float tellTime = 0.45f;

    [Header("Float and vanish (Blasphemous 2 style)")]
    [Tooltip("On = the big bomb is cast from up in the air (he floats up, hovers and comes back down) and his teleports fade out and back in instead of cutting. Off = the old behaviour.")]
    public bool floatAndVanish = false;
    [Tooltip("How high he rises for the big bomb, in world units.")]
    [Range(1f, 6f)] public float hoverHeight = 3.2f;
    [Tooltip("How far he drifts up and down while he hovers.")]
    [Range(0f, 0.5f)] public float hoverBob = 0.12f;
    [Tooltip("Seconds the fade takes when he vanishes into a teleport.")]
    [Range(0.05f, 0.6f)] public float vanishTime = 0.22f;

    [Header("Relentless mode (harder)")]
    [Tooltip("On = after every attack he vanishes and reappears somewhere else in the arena, and his attacks fire in wide volleys at many different spots.")]
    public bool relentless = false;
    [Tooltip("Seconds he stays invisible between an attack and his next appearance.")]
    [Range(0.1f, 1.5f)] public float hiddenTime = 0.45f;
    [Tooltip("Small bombs thrown per cast in the orb volley (two more below half health).")]
    [Range(2, 9)] public int volleyShots = 3;
    [Tooltip("Seconds he stays visible and hittable after each attack before he vanishes, so the player can land a hit or two.")]
    [Range(0f, 5f)] public float exposeTime = 2.2f;

    [Header("Damage (player has 1000 hp)")]
    public int dmgOrb = 140;
    public int dmgBomb = 200;
    public int dmgBolt = 210;
    public int dmgDash = 180;
    public int dmgSlash1 = 140;
    public int dmgSlash2 = 150;
    public int dmgSlash3 = 220;
    public int dmgLunge = 200;
    public int dmgWave = 160;
    public int dmgPenance = 210;
    public int dmgCage = 230;

    [Header("Animation clips (filled by the arena builder)")]
    public Clip[] clips;

    public State CurrentState => state;
    public bool IsDead => state == State.Dead;
    public int Phase => phase;
    public int CurrentHealth => health;

    private Rigidbody2D rb;
    private BoxCollider2D box;
    private SpriteRenderer sr;
    private RadamesAudio sfx;
    private EviternoBrain brain;   // adaptive brain (Thompson bandit + Hedge + physics aim, via Python)
    private PlayerController player;
    private Collider2D playerCol;
    private Rigidbody2D playerRb;
    private readonly Dictionary<string, Sprite[]> lib = new Dictionary<string, Sprite[]>();

    private State state = State.Dormant;
    private int phase = 1;
    private bool facingRight;
    private bool invulnerable = true;
    private bool cagesUsed;
    private Coroutine mainRoutine;
    private float loopTick;          // last time MainLoop made progress (watchdog)
    private Atk lastAtk = Atk.None;
    private bool struck;
    private float idleT;
    private float homeX, homeY;
    private SpriteRenderer flashSr;

    // ui
    private float barAlpha, displayHealth, flashTimer, deathTimer;
    private string subtitle = "";
    private float subTimer, subAlpha, barsAlpha, barsTarget, barsFade = 2f;
    private bool showBar, bannerHidden;
    private SpriteRenderer overlay;
    private static Texture2D texBg, texFill, texLag, texEdge, texBlack;
    private static GUIStyle titleStyle, bannerStyle, subStyle;

    // ------------------------------------------------------------ procedural sprites
    private static Sprite[] boltSprites;
    private static Sprite orbSprite, penanceSprite, ringSprite, cageSprite, whiteSprite;

    private static void Stamp(Color[] px, int w, int h, float cx, float cy, float r, Color c)
    {
        int x0 = Mathf.Max(0, (int)(cx - r - 1)), x1 = Mathf.Min(w - 1, (int)(cx + r + 1));
        int y0 = Mathf.Max(0, (int)(cy - r - 1)), y1 = Mathf.Min(h - 1, (int)(cy + r + 1));
        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                float d = Mathf.Sqrt((x + 0.5f - cx) * (x + 0.5f - cx) + (y + 0.5f - cy) * (y + 0.5f - cy));
                float a = Mathf.Clamp01(r - d + 0.5f) * c.a;
                if (a <= 0f) continue;
                var o = px[y * w + x];
                float na = a + o.a * (1f - a);
                px[y * w + x] = new Color(
                    (c.r * a + o.r * o.a * (1f - a)) / Mathf.Max(0.001f, na),
                    (c.g * a + o.g * o.a * (1f - a)) / Mathf.Max(0.001f, na),
                    (c.b * a + o.b * o.a * (1f - a)) / Mathf.Max(0.001f, na), na);
            }
    }

    private static void StampLine(Color[] px, int w, int h, Vector2 a, Vector2 b, float th, Color c)
    {
        int n = Mathf.Max(2, (int)(Vector2.Distance(a, b) * 1.5f));
        for (int i = 0; i <= n; i++) { var p = Vector2.Lerp(a, b, i / (float)n); Stamp(px, w, h, p.x, p.y, th * 0.5f, c); }
    }

    private static Sprite MakeSprite(Color[] px, int w, int h, Vector2 pivot, float ppu)
    {
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        tex.SetPixels(px);
        tex.Apply();
        tex.filterMode = FilterMode.Bilinear;
        tex.wrapMode = TextureWrapMode.Clamp;
        return Sprite.Create(tex, new Rect(0, 0, w, h), pivot, ppu);
    }

    private static Sprite[] Bolts()
    {
        if (boltSprites != null) return boltSprites;
        boltSprites = new Sprite[4];
        int w = 64, h = 512;
        for (int v = 0; v < 4; v++)
        {
            var px = new Color[w * h];
            var rnd = new System.Random(77 + v * 13);
            float x = w / 2f;
            var pts = new List<Vector2> { new Vector2(x, h - 1) };
            for (int y = h - 1; y > 0; y -= 16)
            {
                x = Mathf.Clamp(x + ((float)rnd.NextDouble() - 0.5f) * 30f, 16f, w - 16f);
                pts.Add(new Vector2(x, y - 16));
            }
            pts[pts.Count - 1] = new Vector2(w / 2f, 0f);
            for (int i = 0; i < pts.Count - 1; i++) StampLine(px, w, h, pts[i], pts[i + 1], 12f, new Color(1f, 0.1f, 0.18f, 0.28f));
            for (int i = 0; i < pts.Count - 1; i++) StampLine(px, w, h, pts[i], pts[i + 1], 6f, new Color(1f, 0.2f, 0.28f, 0.85f));
            for (int i = 0; i < pts.Count - 1; i++) StampLine(px, w, h, pts[i], pts[i + 1], 2.2f, new Color(1f, 0.92f, 0.92f, 1f));
            boltSprites[v] = MakeSprite(px, w, h, new Vector2(0.5f, 0f), 32f);
        }
        return boltSprites;
    }

    private static Sprite Orb()
    {
        if (orbSprite != null) return orbSprite;
        int w = 64, h = 64;
        var px = new Color[w * h];
        Stamp(px, w, h, 32, 32, 30f, new Color(1f, 0.1f, 0.2f, 0.25f));
        Stamp(px, w, h, 32, 32, 20f, new Color(1f, 0.15f, 0.25f, 0.6f));
        Stamp(px, w, h, 32, 32, 11f, new Color(1f, 0.5f, 0.55f, 1f));
        Stamp(px, w, h, 32, 32, 5f, new Color(1f, 0.95f, 0.95f, 1f));
        orbSprite = MakeSprite(px, w, h, new Vector2(0.5f, 0.5f), 32f);
        return orbSprite;
    }

    // Tall pin-shaped column of white light edged with pink-red: one of the Five Penances.
    private static Sprite Penance() { return EviternoPillarArt.Pillar(false); }

    private static Sprite PenanceProcedural()
    {
        if (penanceSprite != null) return penanceSprite;
        int w = 64, h = 288;
        var px = new Color[w * h];
        for (int y = 0; y < h; y++)
        {
            float hw = 6f + 17f * Mathf.Exp(-Mathf.Pow((y - 24f) / 24f, 2f)) + 10f * Mathf.Exp(-Mathf.Pow((y - h * 0.8f) / 34f, 2f));
            float tip = Mathf.Clamp01((h - y) / 36f);
            hw *= Mathf.Sqrt(tip);
            for (int x = 0; x < w; x++)
            {
                float d = Mathf.Abs(x + 0.5f - w / 2f);
                float e = hw - d;
                if (e <= 0f) continue;
                float edge = Mathf.Clamp01(e / 4.5f);
                var c = Color.Lerp(new Color(0.95f, 0.28f, 0.38f), new Color(1f, 0.97f, 0.97f), edge);
                c.a = Mathf.Clamp01(e) * Mathf.Lerp(0.55f, 1f, Mathf.Clamp01(y / 30f));
                px[y * w + x] = c;
            }
        }
        penanceSprite = MakeSprite(px, w, h, new Vector2(0.5f, 0f), 32f);
        return penanceSprite;
    }

    private static Sprite Ring() { var f = EviternoFx.Clip(EviternoFx.RingClip()); return f != null && f.Length > 1 ? f[1] : RingProcedural(); }

    private static Sprite RingProcedural()
    {
        if (ringSprite != null) return ringSprite;
        int w = 128, h = 24;
        var px = new Color[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float nx = (x + 0.5f - w / 2f) / (w / 2f - 2f), ny = (y + 0.5f - h / 2f) / (h / 2f - 2f);
                float r = Mathf.Sqrt(nx * nx + ny * ny);
                float a = Mathf.Clamp01(1f - Mathf.Abs(r - 1f) * 9f) + (r < 1f ? 0.12f : 0f);
                if (a > 0f) px[y * w + x] = new Color(1f, 0.3f, 0.35f, Mathf.Clamp01(a));
            }
        ringSprite = MakeSprite(px, w, h, new Vector2(0.5f, 0.5f), 32f);
        return ringSprite;
    }

    // Grey iron cage that drops during the dark sequence.
    private static Sprite Cage() { var c = EviternoFx.Single("fxCage"); return c != null ? c : CageProcedural(); }

    private static Sprite CageProcedural()
    {
        if (cageSprite != null) return cageSprite;
        int w = 80, h = 160;
        var px = new Color[w * h];
        var grey = new Color(0.66f, 0.67f, 0.71f, 1f);
        var dark = new Color(0.30f, 0.30f, 0.34f, 1f);
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                bool inside = x >= 6 && x < w - 6 && y >= 10 && y < h - 26;
                float top = h - 26 + 24f * (1f - Mathf.Pow(Mathf.Abs(x + 0.5f - w / 2f) / (w / 2f - 6f), 1.6f));
                bool dome = y >= h - 26 && x >= 6 && x < w - 6 && y < top;
                if (!inside && !dome) continue;
                bool bar = (x % 11) < 4;
                bool band = (y > 44 && y < 50) || (y > 100 && y < 106) || y < 16;
                bool frame = x < 10 || x >= w - 10;
                if (bar || band || frame || dome && ((x % 11) < 4 || y > h - 8)) px[y * w + x] = (band || frame) ? dark : grey;
            }
        for (int i = 0; i < 6; i++) StampLine(px, w, h, new Vector2(10 + i * 12, 10), new Vector2(10 + i * 12, 0), 3f, grey);
        cageSprite = MakeSprite(px, w, h, new Vector2(0.5f, 0f), 32f);
        return cageSprite;
    }

    private static Sprite White()
    {
        if (whiteSprite != null) return whiteSprite;
        var px = new[] { Color.white, Color.white, Color.white, Color.white };
        whiteSprite = MakeSprite(px, 2, 2, new Vector2(0.5f, 0.5f), 2f);
        return whiteSprite;
    }

    // ------------------------------------------------------------ setup
    private void Awake()
    {
        rb = GetComponent<Rigidbody2D>();
        box = GetComponent<BoxCollider2D>();
        sr = GetComponent<SpriteRenderer>();
        sfx = GetComponent<RadamesAudio>();
        if (sfx == null) sfx = gameObject.AddComponent<RadamesAudio>();
        brain = GetComponent<EviternoBrain>();
        if (brain == null) brain = gameObject.AddComponent<EviternoBrain>();
        rb.freezeRotation = true;
        rb.gravityScale = 3f;
        rb.bodyType = RigidbodyType2D.Kinematic;   // he sits on the throne until the intro ends
        homeX = transform.position.x;
        homeY = transform.position.y;
        rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        rb.interpolation = RigidbodyInterpolation2D.Interpolate;
        sr.sortingOrder = 9;
        health = maxHealth;
        displayHealth = maxHealth;
        if (clips != null)
            foreach (var c in clips)
                if (c != null && !string.IsNullOrEmpty(c.name)) lib[c.name] = c.frames;
        box.size = new Vector2(1.1f, 2.1f);
        box.offset = new Vector2(0f, 1.05f);
        EviternoFx.SetLibrary(lib);
        Face(false);
    }

    private void Start()
    {
        FindPlayer();
        if (throne == null && arena != null && arena.cryptLayers != null)
            foreach (var l in arena.cryptLayers) if (l != null && l.name == "Throne") { throne = l.transform; break; }
        if (throne != null)
        {
            transform.position = new Vector3(throne.position.x + seatOffset.x, groundY + seatOffset.y, 0f);
            rb.gravityScale = 0f;              // stays on the seat until he stands up
            rb.linearVelocity = Vector2.zero;
        }
        FaceIntro();
        SeatPose(0);
        StartCoroutine(Sequence());
    }

    private Sprite[] Frames(string n) { return lib.TryGetValue(n, out var f) ? f : null; }

    private float Dir => facingRight ? 1f : -1f;
    // Phase 1 uses the mage sheets, phase 2 the sword sheets, and they are drawn facing opposite ways.
    private bool SheetFacesLeft => phase == 1 ? mageFacesLeft : spritesFaceLeft;
    private bool FlipNow => SheetFacesLeft ? facingRight : !facingRight;
    private float TempoNow => tempo * reactionScale * (phase == 2 ? 1.12f : 1f);
    private Vector3 Hand => transform.position + new Vector3(Dir * 0.9f, 1.7f, 0f);
    private static readonly Color Red = new Color(1f, 0.25f, 0.3f, 0.9f);
    private static readonly Color Cyan = new Color(0.45f, 0.8f, 1f, 0.9f);
    private static readonly Color Rock = new Color(0.32f, 0.27f, 0.27f, 0.8f);

    private bool triggered;

    // Called by EviternoZone when the player walks through the arena door. Starts the intro cinematic; the fight follows it.
    public void BeginFight() { triggered = true; }

    private void FindPlayer()
    {
        if (player != null) return;
        player = UnityEngine.Object.FindAnyObjectByType<PlayerController>();
        if (player != null)
        {
            playerCol = player.GetComponent<Collider2D>();
            playerRb = player.GetComponent<Rigidbody2D>();
            if (playerCol != null) Physics2D.IgnoreCollision(playerCol, box, true);
        }
    }

    private float PlayerDx => player != null ? player.transform.position.x - transform.position.x : 0f;
    private bool PlayerAlive => player != null && !player.IsDead;

    private float PredictedX(float seconds)
    {
        if (!PlayerAlive) return transform.position.x;
        float vx = playerRb != null ? playerRb.linearVelocity.x : 0f;
        float x = Mathf.Clamp(player.transform.position.x + vx * seconds, arenaMinX + 1f, arenaMaxX - 1f);
        return brain != null ? brain.PredictX(seconds, x) : x;   // Python's physics aim, blended with this estimate
    }

    private void Face(bool right)
    {
        facingRight = right;
        sr.flipX = FlipNow;
    }

    // The intro is a mage sheet: turn it toward the player like the rest of phase 1.
    private void FaceIntro()
    {
        FindPlayer();
        Face(PlayerAlive && PlayerDx > 0f);
    }

    private void FacePlayer()
    {
        if (!PlayerAlive || Mathf.Abs(PlayerDx) < 0.6f) return;
        Face(PlayerDx > 0f);
    }

    private void StopMoving() { rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y); }

    private void ClampToArena()
    {
        var p = transform.position;
        float x = Mathf.Clamp(p.x, arenaMinX + 1.2f, arenaMaxX - 1.2f);
        if (!Mathf.Approximately(x, p.x))
        {
            transform.position = new Vector3(x, p.y, p.z);
            rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
        }
    }

    // Plays a clip. tick(frame) runs every update; onFrame(frame) runs once when each frame first appears.
    private IEnumerator Anim(string clip, float fps, Action<int> tick = null, Action<int> onFrame = null, bool reverse = false)
    {
        var fr = Frames(clip);
        if (fr == null || fr.Length == 0) yield break;
        float t = 0f;
        int last = -1;
        while (true)
        {
            int f = Mathf.FloorToInt(t * fps);
            if (f >= fr.Length) break;
            sr.sprite = fr[reverse ? fr.Length - 1 - f : f];
            if (onFrame != null) for (int k = last + 1; k <= f; k++) onFrame(k);
            last = f;
            tick?.Invoke(f);
            t += Time.deltaTime * (state == State.Fighting ? TempoNow : 1f);
            yield return null;
        }
    }

    // Like Anim, but plays only frames from..to (inclusive) of a clip.
    private IEnumerator AnimRange(string clip, int from, int to, float fps, Action<int> tick = null, Action<int> onFrame = null)
    {
        var fr = Frames(clip);
        if (fr == null || fr.Length == 0) yield break;
        from = Mathf.Clamp(from, 0, fr.Length - 1);
        to = Mathf.Clamp(to, from, fr.Length - 1);
        int count = to - from + 1;
        float t = 0f;
        int last = from - 1;
        while (true)
        {
            int f = from + Mathf.FloorToInt(t * fps);
            if (f > to) break;
            sr.sprite = fr[f];
            if (onFrame != null) for (int k = last + 1; k <= f; k++) onFrame(k);
            last = f;
            tick?.Invoke(f);
            t += Time.deltaTime * (state == State.Fighting ? TempoNow : 1f);
            yield return null;
        }
    }

    private void Strike(float x0, float x1, float y0, float y1, int dmg)
    {
        if (struck || !PlayerAlive || playerCol == null) return;
        float cx = transform.position.x + Dir * (x0 + x1) * 0.5f;
        float cy = transform.position.y + (y0 + y1) * 0.5f;
        var b = new Bounds(new Vector3(cx, cy, 0f), new Vector3(Mathf.Abs(x1 - x0), Mathf.Abs(y1 - y0), 50f));
        if (b.Intersects(playerCol.bounds))
        {
            struck = true;
            player.TakeDamage(dmg, Dir);
            EviternoFx.HitSpark(playerCol.bounds.center, Dir);
            EviternoFx.HitStop(0.06f);
            Shake(0.18f, 0.2f);
        }
    }

    private static void Shake(float i, float d) { CameraFollow.Shake(i, d); }

    private void Snd(RadamesAudio.Id id, float vol = 1f, float pitch = 1f)
    {
        if (sfx != null) sfx.Play(id, transform.position.x, vol, pitch);
    }

    private void SndAt(RadamesAudio.Id id, float x, float vol = 1f, float pitch = 1f)
    {
        if (sfx != null) sfx.Play(id, x, vol, pitch);
    }

    private RadamesFx Fx(string clip, Vector3 pos, float fps, float scale, bool flip = false, bool loop = false, int order = 12)
    {
        var fr = Frames(clip);
        if (fr == null || fr.Length == 0) return null;
        return RadamesFx.Spawn(fr, pos, fps, scale, flip, loop, order);
    }

    private void Say(string line, float seconds) { subtitle = line; subTimer = seconds; }

    // ------------------------------------------------------------ flow
    // The intro sheet is drawn around the throne seat, not around his feet, so each frame is lifted until its lowest
    // point (the cloak hem when seated) rests on the floor.
    private void SeatPose(int frame)
    {
        var fr = Frames("mIntro");
        if (fr == null || fr.Length == 0) return;
        SeatSprite(fr[Mathf.Clamp(frame, 0, fr.Length - 1)]);
    }

    private void SeatSprite(Sprite s)
    {
        sr.sprite = s;
        float lift = Mathf.Max(0f, -s.bounds.min.y);
        transform.position = new Vector3(homeX + SeatShift, homeY + lift, 0f);
    }

    // The intro sheet is drawn with him seated left of the sprite pivot. When it is mirrored to face the player, it is
    // mirrored around the seat (not around the pivot), so he stays on the throne and then steps off toward the player.
    private float seatAxis = float.NaN;
    private float SeatShift
    {
        get
        {
            if (float.IsNaN(seatAxis))
            {
                var fr = Frames("mIntro");
                seatAxis = fr != null && fr.Length > 30 ? fr[30].bounds.center.x : 0f;
            }
            return sr.flipX ? 2f * seatAxis : 0f;
        }
    }

    private IEnumerator Sequence()
    {
        float wait = 0f, seatT = 0f;
        while (true)
        {
            wait += Time.deltaTime;
            seatT += Time.deltaTime;
            FaceIntro();                                          // seated and rising: look at the player, not at the wall
            SeatPose(Mathf.FloorToInt(seatT * 7f) % 13);          // seated on the throne, cloak stirring
            FindPlayer();
            if (requireTrigger) { if (triggered && wait >= wakeDelay) break; yield return null; continue; }
            bool near = PlayerAlive && Mathf.Abs(PlayerDx) < wakeDistance;
            if (wait >= wakeDelay && near) break;
            if (wait >= wakeDelay * 6f) break;
            yield return null;
        }

        state = State.Intro;
        FaceIntro();
        barsTarget = 1f;
        Snd(RadamesAudio.Id.IntroRumble, 0.8f);
        Say("For I am the First Penitent, and you... shall be the last.", 4.5f);

        // frames 13-60: he rises, the cloak falls away and he leaps down; 61+ goes back to the seat, so it is skipped
        var intro = Frames("mIntro");
        int a = 13, b = intro != null ? Mathf.Min(60, intro.Length - 1) : 0;
        float t = 0f;
        int last = a - 1;
        while (intro != null && a + Mathf.FloorToInt(t * 12f) <= b)
        {
            int f = a + Mathf.FloorToInt(t * 12f);
            SeatSprite(intro[f]);
            for (int k = last + 1; k <= f; k++)
            {
                if (k == 20) { Snd(RadamesAudio.Id.SlamImpact, 0.5f, 0.8f); Shake(0.1f, 0.3f); }
                if (k == 52) Snd(RadamesAudio.Id.SwingFast, 0.7f, 0.9f);
                if (k == 59) { Snd(RadamesAudio.Id.SlamImpact, 0.8f); Shake(0.15f, 0.3f); }
            }
            last = f;
            t += Time.deltaTime;
            yield return null;
        }
        transform.position = new Vector3(homeX + SeatShift, homeY, 0f);
        rb.bodyType = RigidbodyType2D.Dynamic;
        rb.linearVelocity = Vector2.zero;
        FacePlayer();

        // breather between the cinematic and the fight: he stands facing the player while the letterbox eases out
        // and the health bar fades in, then the first attack comes
        barsTarget = 0f;
        barsFade = 1f / Mathf.Max(0.3f, introSettle * 0.8f);
        showBar = true;
        yield return Idle(introSettle, true);
        barsFade = 2f;
        invulnerable = false;
        state = State.Fighting;
        mainRoutine = StartCoroutine(MainLoop());
    }

    private IEnumerator MainLoop()
    {
        while (state == State.Fighting)
        {
            loopTick = Time.time;
            if (!PlayerAlive) { yield return Idle(0.3f, false); continue; }
            FacePlayer();
            float dist = Mathf.Abs(PlayerDx);
            yield return PickAttack(dist);
            if (relentless && state == State.Fighting && PlayerAlive)
            {
                yield return Idle(exposeTime, true);
                if (state == State.Fighting && PlayerAlive) yield return Relocate();
            }
            float rest = (phase == 1 ? UnityEngine.Random.Range(1.0f, 1.6f) : UnityEngine.Random.Range(0.7f, 1.2f)) * attackGap * restScale;
            if (relentless) rest *= 0.45f;
            yield return Idle(rest, true);
        }
    }

    private IEnumerator PickAttack(float dist)
    {
        var ids = new List<Atk>();
        var acts = new List<Func<IEnumerator>>();
        var w = new List<float>();
        void Add(Atk id, Func<IEnumerator> a, float weight) { ids.Add(id); acts.Add(a); w.Add(weight); }

        if (phase == 1)
        {
            if (dist < 5f) { Add(Atk.TeleDash, TeleDash, 2.5f); Add(Atk.Lightning, Lightning, 2f); Add(Atk.OrbVolley, OrbVolley, 1.5f); Add(Atk.BigBomb, BigBomb, 1f); }
            else if (dist < 10f) { Add(Atk.OrbVolley, OrbVolley, 2.5f); Add(Atk.BigBomb, BigBomb, 2f); Add(Atk.Lightning, Lightning, 2f); Add(Atk.TeleDash, TeleDash, 1.5f); }
            else { Add(Atk.BigBomb, BigBomb, 2.5f); Add(Atk.OrbVolley, OrbVolley, 2f); Add(Atk.Lightning, Lightning, 2f); Add(Atk.TeleDash, TeleDash, 2f); }
        }
        else
        {
            if (!cagesUsed && health <= Mathf.RoundToInt(maxHealth * cagesAt)) { cagesUsed = true; yield return Cages(); yield break; }
            if (dist < 6.5f) { Add(Atk.Combo, Combo, 3f); Add(Atk.Lunge, Lunge, 1.5f); Add(Atk.Waves, Waves, 1.5f); Add(Atk.Penances, Penances, 2f); Add(Atk.TeleCombo, TeleCombo, 1f); }
            else { Add(Atk.Lunge, Lunge, 2.5f); Add(Atk.TeleCombo, TeleCombo, 2.5f); Add(Atk.Waves, Waves, 2f); Add(Atk.Penances, Penances, 2.5f); Add(Atk.Combo, Combo, 0.5f); }
        }

        if (phase == 1 && dist > 4f) Add(Atk.HitableOrb, HitableOrb, 1.6f);
        if (phase == 2) Add(Atk.RedChain, RedChain, 1.6f);

        for (int i = 0; i < ids.Count; i++) if (ids[i] == lastAtk && ids.Count > 1) w[i] *= 0.15f;
        int pick;
        if (brain != null) pick = brain.Choose(ids, w);   // bandit when Python is up, otherwise the same weighted dice
        else
        {
            float total = 0f;
            foreach (float x in w) total += x;
            float r = UnityEngine.Random.value * total;
            pick = w.Count - 1;
            for (int i = 0; i < w.Count; i++) { r -= w[i]; if (r <= 0f) { pick = i; break; } }
        }
        lastAtk = ids[pick];
        yield return Tell();
        if (brain != null) brain.BeginAttack(ids[pick]);
        yield return acts[pick]();
        if (brain != null) brain.EndAttack();
    }

    // A short, visible pause before each attack so the player can see one is coming.
    private IEnumerator Tell()
    {
        if (tellTime <= 0f || state != State.Fighting) yield break;
        FacePlayer();
        Snd(RadamesAudio.Id.ChargeWarn, 0.5f, phase == 1 ? 1.2f : 1.4f);
        EviternoFx.Flash(transform.position + new Vector3(0f, 1.3f, 0f), phase == 1 ? Red : Cyan, 2.4f, tellTime);
        yield return Idle(tellTime * (phase == 2 ? 0.8f : 1f), false);
    }

    private IEnumerator Idle(float seconds, bool watchBehind)
    {
        float t = 0f;
        var idle = Frames(phase == 1 ? "mIdle" : "sIdle");
        while (t < seconds)
        {
            StopMoving();
            if (idle != null && idle.Length > 0)
            {
                idleT += Time.deltaTime;
                sr.sprite = idle[Mathf.FloorToInt(idleT * 10f) % idle.Length];
            }
            if (watchBehind && PlayerAlive && Mathf.Abs(PlayerDx) > 1.5f && (PlayerDx > 0f) != facingRight) Face(PlayerDx > 0f);
            t += Time.deltaTime;
            yield return null;
        }
    }

    // ------------------------------------------------------------ teleporting
    // ------------------------------------------------------------ floating and vanishing
    private bool hovering;
    private float hoverTopY, hoverRestY;

    private void EndHover()
    {
        if (!hovering) return;
        hovering = false;
        rb.gravityScale = 3f;
    }

    private void HoverBob()
    {
        if (!hovering) return;
        float y = hoverTopY + Mathf.Sin(Time.time * 3.2f) * hoverBob;
        transform.position = new Vector3(transform.position.x, y, 0f);
        rb.linearVelocity = Vector2.zero;
    }

    private void HoverIdleSprite()
    {
        var idle = Frames(phase == 1 ? "mIdle" : "sIdle");
        if (idle == null || idle.Length == 0) return;
        idleT += Time.deltaTime;
        sr.sprite = idle[Mathf.FloorToInt(idleT * 10f) % idle.Length];
    }

    // He lifts off the floor and hangs in the air, drifting gently, so the big bomb is cast from above.
    private IEnumerator HoverUp()
    {
        float baseY = transform.position.y;
        hoverRestY = baseY;
        hoverTopY = baseY + hoverHeight;
        hovering = true;
        rb.gravityScale = 0f;
        rb.linearVelocity = Vector2.zero;
        Snd(RadamesAudio.Id.ChargeWarn, 0.7f, 0.9f);
        EviternoFx.Shock(transform.position + Vector3.up * 0.15f, Red, 0.5f, 3f, 0.3f);
        EviternoFx.Dust(transform.position + Vector3.up * 0.1f, 6, Rock, 1.4f, 1.2f);
        float dur = 0.7f / TempoNow, t = 0f;
        while (t < dur)
        {
            t += Time.deltaTime;
            float k = Mathf.SmoothStep(0f, 1f, t / dur);
            transform.position = new Vector3(transform.position.x, Mathf.Lerp(baseY, hoverTopY, k), 0f);
            rb.linearVelocity = Vector2.zero;
            FacePlayer();
            HoverIdleSprite();
            yield return null;
        }
    }

    private IEnumerator HoverDown()
    {
        if (!hovering) yield break;
        float from = transform.position.y, dur = 0.45f / TempoNow, t = 0f;
        while (t < dur)
        {
            t += Time.deltaTime;
            float k = Mathf.Clamp01(t / dur);
            transform.position = new Vector3(transform.position.x, Mathf.Lerp(from, hoverRestY, k * k), 0f);
            rb.linearVelocity = Vector2.zero;
            HoverIdleSprite();
            yield return null;
        }
        transform.position = new Vector3(transform.position.x, hoverRestY, 0f);
        EndHover();
        Snd(RadamesAudio.Id.SlamImpact, 0.5f, 1.1f);
        EviternoFx.Dust(transform.position + Vector3.up * 0.1f, 6, Rock, 1.4f, 1.2f);
        Shake(0.1f, 0.2f);
    }

    // Fades his body in or out (used when he vanishes into a teleport).
    private IEnumerator FadeBody(float from, float to, float dur)
    {
        float t = 0f;
        while (t < dur)
        {
            t += Time.deltaTime;
            sr.color = new Color(1f, 1f, 1f, Mathf.Lerp(from, to, t / dur));
            yield return null;
        }
        sr.color = new Color(1f, 1f, 1f, to);
    }

    private IEnumerator TeleportTo(float x, float hiddenExtra = 0f)
    {
        x = Mathf.Clamp(x, arenaMinX + 1.6f, arenaMaxX - 1.6f);
        StopMoving();
        Snd(RadamesAudio.Id.ChargeWarn, 0.6f, 1.5f);
        if (phase == 1)
        {
            Fx("mTele", transform.position, 24f, 1f, FlipNow, false, 11);
            EviternoFx.Flash(transform.position + Vector3.up, Red, 3.2f, 0.3f);
            if (floatAndVanish) yield return FadeBody(1f, 0f, vanishTime); else yield return new WaitForSeconds(0.12f);
            sr.enabled = false;
            yield return new WaitForSeconds(0.2f + hiddenExtra);
            transform.position = new Vector3(x, transform.position.y, 0f);
            FacePlayer();
            Fx("mTeleFront", transform.position, 24f, 1f, FlipNow, false, 11);
            EviternoFx.Flash(transform.position + Vector3.up, Red, 3.6f, 0.35f);
            EviternoFx.Sparks(transform.position + Vector3.up, 0f, 8, Red, 6f);
            sr.enabled = true;
            if (floatAndVanish) yield return FadeBody(0f, 1f, vanishTime * 0.8f); else yield return new WaitForSeconds(0.1f);
        }
        else
        {
            EviternoFx.Shock(transform.position + Vector3.up * 0.15f, Cyan, 0.6f, 3.4f, 0.35f);
            EviternoFx.Flash(transform.position + Vector3.up, Cyan, 2.6f, 0.3f);
            yield return Anim("sTele", 40f);
            sr.enabled = false;
            yield return new WaitForSeconds(0.12f + hiddenExtra);
            transform.position = new Vector3(x, transform.position.y, 0f);
            FacePlayer();
            sr.enabled = true;
            EviternoFx.Shock(transform.position + Vector3.up * 0.15f, Cyan, 0.6f, 3.4f, 0.35f);
            EviternoFx.Flash(transform.position + Vector3.up, Cyan, 2.6f, 0.3f);
            yield return Anim("sTele", 40f, null, null, true);
        }
        StopMoving();
    }

    // Relentless mode: after every attack he fades away, stays hidden for a moment (and cannot be hit) and appears somewhere else.
    private IEnumerator Relocate()
    {
        float cur = transform.position.x;
        float px = PlayerAlive ? player.transform.position.x : 0f;
        float lo = arenaMinX + 2f, hi = arenaMaxX - 2f;
        float best = Mathf.Clamp(cur + (cur < (lo + hi) * 0.5f ? 8f : -8f), lo, hi);
        for (int i = 0; i < 16; i++)
        {
            float x = UnityEngine.Random.Range(lo, hi);
            if (Mathf.Abs(x - cur) < 6f || Mathf.Abs(x - px) < 3.5f) continue;
            best = x;
            break;
        }
        bool wasInvulnerable = invulnerable;
        invulnerable = true;
        yield return TeleportTo(best, hiddenTime);
        invulnerable = wasInvulnerable;
    }

    // The side of the player that has the most room, a few units away.
    private float SpotNearPlayer(float gap)
    {
        float px = PlayerAlive ? player.transform.position.x : 0f;
        float left = px - gap, right = px + gap;
        bool leftOk = left > arenaMinX + 1.6f, rightOk = right < arenaMaxX - 1.6f;
        if (leftOk && rightOk) return UnityEngine.Random.value < 0.5f ? left : right;
        return leftOk ? left : right;
    }

    // ------------------------------------------------------------ phase 1: the mage
    private void Lob(Sprite[] frames, float scale, float flight, float xOffset, int dmg, float radius, float fps, Action<EviternoProjectile> onExplode)
    {
        if (frames == null || frames.Length == 0) return;
        var origin = transform.position + new Vector3(Dir * 0.9f, 1.7f, 0f);
        float tx = Mathf.Clamp(PredictedX(flight) + xOffset, arenaMinX + 1f, arenaMaxX - 1f);
        const float g = 24f;
        float vx = (tx - origin.x) / flight;
        float vy = ((groundY + 0.3f) - origin.y) / flight + 0.5f * g * flight;
        var p = EviternoProjectile.Spawn(frames, origin, scale, 13);
        p.velocity = new Vector2(vx, vy);
        p.gravity = g;
        p.damage = dmg;
        p.radius = radius;
        p.groundY = groundY;
        p.minX = arenaMinX - 14f; p.maxX = arenaMaxX + 14f;
        p.fps = fps;
        p.onExplode = onExplode;
        if (scale > 0.45f) p.trailColor = new Color(0f, 0f, 0f, 0f);
        EviternoFx.Marker(new Vector3(tx, groundY + 0.05f, 0f), flight, radius * 2.4f);
        EviternoFx.Flash(origin, Red, 1.3f, 0.2f);
        Snd(RadamesAudio.Id.OrbThrow, 0.9f, 1.1f);
    }

    private void Explosion(float x, float scale, int dmg)
    {
        var fx = Fx("bombExplosion", new Vector3(x, groundY, 0f), 22f, scale, false, false, 13);
        if (fx != null)
        {
            fx.damage = dmg;
            fx.hitSize = new Vector2(3.2f * scale, 2.2f * scale);
            fx.hitOffset = new Vector2(0f, 1.0f * scale);
            fx.hitFromFrame = 1;
            fx.hitToFrame = 8;
        }
        SndAt(RadamesAudio.Id.SlamImpact, x, 0.9f, scale > 1.1f ? 0.85f : 1.1f);
        EviternoFx.Shock(new Vector3(x, groundY + 0.1f, 0f), new Color(1f, 0.6f, 0.25f, 0.9f), 0.5f * scale, 4.2f * scale, 0.35f);
        EviternoFx.Dust(new Vector3(x, groundY + 0.1f, 0f), Mathf.RoundToInt(8 * scale), new Color(0.35f, 0.28f, 0.25f, 0.8f), 2f * scale, 2.2f);
        EviternoFx.Embers(new Vector3(x, groundY + 0.3f, 0f), Mathf.RoundToInt(10 * scale), scale);
        EviternoFx.Rocks(new Vector3(x, groundY + 0.2f, 0f), Mathf.RoundToInt(5 * scale), 7f * scale);
        Shake(0.12f * scale, 0.25f);
        if (scale > 1.1f) StartCoroutine(FirePillars(x, dmg));
    }

    // After the big bomb: orange pillars erupt outward from the blast along the floor.
    private IEnumerator FirePillars(float x, int dmg)
    {
        for (int i = 0; i < 4; i++)
        {
            float off = 1.0f + i * 1.3f;
            SpawnFirePillar(x - off, dmg);
            SpawnFirePillar(x + off, dmg);
            yield return new WaitForSeconds(0.1f);
        }
    }

    private void SpawnFirePillar(float x, int dmg)
    {
        if (x < arenaMinX + 0.5f || x > arenaMaxX - 0.5f) return;
        var go = new GameObject();
        go.transform.position = new Vector3(x, groundY, 0f);
        var s = go.AddComponent<EviternoStrike>();
        s.mode = EviternoStrike.Mode.Rise;
        s.sprite = EviternoPillarArt.Pillar(true);
        s.fullScale = 1f; s.fullScaleX = 1f;
        s.warn = 0.01f; s.rise = 0.12f; s.hold = 0.55f; s.fade = 0.4f;
        s.damage = Mathf.RoundToInt(dmg * 0.5f);
        s.hitSize = new Vector2(1.2f, EviternoPillarArt.PillarHeightUnits);
        s.hitOffset = new Vector2(0f, EviternoPillarArt.PillarHeightUnits * 0.5f);
        s.groundY = groundY;
        s.order = 13;
        float cx = x;
        s.onImpact = () => EviternoFx.Embers(new Vector3(cx, groundY + 0.2f, 0f), 6, 1f);
    }

    // Blood orbs lobbed at where the player is heading; each leaves a trail and bursts on the floor.
    private IEnumerator OrbVolley()
    {
        int n = health < maxHealth * 0.75f ? 3 : 2;
        for (int i = 0; i < n; i++)
        {
            if (!PlayerAlive) yield break;
            FacePlayer();
            bool fired = false;
            int idx = i;
            yield return Anim("mAtk0102", 17f, f => StopMoving(), f =>
            {
                if (f == 3) EviternoFx.Converge(Hand, Red, 8, 1.4f, 0.35f);
                if (f == 6) { Snd(RadamesAudio.Id.OrbCast, 0.8f); EviternoFx.Flash(Hand, Red, 1.8f, 0.4f); }
                if (f == 9 && !fired)
                {
                    fired = true;
                    EviternoFx.Sparks(Hand, Dir, 8, Red, 6f);
                    if (relentless)
                    {
                        int shots = health < maxHealth * 0.5f ? volleyShots + 1 : volleyShots;
                        for (int s = 0; s < shots; s++)
                        {
                            float spread = (s - (shots - 1) * 0.5f) * 3.1f + UnityEngine.Random.Range(-0.9f, 0.9f);
                            float fl = 0.8f + 0.13f * s + UnityEngine.Random.Range(0f, 0.18f);
                            Lob(Frames("bombSmall"), 0.35f, fl, spread, dmgOrb, 0.75f, 22f, p => Explosion(p.transform.position.x, 0.7f, dmgOrb));
                        }
                    }
                    else
                    {
                        float off = (idx - (n - 1) * 0.5f) * 2.6f;
                        Lob(Frames("bombSmall"), 0.35f, 0.85f, off, dmgOrb, 0.75f, 22f, p => Explosion(p.transform.position.x, 0.7f, dmgOrb));
                    }
                }
            });
        }
    }

    // One slow, heavy bomb that bursts into a wide fire dome.
    private IEnumerator BigBomb()
    {
        FacePlayer();
        if (floatAndVanish) yield return HoverUp();
        bool fired = false;
        yield return Anim("mAtk0102", 11f, f => { StopMoving(); HoverBob(); }, f =>
        {
            if (f == 2 || f == 4) EviternoFx.Converge(Hand, new Color(1f, 0.55f, 0.2f, 1f), 10, 2.2f, 0.45f);
            if (f == 5) { Snd(RadamesAudio.Id.OrbCast, 1f, 0.8f); EviternoFx.Flash(Hand, new Color(1f, 0.5f, 0.2f, 0.9f), 3.0f, 0.7f); }
            if (f == 9 && !fired)
            {
                fired = true;
                EviternoFx.Sparks(Hand, Dir, 12, new Color(1f, 0.55f, 0.25f, 1f), 8f);
                Shake(0.1f, 0.2f);
                Lob(Frames("bombBig"), 0.55f, 1.25f, 0f, dmgBomb, 1.1f, 24f, p => { Explosion(p.transform.position.x, 1.45f, dmgBomb); StartCoroutine(FlameWave(p.transform.position.x)); });
                if (relentless) for (int s = 0; s < 2; s++) Lob(Frames("bombSmall"), 0.35f, 0.9f + 0.15f * s, (s % 2 == 0 ? -1f : 1f) * (4.5f + 2.2f * (s / 2)), dmgOrb, 0.75f, 22f, p => Explosion(p.transform.position.x, 0.7f, dmgOrb));
            }
        });
        if (floatAndVanish) yield return HoverDown();
    }

    // Staff raised: red lightning warns on the floor, then strikes down a column (more of them as he gets hurt).
    private IEnumerator Lightning()
    {
        FacePlayer();
        bool cast = false;
        yield return Anim("mAtk03", 19f, f => StopMoving(), f =>
        {
            if (f == 6) { Snd(RadamesAudio.Id.PillarWarn, 0.9f, 0.8f); EviternoFx.Flash(transform.position + new Vector3(Dir * 0.5f, 3.1f, 0f), Red, 2.2f, 0.45f); EviternoFx.Converge(transform.position + new Vector3(Dir * 0.5f, 3.1f, 0f), Red, 12, 1.8f, 0.5f); }
            if (f == 13 && !cast)
            {
                cast = true;
                float px = PredictedX(1.0f / TempoNow);
                StartCoroutine(BoltStrike(px, 0.95f));
                if (health < maxHealth * 0.85f) StartCoroutine(BoltStrike(px + 3.6f, 1.2f));
                if (health < maxHealth * 0.65f) StartCoroutine(BoltStrike(px - 3.6f, 1.45f));
                if (relentless) StartCoroutine(BoltStrike(UnityEngine.Random.Range(arenaMinX + 1.5f, arenaMaxX - 1.5f), 1.4f));
            }
        });
    }

    private IEnumerator BoltStrike(float x, float warn)
    {
        x = Mathf.Clamp(x, arenaMinX + 1f, arenaMaxX - 1f);
        var warnFx = Fx("redEnergy", new Vector3(x, groundY + 0.2f, 0f), 18f, 1.8f, false, true, 12);
        SndAt(RadamesAudio.Id.PillarWarn, x, 0.8f, 1.2f);
        var tele = EviternoFxPart.Make(EviternoPillarArt.Orb(false), new Vector3(x, groundY + 0.4f, 0f), 13);
        tele.life = warn / TempoNow; tele.scale0 = new Vector3(0.3f, 0.3f, 1f); tele.scale1 = new Vector3(0.9f, 0.9f, 1f);
        tele.c0 = new Color(1f, 0.5f, 0.55f, 0.5f); tele.c1 = Color.white;
        yield return new WaitForSeconds(warn / TempoNow);
        if (warnFx != null) Destroy(warnFx.gameObject);
        if (state == State.Dead) yield break;

        // sustained thin zigzag bolt (red flash first, then pink-white), orbs at its base and top
        var bsp = EviternoPillarArt.Bolts();
        var go = new GameObject("EviternoBolt");
        go.transform.position = new Vector3(x, groundY, 0f);
        var bsr = go.AddComponent<SpriteRenderer>();
        bsr.sortingOrder = 14;
        bsr.sprite = bsp[0];
        const float boltDur = 1.25f;
        var baseOrb = EviternoFxPart.Make(EviternoPillarArt.Orb(false), new Vector3(x, groundY + 0.4f, 0f), 15);
        baseOrb.life = boltDur; baseOrb.fade = 0.25f;
        baseOrb.scale0 = new Vector3(0.8f, 0.8f, 1f); baseOrb.scale1 = new Vector3(1.05f, 1.05f, 1f);
        baseOrb.c0 = Color.white; baseOrb.c1 = Color.white;
        var topOrb = EviternoFxPart.Make(EviternoPillarArt.Orb(false), new Vector3(x, ceilingY + 3.5f, 0f), 15);
        topOrb.life = boltDur; topOrb.fade = 0.25f;
        topOrb.scale0 = new Vector3(1.2f, 1.2f, 1f); topOrb.scale1 = new Vector3(1.5f, 1.5f, 1f);
        topOrb.c0 = Color.white; topOrb.c1 = Color.white;
        SndAt(RadamesAudio.Id.SlamImpact, x, 0.9f, 1.3f);
        EviternoFx.Crystal(x, groundY);
        EviternoFx.Flash(new Vector3(x, groundY + 0.5f, 0f), new Color(1f, 0.6f, 0.65f, 1f), 4f, 0.25f);
        EviternoFx.Shock(new Vector3(x, groundY + 0.1f, 0f), Red, 0.5f, 4f, 0.4f);
        EviternoFx.Sparks(new Vector3(x, groundY + 0.3f, 0f), 0f, 12, Red, 9f);
        EviternoFx.Dust(new Vector3(x, groundY + 0.1f, 0f), 6, Rock, 1.6f, 1.6f);
        EviternoFx.Rocks(new Vector3(x, groundY + 0.2f, 0f), 4, 6f);
        EviternoFx.ScreenFlash(new Color(1f, 0.35f, 0.4f), 0.22f, 0.3f);
        Shake(0.22f, 0.35f);

        float t = 0f;
        bool hit = false;
        while (t < boltDur)
        {
            t += Time.deltaTime;
            bsr.sprite = bsp[Mathf.FloorToInt(t * 14f) % bsp.Length];
            float al = t > boltDur - 0.3f ? Mathf.Clamp01((boltDur - t) / 0.3f) : 1f;
            bsr.color = t < 0.25f ? new Color(1f, 0.18f, 0.24f, 1f) : new Color(1f, 1f, 1f, al);
            if (!hit && t < 0.35f && PlayerAlive && playerCol != null)
            {
                var bb = new Bounds(new Vector3(x, groundY + 4.5f, 0f), new Vector3(1.2f, 10f, 50f));
                if (bb.Intersects(playerCol.bounds))
                {
                    hit = true;
                    player.TakeDamage(dmgBolt, Mathf.Sign(player.transform.position.x - x));
                }
            }
            yield return null;
        }
        Destroy(go);
    }

    // Vanishes, reappears across the arena, glows and dashes straight through the player with a yellow streak.
    private IEnumerator TeleDash()
    {
        float side = UnityEngine.Random.value < 0.5f ? -1f : 1f;
        float px = PlayerAlive ? player.transform.position.x : 0f;
        float sx = px + side * 8f;
        if (sx < arenaMinX + 2f || sx > arenaMaxX - 2f) sx = px - side * 8f;
        yield return TeleportTo(sx);
        FacePlayer();

        var pose = Frames("mAtk0102");
        var hold = pose != null && pose.Length > 0 ? pose[Mathf.Min(10, pose.Length - 1)] : null;
        Snd(RadamesAudio.Id.ChargeWarn, 1f, 1.1f);
        EviternoFx.TelegraphLine(transform.position + new Vector3(0f, 1.0f, 0f), Dir, 18f, 0.55f / TempoNow);
        float w = 0f;
        while (w < 0.55f / TempoNow)
        {
            w += Time.deltaTime;
            StopMoving();
            if (hold != null) sr.sprite = hold;
            sr.color = Color.Lerp(Color.white, new Color(1f, 0.55f, 0.55f), Mathf.PingPong(w * 8f, 1f));
            yield return null;
        }
        sr.color = Color.white;

        struck = false;
        Snd(RadamesAudio.Id.ChargeDash, 1f, 1.15f);
        EviternoFx.Dust(transform.position, 8, Rock, 1.6f, 1.2f);
        EviternoFx.Shock(transform.position + new Vector3(0f, 0.1f, 0f), new Color(1f, 0.8f, 0.4f, 0.9f), 0.5f, 3.2f, 0.3f);
        Shake(0.15f, 0.3f);
        float t = 0f, ghostT = 0f;
        float speed = 21f * TempoNow;
        EviternoFx.Streaks(transform.position + new Vector3(0f, 1.1f, 0f), Dir, 8, new Color(1f, 0.8f, 0.35f, 0.9f));
        while (t < 0.6f)
        {
            t += Time.deltaTime;
            ghostT += Time.deltaTime;
            rb.linearVelocity = new Vector2(Dir * speed, rb.linearVelocity.y);
            if (hold != null) sr.sprite = hold;
            if (ghostT > 0.035f) { ghostT = 0f; EviternoGhost.Spawn(sr, new Color(1f, 0.85f, 0.3f, 0.55f), 0.28f); }
            Strike(-1.4f, 2.4f, 0f, 2.5f, dmgDash);
            if ((Dir > 0f && transform.position.x >= arenaMaxX - 1.3f) || (Dir < 0f && transform.position.x <= arenaMinX + 1.3f)) break;
            yield return null;
        }
        StopMoving();
        yield return Idle(0.25f, false);
    }

    // ------------------------------------------------------------ phase 2: the swordsman
    // Three slashes; the third one throws the huge red crescent.
    private IEnumerator Combo()
    {
        FacePlayer();
        struck = false;
        bool arc = false, ant = false;
        yield return Anim("sAtk123", 30f, f =>
        {
            float vx = 0f;
            if (f >= 3 && f <= 9) vx = 5.5f; else if (f >= 16 && f <= 20) vx = 6.5f; else if (f >= 33 && f <= 36) vx = 5f;
            if (Mathf.Abs(PlayerDx) < 1.4f) vx = 0f;
            rb.linearVelocity = new Vector2(Dir * vx * TempoNow, rb.linearVelocity.y);
            ClampToArena();
            if (f >= 7 && f <= 11) Strike(0.3f, 3.8f, 0f, 2.6f, dmgSlash1);
            if (f >= 21 && f <= 25) Strike(0.3f, 4.6f, 0f, 1.5f, dmgSlash2);
            if (f >= 36 && f <= 42) Strike(-0.5f, 6.8f, 0f, 4.4f, dmgSlash3);
            if (f >= 36 && !arc)
            {
                arc = true;
                Fx("sAtk3Vfx1", transform.position + new Vector3(Dir * 3.2f, 2.0f, 0f), 24f, 0.7f, FlipNow, false, 13);
                Shake(0.25f, 0.3f);
            }
        }, f =>
        {
            if (f == 7 || f == 21 || f == 36) struck = false;
            if (f == 7) EviternoFx.Slash(transform.position + new Vector3(Dir * 1.4f, 1.5f, 0f), facingRight, Cyan, 1.7f, 0.2f, 28f);
            if (f == 21) EviternoFx.Slash(transform.position + new Vector3(Dir * 1.6f, 1.3f, 0f), facingRight, Cyan, 2.0f, 0.22f, -22f);
            if (f == 3 || f == 16 || f == 33) EviternoFx.Dust(transform.position + new Vector3(-Dir * 0.6f, 0.1f, 0f), 4, Rock, 1.2f, 1f);
            if (f == 5 || f == 19) Snd(RadamesAudio.Id.SwingFast, 1f, 1.05f);
            if (f == 34) Snd(RadamesAudio.Id.SwingHeavy, 1f, 0.9f);
            if (f == 33 && !ant) { ant = true; Fx("sAtk3Ant", transform.position + new Vector3(Dir * 0.4f, 0f, 0f), 18f, 1f, FlipNow, false, 13); }
            if (f == 37)
            {
                Snd(RadamesAudio.Id.SlamImpact, 0.9f, 1.1f);
                EviternoFx.Shock(transform.position + new Vector3(Dir * 3.4f, 0.1f, 0f), Red, 0.6f, 4f, 0.4f);
                EviternoFx.Dust(transform.position + new Vector3(Dir * 3.4f, 0.1f, 0f), 8, Rock, 2f, 1.6f);
                EviternoFx.Sparks(transform.position + new Vector3(Dir * 3.4f, 0.3f, 0f), Dir, 8, Red, 8f);
                EviternoFx.Rocks(transform.position + new Vector3(Dir * 3.4f, 0.2f, 0f), 5, 7f);
            }
        });
        rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
    }

    // Sprint with a streak, thrust, then a jumping crescent slash.
    private IEnumerator Lunge()
    {
        FacePlayer();
        struck = false;
        float ghostT = 0f;
        yield return Anim("sAtk45", 28f, f =>
        {
            float vx = 0f;
            if (f >= 2 && f <= 10) vx = 15f; else if (f >= 13 && f <= 22) vx = 7f;
            if (f >= 2 && f <= 10 && Mathf.Abs(PlayerDx) < 1.2f) vx = 0f;
            rb.linearVelocity = new Vector2(Dir * vx * TempoNow, rb.linearVelocity.y);
            ClampToArena();
            ghostT += Time.deltaTime;
            if (f >= 2 && f <= 10 && ghostT > 0.04f) { ghostT = 0f; EviternoGhost.Spawn(sr, new Color(0.4f, 0.8f, 1f, 0.5f), 0.3f); }
            if (f >= 3 && f <= 10) Strike(-0.6f, 2.9f, 0f, 2.4f, dmgLunge);
            if (f >= 16 && f <= 24) Strike(0.2f, 5.4f, 0f, 4.8f, dmgLunge + 30);
        }, f =>
        {
            if (f == 2) { Snd(RadamesAudio.Id.ChargeDash, 0.9f, 1.2f); Fx("sSprintVfx", transform.position, 20f, 1.2f, FlipNow, false, 8); EviternoFx.Dust(transform.position, 7, Rock, 1.6f, 1.2f); EviternoFx.Streaks(transform.position + new Vector3(0f, 1.1f, 0f), Dir, 8, Cyan); }
            if (f == 3 || f == 16) struck = false;
            if (f == 4) Fx("sTrail", transform.position, 24f, 0.9f, FlipNow, false, 8);
            if (f == 16) Snd(RadamesAudio.Id.SwingHeavy, 1f, 0.95f);
            if (f == 18)
            {
                Shake(0.2f, 0.3f); Snd(RadamesAudio.Id.SlamImpact, 0.8f);
                EviternoFx.Slash(transform.position + new Vector3(Dir * 2.2f, 2.4f, 0f), facingRight, new Color(1f, 0.55f, 0.6f, 0.95f), 2.6f, 0.28f, 55f);
                EviternoFx.Shock(transform.position + new Vector3(Dir * 2.6f, 0.1f, 0f), Cyan, 0.6f, 4.5f, 0.4f);
                EviternoFx.Dust(transform.position + new Vector3(Dir * 2.6f, 0.1f, 0f), 7, Rock, 2f, 1.5f);
                EviternoFx.Rocks(transform.position + new Vector3(Dir * 2.6f, 0.2f, 0f), 5, 7f);
            }
        });
        rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
    }

    // Sword planted: crescents with rock spikes burst from both edges of the arena and march toward the middle.
    private IEnumerator Waves()
    {
        yield return Anim("sPenitence", 15f, f => StopMoving(), f =>
        {
            if (f == 4)
            {
                Snd(RadamesAudio.Id.GroundPound, 0.9f);
                EviternoFx.Shock(transform.position + new Vector3(0f, 0.1f, 0f), Red, 0.6f, 6f, 0.5f);
                EviternoFx.Dust(transform.position + new Vector3(0f, 0.1f, 0f), 8, Rock, 2.4f, 1.4f);
            }
            if (f == 7) { Shake(0.25f, 0.5f); StartCoroutine(WaveRoutine()); }
        });
    }

    private IEnumerator WaveRoutine()
    {
        int n = health < maxHealth * 0.2f ? 6 : 5;
        for (int i = 0; i < n; i++)
        {
            float off = i * 2.9f;
            SpawnWave(arenaMinX + 1.3f + off, false);
            SpawnWave(arenaMaxX - 1.3f - off, true);
            Shake(0.1f, 0.2f);
            yield return new WaitForSeconds(0.34f / TempoNow);
        }
    }

    private void SpawnWave(float x, bool flip)
    {
        var fx = Fx("sWave", new Vector3(x, groundY, 0f), 30f, 1.2f, flip, false, 12);
        if (fx == null) return;
        fx.damage = dmgWave;
        fx.hitSize = new Vector2(2.6f, 4.2f);
        fx.hitOffset = new Vector2(0f, 2.1f);
        fx.hitFromFrame = 6;
        fx.hitToFrame = 22;
        EviternoFx.Dust(new Vector3(x, groundY + 0.1f, 0f), 6, Rock, 1.8f, 3f);
        EviternoFx.Sparks(new Vector3(x, groundY + 0.2f, 0f), 0f, 5, Red, 5f);
        
        EviternoFx.Rocks(new Vector3(x, groundY + 0.2f, 0f), 4, 6f);
        SndAt(RadamesAudio.Id.CrystalWave, x, 0.8f, UnityEngine.Random.Range(0.9f, 1.15f));
    }

    // The Five Penances: white columns rise one after another around where the player is going to be.
    private IEnumerator Penances()
    {
        yield return Anim("sPenitence", 14f, f => StopMoving(), f =>
        {
            if (f == 3) Snd(RadamesAudio.Id.PillarWarn, 1f, 0.9f);
            if (f == 7) Shake(0.15f, 0.3f);
            if (f == 7) PenanceVolley();
        });
    }

    private void PenanceVolley()
    {
        int count = 5;
        float px = PredictedX(1f / TempoNow);
        float spacing = 1.3f;
        for (int k = 0; k < count; k++)
        {
            float x = Mathf.Clamp(px + (k - (count - 1) * 0.5f) * spacing, arenaMinX + 1f, arenaMaxX - 1f);
            SpawnPenance(x, (0.85f + 0.2f * k) / TempoNow);
        }
        if (relentless) for (int j = 0; j < 1; j++) SpawnPenance(UnityEngine.Random.Range(arenaMinX + 1f, arenaMaxX - 1f), (1.0f + 0.25f * j) / TempoNow);
    }

    private void SpawnPenance(float x, float warn)
    {
        var go = new GameObject("Penance");
        go.transform.position = new Vector3(x, groundY, 0f);
        var s = go.AddComponent<EviternoStrike>();
        s.mode = EviternoStrike.Mode.Rise;
        s.sprite = Penance(); s.frames = null; s.fullScale = 1f; s.fullScaleX = 1f;
        s.warnSprite = EviternoPillarArt.Orb(false); s.warnScale = 1f;
        s.rise = 0.12f; s.hold = 0.8f; s.fade = 0.45f;
        s.warn = warn;
        s.damage = dmgPenance;
        s.hitSize = new Vector2(1.2f, EviternoPillarArt.PillarHeightUnits);
        s.hitOffset = new Vector2(0f, EviternoPillarArt.PillarHeightUnits * 0.5f);
        s.groundY = groundY;
        s.order = 13;
        float cx = x;
        s.onImpact = () =>
        {
            SndAt(RadamesAudio.Id.PillarRise, cx); Shake(0.18f, 0.25f);
            EviternoFx.Flash(new Vector3(cx, groundY + 0.5f, 0f), new Color(1f, 0.85f, 0.88f, 0.95f), 3.4f, 0.4f, 14);
            EviternoFx.Shock(new Vector3(cx, groundY + 0.1f, 0f), new Color(1f, 0.5f, 0.55f, 0.9f), 0.5f, 3.6f, 0.4f);
            EviternoFx.Dust(new Vector3(cx, groundY + 0.1f, 0f), 5, Rock, 1.4f, 1.4f);
            EviternoFx.Rocks(new Vector3(cx, groundY + 0.2f, 0f), 4, 6f);
            EviternoFx.Sparks(new Vector3(cx, groundY + 0.4f, 0f), 0f, 8, new Color(1f, 0.6f, 0.65f, 1f), 7f);
        };
        SndAt(RadamesAudio.Id.PillarWarn, x, 0.6f, 1.1f);
        EviternoFx.Converge(new Vector3(x, groundY + 0.2f, 0f), new Color(1f, 0.5f, 0.55f, 1f), 6, 1.2f, warn);
    }

    // Teleports next to the player, then goes straight into the combo.
    private IEnumerator TeleCombo()
    {
        yield return TeleportTo(SpotNearPlayer(3.2f));
        FacePlayer();
        yield return new WaitForSeconds(0.1f);
        yield return Combo();
    }

    // The dark sequence: the arena vanishes into black and iron cages drop from above in volleys.
    private IEnumerator Cages()
    {
        invulnerable = true;
        StopMoving();
        Snd(RadamesAudio.Id.PhaseChange, 0.9f, 0.8f);
        yield return TeleportTo(Mathf.Clamp(-Mathf.Sign(PlayerDx == 0f ? 1f : PlayerDx) * 8f, arenaMinX + 2f, arenaMaxX - 2f));
        yield return FadeOverlay(0f, 1f, 0.7f);

        for (int v = 0; v < 3 && PlayerAlive; v++)
        {
            float px = PredictedX(1f);
            int n = 5;
            float x0 = arenaMinX + 2f + UnityEngine.Random.Range(0f, 1.5f);
            float step = (arenaMaxX - arenaMinX - 4f) / (n - 1);
            for (int i = 0; i < n; i++)
            {
                float x = x0 + i * step;
                if (i == v + 1) x = px;               // one always lands where the player is going
                if (i == 2 && v == 1) continue;       // leave a gap to run to
                SpawnCage(x, 0.95f + 0.08f * i);
            }
            yield return new WaitForSeconds(1.9f);
        }
        yield return new WaitForSeconds(0.6f);
        yield return FadeOverlay(1f, 0f, 0.8f);
        invulnerable = false;
        yield return Idle(0.4f, false);
    }

    private void SpawnCage(float x, float warn)
    {
        var go = new GameObject("Cage");
        go.transform.position = new Vector3(x, groundY, 0f);
        var s = go.AddComponent<EviternoStrike>();
        s.mode = EviternoStrike.Mode.Drop;
        s.sprite = Cage(); if (s.sprite != null) { float ck = 5f / Mathf.Max(0.1f, s.sprite.bounds.size.y); go.transform.localScale = new Vector3(ck, ck, 1f); }
        s.warnSprite = Ring();
        s.warn = warn;
        s.damage = dmgCage;
        s.hitSize = new Vector2(1.9f, 4.4f);
        s.hitOffset = new Vector2(0f, 2.2f);
        s.groundY = groundY;
        s.dropFromY = ceilingY + 2f;
        s.order = 13;
        float cx = x;
        s.onImpact = () =>
        {
            SndAt(RadamesAudio.Id.SlamImpact, cx, 1f, 0.8f); Shake(0.2f, 0.3f);
            EviternoFx.Shock(new Vector3(cx, groundY + 0.1f, 0f), new Color(0.7f, 0.72f, 0.8f, 0.8f), 0.5f, 3.4f, 0.35f);
            EviternoFx.Dust(new Vector3(cx, groundY + 0.1f, 0f), 7, new Color(0.45f, 0.45f, 0.5f, 0.8f), 2f, 1.8f);
            EviternoFx.Sparks(new Vector3(cx, groundY + 0.3f, 0f), 0f, 6, new Color(0.8f, 0.82f, 0.9f, 1f), 6f);
        };
        SndAt(RadamesAudio.Id.PillarWarn, x, 0.6f, 0.9f);
    }

    private IEnumerator FadeOverlay(float from, float to, float dur)
    {
        if (overlay == null)
        {
            var cam = Camera.main;
            var go = new GameObject("EviternoVoid");
            if (cam != null) go.transform.SetParent(cam.transform, false);
            go.transform.localPosition = new Vector3(0f, 0f, 8f);
            go.transform.localScale = new Vector3(60f, 40f, 1f);
            overlay = go.AddComponent<SpriteRenderer>();
            overlay.sprite = White();
            overlay.sortingOrder = 5;
        }
        float t = 0f;
        while (t < dur)
        {
            t += Time.deltaTime;
            overlay.color = new Color(0f, 0f, 0f, Mathf.Lerp(from, to, t / dur));
            yield return null;
        }
        overlay.color = new Color(0f, 0f, 0f, to);
    }

    // A slow green orb that the Penitent can strike back: sent back at him it hurts instead of the player.
    private IEnumerator HitableOrb()
    {
        FacePlayer();
        bool fired = false;
        yield return Anim("mAtk0102", 14f, f => StopMoving(), f =>
        {
            if (f == 6) Snd(RadamesAudio.Id.OrbCast, 0.8f, 1.25f);
            if (f == 9 && !fired) { fired = true; ThrowHitable(); }
        });
        float t = 0f;
        while (t < 2.8f && state == State.Fighting && UnityEngine.Object.FindAnyObjectByType<EviternoProjectile>() != null)
        {
            t += Time.deltaTime;
            StopMoving();
            yield return null;
        }
    }

    private void ThrowHitable()
    {
        var fr = Frames("hitable");
        if (fr == null || fr.Length == 0) return;
        var origin = transform.position + new Vector3(Dir * 0.9f, 1.6f, 0f);
        var target = PlayerAlive ? (Vector3)player.transform.position + new Vector3(0f, 1.0f, 0f) : origin + new Vector3(Dir * 6f, -1f, 0f);
        var dir = ((Vector2)(target - origin)).normalized;
        var p = EviternoProjectile.Spawn(fr, origin, 1.5f, 13);
        p.fps = 24f;
        p.velocity = dir * 7.5f * TempoNow;
        p.gravity = 0f;
        p.damage = dmgOrb + 20;
        p.radius = 0.6f;
        p.groundY = groundY;
        p.minX = arenaMinX - 14f; p.maxX = arenaMaxX + 14f;
        p.hittable = true;
        p.owner = this;
        p.trailColor = new Color(0.5f, 1f, 0.55f, 0.45f);
        p.onExplode = pr => { var fx = Fx("bombExplosion", new Vector3(pr.transform.position.x, groundY, 0f), 26f, 0.5f, false, false, 13); };
        Snd(RadamesAudio.Id.OrbThrow, 0.9f, 1.3f);
    }

    // After the big bomb lands, flame pillars race away from the crater along the floor.
    private IEnumerator FlameWave(float x)
    {
        for (int i = 1; i <= 3; i++)
        {
            yield return new WaitForSeconds(0.14f / TempoNow);
            if (state == State.Dead) yield break;
            float l = x - i * 2.4f, r = x + i * 2.4f;
            if (l > arenaMinX + 0.6f) Explosion(l, 0.6f, dmgOrb - 20);
            if (r < arenaMaxX - 0.6f) Explosion(r, 0.6f, dmgOrb - 20);
        }
    }

    // Sword raised: red lightning cracks down in a chain that runs from him across the arena.
    private IEnumerator RedChain()
    {
        FacePlayer();
        yield return Anim("sPenitence", 15f, f => StopMoving(), f =>
        {
            if (f == 3) Snd(RadamesAudio.Id.PillarWarn, 1f, 1.1f);
            if (f == 7) StartCoroutine(ChainRoutine());
        });
    }

    private IEnumerator ChainRoutine()
    {
        float dir = Dir;
        float x = transform.position.x + dir * 2.6f;
        while (x > arenaMinX + 0.8f && x < arenaMaxX - 0.8f && state == State.Fighting)
        {
            StartCoroutine(BoltStrike(x, 0.5f));
            x += dir * 2.5f;
            yield return new WaitForSeconds(0.2f / TempoNow);
        }
    }

    private IEnumerator Flash()
    {
        if (flashSr == null)
        {
            var cam = Camera.main;
            var go = new GameObject("EviternoFlash");
            if (cam != null) go.transform.SetParent(cam.transform, false);
            go.transform.localPosition = new Vector3(0f, 0f, 7f);
            go.transform.localScale = new Vector3(60f, 40f, 1f);
            flashSr = go.AddComponent<SpriteRenderer>();
            flashSr.sprite = White();
            flashSr.sortingOrder = 40;
        }
        float t = 0f;
        while (t < 0.8f)
        {
            t += Time.deltaTime;
            flashSr.color = new Color(1f, 0.9f, 0.9f, 0.85f * (1f - t / 0.8f));
            yield return null;
        }
        flashSr.color = new Color(1f, 1f, 1f, 0f);
    }

    // ------------------------------------------------------------ damage, phase change, death
    /// <summary>Kills him outright from any fighting state (the K key), ignoring his invulnerable windows.</summary>
    public void Kill()
    {
        if (state == State.Dead) return;
        health = 0;
        flashTimer = 0.1f;
        Die();
    }

    public void TakeDamage(int amount, float knockbackDir = 0f)
    {
        if (state == State.Dead || invulnerable || amount <= 0) return;
        health = Mathf.Max(0, health - amount);
        flashTimer = 0.1f;
        Snd(RadamesAudio.Id.Hit, 1f, UnityEngine.Random.Range(0.92f, 1.08f));
        EviternoFx.Blood(transform.position + new Vector3(0f, 1.4f, 0f), knockbackDir, 7);
        EviternoFx.HitStop(0.04f);

        if (health <= 0) { Die(); return; }

        if (phase == 1 && state == State.Fighting && health <= Mathf.RoundToInt(maxHealth * phaseTwoAt))
        {
            if (brain != null) brain.CancelAttack();
            StopAllCoroutines();   // also kills side routines (waves, pillar volleys, chains) so nothing keeps hitting during the transition
            if (overlay != null) overlay.color = new Color(0f, 0f, 0f, 0f);
            StartCoroutine(PhaseChange());
        }
    }

    private IEnumerator PhaseChange()
    {
        state = State.PhaseChange;
        invulnerable = true;
        StopMoving();
        sr.enabled = true;
        sr.color = Color.white;
        ClearHazards();
        Snd(RadamesAudio.Id.PhaseChange);
        barsTarget = 1f;
        Say("Now let the crimson bindings finish what they once began.", 4f);
        sr.flipX = spritesFaceLeft ? facingRight : !facingRight;   // the transition is drawn like the sword sheets

        yield return Anim("transition", 14f, f =>
        {
            if (f == 22 || f == 38) Shake(0.25f, 0.5f);
        }, f =>
        {
            if (f == 18)
            {
                if (arena != null) arena.SwitchToVortex(3f);
                Snd(RadamesAudio.Id.CrystalShards, 1f, 0.7f);
                EviternoFx.ScreenFlash(new Color(0.8f, 0.85f, 1f), 0.85f, 1.1f);
                EviternoFx.Shock(transform.position + Vector3.up * 0.2f, Cyan, 1f, 16f, 0.9f);
                EviternoFx.HitStop(0.15f);
            }
            if (f == 22 || f == 38)
            {
                Snd(RadamesAudio.Id.SlamImpact, 0.8f);
                EviternoFx.Shock(transform.position + Vector3.up * 0.2f, Red, 0.8f, 9f, 0.6f);
                EviternoFx.Dust(transform.position + Vector3.up * 0.2f, 8, Rock, 3f, 1.5f);
            }
        });

        phase = 2;
        barsTarget = 0f;
        Face(PlayerDx > 0f);
        Say("My penance is far from over!", 2.4f);
        Shake(0.4f, 0.8f);
        EviternoFx.Shock(transform.position + Vector3.up * 0.2f, Cyan, 0.8f, 12f, 0.7f);
        yield return Idle(0.9f, false);
        invulnerable = false;
        state = State.Fighting;
        mainRoutine = StartCoroutine(MainLoop());
    }

    // Watchdog: if an attack ever stalls, put him back into a clean idle fight instead of leaving him frozen.
    private void RecoverLoop()
    {
        Debug.LogWarning("EviternoBoss: attack stalled, recovering to idle");
        if (brain != null) brain.CancelAttack();
        StopAllCoroutines();
        ClearHazards();
        sr.enabled = true;
        sr.color = Color.white;
        if (overlay != null) overlay.color = new Color(0f, 0f, 0f, 0f);
        invulnerable = false;
        barsTarget = 0f;
        StopMoving();
        loopTick = Time.time;
        mainRoutine = StartCoroutine(MainLoop());
    }

    private void ClearHazards()
    {
        EndHover();
        foreach (var o in UnityEngine.Object.FindObjectsByType<EviternoProjectile>(FindObjectsInactive.Exclude)) Destroy(o.gameObject);
        foreach (var o in UnityEngine.Object.FindObjectsByType<EviternoStrike>(FindObjectsInactive.Exclude)) Destroy(o.gameObject);
        foreach (var o in UnityEngine.Object.FindObjectsByType<EviternoGhost>(FindObjectsInactive.Exclude)) Destroy(o.gameObject);
        foreach (var o in UnityEngine.Object.FindObjectsByType<RadamesFx>(FindObjectsInactive.Exclude)) Destroy(o.gameObject);
        foreach (var o in UnityEngine.Object.FindObjectsByType<SpriteRenderer>(FindObjectsInactive.Exclude)) if (o != null && o.gameObject.name == "EviternoBolt") Destroy(o.gameObject);
    }

    private void Die()
    {
        state = State.Dead;
        if (brain != null) brain.CancelAttack();
        invulnerable = true;
        StopAllCoroutines();
        ClearHazards();
        if (overlay != null) overlay.color = new Color(0f, 0f, 0f, 0f);
        barsTarget = 0f;
        StartCoroutine(DeathRoutine());
    }

    private IEnumerator DeathRoutine()
    {
        StopMoving();
        sr.enabled = true;
        sr.color = Color.white;
        deathTimer = 0f;
        Shake(0.35f, 1.2f);
        Snd(RadamesAudio.Id.Death);
        EviternoFx.ScreenFlash(Color.white, 0.6f, 0.8f);
        EviternoFx.HitStop(0.22f);
        EviternoFx.Blood(transform.position + new Vector3(0f, 1.4f, 0f), 0f, 24);
        EviternoFx.Shock(transform.position + Vector3.up * 0.2f, Cyan, 0.8f, 11f, 0.9f);
        yield return Anim("sHurt", 11f, null, f => { if (f == 3 || f == 9) Snd(RadamesAudio.Id.SlamImpact, 0.8f); });
        var corpse = Frames("sCorpse");
        if (corpse != null && corpse.Length > 0)
        {
            sr.sprite = corpse[0];
            yield return new WaitForSeconds(0.5f);
            sr.sprite = corpse[corpse.Length - 1];
        }
        yield return new WaitForSeconds(3f);
        float t = 0f;
        while (t < 3f)
        {
            t += Time.deltaTime;
            sr.color = new Color(1f, 1f, 1f, 1f - t / 3f);
            yield return null;
        }
        sr.enabled = false;
    }

    // ------------------------------------------------------------ update + ui
    private void Update()
    {
        displayHealth = displayHealth > health ? Mathf.MoveTowards(displayHealth, health, Time.deltaTime * 40f) : health;
        if (state == State.Dead)
        {
            if (deathTimer > 1.5f) barAlpha = Mathf.MoveTowards(barAlpha, 0f, Time.deltaTime * 0.8f);   // bar leaves after the kill
        }
        else if (showBar || state == State.Fighting || state == State.PhaseChange)
            barAlpha = Mathf.MoveTowards(barAlpha, 1f, Time.deltaTime * (state == State.Intro ? 0.9f : 1.5f));
        if (state == State.Dead) deathTimer += Time.deltaTime;
        if (state == State.Fighting && mainRoutine != null && Time.time - loopTick > 20f) RecoverLoop();

        barsAlpha = Mathf.MoveTowards(barsAlpha, barsTarget, Time.deltaTime * barsFade);
        if (subTimer > 0f) subTimer -= Time.deltaTime;
        subAlpha = Mathf.MoveTowards(subAlpha, subTimer > 0f ? 1f : 0f, Time.deltaTime * 3f);

        if (flashTimer > 0f)
        {
            flashTimer -= Time.deltaTime;
            if (state != State.Dead && sr.enabled) sr.color = flashTimer > 0f ? new Color(1f, 0.55f, 0.55f, 1f) : Color.white;
        }
    }

    private void LateUpdate()
    {
        if (state == State.Dormant || state == State.Intro) StopMoving();
    }

    private static Texture2D Tex(Color c)
    {
        var t = new Texture2D(1, 1);
        t.SetPixel(0, 0, c);
        t.Apply();
        return t;
    }

    // The defeat banner in the Blasphemous title font, gold over a soft black shadow, scaled with the screen.
    private void DrawBanner(string text, float alpha)
    {
        bannerStyle.fontSize = Mathf.RoundToInt(Screen.height * 0.06f);
        var r = new Rect(0f, Screen.height * 0.33f, Screen.width, Screen.height * 0.1f);
        bannerStyle.normal.textColor = new Color(0f, 0f, 0f, 0.85f * alpha);
        GUI.color = Color.white;
        GUI.Label(new Rect(r.x + 3f, r.y + 3f, r.width, r.height), text, bannerStyle);
        bannerStyle.normal.textColor = new Color(0.9f, 0.78f, 0.45f, alpha);
        GUI.Label(r, text, bannerStyle);
    }

    private void OnGUI()
    {
        if (texBg == null)
        {
            texBg = Tex(new Color(0.05f, 0.02f, 0.02f, 0.92f));
            texFill = Tex(new Color(0.72f, 0.08f, 0.08f, 1f));
            texLag = Tex(new Color(0.95f, 0.78f, 0.55f, 1f));
            texEdge = Tex(new Color(0.62f, 0.45f, 0.28f, 1f));
            texBlack = Tex(Color.black);
            titleStyle = new GUIStyle { font = MenuUi.TitleFont, fontSize = 22, fontStyle = FontStyle.Normal, alignment = TextAnchor.MiddleCenter };
            titleStyle.normal.textColor = new Color(0.9f, 0.86f, 0.78f);
            bannerStyle = new GUIStyle { font = MenuUi.TitleFont, fontSize = 64, fontStyle = FontStyle.Normal, alignment = TextAnchor.MiddleCenter };
            bannerStyle.normal.textColor = new Color(0.9f, 0.78f, 0.45f);
            subStyle = new GUIStyle { font = MenuUi.BodyFont, fontSize = 20, fontStyle = FontStyle.Normal, alignment = TextAnchor.MiddleCenter, wordWrap = true };
            subStyle.normal.textColor = new Color(0.96f, 0.93f, 0.82f);
        }
        var prev = GUI.color;

        // letterbox + subtitle during the intro and the transition
        if (barsAlpha > 0.01f)
        {
            GUI.color = new Color(1f, 1f, 1f, barsAlpha);
            float bh = Screen.height * 0.11f;
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, bh), texBlack);
            GUI.DrawTexture(new Rect(0f, Screen.height - bh, Screen.width, bh), texBlack);
        }
        if (subAlpha > 0.01f && !string.IsNullOrEmpty(subtitle))
        {
            GUI.color = new Color(1f, 1f, 1f, subAlpha);
            GUI.Label(new Rect(Screen.width * 0.15f, Screen.height - Screen.height * 0.11f - 6f, Screen.width * 0.7f, 40f), subtitle, subStyle);
        }


        // defeat banner: fades in after the death blow, and is dropped for good as soon as the cutscene comes on
        if (state == State.Dead && CutsceneDirector.IsPlaying) bannerHidden = true;
        if (state == State.Dead && !bannerHidden && deathTimer > 2.5f && deathTimer < 8f)
        {
            float a = Mathf.Clamp01(Mathf.Min((deathTimer - 2.5f) / 1f, (8f - deathTimer) / 1.5f));
            DrawBanner("EVITERNO, LAST DESECRATOR VANQUISHED", a);
        }

        GUI.color = prev;
    }
}

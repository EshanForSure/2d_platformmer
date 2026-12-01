using UnityEngine;

// Visual effects for ignite mode (Q) and the parry, matching the War Censer showcase: teal miasma and white flashes.
// The big pictures (the ignition swing, the strike round the body, the teal trails) are the game's own sprites, played by
// the SpriteAnimator. This adds the extras around them, built in code so nothing has to be wired up in the scene.
// PlayerController adds this component to the player by itself.
//
//   Ignite ON   - the key frame of the ignition animation throws out a thin white ring, a teal ring, a burst of teal
//                 sparks and a bright orb; the screen flashes teal. Teal motes keep rising around the player and the
//                 body keeps a faint teal glow until it is switched off.
//   Ignite OFF  - the game's own quench effect plays over the player (set by Tools > Penitent > Attach Ignition
//                 Animations), a puff of grey-teal smoke, the glow fades away.
//   Parry       - a thin white ring flashes round the player as the swing starts.
//   Parried     - a white orb with a teal ring and a spray of sparks where the blow was turned aside.
[DefaultExecutionOrder(60)]
public class IgniteFx : MonoBehaviour
{
    private static readonly Color Teal = new Color(0.30f, 1f, 0.85f, 1f);
    private static readonly Color TealDeep = new Color(0.05f, 0.65f, 0.62f, 1f);
    private static readonly Color Glow = new Color(0.72f, 1f, 0.95f, 1f);
    private const float BodyHeight = 0.9f;   // chest height above the feet, where the effects are centred

    [Tooltip("The game's own quench effect, played when ignite goes out (filled in by the Attach Ignition Animations tool).")]
    [SerializeField] private Sprite[] quenchFrames;
    [SerializeField] private float quenchFps = 30f;

    private static Material sparkMaterial, puffMaterial;

    private PlayerController player;
    private SpriteRenderer body, weapon, sheet;
    private ParticleSystem aura;
    private Color pulseFrom = Color.white;
    private float pulseStart = -999f, pulseLength = 0.4f;
    private Color applied = Color.white;
    private Sprite[] sheetFrames;
    private float sheetStart, sheetFps = 30f;

    // ------------------------------------------------------------------ setup

    private void Awake()
    {
        player = GetComponent<PlayerController>();
        body = GetComponent<SpriteRenderer>();
        Transform w = transform.Find("HeavyWeapon");
        weapon = w != null ? w.GetComponent<SpriteRenderer>() : null;
        BuildAura();
        BuildSheetRenderer();
    }

    private void OnEnable()
    {
        if (player == null) return;
        player.IgniteChanged += OnIgnite;
        player.IgniteBurst += OnIgniteBurst;
        player.ParryStarted += OnParryStarted;
        player.ParrySucceeded += OnParried;
    }

    private void OnDisable()
    {
        if (player == null) return;
        player.IgniteChanged -= OnIgnite;
        player.IgniteBurst -= OnIgniteBurst;
        player.ParryStarted -= OnParryStarted;
        player.ParrySucceeded -= OnParried;
    }

    private static Material Spark
    {
        get
        {
            if (sparkMaterial == null) sparkMaterial = new Material(Shader.Find("Sprites/Default")) { name = "IgniteFxSpark" };
            return sparkMaterial;
        }
    }

    // A soft round blob (smoke, glow). The texture is made once, in code.
    private static Material Puff
    {
        get
        {
            if (puffMaterial == null)
            {
                const int n = 32;
                var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = "IgnitePuff", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
                for (int y = 0; y < n; y++)
                {
                    for (int x = 0; x < n; x++)
                    {
                        float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(n * 0.5f, n * 0.5f)) / (n * 0.5f);
                        float a = Mathf.Clamp01(1f - d);
                        a = a * a * (3f - 2f * a);
                        tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                    }
                }
                tex.Apply();
                puffMaterial = new Material(Shader.Find("Sprites/Default")) { name = "IgniteFxPuff", mainTexture = tex };
            }
            return puffMaterial;
        }
    }

    // A child renderer at the feet for playing a whole sprite sheet (the quench effect) over the player.
    private void BuildSheetRenderer()
    {
        var go = new GameObject("IgniteSheetFx");
        go.transform.SetParent(transform, false);
        sheet = go.AddComponent<SpriteRenderer>();
        if (body != null)
        {
            sheet.sharedMaterial = body.sharedMaterial;
            sheet.sortingLayerID = body.sortingLayerID;
            sheet.sortingOrder = body.sortingOrder + 5;
        }
        sheet.enabled = false;
    }

    private void PlaySheet(Sprite[] frames, float fps)
    {
        if (sheet == null || frames == null || frames.Length == 0) return;
        sheetFrames = frames;
        sheetFps = Mathf.Max(1f, fps);
        sheetStart = Time.time;
    }

    private void Update()
    {
        if (sheet == null || sheetFrames == null) return;

        int i = (int)((Time.time - sheetStart) * sheetFps);
        if (i >= sheetFrames.Length)
        {
            sheet.enabled = false;
            sheetFrames = null;
            return;
        }

        sheet.sprite = sheetFrames[i];
        sheet.flipX = body != null && body.flipX;
        sheet.enabled = sheet.sprite != null;
    }

    // ------------------------------------------------------------------- glow

    // The body (and the weapon on it) glows faintly teal while ignited, flickering faster as the power runs low, and pulses on every switch.
    private void LateUpdate()
    {
        if (player == null || body == null) return;

        Color c = Color.white;
        if (player.IsIgnited)
        {
            float flicker = player.Power < 20f ? 14f : 6f;
            c = Color.Lerp(Color.white, Glow, 0.35f + 0.2f * Mathf.Sin(Time.unscaledTime * flicker));
        }

        float t = (Time.unscaledTime - pulseStart) / pulseLength;
        if (t >= 0f && t < 1f)
        {
            float k = 1f - t;
            c = Color.Lerp(c, pulseFrom, k * k);
        }

        if (c != applied)   // only write on change, so nothing else that tints the sprite gets stomped while we're idle
        {
            applied = c;
            body.color = c;
            if (weapon != null) weapon.color = c;
        }
    }

    private void Pulse(Color from, float seconds)
    {
        pulseFrom = from;
        pulseLength = Mathf.Max(0.05f, seconds);
        pulseStart = Time.unscaledTime;
    }

    private Vector3 Chest()
    {
        return transform.position + Vector3.up * BodyHeight;
    }

    // ----------------------------------------------------------------- ignite

    // Called the moment ignite switches on or off (the burst itself waits for the animation's key frame).
    private void OnIgnite(bool on)
    {
        if (on)
        {
            if (aura != null) aura.Play();
            Pulse(new Color(0.55f, 1f, 0.9f, 1f), 0.5f);
            return;
        }

        if (aura != null) aura.Stop(true, ParticleSystemStopBehavior.StopEmitting);   // what is already in the air fades out

        return;   // switching ignite off plays no animation, smoke or flash
    }

    // The key frame of the ignition animation: the flames burst out of the censer.
    private void OnIgniteBurst()
    {
        Vector3 chest = Chest();

        Ring(chest, new Color(1f, 1f, 1f, 1f), 7f, 0.22f, 0.07f);   // the thin white ring
        Ring(chest, Teal, 4.2f, 0.4f, 0.12f);                       // the teal ring behind it

        // a spray of teal sparks thrown out of the body
        ParticleSystem sparks = Make("IgniteSparks", chest, null, Spark, 21);
        var m = sparks.main;
        m.duration = 0.3f;
        m.startLifetime = new ParticleSystem.MinMaxCurve(0.3f, 0.65f);
        m.startSpeed = new ParticleSystem.MinMaxCurve(3f, 8f);
        m.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.14f);
        m.startColor = new ParticleSystem.MinMaxGradient(TealDeep, Teal);
        m.gravityModifier = -0.25f;
        var e = sparks.emission;
        e.rateOverTime = 0f;
        e.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)40) });
        var s = sparks.shape;
        s.shapeType = ParticleSystemShapeType.Circle;
        s.radius = 0.2f;
        FadeAndShrink(sparks, 1f, 0f);
        sparks.Play();

        Pop(chest, new Color(0.9f, 1f, 0.97f, 0.9f), 2.4f, 0.24f);    // the bright orb
        HeavyAttackFx.ScreenFlash(new Color(0.4f, 1f, 0.85f, 0.26f), 0.4f);
        CameraFollow.Shake(0.06f, 0.14f);
        Pulse(new Color(0.45f, 1f, 0.9f, 1f), 0.5f);
    }

    // Teal motes drifting up around the body for as long as ignite is on. Parented to the player; the particles stay in the world.
    private void BuildAura()
    {
        var go = new GameObject("IgniteAura");
        go.transform.SetParent(transform, false);
        go.transform.localPosition = new Vector3(0f, BodyHeight, 0f);

        aura = go.AddComponent<ParticleSystem>();
        aura.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var m = aura.main;
        m.playOnAwake = false;
        m.loop = true;
        m.simulationSpace = ParticleSystemSimulationSpace.World;
        m.maxParticles = 120;
        m.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 1.1f);
        m.startSpeed = new ParticleSystem.MinMaxCurve(0.25f, 1f);
        m.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.13f);
        m.startColor = new ParticleSystem.MinMaxGradient(TealDeep, Teal);
        m.gravityModifier = -0.3f;

        var e = aura.emission;
        e.rateOverTime = 22f;

        var s = aura.shape;
        s.shapeType = ParticleSystemShapeType.Box;
        s.scale = new Vector3(0.7f, 1.3f, 0.1f);

        FadeAndShrink(aura, 1f, 0f);

        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = Spark;
        r.renderMode = ParticleSystemRenderMode.Billboard;
        r.sortingOrder = 21;
    }

    // ------------------------------------------------------------------ parry

    // A thin white ring flashes round the player as the swing starts (the game's own swing and teal trail play on the body).
    private void OnParryStarted()
    {
        Ring(Chest(), Color.white, 6f, 0.2f, 0.06f);
        Pulse(new Color(0.7f, 1f, 0.95f, 1f), 0.25f);
    }

    // The blow was turned aside at `spot`.
    private void OnParried(Vector2 spot)
    {
        Vector3 at = new Vector3(spot.x, spot.y, 0f);

        ParticleSystem sparks = Make("ParrySparks", at, null, Spark, 22);
        var m = sparks.main;
        m.duration = 0.3f;
        m.startLifetime = new ParticleSystem.MinMaxCurve(0.2f, 0.45f);
        m.startSpeed = new ParticleSystem.MinMaxCurve(5f, 12f);
        m.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.14f);
        m.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 1f, 1f, 1f), Teal);
        m.gravityModifier = 0.5f;
        var e = sparks.emission;
        e.rateOverTime = 0f;
        e.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)38) });
        var s = sparks.shape;
        s.shapeType = ParticleSystemShapeType.Circle;
        s.radius = 0.05f;
        FadeAndShrink(sparks, 1f, 0f);
        sparks.Play();

        Ring(at, Teal, 5f, 0.3f, 0.1f);
        Pop(at, new Color(1f, 1f, 1f, 0.95f), 1.9f, 0.18f);   // the white orb
        HeavyAttackFx.ScreenFlash(new Color(0.85f, 1f, 1f, 0.22f), 0.18f);
    }

    // ---------------------------------------------------------------- helpers

    // A ring of particles flying straight out from `position`, like a shockwave seen edge-on from the front.
    private static void Ring(Vector3 position, Color color, float speed, float life, float size)
    {
        ParticleSystem ring = Make("Ring", position, null, Spark, 22);
        var m = ring.main;
        m.duration = 0.1f;
        m.startLifetime = life;
        m.startSpeed = speed;
        m.startSize = size;
        m.startColor = color;
        var e = ring.emission;
        e.rateOverTime = 0f;
        e.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)56) });
        var s = ring.shape;
        s.shapeType = ParticleSystemShapeType.Circle;
        s.radius = 0.15f;
        s.radiusThickness = 0f;   // only on the rim, so the particles form a clean ring
        FadeAndShrink(ring, 1f, 0.4f);
        ring.Play();
    }

    // One big soft blob that flashes and is gone almost at once: the "pop" of light.
    private static void Pop(Vector3 position, Color color, float size, float life)
    {
        ParticleSystem pop = Make("Pop", position, null, Puff, 22);
        var m = pop.main;
        m.duration = 0.1f;
        m.startLifetime = life;
        m.startSpeed = 0f;
        m.startSize = size;
        m.startColor = color;
        var e = pop.emission;
        e.rateOverTime = 0f;
        e.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)1) });
        var s = pop.shape;
        s.enabled = false;
        FadeAndShrink(pop, 0.6f, 1.2f);
        pop.Play();
    }

    // A one-shot particle system that destroys itself when its particles have all died.
    private static ParticleSystem Make(string label, Vector3 position, Transform parent, Material material, int sortingOrder)
    {
        var go = new GameObject(label);
        if (parent != null)
        {
            go.transform.SetParent(parent, false);
            go.transform.position = position;
        }
        else
        {
            go.transform.position = new Vector3(position.x, position.y, 0f);
        }

        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = ps.main;
        main.playOnAwake = false;
        main.loop = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.stopAction = ParticleSystemStopAction.Destroy;

        var renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = material;
        renderer.renderMode = ParticleSystemRenderMode.Billboard;
        renderer.sortingOrder = sortingOrder;   // in front of the body and all of its weapon / flame layers
        return ps;
    }

    private static void FadeAndShrink(ParticleSystem ps, float startSize, float endSize)
    {
        var colour = ps.colorOverLifetime;
        colour.enabled = true;
        var gradient = new Gradient();
        gradient.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.4f), new GradientAlphaKey(0f, 1f) });
        colour.color = gradient;

        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, startSize, 1f, endSize));
    }
}

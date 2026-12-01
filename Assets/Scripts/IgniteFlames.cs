using UnityEngine;

// The flames of ignite mode (Q), added to the player by PlayerController.
//
//   Ignite ON  - the key frame of the ignition animation throws out a burst of flames round the body, a wave of fire
//                along the ground, and a spray of embers (the teal rings and sparks come from IgniteFx).
//   While on   - the censer burns with a constant flame. While a swing, the parry or the ignition animation is playing,
//                the game's own sprites draw the fire (the orange flame layer of the overhead swing), so this one steps aside
//                and comes back as soon as the player is free again.
//   Ignite OFF - the flame dies away at once.
//
// Every attack while ignited is the overhead power swing (see PlayerController.StartAttack), so the fire you see during
// an attack is exactly the right-click attack's own flame.
[DefaultExecutionOrder(61)]
public class IgniteFlames : MonoBehaviour
{
    private const float BodyHeight = 0.9f;

    [Tooltip("Where the censer's flame burns while idle / walking: units in front of the player (flips with facing) and above the feet. Nudge until it sits on the censer.")]
    [SerializeField] private Vector2 censerOffset = new Vector2(0.55f, 0.35f);
    [SerializeField] private float flameRate = 34f;
    [SerializeField] private float emberRate = 7f;

    private static Material puffMaterial, sparkMaterial;

    private PlayerController player;
    private ParticleSystem flame, embers;

    // ------------------------------------------------------------------ setup

    private void Awake()
    {
        player = GetComponent<PlayerController>();
        flame = BuildFlame();
        embers = BuildEmbers();
    }

    private void OnEnable()
    {
        if (player == null) return;
        player.IgniteBurst += OnIgniteBurst;
        player.IgniteChanged += OnIgnite;
    }

    private void OnDisable()
    {
        if (player == null) return;
        player.IgniteBurst -= OnIgniteBurst;
        player.IgniteChanged -= OnIgnite;
    }

    private static Material Puff
    {
        get
        {
            if (puffMaterial == null)
            {
                const int n = 32;
                var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = "FlamePuff", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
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
                puffMaterial = new Material(Shader.Find("Sprites/Default")) { name = "IgniteFlamePuff", mainTexture = tex };
            }
            return puffMaterial;
        }
    }

    private static Material Spark
    {
        get
        {
            if (sparkMaterial == null) sparkMaterial = new Material(Shader.Find("Sprites/Default")) { name = "IgniteFlameSpark" };
            return sparkMaterial;
        }
    }

    // The orange -> red colour of a flame over its life: pale yellow at birth, orange, then dark red as it fades.
    private static void FlameLook(ParticleSystem ps, float startSize, float endSize)
    {
        var colour = ps.colorOverLifetime;
        colour.enabled = true;
        var g = new Gradient();
        g.SetKeys(
            new[]
            {
                new GradientColorKey(new Color(1f, 0.95f, 0.55f), 0f),
                new GradientColorKey(new Color(1f, 0.52f, 0.10f), 0.45f),
                new GradientColorKey(new Color(0.55f, 0.10f, 0.05f), 1f),
            },
            new[]
            {
                new GradientAlphaKey(0f, 0f),
                new GradientAlphaKey(0.9f, 0.12f),
                new GradientAlphaKey(0.6f, 0.6f),
                new GradientAlphaKey(0f, 1f),
            });
        colour.color = g;

        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, startSize, 1f, endSize));
    }

    // The constant flame on the censer: soft blobs that rise, shrink and darken.
    private ParticleSystem BuildFlame()
    {
        var go = new GameObject("IgniteCenserFlame");
        go.transform.SetParent(transform, false);

        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var m = ps.main;
        m.playOnAwake = false;
        m.loop = true;
        m.simulationSpace = ParticleSystemSimulationSpace.World;
        m.maxParticles = 90;
        m.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.65f);
        m.startSpeed = new ParticleSystem.MinMaxCurve(0.15f, 0.5f);
        m.startSize = new ParticleSystem.MinMaxCurve(0.22f, 0.4f);
        m.startColor = Color.white;
        m.gravityModifier = -0.9f;   // flames rise

        var e = ps.emission;
        e.rateOverTime = flameRate;
        e.enabled = false;

        var s = ps.shape;
        s.shapeType = ParticleSystemShapeType.Circle;
        s.radius = 0.08f;

        FlameLook(ps, 1f, 0.15f);

        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = Puff;
        r.renderMode = ParticleSystemRenderMode.Billboard;
        r.sortingOrder = 23;
        ps.Play();
        return ps;
    }

    // A few sparks thrown off the flame now and then.
    private ParticleSystem BuildEmbers()
    {
        var go = new GameObject("IgniteCenserEmbers");
        go.transform.SetParent(transform, false);

        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var m = ps.main;
        m.playOnAwake = false;
        m.loop = true;
        m.simulationSpace = ParticleSystemSimulationSpace.World;
        m.maxParticles = 40;
        m.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 1.0f);
        m.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 1.8f);
        m.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.09f);
        m.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.55f, 0.1f, 1f), new Color(1f, 0.9f, 0.4f, 1f));
        m.gravityModifier = -0.25f;

        var e = ps.emission;
        e.rateOverTime = emberRate;
        e.enabled = false;

        var s = ps.shape;
        s.shapeType = ParticleSystemShapeType.Circle;
        s.radius = 0.12f;

        var colour = ps.colorOverLifetime;
        colour.enabled = true;
        var g = new Gradient();
        g.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.5f), new GradientAlphaKey(0f, 1f) });
        colour.color = g;

        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0f));

        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = Spark;
        r.renderMode = ParticleSystemRenderMode.Billboard;
        r.sortingOrder = 24;
        ps.Play();
        return ps;
    }

    // ------------------------------------------------------------- constant fire

    private void LateUpdate()
    {
        if (player == null) return;

        // Burn while ignite is on and the game's own sprites aren't already drawing the swing's flame.
        bool on = player.IsIgnited && !player.IsSwinging && !player.IsDead;

        Vector3 at = transform.position + new Vector3(censerOffset.x * player.FacingDirection, censerOffset.y, 0f);
        flame.transform.position = at;
        embers.transform.position = at;

        var fe = flame.emission;
        fe.enabled = on;
        var ee = embers.emission;
        ee.enabled = on;
    }

    private void OnIgnite(bool on)
    {
        if (on) return;

        // Put out: no new flames; what is in the air fades out by itself.
        var fe = flame.emission;
        fe.enabled = false;
        var ee = embers.emission;
        ee.enabled = false;
    }

    // ------------------------------------------------------------------ the burst

    // The key frame of the ignition animation: the censer flares up. Flames pour out round the body, a wave of fire runs
    // along the ground to both sides, and embers fly off.
    private void OnIgniteBurst()
    {
        Vector3 chest = transform.position + Vector3.up * BodyHeight;
        Vector3 feet = transform.position + Vector3.up * 0.1f;

        // flames billowing up round the body
        ParticleSystem bloom = Make("IgniteFlameBloom", chest, Puff, 23);
        var m = bloom.main;
        m.duration = 0.3f;
        m.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 0.95f);
        m.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 3.2f);
        m.startSize = new ParticleSystem.MinMaxCurve(0.35f, 0.75f);
        m.startColor = Color.white;
        m.gravityModifier = -0.6f;
        var e = bloom.emission;
        e.rateOverTime = 0f;
        e.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)46) });
        var s = bloom.shape;
        s.shapeType = ParticleSystemShapeType.Circle;
        s.radius = 0.45f;
        FlameLook(bloom, 1f, 0.2f);
        bloom.Play();

        // a wave of fire running out along the ground
        ParticleSystem wave = Make("IgniteFlameWave", feet, Puff, 22);
        var w = wave.main;
        w.duration = 0.2f;
        w.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.6f);
        w.startSpeed = new ParticleSystem.MinMaxCurve(3f, 6f);
        w.startSize = new ParticleSystem.MinMaxCurve(0.3f, 0.55f);
        w.startColor = Color.white;
        w.gravityModifier = -0.3f;
        var we = wave.emission;
        we.rateOverTime = 0f;
        we.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)26) });
        var ws = wave.shape;
        ws.shapeType = ParticleSystemShapeType.Box;
        ws.scale = new Vector3(0.1f, 0.05f, 0.1f);
        var vel = wave.velocityOverLifetime;
        vel.enabled = true;
        vel.space = ParticleSystemSimulationSpace.World;
        vel.x = new ParticleSystem.MinMaxCurve(-5f, 5f);   // thrown left and right
        vel.y = new ParticleSystem.MinMaxCurve(0f, 0f);
        vel.z = new ParticleSystem.MinMaxCurve(0f, 0f);
        FlameLook(wave, 1f, 0.3f);
        wave.Play();

        // embers out to both sides
        HeavyAttackFx.Embers(chest, Vector2.right, 1.2f);
        HeavyAttackFx.Embers(chest, Vector2.left, 1.2f);

        HeavyAttackFx.ScreenFlash(new Color(1f, 0.55f, 0.15f, 0.12f), 0.3f);
    }

    // A one-shot particle system that destroys itself when its particles have all died.
    private static ParticleSystem Make(string label, Vector3 position, Material material, int sortingOrder)
    {
        var go = new GameObject(label);
        go.transform.position = new Vector3(position.x, position.y, 0f);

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
        renderer.sortingOrder = sortingOrder;
        return ps;
    }
}

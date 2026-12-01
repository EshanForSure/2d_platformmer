using System.Collections.Generic;
using UnityEngine;

// Blue slide trail for the dash, in the style of the original game:
//   - glowing blue afterimages of the character, left behind every few hundredths of a second, that fade and shrink
//   - a stream of blue speed-streak sparks thrown backwards from the feet
// PlayerController calls Begin() when the dash starts and End() when it finishes (or is cancelled).
[DisallowMultipleComponent]
public class DashTrail : MonoBehaviour
{
    [Header("Afterimages")]
    [Tooltip("Seconds between afterimages while dashing.")]
    [SerializeField] private float spawnInterval = 0.05f;
    [Tooltip("Seconds an afterimage takes to fade out.")]
    [SerializeField] private float lifetime = 0.28f;
    [SerializeField] private Color startColor = new Color(0.3f, 0.6f, 1f, 0.5f);
    [SerializeField] private Color endColor = new Color(0.15f, 0.35f, 1f, 0f);
    [Tooltip("How much of its size an afterimage loses as it fades (0 = none).")]
    [SerializeField, Range(0f, 0.5f)] private float shrink = 0.12f;

    [Header("Streak sparks")]
    [Tooltip("Extra blue speed-streak sparks. Off = afterimages only.")]
    [SerializeField] private bool streaks = false;
    [SerializeField] private float streakRate = 60f;

    private class Afterimage
    {
        public GameObject root;
        public SpriteRenderer[] renderers;
        public Vector3 baseScale;
        public float age;
    }

    private readonly List<Afterimage> active = new List<Afterimage>();
    private readonly Stack<Afterimage> pool = new Stack<Afterimage>();
    private SpriteRenderer body;
    private Material silhouette;
    private ParticleSystem streakSystem;
    private Transform holder;
    private bool dashing;
    private float spawnTimer;
    private float direction = 1f;

    private void Awake()
    {
        body = GetComponent<SpriteRenderer>();

        Shader shader = Shader.Find("Sprites/DashSilhouette");
        if (shader == null)
        {
            shader = Shader.Find("Sprites/Default");   // still blue, just not glowing
        }
        silhouette = new Material(shader) { name = "DashTrailSilhouette" };

        // Afterimages live in the scene root (not under the player) so they stay where they were left.
        holder = new GameObject("DashTrailAfterimages").transform;

        if (streaks)
        {
            BuildStreakSystem();
        }
    }

    private void OnDestroy()
    {
        if (holder != null)
        {
            Destroy(holder.gameObject);
        }
        if (silhouette != null)
        {
            Destroy(silhouette);
        }
    }

    public void Begin(float facing)
    {
        dashing = true;
        direction = facing >= 0f ? 1f : -1f;
        spawnTimer = 0f;   // first afterimage appears immediately

        if (streakSystem != null)
        {
            streakSystem.transform.localPosition = new Vector3(0f, 0.12f, 0f);
            var shape = streakSystem.shape;
            shape.rotation = new Vector3(0f, -90f * direction, 0f);   // throw the sparks backwards
            var emission = streakSystem.emission;
            emission.rateOverTime = streakRate;
            if (!streakSystem.isPlaying)
            {
                streakSystem.Play();
            }
        }
    }

    public void End()
    {
        dashing = false;
        if (streakSystem != null)
        {
            var emission = streakSystem.emission;
            emission.rateOverTime = 0f;
        }
    }

    private void LateUpdate()
    {
        float dt = Time.deltaTime;

        if (dashing)
        {
            spawnTimer -= dt;
            if (spawnTimer <= 0f)
            {
                spawnTimer += spawnInterval;
                Spawn();
            }
        }

        for (int i = active.Count - 1; i >= 0; i--)
        {
            Afterimage a = active[i];
            a.age += dt;
            float t = a.age / Mathf.Max(0.01f, lifetime);
            if (t >= 1f)
            {
                a.root.SetActive(false);
                pool.Push(a);
                active.RemoveAt(i);
                continue;
            }

            // Fade quickly at first then linger, like a motion smear.
            float eased = 1f - (1f - t) * (1f - t);
            Color c = Color.Lerp(startColor, endColor, eased);
            foreach (SpriteRenderer sr in a.renderers)
            {
                SetTint(sr, c);
            }
            a.root.transform.localScale = a.baseScale * (1f - shrink * eased);
        }
    }

    // Copies the body and every visible weapon layer (not the cross-dissolve ghosts) as one blue silhouette.
    private void Spawn()
    {
        SpawnAt(transform.position, 0f);
    }

    /// <summary>Leaves a line of blue afterimages from 'from' to 'to' (used by the teleport, which jumps instantly).</summary>
    public void Path(Vector3 from, Vector3 to, float step)
    {
        float len = Vector3.Distance(from, to);
        int n = Mathf.Clamp(Mathf.CeilToInt(len / Mathf.Max(0.1f, step)), 2, 14);
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)(n - 1);
            SpawnAt(Vector3.Lerp(from, to, t), (1f - t) * lifetime * 0.6f);   // the ones near the start are older, so they fade first
        }
    }

    private void SpawnAt(Vector3 pos, float startAge)
    {
        if (body == null || body.sprite == null)
        {
            return;
        }

        List<SpriteRenderer> sources = new List<SpriteRenderer> { body };
        foreach (SpriteRenderer child in GetComponentsInChildren<SpriteRenderer>())
        {
            if (child == body || !child.enabled || child.sprite == null || child.name.StartsWith("BlendGhost"))
            {
                continue;
            }
            sources.Add(child);
        }

        Afterimage a = pool.Count > 0 ? pool.Pop() : CreateAfterimage();
        EnsureRendererCount(a, sources.Count);

        a.age = startAge;
        a.root.transform.position = pos;
        a.root.transform.rotation = transform.rotation;
        a.baseScale = transform.lossyScale;
        a.root.transform.localScale = a.baseScale;
        a.root.SetActive(true);

        for (int i = 0; i < a.renderers.Length; i++)
        {
            SpriteRenderer sr = a.renderers[i];
            if (i >= sources.Count)
            {
                sr.enabled = false;
                continue;
            }

            SpriteRenderer src = sources[i];
            sr.enabled = true;
            sr.sprite = src.sprite;
            sr.flipX = src.flipX;
            sr.flipY = src.flipY;
            sr.sortingLayerID = src.sortingLayerID;
            sr.sortingOrder = src.sortingOrder - 5;   // behind the real character
            SetTint(sr, startColor);
            sr.transform.localPosition = a.root.transform.InverseTransformPoint(src.transform.position - transform.position + pos);
        }

        active.Add(a);
    }

    private static readonly int TintId = Shader.PropertyToID("_Tint");
    private MaterialPropertyBlock block;

    // The 2D renderer doesn't pass SpriteRenderer.color to a custom shader, so the tint is set directly.
    private void SetTint(SpriteRenderer sr, Color c)
    {
        if (block == null)
        {
            block = new MaterialPropertyBlock();
        }
        sr.GetPropertyBlock(block);
        block.SetColor(TintId, c);
        sr.SetPropertyBlock(block);
    }

    private Afterimage CreateAfterimage()
    {
        var a = new Afterimage { root = new GameObject("Afterimage") };
        a.root.transform.SetParent(holder, false);
        a.renderers = new SpriteRenderer[0];
        return a;
    }

    private void EnsureRendererCount(Afterimage a, int needed)
    {
        if (a.renderers.Length >= needed)
        {
            return;
        }

        var list = new List<SpriteRenderer>(a.renderers);
        while (list.Count < needed)
        {
            var go = new GameObject("Layer");
            go.transform.SetParent(a.root.transform, false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sharedMaterial = silhouette;
            list.Add(sr);
        }
        a.renderers = list.ToArray();
    }

    private void BuildStreakSystem()
    {
        var go = new GameObject("DashStreaks");
        go.transform.SetParent(transform, false);

        streakSystem = go.AddComponent<ParticleSystem>();
        streakSystem.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = streakSystem.main;
        main.playOnAwake = false;
        main.loop = true;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.15f, 0.35f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(2f, 6f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.1f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.3f, 0.7f, 1f, 0.9f), new Color(0.7f, 0.9f, 1f, 0.9f));
        main.gravityModifier = 0f;

        var emission = streakSystem.emission;
        emission.rateOverTime = 0f;

        var shape = streakSystem.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(0.1f, 1.1f, 0.1f);   // spread from the feet up to chest height
        shape.rotation = new Vector3(0f, -90f, 0f);

        // Fade out and shrink along the lifetime.
        var colour = streakSystem.colorOverLifetime;
        colour.enabled = true;
        var gradient = new Gradient();
        gradient.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
        colour.color = gradient;

        var size = streakSystem.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.2f));

        // Long thin streaks along the direction of travel, not round dots.
        var psr = go.GetComponent<ParticleSystemRenderer>();
        psr.sharedMaterial = silhouette;
        psr.renderMode = ParticleSystemRenderMode.Stretch;
        psr.velocityScale = 0.08f;
        psr.lengthScale = 3f;
        psr.sortingOrder = body != null ? body.sortingOrder - 4 : 5;
    }
}

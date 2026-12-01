using UnityEngine;

// Gentle life for the Radamés arena: light shafts breathe and dust motes drift upward through them.
public class ArenaAmbience : MonoBehaviour
{
    public SpriteRenderer[] shafts;
    public float[] baseAlpha;
    public Sprite dustSprite;
    public int dustCount = 70;
    public Vector2 areaMin = new Vector2(-12f, -2.2f);
    public Vector2 areaMax = new Vector2(12f, 9f);

    private Transform[] dust;
    private float[] speed, sway, phase;
    private SpriteRenderer[] dustRenderers;

    private void Start()
    {
        if (dustSprite == null) return;
        dust = new Transform[dustCount];
        dustRenderers = new SpriteRenderer[dustCount];
        speed = new float[dustCount];
        sway = new float[dustCount];
        phase = new float[dustCount];
        for (int i = 0; i < dustCount; i++)
        {
            var go = new GameObject("Dust");
            go.transform.SetParent(transform, false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = dustSprite;
            sr.sortingOrder = 31;
            float s = Random.Range(0.1f, 0.3f);
            go.transform.localScale = new Vector3(s, s, 1f);
            go.transform.position = new Vector3(Random.Range(areaMin.x, areaMax.x), Random.Range(areaMin.y, areaMax.y), 0f);
            sr.color = new Color(0.8f, 0.85f, 0.95f, Random.Range(0.1f, 0.35f));
            dust[i] = go.transform;
            dustRenderers[i] = sr;
            speed[i] = Random.Range(0.08f, 0.3f);
            sway[i] = Random.Range(0.1f, 0.5f);
            phase[i] = Random.Range(0f, 6.28f);
        }
    }

    private void Update()
    {
        float t = Time.time;
        if (shafts != null)
        {
            for (int i = 0; i < shafts.Length; i++)
            {
                if (shafts[i] == null) continue;
                float a = (baseAlpha != null && i < baseAlpha.Length ? baseAlpha[i] : 0.3f) * (0.8f + 0.2f * Mathf.Sin(t * 0.35f + i * 1.7f));
                var c = shafts[i].color; c.a = a; shafts[i].color = c;
            }
        }
        if (dust == null) return;
        for (int i = 0; i < dust.Length; i++)
        {
            var p = dust[i].position;
            p.y += speed[i] * Time.deltaTime;
            p.x += Mathf.Sin(t * 0.5f + phase[i]) * sway[i] * Time.deltaTime;
            if (p.y > areaMax.y) { p.y = areaMin.y; p.x = Random.Range(areaMin.x, areaMax.x); }
            dust[i].position = p;
        }
    }
}

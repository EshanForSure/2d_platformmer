using UnityEngine;

// Hit reaction matched to the real Radamés fight: on every hit the whole sprite flashes a flat white silhouette,
// then fades through a pale icy blue. Replaces the red tint RadamesBoss applies when it takes damage.
// Installs itself on any RadamesBoss when a scene loads, so no scene or prefab edits are needed.
[DisallowMultipleComponent]
public class RadamesHitFlash : MonoBehaviour
{
    [Tooltip("Seconds of solid white.")]
    public float whiteTime = 0.07f;
    [Tooltip("Seconds of the blue fade after the white.")]
    public float fadeTime = 0.12f;
    public Color fadeColor = new Color(0.6f, 0.8f, 1f, 0.8f);

    private RadamesBoss boss;
    private SpriteRenderer sr;
    private SpriteRenderer overlay;
    private int lastHealth;
    private float t = -1f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        foreach (var b in UnityEngine.Object.FindObjectsByType<RadamesBoss>(FindObjectsSortMode.None))
            if (b.GetComponent<RadamesHitFlash>() == null)
                b.gameObject.AddComponent<RadamesHitFlash>();
    }

    private void Awake()
    {
        boss = GetComponent<RadamesBoss>();
        sr = GetComponent<SpriteRenderer>();

        // "GUI/Text Shader" draws the sprite's alpha in the vertex colour, which gives a flat silhouette.
        var shader = Shader.Find("GUI/Text Shader");
        if (boss == null || sr == null || shader == null) { Destroy(this); return; }

        var go = new GameObject("HitFlash");
        go.transform.SetParent(transform, false);
        overlay = go.AddComponent<SpriteRenderer>();
        overlay.material = new Material(shader);
        overlay.enabled = false;
    }

    private void Start()
    {
        if (boss != null) lastHealth = boss.CurrentHealth;
    }

    private void LateUpdate()
    {
        if (boss == null || overlay == null) return;

        int hp = boss.CurrentHealth;
        if (hp < lastHealth) t = 0f;
        lastHealth = hp;

        if (t < 0f) return;

        t += Time.deltaTime;
        if (t >= whiteTime + fadeTime)
        {
            t = -1f;
            overlay.enabled = false;
            return;
        }

        overlay.enabled = true;
        overlay.sprite = sr.sprite;
        overlay.flipX = sr.flipX;
        overlay.sortingLayerID = sr.sortingLayerID;
        overlay.sortingOrder = sr.sortingOrder + 1;

        if (t < whiteTime) overlay.color = Color.white;
        else
        {
            float k = (t - whiteTime) / fadeTime;
            overlay.color = new Color(fadeColor.r, fadeColor.g, fadeColor.b, fadeColor.a * (1f - k));
        }

        // cancel the red hit tint that RadamesBoss.Update applies
        var c = sr.color;
        if (Mathf.Abs(c.r - 1f) < 0.01f && Mathf.Abs(c.g - 0.55f) < 0.02f) sr.color = Color.white;
    }
}

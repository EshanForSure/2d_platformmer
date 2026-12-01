using System.Collections;
using UnityEngine;

/// <summary>
/// Sits inside the boss arena below the collapse room. When the falling player enters it, the camera switches to
/// the arena's bounds, the bridge backgrounds are hidden, the music crossfades and Radamés wakes up.
/// </summary>
[RequireComponent(typeof(BoxCollider2D))]
public class ArenaDrop : MonoBehaviour
{
    [Header("Camera bounds inside the arena")]
    public float minX = 27.4f;
    public float maxX = 52.6f;
    public float minY = -19f;
    public float maxY = -5.8f;

    [Header("Boss")]
    public RadamesBoss boss;

    [Header("Music")]
    public AudioSource levelMusic;
    public AudioSource arenaMusic;
    public float musicFade = 1.5f;

    [Header("Look")]
    [Tooltip("Bridge-only objects to switch off once the player is in the arena (sky, towers, mist).")]
    public GameObject[] hideOnEnter;
    public SpriteRenderer[] vignettes;
    public float vignetteAlpha = 1f;

    private bool entered;

    private void Awake()
    {
        GetComponent<BoxCollider2D>().isTrigger = true;
        if (arenaMusic != null) { arenaMusic.playOnAwake = false; arenaMusic.Stop(); }
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (entered || other.GetComponentInParent<PlayerController>() == null) return;
        entered = true;
        if (CameraFollow.Instance != null) CameraFollow.Instance.SetBounds(minX, maxX, minY, maxY);
        foreach (var g in hideOnEnter) if (g != null) g.SetActive(false);
        if (boss != null) boss.Activate();
        StartCoroutine(Fades());
    }

    private IEnumerator Fades()
    {
        float startLevel = levelMusic != null ? levelMusic.volume : 0f;
        float targetArena = arenaMusic != null ? arenaMusic.volume : 0f;
        if (arenaMusic != null) { arenaMusic.volume = 0f; arenaMusic.Play(); }
        var startA = new float[vignettes.Length];
        for (int i = 0; i < vignettes.Length; i++) if (vignettes[i] != null) startA[i] = vignettes[i].color.a;

        float t = 0f;
        while (t < musicFade)
        {
            t += Time.deltaTime;
            float k = Mathf.Clamp01(t / musicFade);
            if (levelMusic != null) levelMusic.volume = Mathf.Lerp(startLevel, 0f, k);
            if (arenaMusic != null) arenaMusic.volume = Mathf.Lerp(0f, targetArena, k);
            for (int i = 0; i < vignettes.Length; i++)
            {
                if (vignettes[i] == null) continue;
                var c = vignettes[i].color; c.a = Mathf.Lerp(startA[i], vignetteAlpha, k); vignettes[i].color = c;
            }
            yield return null;
        }
        if (levelMusic != null) levelMusic.Stop();
    }
}

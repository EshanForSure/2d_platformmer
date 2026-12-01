using UnityEngine;

/// <summary>Loops a list of sprites on this SpriteRenderer (torches, candles).</summary>
[RequireComponent(typeof(SpriteRenderer))]
public class SpriteLoop : MonoBehaviour
{
    public Sprite[] frames;
    public float fps = 10f;
    [Tooltip("Start each copy at a random frame so neighbours don't flicker in sync.")]
    public bool randomStart = true;

    private SpriteRenderer sr;
    private float t;

    private void Awake()
    {
        sr = GetComponent<SpriteRenderer>();
        if (randomStart && frames != null && frames.Length > 0) t = Random.Range(0f, frames.Length);
    }

    private void Update()
    {
        if (frames == null || frames.Length == 0) return;
        t += Time.deltaTime * fps;
        sr.sprite = frames[(int)t % frames.Length];
    }
}

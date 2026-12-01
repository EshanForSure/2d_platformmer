using UnityEngine;

// Wind effect for the double jump, using the game's own "air jump spiral dust" animation (Assets/Resources/AirJumpFx):
// a spiral of wind streaks is kicked up where the second jump starts, and a smaller, fainter one trails behind while rising.
public class AirJumpSmoke : MonoBehaviour
{
    private static Sprite[] frames;

    private Collider2D col;
    private int order = 9;
    private float nextTrail, trailUntil;
    private int trailsLeft;

    private static Sprite[] Frames
    {
        get
        {
            if (frames != null && frames.Length > 0) return frames;
            frames = Resources.LoadAll<Sprite>("AirJumpFx/airJumpSpiralDust");
            System.Array.Sort(frames, (a, b) => string.CompareOrdinal(a.name, b.name));
            return frames;
        }
    }

    private class Wind : MonoBehaviour
    {
        public Sprite[] frames;
        public SpriteRenderer sr;
        public float fps = 26f, age, alpha = 1f;
        public Vector2 drift;

        private void Update()
        {
            age += Time.deltaTime;
            int f = Mathf.FloorToInt(age * fps);
            if (f >= frames.Length) { Destroy(gameObject); return; }
            sr.sprite = frames[f];
            transform.position += (Vector3)(drift * Time.deltaTime);
            sr.color = new Color(1f, 1f, 1f, alpha);
        }
    }

    private static void SpawnWind(Vector3 pos, float scale, float alpha, int order, bool flip, Vector2 drift, float fps)
    {
        var fr = Frames;
        if (fr == null || fr.Length == 0) return;
        var go = new GameObject("AirJumpWind");
        go.transform.position = pos;
        go.transform.localScale = new Vector3(scale, scale, 1f);
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = fr[0];
        sr.flipX = flip;
        sr.sortingOrder = order;
        var w = go.AddComponent<Wind>();
        w.frames = fr; w.sr = sr; w.alpha = alpha; w.drift = drift; w.fps = fps;
    }

    /// <summary>The main swirl of wind where the second jump is kicked off.</summary>
    public static void Burst(Vector3 feet, int order)
    {
        SpawnWind(feet + new Vector3(0f, 0.05f, 0f), 1.25f, 1f, order, Random.value < 0.5f, Vector2.zero, 24f);
    }

    /// <summary>Leaves two smaller, fainter swirls behind as the player rises.</summary>
    public void Begin(float seconds)
    {
        if (col == null) col = GetComponent<Collider2D>();
        var sr = GetComponentInChildren<SpriteRenderer>();
        order = sr != null ? sr.sortingOrder - 1 : 9;
        trailsLeft = 2;
        nextTrail = Time.time + 0.12f;
    }

    private void Update()
    {
        if (trailsLeft <= 0 || Time.time < nextTrail) return;
        trailsLeft--;
        nextTrail = Time.time + 0.12f;
        if (col == null) col = GetComponent<Collider2D>();
        Vector3 feet = col != null ? new Vector3(col.bounds.center.x, col.bounds.min.y, 0f) : transform.position;
        float k = trailsLeft == 1 ? 0.85f : 0.65f;
        SpawnWind(feet, k, 0.55f * k, order, Random.value < 0.5f, new Vector2(0f, -0.3f), 28f);
    }
}

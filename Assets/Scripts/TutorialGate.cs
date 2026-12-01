using System.Collections;
using UnityEngine;

// A stone slab that blocks the tutorial corridor until its lesson is done, then rumbles down into the floor.
public class TutorialGate : MonoBehaviour
{
    [Tooltip("The art that sinks. It is drawn behind the floor tiles, so it disappears into the ground.")]
    public Transform slab;
    [Tooltip("The solid collider that blocks the player. Switched off once the slab is well on its way down.")]
    public Collider2D block;
    public float sinkDistance = 6.6f;
    public float duration = 1.6f;

    bool opened;
    public bool IsOpen { get { return opened; } }

    public void Open()
    {
        if (opened || slab == null) return;
        opened = true;
        StartCoroutine(Sink());
    }

    IEnumerator Sink()
    {
        Vector3 from = slab.position;
        if (CameraFollow.Instance != null) CameraFollow.Shake(0.16f, duration);
        for (float t = 0f; t < duration; t += Time.deltaTime)
        {
            float k = t / duration;
            k = k * k * (3f - 2f * k);
            float jitter = Mathf.Sin(t * 70f) * 0.03f * (1f - k);
            slab.position = from + new Vector3(jitter, -sinkDistance * k, 0f);
            if (block != null && k > 0.35f) block.enabled = false;
            yield return null;
        }
        slab.position = from + Vector3.down * sinkDistance;
        if (block != null) block.enabled = false;
    }
}

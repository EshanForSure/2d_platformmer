using UnityEngine;

// A trigger volume owned by EviternoZone: the Radames-arena exit portal or the pathway's fight-start line.
[RequireComponent(typeof(BoxCollider2D))]
public class EviternoZoneTrigger : MonoBehaviour
{
    public enum Kind { Portal, FightStart }

    public Kind kind;
    public EviternoZone zone;

    private void Awake()
    {
        GetComponent<BoxCollider2D>().isTrigger = true;
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (zone == null) return;
        var player = other.GetComponentInParent<PlayerController>();
        if (player != null) zone.OnTrigger(kind, player);
    }

    private void OnDrawGizmos()
    {
        var box = GetComponent<BoxCollider2D>();
        if (box == null) return;
        Gizmos.color = kind == Kind.Portal ? new Color(1f, 0.6f, 0.9f, 0.5f) : new Color(1f, 0.3f, 0.3f, 0.5f);
        Gizmos.DrawWireCube(transform.position + (Vector3)box.offset, box.size);
    }
}

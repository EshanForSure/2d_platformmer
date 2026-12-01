using UnityEngine;

/// <summary>
/// Keeps the player inside the boss arena once they have dropped in. The arena's walls are only tall enough for the
/// visible room, so with the metal-wall cling (and the double jump) a player could climb out over the top and back up
/// into the bridge level. As soon as the player is fully inside, an invisible ceiling closes the top of the arena while the boss is alive. It opens again the moment Radamés dies.
/// </summary>
public class ArenaSeal : MonoBehaviour
{
    [Header("Arena (world units)")]
    public float minX = 27.4f;
    public float maxX = 50.1f;
    [Tooltip("Underside of the ceiling. The stalactite fringe the player sees sits just below this.")]
    public float ceilingY = -5.6f;

    private GameObject ceiling;
    private PlayerController player;
    private RadamesBoss radames;
    private Collider2D playerCollider;

    private void Start()
    {
        ceiling = new GameObject("ArenaCeiling");
        ceiling.transform.SetParent(transform, false);
        int ground = LayerMask.NameToLayer("Ground");
        if (ground >= 0) ceiling.layer = ground;
        BoxCollider2D box = ceiling.AddComponent<BoxCollider2D>();
        float width = (maxX - minX) + 6f;
        box.size = new Vector2(width, 3f);
        ceiling.transform.position = new Vector3((minX + maxX) * 0.5f, ceilingY + 1.5f, 0f);
        ceiling.SetActive(false);
    }

    private void Update()
    {
        if (ceiling == null) return;
        // Once Radamés is dead the way out (up the right-hand metal wall) is meant to be open: take the ceiling away for good.
        if (radames == null) radames = FindFirstObjectByType<RadamesBoss>();
        if (radames != null && radames.IsDead)
        {
            ceiling.SetActive(false);
            enabled = false;
            return;
        }
        if (ceiling.activeSelf) return;

        if (player == null)
        {
            player = FindFirstObjectByType<PlayerController>();
            if (player != null) playerCollider = player.GetComponent<Collider2D>();
            if (player == null) return;
        }

        // Only seal once the whole player is below the ceiling and between the walls (so nobody gets pinned inside it).
        Bounds b = playerCollider != null ? playerCollider.bounds : new Bounds(player.transform.position, Vector3.one);
        if (b.max.y < ceilingY - 0.1f && b.min.x > minX && b.max.x < maxX && b.max.y > ceilingY - 14f)
        {
            ceiling.SetActive(true);
        }
    }
}

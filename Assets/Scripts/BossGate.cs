using UnityEngine;

/// <summary>
/// The entrance at the end of the bridge. When the player walks into it the screen fades slowly to black and the
/// Radamés arena loads (see SceneTransition). Move the object left or right to change where the boss is.
/// If the endless level generator is switched on, the entrance drops itself onto the ground it builds; otherwise it
/// stays exactly where it was placed.
/// </summary>
public class BossGate : MonoBehaviour
{
    [SerializeField] private string arenaScene = "RadamesArena";
    [Tooltip("Seconds to fade out of the level.")]
    [SerializeField] private float fadeOut = 1.8f;
    [Tooltip("Seconds to fade into the arena.")]
    [SerializeField] private float fadeIn = 2.2f;
    [SerializeField] private Vector2 triggerSize = new Vector2(1.2f, 8f);

    private bool used;

    private void Start()
    {
        LevelGenerator generator = FindFirstObjectByType<LevelGenerator>();
        if (generator != null && generator.enabled)
        {
            generator.Initialize();
            Vector3 position = transform.position;
            position.y = generator.GroundTop;
            transform.position = position;
        }

        BoxCollider2D box = GetComponent<BoxCollider2D>();
        if (box == null)
        {
            box = gameObject.AddComponent<BoxCollider2D>();
        }
        box.isTrigger = true;
        box.size = triggerSize;
        box.offset = new Vector2(0f, triggerSize.y * 0.5f);
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (used || other.GetComponentInParent<PlayerController>() == null)
        {
            return;
        }

        used = true;
        SceneTransition.Go(arenaScene, fadeOut, fadeIn);
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0.4f, 0.8f, 1f, 0.5f);
        Gizmos.DrawWireCube(transform.position + new Vector3(0f, triggerSize.y * 0.5f, 0f), triggerSize);
    }
}

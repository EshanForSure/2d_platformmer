using UnityEngine;

// Put this on a solid wall collider the player may hang on (the boss arena's metal lattice walls).
// ONLY the height covered by the lattice art can be grabbed. Everywhere else the wall is plain stone:
// no hanging and no sliding. A ClingWall with no lattice art assigned can't be grabbed at all.
public class ClingWall : MonoBehaviour
{
    [Tooltip("The metal lattice pieces on this wall. Only the height they cover can be grabbed.")]
    public SpriteRenderer[] latticeArt;

    public bool CanGrabAt(float y)
    {
        if (latticeArt == null) return false;
        for (int i = 0; i < latticeArt.Length; i++)
        {
            SpriteRenderer art = latticeArt[i];
            if (art == null || !art.enabled || !art.gameObject.activeInHierarchy) continue;
            Bounds b = art.bounds;
            if (y >= b.min.y && y <= b.max.y) return true;
        }
        return false;
    }
}

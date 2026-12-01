using UnityEngine;

// Marks the "BUILDING BLOCKS" palette group in SampleScene. The palette is only there to pick pieces from in the editor,
// so it removes itself when the game starts. Copy a piece out of the group (or drag its prefab from
// Assets/BuildingBlocks/Prefabs) to use it in the map - anything left inside the group disappears on Play.
public class BuildingBlocksPalette : MonoBehaviour
{
    void Awake()
    {
        Destroy(gameObject);
    }
}

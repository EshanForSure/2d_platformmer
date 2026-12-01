using UnityEngine;

// Put on a "Decoration"-tagged prop. The player's slash already destroys anything with that tag in reach;
// this leaves broken pieces behind (e.g. a marble statue becomes its broken version) and gives the hit some weight.
public class TutorialBreakable : MonoBehaviour
{
    public Sprite brokenSprite;
    public Vector3 brokenOffset;
    public int brokenOrder = -4;
    public Color brokenTint = Color.white;

    void OnDestroy()
    {
        // OnDestroy also runs when the scene unloads; only react to the player actually breaking it.
        if (!Application.isPlaying || !gameObject.scene.isLoaded) return;
        if (CameraFollow.Instance != null) CameraFollow.Shake(0.05f, 0.12f);
        if (brokenSprite == null) return;

        var go = new GameObject(name + "_Broken");
        go.transform.position = transform.position + brokenOffset;
        go.transform.localScale = transform.lossyScale;
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = brokenSprite;
        sr.sortingOrder = brokenOrder;
        sr.color = brokenTint;
    }
}

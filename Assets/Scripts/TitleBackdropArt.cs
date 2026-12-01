using UnityEngine;

// The sprites the title screen's backdrop is built from. One asset lives in Resources (Resources/TitleBackdropArt) so the
// title screen can find it without anything being wired up in the scene.
[CreateAssetMenu(menuName = "Hero Knight/Title Backdrop Art", fileName = "TitleBackdropArt")]
public class TitleBackdropArt : ScriptableObject
{
    [Header("Sacred City at dusk")]
    public Sprite sky;
    public Sprite farCity;
    public Sprite midCity;

    [Header("Foreground")]
    [Tooltip("The knight's idle frames. They are palette-indexed, so the title screen draws them as a backlit silhouette.")]
    public Sprite[] knightIdle;
    [Tooltip("A crow perched on a grave (frames already have transparency).")]
    public Sprite[] crowIdle;
}

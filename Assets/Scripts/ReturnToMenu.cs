using UnityEngine;

// Kept so scenes that already have it still work: Esc / Start now opens the pause menu (PauseMenu), whose MAIN MENU entry
// goes back to the title screen. This only passes the menu scene's name on to it.
public class ReturnToMenu : MonoBehaviour
{
    [Tooltip("Scene loaded by the pause menu's MAIN MENU. It must be in the Build Profiles scene list.")]
    [SerializeField] private string menuSceneName = "MainMenu";

    private void Awake()
    {
        PauseMenu.Ensure(menuSceneName);
    }
}

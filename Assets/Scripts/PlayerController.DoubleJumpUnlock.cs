using UnityEngine;
using UnityEngine.SceneManagement;

// The double jump is a reward: it stays locked until the first boss (Radamés) is defeated and his cutscene has finished.
// CutsceneDirector calls PlayerController.UnlockDoubleJump() at that moment and shows the "Double Jump" banner.
// The unlock survives dying and reloading the scene, and is forgotten when a new run starts from the main menu.
public partial class PlayerController
{
    [Header("Double Jump Unlock")]
    [Tooltip("On: the double jump is locked until Radamés is defeated. Off: it is always available (the old behaviour).")]
    [SerializeField] private bool doubleJumpNeedsUnlock = true;

    private static bool doubleJumpUnlocked;

    public static bool DoubleJumpUnlocked => doubleJumpUnlocked;

    public static void UnlockDoubleJump()
    {
        doubleJumpUnlocked = true;
    }

    private bool DoubleJumpAvailable => doubleJumpEnabled && (!doubleJumpNeedsUnlock || doubleJumpUnlocked);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetDoubleJumpUnlock()
    {
        doubleJumpUnlocked = false;
        SceneManager.sceneLoaded -= OnSceneLoadedResetUnlock;
        SceneManager.sceneLoaded += OnSceneLoadedResetUnlock;
    }

    private static void OnSceneLoadedResetUnlock(Scene scene, LoadSceneMode mode)
    {
        if (scene.name == "MainMenu") doubleJumpUnlocked = false;
    }
}

using UnityEngine;
using UnityEngine.SceneManagement;

// Support for the opening of the game (IntroCoffin) and the tutorial that follows it, kept in its own file:
//  - the Penitent wakes up half-dead, and that health is carried into the next scene (PendingHealthFraction)
//  - in the intro and in the tutorial nothing can hurt him. A blow is swallowed in TryParryHit (see PlayerController.IgniteParry.cs),
//    AFTER the parry check, so a real parry still counts and the parry lesson of the tutorial keeps working.
public partial class PlayerController
{
    [Header("Unhurtable scenes (intro + tutorial)")]
    [Tooltip("In these scenes nothing can damage the player (a parried blow still counts for the parry lesson).")]
    [SerializeField] private string[] unhurtableScenes = { "IntroCoffin", "TutorialMap" };
    [Tooltip("Testing: nothing can hurt the player in any scene.")]
    [SerializeField] private bool alwaysUnhurtable;

    /// <summary>Health (0..1 of max) the next scene's player starts with. -1 = nothing pending. Used once, then cleared.</summary>
    public static float PendingHealthFraction = -1f;

    public bool IsUnhurtable
    {
        get
        {
            if (alwaysUnhurtable) return true;
            if (unhurtableScenes == null) return false;
            string current = SceneManager.GetActiveScene().name;
            foreach (string s in unhurtableScenes)
            {
                if (!string.IsNullOrEmpty(s) && s == current) return true;
            }
            return false;
        }
    }

    /// <summary>Sets the current health to a fraction of the maximum (at least 1 point, so it never kills).</summary>
    public void SetHealthFraction(float fraction)
    {
        health = Mathf.Clamp(Mathf.RoundToInt(maxHealth * Mathf.Clamp01(fraction)), 1, maxHealth);
    }

    /// <summary>Call just before loading the next scene: that scene's player starts with the same share of health.</summary>
    public static void CarryHealthToNextScene(PlayerController p)
    {
        if (p == null) return;
        PendingHealthFraction = p.CurrentHealth / (float)Mathf.Max(1, p.MaxHealth);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void HookSceneLoaded()
    {
        SceneManager.sceneLoaded -= ApplyPendingHealth;
        SceneManager.sceneLoaded += ApplyPendingHealth;
    }

    // Runs after the new scene's Awake calls and before its first Start, so the HUD never shows the full bar.
    private static void ApplyPendingHealth(Scene scene, LoadSceneMode mode)
    {
        if (PendingHealthFraction < 0f) return;
        float fraction = PendingHealthFraction;
        PendingHealthFraction = -1f;
        PlayerController p = FindFirstObjectByType<PlayerController>();
        if (p != null) p.SetHealthFraction(fraction);
    }
}

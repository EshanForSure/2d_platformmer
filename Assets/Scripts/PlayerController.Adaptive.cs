using UnityEngine;

// Read-only window into the player's private state, used by the Radamés adaptive brain.
// A separate partial file so the main PlayerController is untouched.
public partial class PlayerController
{
    public bool DashReady => clock >= dashReadyTime;
    public bool TeleportReady => clock >= teleportReadyTime;
    public bool ParryReady => clock >= parryReadyTime;
    public bool IsInvulnerable => clock < invulnerableUntil;
    public float HealthFraction => maxHealth > 0 ? health / (float)maxHealth : 0f;
}

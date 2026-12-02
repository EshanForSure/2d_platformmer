using UnityEngine;

// K = instantly kills the boss you are fighting right now (Radames or Eviterno, or the older generic boss).
// Only a boss whose fight is on is touched: one that is still asleep, in its intro or already dead is left alone,
// so pressing K in the hallway does nothing.
public partial class PlayerController
{
    private void KillCurrentBoss()
    {
        foreach (RadamesBoss radames in FindObjectsByType<RadamesBoss>(FindObjectsSortMode.None))
        {
            if (radames.CurrentState == RadamesBoss.State.Fighting || radames.CurrentState == RadamesBoss.State.PhaseChange)
            {
                radames.Kill();
            }
        }

        foreach (EviternoBoss eviterno in FindObjectsByType<EviternoBoss>(FindObjectsSortMode.None))
        {
            if (eviterno.CurrentState == EviternoBoss.State.Fighting || eviterno.CurrentState == EviternoBoss.State.PhaseChange)
            {
                eviterno.Kill();
            }
        }

        foreach (BossController boss in FindObjectsByType<BossController>(FindObjectsSortMode.None))
        {
            if (boss.CurrentState == BossController.State.Chase || boss.CurrentState == BossController.State.Attack)
            {
                boss.TakeDamage(boss.MaxHealth + 1, FacingDirection);
            }
        }
    }
}

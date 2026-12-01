using System.IO;
using UnityEngine;

public static class AppendPending
{
    public static string Run()
    {
        string p = Application.dataPath + "/../AgentBackup/EVITERNO_PENDING.md";
        File.AppendAllText(p,
@"
## Latest effects pass (EviternoFx.cs, backup EviternoFx.v2.cs.bak)
Checked the sheets by their numbers (sizes, colours), not by eye:
- Ground impacts / bomb landing marker: back on the flat MEM201 shockwave (tinted red / cyan / orange per attack).
  Another edit had pointed them at sAtk3Vfx1, which is a 15-unit sword arc, so every impact would have drawn a giant arc.
- Sword swings use the FireMoon slash sheets (red / cyan). sAtk3Ant is the anticipation effect; the combo already spawns it before swing 3.
- Lightning base: red crystal burst plus one dust puff. Lightning telegraph: floor energy AND the thin red column from the video.
- Flashes keep their colour again (red cast, cyan teleport, orange bomb) while still using the game's bomb-flash frames.
Still unseen: if a ring looks too big or too flat, scale the s1 values in the EviternoFx.Shock calls in EviternoBoss.cs.
Not touched: sAtk3Vfx2 (second layer of the ATK03 slash) is unused; its alignment relative to sAtk3Vfx1 is unknown.
");
        return "ok";
    }
}

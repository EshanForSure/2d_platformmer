using System.IO;
using UnityEngine;

public static class WritePending
{
    public static string Run()
    {
        string dir = Application.dataPath + "/../AgentBackup";
        Directory.CreateDirectory(dir);
        string txt =
@"# Eviterno - pending / unverified (written mid-session so nothing is lost)

## Nothing below has been seen running
Play mode never advanced in the agent's session, so every effect was only checked by compiling (0 errors).
First thing to do: press Play in SampleScene, fight Eviterno and check each attack against the list below.

## Effects pass (focus of the current session)
- Effect sheets come from Blasphemous's own art: lightningBolt_fxs, Radames rocks + crystal, wallCrumble dust, groundSparks,
  BloodSplattersV3, Slice_damage / Blunt_damage, FireMoonSlash, MEM201 Shockwave, DashCounterSlash, wingedteleport cage.
- Guesses to verify by eye (fix = one line each):
  * EviternoFx.SlashSpritesFaceRight (slash sheets assumed to face right; flip the bool if the arcs are mirrored)
  * Bolt/pillar frame order: indices 54,56..62 of fxBolt / fxPillar (EviternoFx.BoltFrames / PillarFrames)
  * Penance column size: s.fullScale 1.75 / fullScaleX 1.1 (EviternoBoss.SpawnPenance)
  * Cage scale: sprite height normalised to 5 units (EviternoBoss.SpawnCage)
  * Dust / rock / spark scales and tints (EviternoFx.Dust, Rocks, Sparks)
  * Hit-stop lengths (EviternoFx.HitStop calls) and flash brightness (phase change 0.85, bolt 0.22)

## Level / flow (done, untested)
- Hallway starts at x=49.1 right after the slab room; SlabRoom_Gate opens when Radames dies; climb is inside the pit.
- Eviterno stays dormant until the arena-door trigger (EviternoBoss.requireTrigger / BeginFight), then intro, then fight.

## Not done from the full brief
- Dedicated boss camera (dynamic framing, cinematic intro / phase-change shots): only letterbox bars exist.
- Animation-event driven hitboxes: attacks are frame-index timed in code, not animation events.
- Sound effects for the new impact effects (only the existing RadamesAudio ids are used).
- Boss health bar / victory banner: the user asked earlier to REMOVE these for both bosses, which conflicts with the brief - decide.
- Full playtest of both phases and the death sequence.

## Backups
AgentBackup/*.bak hold the files from before each pass (EviternoBoss v1/v2/v3, EviternoFx v1, Hazards v2, Builder v1/v2, PlayerController v1).
";
        File.WriteAllText(dir + "/EVITERNO_PENDING.md", txt);
        return "written " + dir + "/EVITERNO_PENDING.md";
    }
}

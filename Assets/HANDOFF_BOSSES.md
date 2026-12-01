# Boss game handoff (Unity 6000.6, 2D side-scroller, Blasphemous art)

Last updated: 2026-11-30. Written so another AI can pick up without the chat history.
Project root: `E:\project\2d_platformmer`. Scenes: `MainMenu`, `SampleScene` (the real level), `RadamesArena` (standalone copy), `EviternoArena` (standalone test copy).

## How the level fits together (SampleScene, world units)
| Piece | Position |
|---|---|
| Surface ground (bridge) | top y = -2.25, x -32..31 |
| CollapseRoom (sealed room, crumbling slab floor) | x 31..50.3, floor y -2.3; player falls through into the Radames arena |
| Radames arena (`/BossArena`) | x 28..52, floor y -17.25; walls: left x 27.4..28.4, right x 51.6..52.6 |
| Climb exit (new) | nook outside the arena's right wall, x 52..61, platforms up to y -4.8 |
| Eviterno pathway (long crypt corridor) | x 60..122, floor y -2.25 |
| Eviterno arena | centre x = 134 (spans 122..146), floor y -2.25, throne on the right |

Flow: fall into the Radames arena -> kill Radames -> 3 s later the upper right wall opens, climb platforms appear and the camera is freed vertically -> jump Ledge_HighRight -> P1 (y -7.6) -> P2 (y -4.8) -> pathway floor (y -2.25) -> `PathEnter` trigger frees the camera for the crypt -> walk the pathway -> `FightStart` trigger locks the room and Eviterno (waking by distance) stands up from the throne.

## Player numbers (for platform design)
Jump 3.8 units, air jump +3.1, move speed 6, player collider 0.7 x 2.15. Existing arena steps are about 2.6 high; keep new steps at or under 2.8.

## Key scripts (Assets/Scripts)
- `EviternoBoss.cs` (about 60 KB): both phases, all attacks, intro. Clip names come from `Editor/EviternoSlicer.cs`.
- `EviternoFx.cs`: procedural effects (dust, sparks, slashes, shock rings, telegraphs, screen flash, hit-stop). Called from the boss code.
- `EviternoHazards.cs`: projectiles, strikes (pillars, bolts, cages), ghosts.
- `EviternoArena.cs`: crypt <-> vortex look fade. `EviternoZone.cs` + `EviternoZoneTrigger.cs`: the section in SampleScene (exit opening, camera bounds, fight lock).
- `ArenaDrop.cs` (Radames arena entry, camera bounds 27.4..52.6 x -19..-5.8), `CollapseRoom.cs`, `BossGate.cs`, `CameraFollow.cs` (`SetBounds(minX,maxX,minY,maxY)` takes visible edges).
- `Editor/EviternoArenaBuilder.cs`: rebuilds everything from scratch, safe to re-run.
  - Menu `Tools/Bosses/Eviterno/Build Zone In SampleScene` = the real section (pathway, arena, climb, triggers).
  - Menu `Tools/Bosses/Eviterno/Build Arena Scene (standalone test)` = `EviternoArena.unity`.
  - Layout constants are at the top (`ZoneArenaX`, `PathX0`, `PathStartX`). Climb platforms are in `BuildClimb()`.

## Done so far
1. Eviterno arena, both phases, built from the game's own room sheets (earlier session).
2. Effects layer for every attack: muzzle flashes, landing markers, lightning telegraph + crystal, dash path streak, slash arcs, dust, shockwaves, hit sparks and hit-stop, phase-change flash, death flash. (Another session later added more to `EviternoFx.cs`.)
3. Facing bug when standing up from the throne: the intro sheet faces LEFT like every other sheet (its last frame has the same silhouette as the idle frame). The old code assumed it faced right and flipped it, so he turned away from the player. Fixed with `introSheetFacesLeft` in `EviternoBoss.cs` (old serialized `introFacesRight` is gone and ignored).
4. Pathway and arena placed right of the Radames arena on the upper level, wired by `EviternoZone`.
5. Climb exit out of the Radames arena (this session): `Arena/Wall_R` was split at y -8.5; `Wall_R_Upper` (solid until Radames dies) and the `ClimbExit` platforms (cloned from the arena's own `Ledge_HighRight`; off until Radames dies) are wired in `EviternoZone`. A catch floor at y -10.1 under the climb stops falls from leaving the arena. Geometry checked with physics overlap tests: step rises 2.5 to 2.8, gaps 0.5 to 1.9, head clearance fine.

## NOT verified (no one has seen these running)
Play mode would not advance in the AI tool session (`Time.frameCount` stuck at 1-2), so none of the following has been watched live: the intro facing fix, the new attack effects, the climb (jump feel, camera following up, `PathEnter` fade), the wall opening on Radames' death. Please play through and check, in this order:
1. Kill Radames (or call `RadamesBoss` death) -> after about 3 s the platforms should appear. Can the player reach the pathway? Does the camera follow upward?
2. Walk the pathway; does the crypt look and camera bounds switch at `PathEnter`?
3. Approach the throne: Eviterno should face left toward the player while sitting and while standing up.
4. Fight: hit-stop length, flash brightness, telegraph readability.

## Known gaps / ideas
- Phase 2 vortex is dimmer than the footage; a couple of flat dark blocks in the phase-2 ruins layer.
- Nothing in the main menu links to `EviternoArena` (standalone test scene).
- The platforms just switch on; a rise-up animation and a rumble would feel better.
- Eviterno death does not unlock any further exit yet (the `FightLock` just opens).
- Old `EviternoPortal` was removed; `EviternoZone.portal` and `teleportPlayer` remain only for backward compatibility.

## Tool notes for AI sessions
- Unity is driven through the MCP `unity__*` tools. `Editor/GrepTool.cs` gives `Grep(file, regex)`, `Range(file, from, to)` and `Replace(file, old, new)` (single unique match) callable from `eval`.
- `write_text_file` needs `confirm=true` to overwrite an existing file.
- `run_script` can run throwaway C# from `Assets/AgentScripts~/` (Unity ignores folders ending in `~`). Contents there are scratch tools (patch scripts, geometry probes) and can be deleted.
- Backups of files patched by script: `<project>/AgentBackup/EviternoBoss.cs.bak` (before effects patch) and `EviternoArenaBuilder.cs.bak` (before climb patch).
- Screenshots land on the Windows machine, so the AI cannot view them; verify with colliders, bounds and console instead.
- Console may still show 2 stale compile errors from 08:12 about `EviternoProjectile.hittable/owner`; compilation itself is currently clean.


## PENDING WORK (written 2026-11-30, before more implementation)
The user pasted a full "cinematic two-phase boss arena" spec (Stages 1-10). Most pieces already exist from earlier sessions, but NOTHING has been watched running (Play mode stalls in the AI tool session), so every item below needs a real playtest first. Status is from reading code, not from play.

### Likely already in place (needs playtest + polish)
- Arena (both looks) and boundaries, colliders, camera bounds via EviternoZone / EviternoArena.
- Intro: boss sleeps until the player is near, rises from the throne, subtitle line, letterbox bars (`barsTarget`), then fights. Facing fix applied but unseen.
- Phase 1 + phase 2 attacks and a phase-change sequence (transition clip, screen flash, arena fade to vortex).
- Death routine, hit-stop, shake, hit sparks, per-attack effects (EviternoFx).
- Boss health bar drawn from the boss script (`displayHealth`).

### Still to do, in priority order
1. PLAYTEST everything end to end (open `Assets/Scenes/SampleScene.unity`, kill Radames, climb out, walk the pathway, fight). Fix whatever breaks first: facing on rise, climb jumps, PathEnter camera switch, hit-stop feel, flash brightness.
2. Asset-to-animation mapping document (spec Stage 1): list each clip from `EviternoSlicer.AllClipNames()` with what its frames actually show, and which attack/state uses it. Not written yet.
3. Check every attack against the spec checklist: anticipation, telegraph, hitbox only on active frames (one hit per swing, `struck` flag), impact effect, recovery, cooldown. Confirm no attack can leave the boss stuck (add a watchdog that returns to Idle if a state runs far too long).
4. Cinematic polish: boss title card with a dramatic fade-in, camera push-in during intro and phase change (the camera currently only has bounds, no dedicated boss camera zoom), phase-change lighting/overlay pass.
5. Boss UI: separate phase-1 and phase-2 health segments, smooth drain with a lagging damage bar, name display, hide on death. Verify what the current OnGUI bar shows before rewriting.
6. Death/victory: make sure all hitboxes, projectiles, strikes and particles are destroyed when he dies; add a victory presentation; unlock the exit.
7. Phase 2 must feel different (faster, shorter recovery, new combos); compare against footage `Blasphemous_2_-_Eviterno__First_of_the_Penitents___Last_Desecrator__No_Damage__No_Prayers_.mp4` and tune.
8. Visual gaps: dim vortex in phase 2, flat dark blocks in phase-2 ruins, hanging martyrs placement.

### Other user requests recorded in the memory notes (not done by this session)
- Mouse controls: right click = parry; left click = overhead power swing while power (ignite) is on, otherwise normal slash; change nothing else.
- Radames arena: a single gate on the right side; reduce the left side's 4 gates to one; make the arena's right wall/hallway blend with the pathway toward the Eviterno arena (or hide the second arena's wall and path entirely).

### Rules the user set
Keep the existing player controller and project; do not create a new project; use the extracted assets rather than substitutes; prefer real gameplay and visuals over lots of scripts.


## Update (same day, later): code-level fixes made without playtesting
- Phase change now calls StopAllCoroutines() (plus resets the black overlay), so side routines (waves, pillar volleys, chains) cannot keep hitting during the transition.
- Watchdog added: `loopTick` / `RecoverLoop()` in EviternoBoss.cs. If the fighting loop makes no progress for 20 s the boss is reset to a clean idle fight (logs a warning "attack stalled").
- Boss health bar now fades out about 1.5 s after death (it stayed on screen before).
- Still unverified in play; items 1-8 in the pending list above are unchanged except: stuck-state watchdog (item 3, part) and bar hiding (item 5, part) are done.


## REVERTED at the user's request: the seat-position change and the hovering Lightning rewrite were undone (seat is back to seatOffset (0.64, 0.27), Lightning is the original ground version). Footage measurements, kept for reference: he leans out to the LEFT of the throne (body centre about 1.5 units left of its centre); in phase 1 lightning he hovers about 3.4 units up on the side away from the player and bolts land under him, then on the player, then at the far edge; floor sits about 18% above the screen bottom in the video (build: 13%); a kneeling statue prop sits at the arena centre in the video (not in the room sheet).

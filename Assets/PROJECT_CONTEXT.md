# 2d_platformmer — Context / Handoff (updated 2026-11-26)

Unity 6000.6 (URP 2D). Blasphemous-2-style character (the Penitent One). Main scene: Assets/Scenes/SampleScene.unity.
Player GameObject: `/Player` with PlayerController, SpriteAnimator, PlayerSfx, DashTrail (auto-added), children HeavyWeapon / HeavyMiasma / HeavyFx (weapon, smoke and flame layers).

## Controls
Move A/D, Space jump, Left click = slash (and now HOLD = charge attack), Right click = overhead, Shift = dash/slide, E = teleport, R = heal.

## Key discoveries (important!)
- In the scene, `slash` AND `overhead` both play the clip `heavy_slash` (26 frames, has overlay + fx + miasma layers). Scene values override script defaults, so always read serialized values (SerializedObject) instead of trusting defaults in the script.
  - slash: heavy_slash 0-25, dur 0.7, key frame 14, cancel 20
  - overhead: heavy_slash 0-25, dur 0.92, key 14, cancel 21
  - airSlash: heavy_air 0-16, dur 0.48, key 11
  - dash: dash 0-17, dur 0.4
- SpriteAnimator layers: Overlay = weapon (HeavyWeapon), Fx = flame (HeavyFx), Miasma = smoke (HeavyMiasma).
- The 2D renderer does NOT pass SpriteRenderer.color to custom shaders -> DashSilhouette shader uses its own `_Tint`, set through a MaterialPropertyBlock (DashTrail.SetTint).

## Changes made so far
1. **Left click has no effects** (done, verified in Play mode):
   - PlayerController.PlayImpactEffects is skipped for a normal slash (no sparks, dust, screen shake, hit-stop). Option `slashEffects` (default off) brings it back.
   - `SpriteAnimator.HideEffects` (property) hides flame + smoke layers; PlayerController.StartAttack sets it true for left-click slash, ExitAction resets it. Overhead (right click) keeps everything.
   - Air left click plays the plain slash too (`heavyEffectsOnAirSlash` = false). 
2. **Blue dash trail** (done, verified): `Assets/Scripts/DashTrail.cs` + `Assets/Resources/DashSilhouette.shader` (alpha blended, `_Tint`). Blue afterimages every 0.05s, lifetime 0.28s, start colour (0.3,0.6,1,0.5). Streak sparks off by default. PlayerController calls dashTrail.Begin() in StartDash and End() in ExitAction. Only the "blue afterimage" is confirmed from a review of the original game; spacing/colour are estimates.
3. **Charge attack (hold left click)**: see section below.

## Charge attack design (what was implemented)
- Press left click on the ground -> State.Charge. Released within `chargeTapTime` (0.15s) = normal slash. Held longer = windup pose plays and holds, body glows/pulses, charge level 0..1 over `chargeFullTime`.
- Release with level >= `minChargeLevel` = charged slash: bigger reach (`chargedReachMultiplier`), more damage (up to `chargedMaxDamage`), full effects (flame + smoke, sparks, shake, hit-stop). Releasing a weak charge = normal slash.
- Dash / teleport cancel a charge. Taking damage cancels it.
- All values are serialized on PlayerController under "Charge Attack". NOTE: I could not watch the reference video (https://youtu.be/ZbgVW7wGHP8, 0:57); timings are best guesses and meant to be tuned.

## How to test without the Editor window focused
The Editor barely ticks in the background. Pattern that works: start the action by reflection in an eval, set `EditorApplication.isPaused = true` in an update callback, then call `EditorApplication.Step()` N times, then capture_game_view.

## Files touched
Assets/Scripts/PlayerController.cs, SpriteAnimator.cs, DashTrail.cs (new), Assets/Resources/DashSilhouette.shader (new), this file.

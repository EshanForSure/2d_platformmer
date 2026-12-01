using System.Collections;
using UnityEngine;

/// <summary>
/// After Radamés is dead (and his cutscene has played) the gates that were lowered over the collapse room above the arena
/// are lifted, so the player can climb out of the arena and leave:
///   - the left door (the one that slammed shut behind the player) rises and stops blocking
///   - the right gate's bars rise and its blocking collider is switched off
/// Pure scenery + colliders; nothing here touches the boss or the player.
/// </summary>
public class ArenaExitGates : MonoBehaviour
{
    [Header("Left door (CollapseRoom/Door)")]
    public Transform door;
    public Collider2D doorCollider;
    [Tooltip("How far the door rises.")]
    public float doorLift = 7.5f;

    [Header("Right gate (CollapseRoom/Gate_Right + SlabRoom_Gate)")]
    public Transform gateBars;
    public Collider2D gateCollider;
    public float gateLift = 5f;

    [Header("Timing")]
    [Tooltip("Seconds after the cutscene before the gates start to rise.")]
    public float delay = 0.8f;
    public float liftTime = 1.8f;

    private RadamesBoss radames;
    private bool lifted;

    private void Update()
    {
        if (lifted) return;
        if (radames == null) radames = FindFirstObjectByType<RadamesBoss>();
        if (radames == null || !radames.IsDead) return;
        if (CutsceneDirector.FirstBossCutscenePending || CutsceneDirector.IsPlaying) return;
        lifted = true;
        StartCoroutine(Lift());
    }

    private IEnumerator Lift()
    {
        yield return new WaitForSeconds(delay);

        // the passage is usable straight away; the bars then rise as scenery
        if (doorCollider != null) doorCollider.enabled = false;
        if (gateCollider != null) gateCollider.enabled = false;

        Vector3 doorFrom = door != null ? door.position : Vector3.zero;
        Vector3 gateFrom = gateBars != null ? gateBars.position : Vector3.zero;
        float t = 0f;
        while (t < liftTime)
        {
            t += Time.deltaTime;
            float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / liftTime));
            if (door != null) door.position = doorFrom + Vector3.up * (doorLift * k);
            if (gateBars != null) gateBars.position = gateFrom + Vector3.up * (gateLift * k);
            if (k < 1f) CameraFollow.Shake(0.03f, 0.1f);
            yield return null;
        }
        if (door != null) door.position = doorFrom + Vector3.up * doorLift;
        if (gateBars != null) gateBars.position = gateFrom + Vector3.up * gateLift;
    }
}

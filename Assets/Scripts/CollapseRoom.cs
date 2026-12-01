using System.Collections;
using UnityEngine;

/// <summary>
/// The sealed room at the end of the bridge. When the player steps inside (crosses the left gate), BOTH gates drop shut:
/// the left door stays shut for good, the right gate is re-opened by ArenaExitGates once Radamés is dead.
/// The slab floor is then armed: each slab breaks if stood on too long. If the player somehow avoids them, the remaining
/// slabs start giving way on their own after a while, so the player always ends up falling into the arena below.
/// </summary>
[RequireComponent(typeof(BoxCollider2D))]
public class CollapseRoom : MonoBehaviour
{
    [Header("Left door")]
    public Transform door;
    public Collider2D doorCollider;
    [Tooltip("How far above its closed spot the door waits (raised).")]
    public float doorRaise = 7f;
    public float doorDropTime = 0.22f;
    public AudioClip doorSlam;
    [Range(0f, 1f)] public float doorSlamVolume = 0.9f;

    [Header("Right gate (opened again by ArenaExitGates when the boss dies)")]
    public Transform rightGate;
    public Collider2D rightGateCollider;
    public float rightGateRaise = 5f;

    [Header("Floor")]
    public CrumbleSlab[] slabs;
    [Tooltip("Seconds after the door shuts before the floor starts breaking up by itself.")]
    public float forceCollapseAfter = 9f;
    [Tooltip("Gap between slabs breaking up by themselves.")]
    public float forceCollapseInterval = 0.7f;

    private bool shut;
    private Vector3 doorClosedPos;
    private Vector3 rightClosedPos;

    private void Awake()
    {
        GetComponent<BoxCollider2D>().isTrigger = true;
        if (door != null)
        {
            doorClosedPos = door.position;
            door.position = doorClosedPos + Vector3.up * doorRaise;
        }
        if (doorCollider != null) doorCollider.enabled = false;
        if (rightGate != null)
        {
            rightClosedPos = rightGate.position;
            rightGate.position = rightClosedPos + Vector3.up * rightGateRaise;
        }
        if (rightGateCollider != null) rightGateCollider.enabled = false;
        foreach (var s in slabs) if (s != null) s.armed = false;
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (shut || other.GetComponentInParent<PlayerController>() == null) return;
        shut = true;
        StartCoroutine(Shut());
    }

    private IEnumerator Shut()
    {
        Vector3 doorFrom = door != null ? door.position : Vector3.zero;
        Vector3 rightFrom = rightGate != null ? rightGate.position : Vector3.zero;
        float t = 0f;
        while (t < doorDropTime)
        {
            t += Time.deltaTime;
            float k = Mathf.Clamp01(t / doorDropTime);
            k *= k;
            if (door != null) door.position = Vector3.Lerp(doorFrom, doorClosedPos, k);
            if (rightGate != null) rightGate.position = Vector3.Lerp(rightFrom, rightClosedPos, k);
            yield return null;
        }
        if (door != null) door.position = doorClosedPos;
        if (rightGate != null) rightGate.position = rightClosedPos;
        if (doorCollider != null) doorCollider.enabled = true;
        if (rightGateCollider != null) rightGateCollider.enabled = true;
        CameraFollow.Shake(0.25f, 0.35f);
        if (doorSlam != null) AudioSource.PlayClipAtPoint(doorSlam, door != null ? door.position : transform.position, doorSlamVolume);

        foreach (var s in slabs) if (s != null) s.armed = true;

        yield return new WaitForSeconds(forceCollapseAfter);
        var order = (CrumbleSlab[])slabs.Clone();
        for (int i = order.Length - 1; i > 0; i--)
        {
            int j = Random.Range(0, i + 1);
            (order[i], order[j]) = (order[j], order[i]);
        }
        foreach (var s in order)
        {
            if (s == null || s.Broken) continue;
            s.Break();
            yield return new WaitForSeconds(forceCollapseInterval);
        }
    }
}

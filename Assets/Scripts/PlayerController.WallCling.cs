using UnityEngine;

// Wall hang + slow slide for the boss arena's metal lattice walls (see ClingWall).
// Hold towards a ClingWall while in the air and falling: the player grabs on, stops falling and slides down slowly.
// Let go of the direction (or press away) to drop off; Jump kicks off the wall. Everything else is untouched.
public partial class PlayerController
{
    [Header("Wall Cling (metal lattice)")]
    [SerializeField] private bool wallClingEnabled = true;
    [Tooltip("How fast the player slides down while hanging (units per second). Lower = slower.")]
    [SerializeField] private float wallSlideSpeed = 1.4f;
    [Tooltip("How quickly the fall is caught when grabbing the wall.")]
    [SerializeField] private float wallGrabDeceleration = 70f;
    [Tooltip("How close to the wall counts as touching it.")]
    [SerializeField] private float wallClingCheckDistance = 0.08f;
    [Tooltip("Jump while hanging kicks the player off the wall.")]
    [SerializeField] private bool wallJumpEnabled = true;
    [SerializeField] private Vector2 wallJumpVelocity = new Vector2(7f, 14f);
    [Tooltip("Seconds the sideways kick-off is kept before normal air control returns.")]
    [SerializeField] private float wallJumpLockTime = 0.15f;

    private bool wallClinging;
    private float clingSide;             // -1 = wall on the left, +1 = wall on the right
    private bool wallJumpRequested;
    private float wallJumpLockUntil;
    private float wallJumpDirection;

    public bool IsWallClinging => wallClinging;

    // Is there a grabbable wall right beside the player on this side (-1 / +1), at the player's current height?
    private bool FindClingWall(float side)
    {
        int count = boxCollider.Cast(new Vector2(side, 0f), wallFilter, wallHits, wallClingCheckDistance);
        float y = boxCollider.bounds.center.y;
        for (int i = 0; i < count; i++)
        {
            if (Mathf.Abs(wallHits[i].normal.x) < 0.5f) continue;   // floor / ceiling contact
            Collider2D other = wallHits[i].collider;
            if (other == null) continue;
            ClingWall wall = other.GetComponent<ClingWall>();
            if (wall != null && wall.CanGrabAt(y)) return true;
        }
        return false;
    }

    // Called from UpdateNormal (Update). Returns true if the jump press was used to kick off the wall.
    private bool HandleWallClingInput()
    {
        if (wallClinging && wallJumpEnabled && pJump)
        {
            wallJumpRequested = true;
            return true;
        }
        return false;
    }

    // Called from FixedUpdate. Grabs, holds and releases the wall, and applies the slow slide.
    private void ApplyWallCling()
    {
        if (!wallClingEnabled || state != State.Normal || isGrounded)
        {
            wallClinging = false;
            wallJumpRequested = false;
            return;
        }

        // Keep the kick-off speed for a moment so the "no sliding in the air" rule doesn't swallow it.
        if (clock < wallJumpLockUntil)
        {
            rb.linearVelocity = new Vector2(wallJumpDirection * wallJumpVelocity.x, rb.linearVelocity.y);
            return;
        }

        if (wallClinging && wallJumpRequested)
        {
            wallJumpRequested = false;
            wallClinging = false;
            wallJumpDirection = -clingSide;
            wallJumpLockUntil = clock + wallJumpLockTime;
            SetFacing(wallJumpDirection > 0f);
            rb.linearVelocity = new Vector2(wallJumpDirection * wallJumpVelocity.x, wallJumpVelocity.y);
            Raise(PlayerAction.Jump);
            return;
        }
        wallJumpRequested = false;

        float want = Mathf.Abs(moveInput) > 0.1f ? Mathf.Sign(moveInput) : 0f;

        if (wallClinging)
        {
            // Let go: pushing away from the wall, or the wall (lattice) is no longer beside us.
            if ((want != 0f && want != clingSide) || !FindClingWall(clingSide))
            {
                wallClinging = false;
                return;
            }
        }
        else
        {
            // Grab: hold towards a grabbable wall while falling (not while still rising from a jump).
            if (want == 0f || rb.linearVelocity.y > 0.5f || !FindClingWall(want))
            {
                return;
            }
            wallClinging = true;
            clingSide = want;
            airJumpUsed = false;   // hanging refreshes the double jump
            SetFacing(clingSide > 0f);
        }

        // Hanging: no sideways drift, and the fall is caught and held at a slow slide.
        float vy = Mathf.MoveTowards(rb.linearVelocity.y, -wallSlideSpeed, wallGrabDeceleration * Time.fixedDeltaTime);
        rb.linearVelocity = new Vector2(0f, vy);
    }
}

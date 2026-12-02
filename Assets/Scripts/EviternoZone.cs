using System.Collections;
using UnityEngine;

// Eviterno's section of the main scene. It sits to the right of the Radames arena, on the upper level:
//   Radames dies -> his defeat cutscene plays (CutsceneDirector) -> the screen fades and the player is carried to the start
//   of a long crypt pathway (no climbing platforms) -> walking along the pathway and through the arena door (fight-start
//   trigger) locks the room, switches the camera to the arena bounds and Eviterno (who wakes by distance) rises from his throne.
// Everything here is wired by EviternoArenaBuilder.BuildZone(); nothing needs to be set by hand.
public class EviternoZone : MonoBehaviour
{
    [Header("Wiring (filled by EviternoArenaBuilder.BuildZone)")]
    public RadamesBoss radames;
    public EviternoBoss eviterno;
    public EviternoArena arena;
    [Tooltip("Optional glowing doorway. Not used by the climb layout (left empty), kept so older scenes still work.")]
    public GameObject portal;
    [Tooltip("Wall at the arena door that closes behind the player when the fight starts.")]
    public GameObject fightLock;
    [Tooltip("Only used when teleportPlayer is on: where the player appears at the start of the pathway.")]
    public Vector2 pathStart;
    [Tooltip("Main-level scenery switched off once the player reaches the pathway.")]
    public GameObject[] hideOnEnter;
    [Tooltip("Switched ON while the screen is black as the player walks into the hallway (the crypt pathway art), hidden until then.")]
    public GameObject[] showOnEnter;
    [Tooltip("Music cut when the player reaches the pathway.")]
    public AudioSource[] silence;

    [Header("Radames exit (climb out of the first arena)")]
    [Tooltip("Switched ON after Radames dies (and his cutscene has played): the pathway and Eviterno's arena.")]
    public GameObject[] openOnRadamesDeath;
    [Tooltip("Switched OFF when Radames dies: the invisible upper part of the arena's right wall.")]
    public GameObject[] closeOnRadamesDeath;
    [Tooltip("Camera bounds (visible edges) once the exit is open: lets the camera follow the climb upward.")]
    public Vector4 climbBounds = new Vector4(27.4f, 62f, -19f, 9.2f);
    [Tooltip("On (default): once Radames is dead and his cutscene is over, the screen fades and the player is carried to pathStart. Off: the player has to find their own way to the pathway.")]
    public bool teleportPlayer = true;
    [Tooltip("On: after Radamés dies and his cutscene has played, the player STAYS in his arena - no teleport, no climb-out, the invisible wall stays shut. Off (default): the exit to Eviterno's pathway opens).")]
    public bool keepPlayerInRadamesArena = false;

    [Header("Camera bounds (visible edges: minX, maxX, minY, maxY)")]
    public Vector4 pathBounds = new Vector4(60f, 146.4f, -4f, 9.2f);
    public Vector4 arenaBounds = new Vector4(121.6f, 146.4f, -4f, 9.2f);

    [Header("Timing")]
    public float portalDelay = 3f;
    public float fadeOut = 0.5f;
    public float fadeIn = 1.0f;

    private bool exitOpen, entered, fightStarted, unlocked;
    private float deadTimer, fade;
    private static Texture2D black;

    private void Start()
    {
        if (portal != null) portal.SetActive(false);
        if (fightLock != null) fightLock.SetActive(false);
        foreach (var g in openOnRadamesDeath) if (g != null) g.SetActive(false);
        if (showOnEnter != null) foreach (var g in showOnEnter) if (g != null) g.SetActive(false);
        if (LevelSelect.ConsumeEviterno()) StartCoroutine(StartAtHallway());
    }

    // Title-screen level-select: skip Radames and start in the hallway just inside the crypt.
    [Tooltip("Where the player appears when the game is started from the level-select's Eviterno option.")]
    public Vector2 hallwayStart = new Vector2(70f, -1.8f);

    private IEnumerator StartAtHallway()
    {
        yield return null;
        yield return null;
        PlayerController player = FindFirstObjectByType<PlayerController>();
        if (player == null) yield break;
        exitOpen = true;
        foreach (var g in closeOnRadamesDeath) if (g != null) g.SetActive(false);
        foreach (var g in openOnRadamesDeath) if (g != null) g.SetActive(true);
        yield return EnterPath(player, true, hallwayStart);
    }

    private void Update()
    {
        if (!exitOpen && radames != null && radames.IsDead)
        {
            deadTimer += Time.deltaTime;
            if (deadTimer >= portalDelay && !CutsceneDirector.FirstBossCutscenePending) OpenExit();
        }
        if (fightStarted && !unlocked && eviterno != null && eviterno.IsDead)
        {
            unlocked = true;
            if (fightLock != null) fightLock.SetActive(false);
        }
    }

    private void OpenExit()
    {
        exitOpen = true;
        if (keepPlayerInRadamesArena)
        {
            // The exit gates (ArenaExitGates) open and the player can climb out of the arena. Without this the camera
            // stays locked to the arena's bounds and stops following. Let it follow the climb, then hand it back to the
            // open level as soon as the player is above the arena.
            if (CameraFollow.Instance != null)
                CameraFollow.Instance.SetBoundsUntilAbove(climbBounds.x, climbBounds.y, climbBounds.z, climbBounds.w,
                    CameraFollow.Instance.DefaultMinY + 0.5f);
            return;
        }
        foreach (var g in closeOnRadamesDeath) if (g != null) g.SetActive(false);
        foreach (var g in openOnRadamesDeath) if (g != null) g.SetActive(true);
        if (portal != null) portal.SetActive(true);

        if (teleportPlayer)
        {
            PlayerController player = FindFirstObjectByType<PlayerController>();
            if (player != null && !entered) StartCoroutine(EnterPath(player));
        }
        else
        {
            SetBounds(climbBounds);
        }
    }

    public void OnTrigger(EviternoZoneTrigger.Kind kind, PlayerController player)
    {
        if (kind == EviternoZoneTrigger.Kind.Portal)
        {
            if (!entered) StartCoroutine(EnterPath(player));
        }
        else if (!fightStarted)
        {
            fightStarted = true;
            if (eviterno != null) eviterno.BeginFight();
            if (fightLock != null) fightLock.SetActive(true);
            SetBounds(arenaBounds);
        }
    }

    private static void SetBounds(Vector4 b)
    {
        if (CameraFollow.Instance != null) CameraFollow.Instance.SetBounds(b.x, b.y, b.z, b.w);
    }

    private IEnumerator EnterPath(PlayerController player, bool instant = false, Vector2? spawn = null)
    {
        entered = true;
        if (instant) fade = 1f; else yield return Fade(0f, 1f, fadeOut);

        foreach (var a in silence) if (a != null) a.Stop();
        foreach (var g in hideOnEnter) if (g != null) g.SetActive(false);
        if (showOnEnter != null) foreach (var g in showOnEnter) if (g != null) g.SetActive(true);
        if (portal != null) portal.SetActive(false);
        if (arena != null)
        {
            arena.controlCamera = true;
            if (Camera.main != null) Camera.main.backgroundColor = arena.cameraCrypt;
        }

        Vector3 at = player.transform.position;
        if (teleportPlayer || spawn.HasValue)
        {
            Vector2 s = spawn ?? pathStart;
            at = new Vector3(s.x, s.y, 0f);
            player.transform.position = at;
            var rb = player.GetComponent<Rigidbody2D>();
            if (rb != null) rb.linearVelocity = Vector2.zero;
        }

        var cam = Camera.main;
        if (cam != null)
        {
            float halfH = cam.orthographicSize, halfW = halfH * cam.aspect;
            float x = Mathf.Clamp(at.x, pathBounds.x + halfW, Mathf.Max(pathBounds.x + halfW, pathBounds.y - halfW));
            cam.transform.position = new Vector3(x, pathBounds.z + halfH, cam.transform.position.z);
        }
        SetBounds(pathBounds);
        yield return null;
        yield return Fade(1f, 0f, fadeIn);
    }

    private IEnumerator Fade(float from, float to, float seconds)
    {
        float t = 0f;
        while (t < seconds)
        {
            t += Time.deltaTime;
            fade = Mathf.Lerp(from, to, Mathf.Clamp01(t / seconds));
            yield return null;
        }
        fade = to;
    }

    private void OnGUI()
    {
        if (fade <= 0.001f) return;
        if (black == null)
        {
            black = new Texture2D(1, 1);
            black.SetPixel(0, 0, Color.black);
            black.Apply();
        }
        var prev = GUI.color;
        GUI.color = new Color(1f, 1f, 1f, fade);
        GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), black);
        GUI.color = prev;
    }
}

using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// The opening of the game, rebuilt from the game's own assets (no video):
//   black -> the camera slowly tilts down a crack of light in the cave roof -> the Penitent One lies breathing in his
//   coffin -> he sits up, hops out and drops onto the rubble -> kneels, breathing -> stands -> he dissolves into the real
//   Penitent (the one holding the censer), the HUD is back and the player takes over. The way out of the crypt leads on
//   to the tutorial.
// The animation is the Penitent's own "TPO_RisingFromCoffinBreathingLoop" frames, played by this script on a plain
// SpriteRenderer, while the real player is hidden and frozen until the hand-over.
// He wakes with half health, which is carried into the tutorial (see PlayerController.IntroSupport.cs).
public class IntroSequence : MonoBehaviour
{
    [Header("Art")]
    [Tooltip("TPO_RisingFromCoffinBreathingLoop frames (46): 0-5 sit up, 6-12 hop out, 13-17 fall, 18-37 kneel and breathe, 38-45 stand.")]
    public Sprite[] frames;

    [Header("Staging")]
    [Tooltip("Where the Penitent's pivot sits while he lies in the coffin.")]
    public Vector3 coffinPos = new Vector3(0f, 0f, 0f);
    [Tooltip("Where his feet land, and where the real player takes over. Lower Y = lower on screen. The hop eases from the coffin height to this one.")]
    public Vector3 landPos = new Vector3(0.8f, -0.15f, 0f);
    public float cameraX = 0f;
    public float panStartY = 13.5f;
    public float panEndY = 3f;

    [Header("Timing (seconds)")]
    public float blackTime = 2.5f;
    public float fadeInTime = 4f;
    public float panTime = 15f;
    public float holdTime = 3.5f;
    public float kneelTime = 2.2f;

    [Header("Hand-over to the real player (the one with the censer)")]
    [Tooltip("Seconds the animated Penitent dissolves into the real one. The controls come back when it ends.")]
    public float handoverTime = 0.6f;
    [Tooltip("Health he wakes with, as a share of the maximum. It carries into the tutorial.")]
    [Range(0.01f, 1f)] public float startHealth = 0.5f;

    [Header("Cutscenes before the intro (Resources/Cutscenes)")]
    [Tooltip("Played full screen, one after the other, right after the main menu and before the intro starts. Enter skips a clip.")]
    public bool playStartCutscenes = true;
    public string[] startCutscenes = { "CTS01", "CTS03" };

    [Header("Next")]
    public string nextScene = "TutorialMap";
    public float exitX = 38f;

    const int SitEnd = 5, HopStart = 6, FallEnd = 17, KneelStart = 18, KneelEnd = 37, StandStart = 38;

    Camera cam;
    CameraFollow follow;
    PlayerController player;
    SpriteRenderer actor;
    AudioSource bgm;
    float bgmVolume = 1f;
    GameHUD hud;
    readonly List<Canvas> hudCanvases = new List<Canvas>();

    float fade = 1f;
    float hintUntil, hintFrom;
    bool control, leaving, skipped;

    static readonly int[] BreathSeq = { 0, 1, 2, 1 };

    // ------------------------------------------------------------------ setup
    void Awake()
    {
        cam = Camera.main;
        follow = cam != null ? cam.GetComponent<CameraFollow>() : null;
        player = FindFirstObjectByType<PlayerController>();

        if (follow != null) follow.enabled = false;
        if (cam != null) cam.transform.position = new Vector3(cameraX, panStartY, -10f);
        SetPlayer(false);

        var go = GameObject.Find("BGM");
        if (go != null) { bgm = go.GetComponent<AudioSource>(); if (bgm != null) { bgmVolume = bgm.volume; bgm.volume = 0f; } }

        var a = new GameObject("Penitent (intro)");
        a.transform.position = coffinPos;
        actor = a.AddComponent<SpriteRenderer>();
        actor.sortingOrder = 5;
        Show(0, coffinPos);
    }

    IEnumerator Start()
    {
        yield return null;                 // the HUD is created after the scene loads
        hud = FindFirstObjectByType<GameHUD>();
        SetHud(false);
        if (player != null) player.SetHealthFraction(startHealth);   // he wakes half-dead

        // CTS01, CTS03 ... between the main menu and the intro. The screen stays black (fade = 1) around them.
        if (playStartCutscenes && startCutscenes != null && startCutscenes.Length > 0)
        {
            var dir = FindFirstObjectByType<CutsceneDirector>();
            if (dir == null) dir = gameObject.AddComponent<CutsceneDirector>();
            dir.startCutscenes = new string[0];
            for (int i = 0; i < startCutscenes.Length; i++)
                if (!string.IsNullOrEmpty(startCutscenes[i])) yield return dir.Play(startCutscenes[i], true, true);
        }
        yield return Run();
    }

    // on = false: hidden, frozen and out of the physics. on = true: back in the world; controls = false keeps the
    // controller switched off (used during the hand-over so he cannot walk away from the dissolving animation).
    void SetPlayer(bool on, bool controls = true)
    {
        if (player == null) return;
        var sr = player.GetComponent<SpriteRenderer>();
        var rb = player.GetComponent<Rigidbody2D>();
        var anim = player.GetComponent<SpriteAnimator>();
        if (!on)
        {
            if (rb != null) { rb.linearVelocity = Vector2.zero; rb.simulated = false; }
            player.enabled = false;
            if (anim != null) anim.enabled = false;
            if (sr != null) sr.enabled = false;
        }
        else
        {
            player.transform.position = landPos;
            if (rb != null) { rb.simulated = true; rb.linearVelocity = Vector2.zero; }
            if (sr != null) sr.enabled = true;
            if (anim != null) anim.enabled = true;
            player.enabled = controls;
        }
    }

    void SetHud(bool on)
    {
        if (hud == null) return;
        if (hudCanvases.Count == 0)
        {
            foreach (var c in hud.GetComponentsInChildren<Canvas>(true)) hudCanvases.Add(c);
            var own = hud.GetComponentInParent<Canvas>();
            if (own != null && !hudCanvases.Contains(own)) hudCanvases.Add(own);
        }
        foreach (var c in hudCanvases) if (c != null) c.enabled = on;
    }

    void Show(int i, Vector3 pos)
    {
        if (frames == null || frames.Length == 0 || actor == null) return;
        actor.sprite = frames[Mathf.Clamp(i, 0, frames.Length - 1)];
        actor.transform.position = pos;
    }

    // The frames carry the hop and the drop in their own pivots. On top of that the pivot itself eases from the coffin
    // height down to the landing height, so he lies in the coffin where the painting has it and lands lower, on the rubble.
    Vector3 ActorPos(int frame)
    {
        float k = Mathf.InverseLerp(SitEnd, FallEnd, frame);
        return Vector3.Lerp(coffinPos, landPos, Smooth(k));
    }

    static float Smooth(float x)
    {
        x = Mathf.Clamp01(x);
        return x * x * (3f - 2f * x);
    }

    bool SkipPressed()
    {
        var k = Keyboard.current;
        return k != null && (k.enterKey.wasPressedThisFrame || k.spaceKey.wasPressedThisFrame);
    }

    // ------------------------------------------------------------------ the sequence
    IEnumerator Run()
    {
        // 1. black
        for (float t = 0f; t < blackTime && !skipped; t += Time.deltaTime)
        {
            if (SkipPressed()) skipped = true;
            ShowBreath(t);
            yield return null;
        }

        // 2. the light appears and the camera tilts down the crack to the coffin
        for (float t = 0f; t < panTime && !skipped; t += Time.deltaTime)
        {
            if (SkipPressed()) skipped = true;
            float k = Smooth(t / panTime);
            cam.transform.position = new Vector3(cameraX, Mathf.Lerp(panStartY, panEndY, k), -10f);
            fade = 1f - Mathf.Clamp01(t / fadeInTime);
            if (bgm != null) bgm.volume = bgmVolume * Mathf.Clamp01(t / (panTime * 0.6f));
            ShowBreath(t + blackTime);
            yield return null;
        }
        cam.transform.position = new Vector3(cameraX, panEndY, -10f);
        fade = 0f;
        if (bgm != null) bgm.volume = bgmVolume;

        // 3. he lies there, breathing
        for (float t = 0f; t < holdTime && !skipped; t += Time.deltaTime)
        {
            if (SkipPressed()) skipped = true;
            ShowBreath(t);
            yield return null;
        }

        // 4. sits up, hops out of the coffin and drops onto the rubble
        for (int f = 3; f <= FallEnd; f++)
        {
            Show(f, ActorPos(f));
            if (f == FallEnd && CameraFollow.Instance != null) CameraFollow.Shake(0.09f, 0.25f);
            yield return new WaitForSeconds(1f / 12f);
        }
        Show(FallEnd, landPos);

        // 5. kneels, breathing; the HUD comes back (already at half health)
        SetHud(true);
        int span = KneelEnd - KneelStart + 1;
        for (float t = 0f; t < kneelTime; t += Time.deltaTime)
        {
            Show(KneelStart + Mathf.FloorToInt(t * 9f) % span, landPos);
            yield return null;
        }

        // 6. stands up
        for (int f = StandStart; f < frames.Length; f++)
        {
            Show(f, landPos);
            yield return new WaitForSeconds(1f / 9f);
        }

        // 7. hand-over. The real Penitent (censer in hand) is put exactly where the animation stands and fades in
        //    underneath the last frame; then the animation dissolves away on top of him. The camera starts following
        //    right away so it eases onto him instead of snapping, and the controls come back when the dissolve ends.
        SetPlayer(true, false);
        if (actor != null) actor.sortingOrder = 30;          // above every layer of the real player
        if (follow != null) follow.enabled = true;

        SpriteRenderer[] parts = player != null ? player.GetComponentsInChildren<SpriteRenderer>(true) : new SpriteRenderer[0];
        var baseColors = new Color[parts.Length];
        for (int i = 0; i < parts.Length; i++) baseColors[i] = parts[i].color;

        for (float t = 0f; t < handoverTime; t += Time.deltaTime)
        {
            float u = Mathf.Clamp01(t / Mathf.Max(0.01f, handoverTime));
            float playerAlpha = Smooth(u / 0.45f);                      // he fades in first, hidden behind the animation
            float actorAlpha = 1f - Smooth((u - 0.3f) / 0.7f);          // then the animation fades away over him
            for (int i = 0; i < parts.Length; i++)
            {
                if (parts[i] == null) continue;
                Color c = baseColors[i];
                c.a *= playerAlpha;
                parts[i].color = c;
            }
            if (actor != null) actor.color = new Color(1f, 1f, 1f, actorAlpha);
            yield return null;
        }
        for (int i = 0; i < parts.Length; i++) if (parts[i] != null) parts[i].color = baseColors[i];
        if (actor != null) Destroy(actor.gameObject);

        if (player != null) player.enabled = true;                      // the controls come back
        control = true;
        hintFrom = Time.time;
        hintUntil = Time.time + 9f;
    }

    void ShowBreath(float t)
    {
        Show(BreathSeq[Mathf.FloorToInt(t / 0.6f) % BreathSeq.Length], coffinPos);
    }

    // ------------------------------------------------------------------ leaving the crypt
    void Update()
    {
        if (!control || leaving || player == null) return;
        if (player.transform.position.x >= exitX)
        {
            leaving = true;
            hintUntil = 0f;
            if (!string.IsNullOrEmpty(nextScene) && Application.CanStreamedLevelBeLoaded(nextScene))
            {
                PlayerController.CarryHealthToNextScene(player);   // he arrives in the tutorial as hurt as he is now
                SceneTransition.Go(nextScene);
            }
        }
    }

    void OnDestroy()
    {
        if (bgm != null) bgm.volume = bgmVolume;
    }

    // ------------------------------------------------------------------ black cover and one hint
    static GUIStyle hintStyle;

    void OnGUI()
    {
        if (Event.current.type != EventType.Repaint) return;
        if (fade > 0.001f && !CutsceneDirector.IsPlaying)   // a cutscene draws its own black
        {
            GUI.color = new Color(0f, 0f, 0f, fade);
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = Color.white;
        }
        if (Time.time < hintUntil)
        {
            if (hintStyle == null)
            {
                hintStyle = new GUIStyle { alignment = TextAnchor.MiddleCenter, font = MenuUi.BodyFont };
            }
            float u = Screen.height / 1080f;
            float a = Mathf.Clamp01(Mathf.Min((Time.time - hintFrom) / 1.2f, (hintUntil - Time.time) / 1.5f));
            hintStyle.fontSize = Mathf.RoundToInt(28f * u);
            hintStyle.normal.textColor = new Color(0.86f, 0.72f, 0.45f, a);
            GUI.Label(new Rect(0, Screen.height - 150f * u, Screen.width, 50f * u), "A  /  D   -   WALK        FOLLOW THE PATH OUT OF THE CRYPT", hintStyle);
        }
    }
}

using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.Video;

/// <summary>
/// Plays the story cutscenes (Resources/Cutscenes/*.webm) full screen, with the game paused underneath.
///
///   - startCutscenes (empty by default): CTS01 and CTS03 are played by IntroSequence, between the main menu and the intro level
///   - CTS108 after Radamés (first boss) is defeated
///   - CTS17 after Eviterno (second boss) is defeated
///
/// Everything is found automatically, so the scene only needs this one component on any object.
/// Enter (or gamepad Y) skips the clip that is playing.
/// </summary>
public class CutsceneDirector : MonoBehaviour
{
    [Header("Clips (names of files in Resources/Cutscenes)")]
    public string[] startCutscenes = { };   // CTS01 + CTS03 now play before the intro (IntroSequence.startCutscenes)
    public string firstBossCutscene = "CTS108";
    public string secondBossCutscene = "CTS17";

    [Header("Timing")]
    [Tooltip("Seconds after Radamés dies before his cutscene starts (lets his death animation and fade finish).")]
    public float firstBossDelay = 6f;
    [Tooltip("Seconds after Eviterno dies before his cutscene starts.")]
    public float secondBossDelay = 7.5f;
    [Tooltip("Seconds to fade to / from black around each clip.")]
    public float fadeTime = 0.6f;
    public bool allowSkip = true;

    private static bool startPlayed;
    private static bool busy;

    /// <summary>True while a cutscene is on screen, from its fade-out of the game to its fade back in.</summary>
    public static bool IsPlaying => busy;

    /// <summary>True from the start of the level until Radamés' defeat cutscene has finished (so the level waits for it).</summary>
    public static bool FirstBossCutscenePending { get; private set; }

    private RadamesBoss radames;
    private EviternoBoss eviterno;

    // what to give back if this director is destroyed (scene reload / back to menu) in the middle of a cutscene
    private bool playingHere;
    private float savedScale;
    private bool savedPause;
    private GameObject cutsceneRoot;

    // A new run (back at the main menu) gets its opening cutscenes again.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        startPlayed = false;
        busy = false;
        FirstBossCutscenePending = false;
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (scene.name == "MainMenu") startPlayed = false;
    }

    private IEnumerator Start()
    {
        radames = FindFirstObjectByType<RadamesBoss>();
        eviterno = FindFirstObjectByType<EviternoBoss>();

        if (radames != null && !string.IsNullOrEmpty(firstBossCutscene))
        {
            FirstBossCutscenePending = Resources.Load<VideoClip>("Cutscenes/" + firstBossCutscene) != null;
            StartCoroutine(AfterDeath(() => radames.IsDead, firstBossDelay, firstBossCutscene, true));
        }
        else
        {
            FirstBossCutscenePending = false;
        }
        if (eviterno != null && !string.IsNullOrEmpty(secondBossCutscene))
            StartCoroutine(AfterDeath(() => eviterno.IsDead, secondBossDelay, secondBossCutscene));

        if (!startPlayed)
        {
            startPlayed = true;
            yield return null; // let the scene's own Start methods run first
            foreach (string clip in startCutscenes)
                yield return Play(clip);
        }
    }

    private IEnumerator AfterDeath(System.Func<bool> isDead, float delay, string clip, bool firstBoss = false)
    {
        while (!isDead()) yield return null;
        yield return new WaitForSeconds(delay);
        yield return Play(clip);
        if (firstBoss)
        {
            FirstBossCutscenePending = false;
            PlayerController.UnlockDoubleJump();           // the reward for Radamés
            AbilityUnlockPopup.ShowDoubleJump();           // and the banner that tells the player about it
        }
    }

    public IEnumerator Play(string clipName, bool fromBlack = false, bool endBlack = false)
    {
        while (busy) yield return null;

        VideoClip clip = Resources.Load<VideoClip>("Cutscenes/" + clipName);
        if (clip == null)
        {
            Debug.LogWarning("CutsceneDirector: no clip 'Resources/Cutscenes/" + clipName + "'.");
            yield break;
        }

        busy = true;
        float prevScale = Time.timeScale;
        bool prevPause = AudioListener.pause;
        playingHere = true;
        savedScale = prevScale;
        savedPause = prevPause;

        // ---- screen: video, then a black veil on top of it
        GameObject go = new GameObject("Cutscene_" + clipName);
        cutsceneRoot = go;
        Canvas canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 31000; // above the HUD, below SceneTransition's fade

        Image back = NewImage("Black", go.transform, Color.black);
        Stretch(back.rectTransform);

        RenderTexture rt = new RenderTexture(Mathf.Max(16, (int)clip.width), Mathf.Max(16, (int)clip.height), 0);
        GameObject videoObject = new GameObject("Video", typeof(RectTransform), typeof(RawImage), typeof(AspectRatioFitter));
        videoObject.transform.SetParent(go.transform, false);
        RawImage raw = videoObject.GetComponent<RawImage>();
        raw.texture = rt;
        raw.color = Color.black;
        raw.raycastTarget = false;
        AspectRatioFitter fitter = videoObject.GetComponent<AspectRatioFitter>();
        fitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
        fitter.aspectRatio = clip.height > 0 ? (float)clip.width / clip.height : 16f / 9f;
        Stretch(videoObject.GetComponent<RectTransform>());

        Text hint = null;
        if (allowSkip)
        {
            hint = NewText("SkipHint", go.transform, "ENTER  -  SKIP");
            hint.color = new Color(1f, 1f, 1f, 0f);
        }

        Image veil = NewImage("Veil", go.transform, new Color(0f, 0f, 0f, 0f));
        Stretch(veil.rectTransform);

        // ---- player
        VideoPlayer vp = go.AddComponent<VideoPlayer>();
        vp.playOnAwake = false;
        vp.source = VideoSource.VideoClip;
        vp.clip = clip;
        vp.isLooping = false;
        vp.renderMode = VideoRenderMode.RenderTexture;
        vp.targetTexture = rt;
        vp.waitForFirstFrame = true;
        vp.skipOnDrop = true;

        AudioSource audio = go.AddComponent<AudioSource>();
        audio.playOnAwake = false;
        audio.ignoreListenerPause = true; // the game's sound is paused for the cutscene, the cutscene's own is not
        vp.audioOutputMode = VideoAudioOutputMode.AudioSource;
        ushort tracks = clip.audioTrackCount;
        if (tracks > 0)
        {
            vp.controlledAudioTrackCount = tracks;
            for (ushort i = 0; i < tracks; i++)
            {
                vp.EnableAudioTrack(i, true);
                vp.SetTargetAudioSource(i, audio);
            }
        }

        bool ended = false;
        vp.loopPointReached += _ => ended = true;

        // ---- fade the game to black, pause it, start the video
        if (fromBlack) veil.color = new Color(0f, 0f, 0f, 1f);   // the caller already has the screen black
        else yield return FadeVeil(veil, 0f, 1f, fadeTime);
        Time.timeScale = 0f;
        AudioListener.pause = true;

        vp.Prepare();
        float waited = 0f;
        while (!vp.isPrepared && waited < 10f)
        {
            waited += Time.unscaledDeltaTime;
            yield return null;
        }

        if (vp.isPrepared)
        {
            vp.Play();
            waited = 0f;
            while (!vp.isPlaying && waited < 3f)
            {
                waited += Time.unscaledDeltaTime;
                yield return null;
            }
            raw.color = Color.white;
            yield return FadeVeil(veil, 1f, 0f, Mathf.Min(fadeTime, 0.4f));

            float shown = 0f;
            while (!ended)
            {
                shown += Time.unscaledDeltaTime;
                if (hint != null)
                {
                    float a = Mathf.Clamp01((shown - 1f) / 0.6f) * Mathf.Clamp01((6f - shown) / 0.6f);
                    hint.color = new Color(1f, 1f, 1f, a * 0.7f);
                }
                if (allowSkip && shown > 0.5f && SkipPressed()) break;
                if (vp.frameCount > 0 && vp.frame >= (long)vp.frameCount - 2) break;
                yield return null;
            }
            yield return FadeVeil(veil, 0f, 1f, fadeTime);
        }
        else
        {
            Debug.LogWarning("CutsceneDirector: '" + clipName + "' could not be prepared.");
        }

        // ---- tidy up, give the game back
        vp.Stop();
        raw.texture = null;
        rt.Release();
        Destroy(rt);
        Time.timeScale = prevScale < 0.9f ? 1f : prevScale;
        AudioListener.pause = prevPause;

        if (!endBlack) yield return FadeVeil(veil, 1f, 0f, fadeTime);   // endBlack: the caller keeps the screen black
        Destroy(go);
        playingHere = false;
        busy = false;
    }

    private void OnDestroy()
    {
        if (!playingHere) return;
        playingHere = false;
        Time.timeScale = savedScale < 0.9f ? 1f : savedScale;
        AudioListener.pause = savedPause;
        if (cutsceneRoot != null) Destroy(cutsceneRoot);
        busy = false;
    }

    private static IEnumerator FadeVeil(Image veil, float from, float to, float seconds)
    {
        float t = 0f;
        while (t < seconds)
        {
            t += Time.unscaledDeltaTime;
            veil.color = new Color(0f, 0f, 0f, Mathf.Lerp(from, to, Mathf.Clamp01(t / seconds)));
            yield return null;
        }
        veil.color = new Color(0f, 0f, 0f, to);
    }

    private static bool SkipPressed()
    {
        Keyboard kb = Keyboard.current;
        if (kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame)) return true;
        Gamepad pad = Gamepad.current;
        return pad != null && pad.buttonNorth.wasPressedThisFrame;
    }

    private static Image NewImage(string name, Transform parent, Color color)
    {
        GameObject o = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        o.transform.SetParent(parent, false);
        Image img = o.GetComponent<Image>();
        img.color = color;
        img.raycastTarget = false;
        return img;
    }

    private static Text NewText(string name, Transform parent, string text)
    {
        GameObject o = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        o.transform.SetParent(parent, false);
        Text t = o.GetComponent<Text>();
        t.font = MenuUi.BodyFont;
        t.text = text;
        t.fontSize = 22;
        t.alignment = TextAnchor.LowerRight;
        t.raycastTarget = false;
        RectTransform rt = t.rectTransform;
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(40f, 30f);
        rt.offsetMax = new Vector2(-40f, -30f);
        return t;
    }

    private static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }
}

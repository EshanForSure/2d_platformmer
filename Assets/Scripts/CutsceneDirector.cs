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
///   - CTS17 after Eviterno (second boss) is defeated, followed by the end credits (EndCredits) and the return to the main menu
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

    [Header("End credits")]
    [Tooltip("After Eviterno's cutscene the end credits roll, then this scene is loaded. Empty = no credits (the game just carries on).")]
    public string creditsReturnScene = "MainMenu";

    [Header("Cutscene audio and subtitles")]
    [Tooltip("Audio is loaded from Resources/CutsceneAudio/<clip name> (e.g. CTS01.ogg) and kept in step with the video's own clock. Seconds the audio plays LATER than the video: + delays it, - brings it forward. Use this to nudge it if it ever feels slightly early or late.")]
    public float audioOffset = 0f;
    [Range(0f, 1f)] public float audioVolume = 1f;
    [Tooltip("Subtitles are loaded from Resources/CutsceneSubtitles/<clip name>.txt in SubRip (.srt) layout. Seconds the subtitles show LATER than their times.")]
    public float subtitleOffset = 0f;
    [Tooltip("Subtitle text height as a fraction of the screen height.")]
    [Range(0.02f, 0.06f)] public float subtitleSize = 0.036f;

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
            StartCoroutine(AfterDeath(() => eviterno.IsDead, secondBossDelay, secondBossCutscene, false, true));

        if (!startPlayed)
        {
            startPlayed = true;
            yield return null; // let the scene's own Start methods run first
            foreach (string clip in startCutscenes)
                yield return Play(clip);
        }
    }

    private IEnumerator AfterDeath(System.Func<bool> isDead, float delay, string clip, bool firstBoss = false, bool endsGame = false)
    {
        while (!isDead()) yield return null;
        yield return new WaitForSeconds(delay);
        bool credits = endsGame && !string.IsNullOrEmpty(creditsReturnScene);
        yield return Play(clip, false, credits);   // credits: the cutscene's closing black hands straight over to the credits
        if (firstBoss)
        {
            FirstBossCutscenePending = false;
            PlayerController.UnlockDoubleJump();           // the reward for Radamés
            AbilityUnlockPopup.ShowDoubleJump();           // and the banner that tells the player about it
        }
        if (credits)
            yield return EndCredits.Run(creditsReturnScene);   // "Thanks for playing" + the team, then back to the main menu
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

        // ---- subtitles in the Blasphemous body font
        Text subtitle = NewSubtitle(go.transform);
        System.Collections.Generic.List<SubCue> cues = LoadCues(clipName);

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

        // the cutscene's own sound (the video files carry none): started and kept in step with the video clock below
        AudioClip cutAudio = Resources.Load<AudioClip>("CutsceneAudio/" + clipName);
        if (cutAudio != null)
        {
            audio.clip = cutAudio;
            audio.loop = false;
            audio.volume = audioVolume;
        }
        else
        {
            Debug.Log("CutsceneDirector: no audio 'Resources/CutsceneAudio/" + clipName + "' (the cutscene plays silent).");
        }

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
                SyncAudioAndSubtitles(vp, audio, cutAudio, subtitle, cues);
                if (allowSkip && shown > 0.5f && SkipPressed()) break;
                if (vp.frameCount > 0 && vp.frame >= (long)vp.frameCount - 2) break;
                yield return null;
            }
            subtitle.text = "";
            if (audio.isPlaying) StartCoroutine(FadeAudio(audio, fadeTime));
            yield return FadeVeil(veil, 0f, 1f, fadeTime);
        }
        else
        {
            Debug.LogWarning("CutsceneDirector: '" + clipName + "' could not be prepared.");
        }

        // ---- tidy up, give the game back
        audio.Stop();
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

    // ---------------------------------------------------------------- audio + subtitles

    private struct SubCue
    {
        public float start, end;
        public string text;
    }

    // Keeps the sound on the video's own clock: starts it when the video reaches its time, and re-seeks it if it ever drifts.
    // Then shows the subtitle whose time it is, fading in and out.
    private void SyncAudioAndSubtitles(VideoPlayer vp, AudioSource audio, AudioClip clip, Text sub, System.Collections.Generic.List<SubCue> cues)
    {
        float t = (float)vp.time;

        if (clip != null && vp.isPlaying)
        {
            float want = t - audioOffset;
            if (!audio.isPlaying)
            {
                if (want >= 0f && want < clip.length - 0.05f)
                {
                    audio.time = want;
                    audio.Play();
                }
            }
            else if (Mathf.Abs(audio.time - want) > 0.12f)
            {
                audio.time = Mathf.Clamp(want, 0f, clip.length - 0.05f);
            }
        }

        string line = "";
        float alpha = 0f;
        float st = t - subtitleOffset;
        if (cues != null)
        {
            for (int i = 0; i < cues.Count; i++)
            {
                if (st < cues[i].start || st > cues[i].end) continue;
                line = cues[i].text;
                alpha = Mathf.Clamp01(Mathf.Min((st - cues[i].start) / 0.2f, (cues[i].end - st) / 0.25f));
                break;
            }
        }
        sub.text = line;
        Color c = sub.color;
        c.a = alpha;
        sub.color = c;
    }

    private static IEnumerator FadeAudio(AudioSource source, float seconds)
    {
        float start = source != null ? source.volume : 0f;
        float t = 0f;
        while (t < seconds && source != null)
        {
            t += Time.unscaledDeltaTime;
            source.volume = Mathf.Lerp(start, 0f, Mathf.Clamp01(t / Mathf.Max(0.01f, seconds)));
            yield return null;
        }
    }

    private Text NewSubtitle(Transform parent)
    {
        GameObject o = new GameObject("Subtitle", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        o.transform.SetParent(parent, false);
        Text t = o.GetComponent<Text>();
        t.font = MenuUi.BodyFont;   // the Blasphemous body font, as in the game's own dialogue
        t.fontSize = Mathf.Max(18, Mathf.RoundToInt(Screen.height * subtitleSize));
        t.alignment = TextAnchor.LowerCenter;
        t.color = new Color(0.93f, 0.88f, 0.76f, 0f);   // parchment
        t.supportRichText = true;
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.raycastTarget = false;
        t.text = "";
        RectTransform rt = t.rectTransform;
        rt.anchorMin = new Vector2(0.14f, 0.05f);
        rt.anchorMax = new Vector2(0.86f, 0.25f);
        rt.offsetMin = rt.offsetMax = Vector2.zero;
        Shadow shadow = o.AddComponent<Shadow>();
        shadow.effectColor = new Color(0f, 0f, 0f, 0.9f);
        float d = Mathf.Max(1.5f, Screen.height / 540f);
        shadow.effectDistance = new Vector2(d, -d);
        return t;
    }

    // Reads Resources/CutsceneSubtitles/<clip>.txt written like an .srt file:
    //   1
    //   00:00:05,000 --> 00:00:08,500
    //   The line (one or two rows).
    // Lines that start with # are ignored. A missing file just means no subtitles.
    private static System.Collections.Generic.List<SubCue> LoadCues(string clipName)
    {
        var cues = new System.Collections.Generic.List<SubCue>();
        TextAsset asset = Resources.Load<TextAsset>("CutsceneSubtitles/" + clipName);
        if (asset == null) return cues;

        string[] lines = asset.text.Replace("\r", "").Split('\n');
        int i = 0;
        while (i < lines.Length)
        {
            string line = lines[i].Trim();
            int arrow = line.IndexOf("-->", System.StringComparison.Ordinal);
            if (arrow < 0) { i++; continue; }

            float a, b;
            if (!ParseTime(line.Substring(0, arrow), out a) || !ParseTime(line.Substring(arrow + 3), out b)) { i++; continue; }
            i++;
            var text = new System.Text.StringBuilder();
            while (i < lines.Length && lines[i].Trim().Length > 0)
            {
                if (!lines[i].TrimStart().StartsWith("#"))
                {
                    if (text.Length > 0) text.Append('\n');
                    text.Append(lines[i].Trim());
                }
                i++;
            }
            if (text.Length > 0) cues.Add(new SubCue { start = a, end = b, text = text.ToString() });
        }
        return cues;
    }

    // 00:01:05,250 or 00:01:05.250 or 01:05.25 -> seconds
    private static bool ParseTime(string s, out float seconds)
    {
        seconds = 0f;
        string[] parts = s.Trim().Replace(',', '.').Split(':');
        float total = 0f;
        for (int k = 0; k < parts.Length; k++)
        {
            float v;
            if (!float.TryParse(parts[k], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v)) return false;
            total = total * 60f + v;
        }
        seconds = total;
        return true;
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

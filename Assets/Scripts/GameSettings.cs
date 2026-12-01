using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

// All player-adjustable settings: saved in PlayerPrefs, applied at startup in every scene, and read by the game through the
// small accessors at the bottom (DamageTakenMultiplier, ShakeScale, FlashScale, HitStop).
//
//   Audio     master / music / effects volume
//   Video     display mode, resolution, v-sync, frame limit, graphics quality, FPS counter
//   Gameplay  difficulty, screen shake, hit stop, screen flash
//
// The settings screen (SettingsMenu) is just a view over this class, so a new setting is: a key, a field, a setter that saves
// and applies it, and one row in SettingsMenu.BuildTabs.
public static class GameSettings
{
    private const string KMaster = "MasterVolume";      // same key the old options menu used, so saved volumes carry over
    private const string KMusic = "MusicVolume";
    private const string KEffects = "EffectsVolume";
    private const string KDisplay = "DisplayMode";
    private const string KResW = "ResolutionW";
    private const string KResH = "ResolutionH";
    private const string KVSync = "VSync";
    private const string KFrameCap = "FrameCap";
    private const string KQuality = "QualityLevel";
    private const string KShowFps = "ShowFps";
    private const string KDifficulty = "Difficulty";
    private const string KShake = "ScreenShake";
    private const string KHitStop = "HitStop";
    private const string KFlash = "ScreenFlash";

    public static readonly string[] OnOff = { "ON", "OFF" };
    public static readonly string[] DisplayModes = { "FULLSCREEN", "WINDOWED" };
    public static readonly string[] FrameCapLabels = { "30 FPS", "60 FPS", "90 FPS", "120 FPS", "144 FPS", "UNLIMITED" };
    private static readonly int[] FrameCaps = { 30, 60, 90, 120, 144, 0 };   // 0 = unlimited
    public static readonly string[] Difficulties = { "EASY", "NORMAL", "HARD" };
    private static readonly float[] DifficultyDamage = { 0.5f, 1f, 1.5f };   // multiplier on damage the player takes
    public static readonly string[] ShakeLevels = { "OFF", "LOW", "NORMAL", "HIGH" };
    private static readonly float[] ShakeScales = { 0f, 0.5f, 1f, 1.5f };
    public static readonly string[] FlashLevels = { "FULL", "REDUCED", "OFF" };
    private static readonly float[] FlashScales = { 1f, 0.4f, 0f };

    // Raised after any setting changes (the title screen uses it to rescale its music).
    public static event Action Changed;

    private static bool loaded, inTitle, displaySaved;
    private static float master = 1f, music = 1f, effects = 1f;
    private static int displayMode, resW, resH, frameCap, quality, difficulty = 1, shake = 2, flash;
    private static bool vsync = true, showFps, hitStop = true;

    // what the project started with, restored by "reset to defaults"
    private static int defQuality, defDisplay;
    private static bool defVsync;

    private static string[] resLabels, qualityLabels;
    private static Vector2Int[] resValues;
    private static FpsCounter fpsCounter;

    // ------------------------------------------------------------------ startup

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Boot()
    {
        Load();
        ApplyAll();
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        inTitle = UnityEngine.Object.FindFirstObjectByType<TitleScreen>() != null;
        ApplyAudio();
        EnsureFpsCounter();
    }

    private static void Load()
    {
        if (loaded) return;
        loaded = true;

        defQuality = QualitySettings.GetQualityLevel();
        defVsync = QualitySettings.vSyncCount > 0;
        defDisplay = Screen.fullScreen ? 0 : 1;

        master = Mathf.Clamp01(PlayerPrefs.GetFloat(KMaster, 1f));
        music = Mathf.Clamp01(PlayerPrefs.GetFloat(KMusic, 1f));
        effects = Mathf.Clamp01(PlayerPrefs.GetFloat(KEffects, 1f));

        displaySaved = PlayerPrefs.HasKey(KDisplay) || PlayerPrefs.HasKey(KResW);
        displayMode = Mathf.Clamp(PlayerPrefs.GetInt(KDisplay, defDisplay), 0, DisplayModes.Length - 1);
        resW = PlayerPrefs.GetInt(KResW, 0);
        resH = PlayerPrefs.GetInt(KResH, 0);
        vsync = PlayerPrefs.GetInt(KVSync, defVsync ? 1 : 0) != 0;
        frameCap = Mathf.Clamp(PlayerPrefs.GetInt(KFrameCap, FrameCaps.Length - 1), 0, FrameCaps.Length - 1);
        quality = Mathf.Clamp(PlayerPrefs.GetInt(KQuality, defQuality), 0, Mathf.Max(0, QualitySettings.names.Length - 1));
        showFps = PlayerPrefs.GetInt(KShowFps, 0) != 0;

        difficulty = Mathf.Clamp(PlayerPrefs.GetInt(KDifficulty, 1), 0, Difficulties.Length - 1);
        shake = Mathf.Clamp(PlayerPrefs.GetInt(KShake, 2), 0, ShakeLevels.Length - 1);
        hitStop = PlayerPrefs.GetInt(KHitStop, 1) != 0;
        flash = Mathf.Clamp(PlayerPrefs.GetInt(KFlash, 0), 0, FlashLevels.Length - 1);
    }

    private static void ApplyAll()
    {
        ApplyQuality();
        ApplyFrameRate();
        ApplyAudio();
        if (displaySaved) ApplyDisplay();   // never touch the window until the player has chosen something
        EnsureFpsCounter();
    }

    // ------------------------------------------------------------------ audio

    // The title screen calls this: its music follows Music Volume and there are no effects to scale yet.
    public static void SetTitleContext(bool title)
    {
        Load();
        inTitle = title;
        ApplyAudio();
    }

    private static void ApplyAudio()
    {
        // In a level everything audible is an effect, so Effects Volume scales the whole listener there.
        AudioListener.volume = master * (inTitle ? 1f : effects);
    }

    public static float MasterVolume { get { Load(); return master; } }
    public static float MusicVolume { get { Load(); return music; } }
    public static float EffectsVolume { get { Load(); return effects; } }

    public static void SetMasterVolume(float v) { Load(); master = Mathf.Clamp01(v); PlayerPrefs.SetFloat(KMaster, master); ApplyAudio(); Changed?.Invoke(); }
    public static void SetMusicVolume(float v) { Load(); music = Mathf.Clamp01(v); PlayerPrefs.SetFloat(KMusic, music); Changed?.Invoke(); }
    public static void SetEffectsVolume(float v) { Load(); effects = Mathf.Clamp01(v); PlayerPrefs.SetFloat(KEffects, effects); ApplyAudio(); Changed?.Invoke(); }

    // ------------------------------------------------------------------ video

    public static int DisplayMode { get { Load(); return displayMode; } }

    public static void SetDisplayMode(int i)
    {
        Load();
        displayMode = Mathf.Clamp(i, 0, DisplayModes.Length - 1);
        PlayerPrefs.SetInt(KDisplay, displayMode);
        displaySaved = true;
        ApplyDisplay();
        Changed?.Invoke();
    }

    public static string[] ResolutionLabels { get { BuildResolutions(); return resLabels; } }

    public static int ResolutionIndex
    {
        get
        {
            Load();
            BuildResolutions();
            int tw = resW > 0 ? resW : 1280, th = resH > 0 ? resH : 720;
            int best = 0, bestDiff = int.MaxValue;
            for (int i = 0; i < resValues.Length; i++)
            {
                int d = Mathf.Abs(resValues[i].x - tw) + Mathf.Abs(resValues[i].y - th);
                if (d < bestDiff) { bestDiff = d; best = i; }
            }
            return best;
        }
    }

    public static void SetResolutionIndex(int i)
    {
        Load();
        BuildResolutions();
        i = Mathf.Clamp(i, 0, resValues.Length - 1);
        resW = resValues[i].x;
        resH = resValues[i].y;
        PlayerPrefs.SetInt(KResW, resW);
        PlayerPrefs.SetInt(KResH, resH);
        displaySaved = true;
        if (displayMode == 1) ApplyDisplay();
        Changed?.Invoke();
    }

    public static bool VSync { get { Load(); return vsync; } }
    public static void SetVSync(bool on) { Load(); vsync = on; PlayerPrefs.SetInt(KVSync, on ? 1 : 0); ApplyFrameRate(); Changed?.Invoke(); }

    public static int FrameCapIndex { get { Load(); return frameCap; } }
    public static void SetFrameCapIndex(int i) { Load(); frameCap = Mathf.Clamp(i, 0, FrameCaps.Length - 1); PlayerPrefs.SetInt(KFrameCap, frameCap); ApplyFrameRate(); Changed?.Invoke(); }

    public static string[] QualityNames
    {
        get
        {
            if (qualityLabels == null || qualityLabels.Length != QualitySettings.names.Length)
            {
                string[] names = QualitySettings.names;
                qualityLabels = new string[names.Length];
                for (int i = 0; i < names.Length; i++) qualityLabels[i] = names[i].ToUpperInvariant();
            }
            return qualityLabels;
        }
    }

    public static int QualityLevel { get { Load(); return quality; } }
    public static void SetQualityLevel(int i) { Load(); quality = Mathf.Clamp(i, 0, Mathf.Max(0, QualitySettings.names.Length - 1)); PlayerPrefs.SetInt(KQuality, quality); ApplyQuality(); Changed?.Invoke(); }

    public static bool ShowFps { get { Load(); return showFps; } }
    public static void SetShowFps(bool on) { Load(); showFps = on; PlayerPrefs.SetInt(KShowFps, on ? 1 : 0); EnsureFpsCounter(); Changed?.Invoke(); }

    private static void ApplyQuality()
    {
        if (QualitySettings.GetQualityLevel() != quality)
        {
            QualitySettings.SetQualityLevel(quality, true);
            ApplyFrameRate();   // a quality level carries its own v-sync setting
        }
    }

    private static void ApplyFrameRate()
    {
        QualitySettings.vSyncCount = vsync ? 1 : 0;
        Application.targetFrameRate = FrameCaps[frameCap] > 0 ? FrameCaps[frameCap] : -1;   // ignored by Unity while v-sync is on
    }

    private static void ApplyDisplay()
    {
        if (displayMode == 0)
        {
            Screen.fullScreenMode = FullScreenMode.FullScreenWindow;
        }
        else
        {
            int w = resW > 0 ? resW : 1280;
            int h = resH > 0 ? resH : 720;
            Screen.SetResolution(w, h, FullScreenMode.Windowed);
        }
    }

    private static void EnsureFpsCounter()
    {
        if (fpsCounter == null)
        {
            if (!showFps) return;
            var go = new GameObject("FpsCounter");
            UnityEngine.Object.DontDestroyOnLoad(go);
            fpsCounter = go.AddComponent<FpsCounter>();
        }
        fpsCounter.enabled = showFps;
    }

    // the resolutions the monitor supports (one entry per size), plus a few common windowed sizes that fit on it
    private static void BuildResolutions()
    {
        if (resLabels != null) return;
        var map = new SortedDictionary<long, Vector2Int>();
        foreach (Resolution r in Screen.resolutions)
        {
            if (r.width >= 800) map[(long)r.width * 100000 + r.height] = new Vector2Int(r.width, r.height);
        }
        Resolution cur = Screen.currentResolution;
        int maxW = Mathf.Max(cur.width, 1280), maxH = Mathf.Max(cur.height, 720);
        foreach (Vector2Int s in new[] { new Vector2Int(1280, 720), new Vector2Int(1600, 900), new Vector2Int(1920, 1080), new Vector2Int(2560, 1440) })
        {
            if (s.x <= maxW && s.y <= maxH) map[(long)s.x * 100000 + s.y] = s;
        }
        resValues = new Vector2Int[map.Count];
        resLabels = new string[map.Count];
        int n = 0;
        foreach (var kv in map)
        {
            resValues[n] = kv.Value;
            resLabels[n] = kv.Value.x + " x " + kv.Value.y;
            n++;
        }
    }

    // ------------------------------------------------------------------ gameplay

    public static int Difficulty { get { Load(); return difficulty; } }
    public static void SetDifficulty(int i) { Load(); difficulty = Mathf.Clamp(i, 0, Difficulties.Length - 1); PlayerPrefs.SetInt(KDifficulty, difficulty); Changed?.Invoke(); }

    public static int ShakeLevel { get { Load(); return shake; } }
    public static void SetShakeLevel(int i) { Load(); shake = Mathf.Clamp(i, 0, ShakeLevels.Length - 1); PlayerPrefs.SetInt(KShake, shake); Changed?.Invoke(); }

    public static bool HitStop { get { Load(); return hitStop; } }
    public static void SetHitStop(bool on) { Load(); hitStop = on; PlayerPrefs.SetInt(KHitStop, on ? 1 : 0); Changed?.Invoke(); }

    public static int FlashLevel { get { Load(); return flash; } }
    public static void SetFlashLevel(int i) { Load(); flash = Mathf.Clamp(i, 0, FlashLevels.Length - 1); PlayerPrefs.SetInt(KFlash, flash); Changed?.Invoke(); }

    // read by the game ------------------------------------------------------

    // PlayerController.TakeDamage scales every hit by this (Easy 0.5, Normal 1, Hard 1.5).
    public static float DamageTakenMultiplier { get { Load(); return DifficultyDamage[difficulty]; } }

    // CameraFollow.Shake scales the shake strength by this (0 = no shake).
    public static float ShakeScale { get { Load(); return ShakeScales[shake]; } }

    // GameHUD scales the damage / low-health screen flash by this.
    public static float FlashScale { get { Load(); return FlashScales[flash]; } }

    // ------------------------------------------------------------------ reset / save

    public static void ResetToDefaults()
    {
        Load();
        foreach (string key in new[] { KMaster, KMusic, KEffects, KDisplay, KResW, KResH, KVSync, KFrameCap, KQuality, KShowFps, KDifficulty, KShake, KHitStop, KFlash })
        {
            PlayerPrefs.DeleteKey(key);
        }

        master = music = effects = 1f;
        displayMode = defDisplay;
        resW = resH = 0;
        displaySaved = false;
        vsync = defVsync;
        frameCap = FrameCaps.Length - 1;
        quality = defQuality;
        showFps = false;
        difficulty = 1;
        shake = 2;
        hitStop = true;
        flash = 0;

        ApplyQuality();
        ApplyFrameRate();
        ApplyAudio();
        Screen.fullScreenMode = displayMode == 0 ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed;
        EnsureFpsCounter();
        PlayerPrefs.Save();
        Changed?.Invoke();
    }

    public static void Save()
    {
        PlayerPrefs.Save();
    }
}

using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Slow, steady scene change. The picture and the sound ease to black, the next scene loads in the background while the
/// screen is dark, then picture and sound ease back in. The fade lives on its own object that survives the scene change,
/// so the new scene needs nothing added to it.
///
///   SceneTransition.Go("RadamesArena");
/// </summary>
public class SceneTransition : MonoBehaviour
{
    private static SceneTransition instance;

    private Image veil;
    private bool busy;

    public static bool IsBusy => instance != null && instance.busy;

    public static void Go(string sceneName, float fadeOut = 1.8f, float fadeIn = 2.2f)
    {
        Ensure();
        if (instance.busy)
        {
            return;
        }
        instance.StartCoroutine(instance.Run(sceneName, fadeOut, fadeIn));
    }

    private static void Ensure()
    {
        if (instance != null)
        {
            return;
        }

        GameObject host = new GameObject("SceneTransition");
        DontDestroyOnLoad(host);
        instance = host.AddComponent<SceneTransition>();
        instance.BuildVeil();
    }

    private void BuildVeil()
    {
        Canvas canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 32000; // above every HUD and menu

        GameObject imageObject = new GameObject("Veil");
        imageObject.transform.SetParent(transform, false);
        veil = imageObject.AddComponent<Image>();
        veil.color = new Color(0f, 0f, 0f, 0f);
        veil.raycastTarget = false;

        RectTransform rect = veil.rectTransform;
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }

    private IEnumerator Run(string sceneName, float fadeOut, float fadeIn)
    {
        busy = true;
        float volume = AudioListener.volume;

        AsyncOperation load = SceneManager.LoadSceneAsync(sceneName);
        if (load == null)
        {
            Debug.LogError("SceneTransition: scene '" + sceneName + "' can't be loaded. Is it in File > Build Settings?");
            busy = false;
            yield break;
        }
        load.allowSceneActivation = false;

        // Fade out: picture and sound together.
        for (float t = 0f; t < fadeOut; t += Time.unscaledDeltaTime)
        {
            float k = Ease(t / fadeOut);
            SetVeil(k);
            AudioListener.volume = volume * (1f - k);
            yield return null;
        }
        SetVeil(1f);
        AudioListener.volume = 0f;

        // Unity holds a background load at 90% until it is allowed to switch.
        while (load.progress < 0.9f)
        {
            yield return null;
        }
        load.allowSceneActivation = true;
        while (!load.isDone)
        {
            yield return null;
        }
        yield return null; // let the new scene's Start methods run behind the black

        // GameSettings re-applies the saved volume when a scene loads, so take the sound back down first.
        AudioListener.volume = 0f;

        for (float t = 0f; t < fadeIn; t += Time.unscaledDeltaTime)
        {
            float k = Ease(t / fadeIn);
            SetVeil(1f - k);
            AudioListener.volume = volume * k;
            yield return null;
        }
        SetVeil(0f);
        AudioListener.volume = volume;
        busy = false;
    }

    private void SetVeil(float alpha)
    {
        veil.color = new Color(0f, 0f, 0f, Mathf.Clamp01(alpha));
    }

    // Smootherstep: eases in and out with no visible start or stop.
    private static float Ease(float t)
    {
        t = Mathf.Clamp01(t);
        return t * t * t * (t * (t * 6f - 15f) + 10f);
    }
}

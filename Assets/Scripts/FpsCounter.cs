using UnityEngine;

// Tiny on-screen frame-rate readout (Settings > Video > Show FPS). Created and toggled by GameSettings; it survives scene loads.
public class FpsCounter : MonoBehaviour
{
    private float accum, shown;
    private int frames;
    private GUIStyle style;

    private void Update()
    {
        accum += Time.unscaledDeltaTime;
        frames++;
        if (accum >= 0.5f)
        {
            shown = frames / accum;
            frames = 0;
            accum = 0f;
        }
    }

    private void OnGUI()
    {
        if (style == null)
        {
            style = new GUIStyle(GUI.skin.label) { font = MenuUi.BodyFont, alignment = TextAnchor.UpperRight, fontStyle = FontStyle.Normal };
        }
        style.fontSize = Mathf.Max(14, Mathf.RoundToInt(Screen.height * 0.022f));

        string text = Mathf.RoundToInt(shown) + " FPS";
        var r = new Rect(Screen.width - 230f, 8f, 220f, 40f);
        style.normal.textColor = new Color(0f, 0f, 0f, 0.85f);
        GUI.Label(new Rect(r.x + 1.5f, r.y + 1.5f, r.width, r.height), text, style);
        style.normal.textColor = new Color(0.93f, 0.88f, 0.76f, 1f);
        GUI.Label(r, text, style);
    }
}

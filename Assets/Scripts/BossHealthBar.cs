using UnityEngine;
using UnityEngine.SceneManagement;

// The boss health bar and name, drawn bottom-centre of the screen for as long as a boss fight is on.
// Built in code and started by itself (no scene setup), like GameHUD. It watches Radames and Eviterno:
//   - appears when the boss's fight begins (after his intro), shows his name in the Blasphemous title font
//   - the red bar glides down as he is hurt, with a white chip on the part just lost that waits a moment and then wipes away
//   - a small notch marks where phase two starts; Eviterno's name changes with his phase
//   - after the kill the empty bar lingers a moment, then fades out
// It hides while the game is paused or a cutscene is playing.
public class BossHealthBar : MonoBehaviour
{
    private const float DeathHold = 1.4f;

    private static readonly Color Gold = new Color(0.62f, 0.45f, 0.28f, 1f);
    private static readonly Color GoldBright = new Color(0.9f, 0.78f, 0.45f, 1f);
    private static readonly Color FrameDark = new Color(0.12f, 0.07f, 0.05f, 1f);
    private static readonly Color Back = new Color(0.05f, 0.02f, 0.02f, 0.95f);
    private static readonly Color Fill = new Color(0.72f, 0.08f, 0.08f, 1f);
    private static readonly Color Chip = new Color(1f, 1f, 1f, 0.95f);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        Ensure();
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        Ensure();
    }

    private static void Ensure()
    {
        if (FindFirstObjectByType<BossHealthBar>() != null) return;
        GameObject host = new GameObject("BossHealthBar");
        host.AddComponent<BossHealthBar>();
        DontDestroyOnLoad(host);
    }

    private RadamesBoss radames;
    private EviternoBoss eviterno;
    private float pollTimer;
    private float alpha, deadTimer;

    // what the bar shows right now
    private string bossName = "";
    private float maxHealth = 1f;
    private float phaseMark;          // 0..1 where phase two starts (0 = no notch)
    private float shown = -1f, shownVelocity;
    private float chip, chipVelocity, chipHoldUntil, lastHealth = -1f;

    private GUIStyle nameStyle;

    // ----------------------------------------------------------------- update

    private void Update()
    {
        float dt = Time.unscaledDeltaTime;
        pollTimer -= dt;
        if (pollTimer <= 0f)
        {
            pollTimer = 0.2f;
            Poll();
        }

        bool bound = radames != null || eviterno != null;
        if (!bound)
        {
            alpha = Mathf.MoveTowards(alpha, 0f, dt * 2f);
            shown = -1f;
            return;
        }

        float hp;
        bool dead, fighting;
        if (radames != null)
        {
            bossName = radames.bossName;
            maxHealth = Mathf.Max(1, radames.maxHealth);
            phaseMark = radames.Phase == 1 ? radames.phaseTwoAt : 0f;
            hp = radames.CurrentHealth;
            dead = radames.IsDead;
            fighting = radames.CurrentState == RadamesBoss.State.Fighting || radames.CurrentState == RadamesBoss.State.PhaseChange;
        }
        else
        {
            bossName = eviterno.Phase == 1 ? eviterno.phase1Name : eviterno.phase2Name;
            maxHealth = Mathf.Max(1, eviterno.maxHealth);
            phaseMark = eviterno.Phase == 1 ? eviterno.phaseTwoAt : 0f;
            hp = eviterno.CurrentHealth;
            dead = eviterno.IsDead;
            fighting = eviterno.CurrentState == EviternoBoss.State.Fighting || eviterno.CurrentState == EviternoBoss.State.PhaseChange;
        }

        deadTimer = dead ? deadTimer + dt : 0f;
        float target = (fighting || (dead && deadTimer < DeathHold)) ? 1f : 0f;
        alpha = Mathf.MoveTowards(alpha, target, dt * (target > alpha ? 2f : 1.2f));
        if (target <= 0f && alpha <= 0f)
        {
            radames = null;
            eviterno = null;
            shown = -1f;
            return;
        }

        // The red bar glides to the real value; the white chip marks what was just lost, waits, then wipes away behind it.
        if (shown < 0f)
        {
            shown = chip = lastHealth = hp;
            shownVelocity = chipVelocity = 0f;
        }

        if (hp < lastHealth) chipHoldUntil = Time.unscaledTime + 0.3f;
        lastHealth = hp;

        shown = Mathf.SmoothDamp(shown, hp, ref shownVelocity, 0.12f, Mathf.Infinity, dt);
        if (Mathf.Abs(shown - hp) < 0.01f) shown = hp;

        if (hp <= 0f)
        {
            chip = shown;   // nothing left to wait for: the chip follows the red bar straight down
            chipVelocity = 0f;
        }
        else if (chip > shown)
        {
            if (Time.unscaledTime >= chipHoldUntil)
            {
                chip = Mathf.SmoothDamp(chip, shown, ref chipVelocity, 0.2f, Mathf.Infinity, dt);
                if (chip - shown < 0.01f) chip = shown;
            }
        }
        else
        {
            chip = shown;
            chipVelocity = 0f;
        }
    }

    // Picks the boss whose fight is on. A boss we are already showing is kept (so a dead one can linger and fade).
    private void Poll()
    {
        foreach (RadamesBoss r in FindObjectsByType<RadamesBoss>(FindObjectsSortMode.None))
        {
            if (r.CurrentState != RadamesBoss.State.Fighting && r.CurrentState != RadamesBoss.State.PhaseChange) continue;
            if (r != radames) Bind(r, null);
            return;
        }

        foreach (EviternoBoss e in FindObjectsByType<EviternoBoss>(FindObjectsSortMode.None))
        {
            if (e.CurrentState != EviternoBoss.State.Fighting && e.CurrentState != EviternoBoss.State.PhaseChange) continue;
            if (e != eviterno) Bind(null, e);
            return;
        }
    }

    private void Bind(RadamesBoss r, EviternoBoss e)
    {
        radames = r;
        eviterno = e;
        shown = -1f;   // start the bar full of whatever he has now
        deadTimer = 0f;
    }

    // -------------------------------------------------------------------- draw

    private void OnGUI()
    {
        if (Event.current.type != EventType.Repaint) return;
        if (alpha <= 0.01f || shown < 0f || (radames == null && eviterno == null)) return;
        if (PauseMenu.BlocksGameplayInput || CutsceneDirector.IsPlaying) return;

        float W = Screen.width, H = Screen.height, s = H / 1080f;
        float barW = Mathf.Clamp(W * 0.42f, 360f, 1000f);
        float barH = Mathf.Max(12f, 22f * s);
        float pad = Mathf.Max(2f, 3f * s);
        float x = (W - barW) * 0.5f;
        float y = H * 0.855f;   // above the letterbox of the cutscenes, clear of the controls hint on the left

        Color prev = GUI.color;

        // frame: gold edge, dark inner line, black well
        Rect outer = new Rect(x - pad * 2f, y - pad * 2f, barW + pad * 4f, barH + pad * 4f);
        Box(outer, Gold);
        Box(new Rect(outer.x + pad * 0.7f, outer.y + pad * 0.7f, outer.width - pad * 1.4f, outer.height - pad * 1.4f), FrameDark);
        Box(new Rect(x, y, barW, barH), Back);

        // the white chip on what was just lost, then the red bar on top of it
        float chipFrac = Mathf.Clamp01(chip / maxHealth);
        float fillFrac = Mathf.Clamp01(shown / maxHealth);
        if (chipFrac > fillFrac) Box(new Rect(x, y, barW * chipFrac, barH), Chip);
        if (fillFrac > 0f)
        {
            Box(new Rect(x, y, barW * fillFrac, barH), Fill);
            Box(new Rect(x, y, barW * fillFrac, barH * 0.35f), new Color(1f, 0.45f, 0.4f, 0.22f));   // a soft highlight along the top
        }

        // phase-two notch
        if (phaseMark > 0.01f)
        {
            Box(new Rect(x + barW * phaseMark - pad * 0.4f, y, pad * 0.8f, barH), new Color(0f, 0f, 0f, 0.8f));
        }

        // little gold wings either side of the frame
        float wing = 46f * s, wingH = Mathf.Max(2f, 2f * s);
        Box(new Rect(outer.x - wing - pad, y + barH * 0.5f - wingH * 0.5f, wing, wingH), Gold);
        Box(new Rect(outer.xMax + pad, y + barH * 0.5f - wingH * 0.5f, wing, wingH), Gold);

        // the name, in the title font, gold over a soft shadow
        int size = Mathf.Max(14, Mathf.RoundToInt(H * 0.027f));
        if (nameStyle == null)
        {
            nameStyle = new GUIStyle { font = MenuUi.TitleFont, fontStyle = FontStyle.Normal, alignment = TextAnchor.MiddleCenter };
        }
        nameStyle.fontSize = size;
        Rect label = new Rect(x - 120f * s, outer.y - size * 1.6f - pad, barW + 240f * s, size * 1.6f);
        GUI.color = new Color(1f, 1f, 1f, alpha);
        nameStyle.normal.textColor = new Color(0f, 0f, 0f, 0.85f);
        GUI.Label(new Rect(label.x + 2f * s, label.y + 2f * s, label.width, label.height), bossName.ToUpperInvariant(), nameStyle);
        nameStyle.normal.textColor = GoldBright;
        GUI.Label(label, bossName.ToUpperInvariant(), nameStyle);

        GUI.color = prev;
    }

    private void Box(Rect r, Color c)
    {
        GUI.color = new Color(c.r, c.g, c.b, c.a * alpha);
        GUI.DrawTexture(r, Texture2D.whiteTexture);
    }
}

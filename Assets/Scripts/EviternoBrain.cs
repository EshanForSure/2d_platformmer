using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Eviterno's adaptive brain. It does not guess the player's habits and bet on them; it learns which of his attacks
/// actually land, using the Python process (Assets/PythonBrain/eviterno_server.py):
///  1. BANDIT   - a Thompson-sampling bandit per situation (distance x grounded x dash ready) picks the attack.
///  2. HEDGE    - six predictors of "what will the player do in the next 0.7 s" are weighted by exp(-eta*loss), so the
///                blend can never be much worse than guessing (shown in the overlay with its guaranteed bound).
///  3. AIM      - bolts, pillars and bombs go where the player's measured speed puts him (position + velocity * delay).
/// Everything is visible in the overlay (F8). F7 resets what it has learned, [ and ] change ruthlessness,
/// F6 flips Python on/off so the hit rates can be compared live. If Python is not reachable Eviterno falls back to his
/// designer weights and his own aim, exactly as before.
/// </summary>
[DisallowMultipleComponent]
public class EviternoBrain : MonoBehaviour
{
    [Header("Behaviour")]
    public bool adaptive = true;
    [Tooltip("0 = ignore the bandit (designer weights only). 1 = always take the attack the bandit expects to land.")]
    [Range(0f, 1f)] public float ruthlessness = 0.85f;

    [Header("Runtime overlay")]
    public bool showOverlay = false;   // debug panel: off unless turned on by hand
    public Key toggleOverlayKey = Key.F8;
    public Key resetModelKey = Key.F7;
    public Key lessRuthlessKey = Key.LeftBracket;
    public Key moreRuthlessKey = Key.RightBracket;

    private const float TICK = 0.25f;
    private const int NA = 13, K = 8;

    private static readonly string[] Cls = { "Hold", "Approach", "Retreat", "Jump", "Dash", "Teleport", "Attack", "Heal/Parry" };

    // damage of one hit, indexed by (int)EviternoBoss.Atk. The bandit maximises P(hit) * damage.
    private static readonly float[] Dmg = { 0f, 140f, 200f, 210f, 180f, 160f, 200f, 200f, 160f, 210f, 200f, 210f, 230f };

    // seconds an attack can still hurt after its animation ended (bolts, pillars, waves and flame bursts outlive it)
    private static readonly float[] Linger = { 0f, 1.4f, 2.4f, 2.8f, 0.5f, 0.8f, 0.6f, 0.6f, 2.4f, 3.2f, 0.6f, 3.4f, 0f };

    // Starting belief: chance the attack hits for each player response (Hold, Approach, Retreat, Jump, Dash, Teleport, Attack, Heal/Parry).
    private static readonly float[,] Prior =
    {
        { 0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f },
        { 0.55f, 0.45f, 0.50f, 0.35f, 0.25f, 0.20f, 0.45f, 0.75f },   // Orb volley
        { 0.60f, 0.50f, 0.55f, 0.50f, 0.35f, 0.25f, 0.55f, 0.80f },   // Big bomb
        { 0.65f, 0.50f, 0.50f, 0.45f, 0.30f, 0.25f, 0.55f, 0.80f },   // Lightning
        { 0.75f, 0.70f, 0.60f, 0.30f, 0.25f, 0.20f, 0.60f, 0.80f },   // Tele-dash
        { 0.60f, 0.35f, 0.55f, 0.30f, 0.30f, 0.20f, 0.15f, 0.70f },   // Hitable orb
        { 0.80f, 0.80f, 0.45f, 0.35f, 0.25f, 0.20f, 0.65f, 0.85f },   // Combo
        { 0.75f, 0.70f, 0.50f, 0.35f, 0.25f, 0.20f, 0.60f, 0.80f },   // Lunge
        { 0.60f, 0.50f, 0.55f, 0.25f, 0.30f, 0.20f, 0.55f, 0.75f },   // Waves
        { 0.75f, 0.55f, 0.55f, 0.50f, 0.40f, 0.30f, 0.65f, 0.85f },   // Penances
        { 0.80f, 0.80f, 0.50f, 0.40f, 0.30f, 0.25f, 0.65f, 0.85f },   // Tele-combo
        { 0.65f, 0.55f, 0.45f, 0.45f, 0.35f, 0.25f, 0.60f, 0.80f },   // Red chain
        { 0.70f, 0.60f, 0.55f, 0.50f, 0.40f, 0.30f, 0.65f, 0.80f },   // Cages
    };

    private EviternoBoss boss;
    private PlayerController player;
    private EviternoPyBridge py;
    private bool bound;
    private int tickId;
    private float tickTimer, saveTimer;
    private bool wasUtility;

    // ---- attack decisions and outcomes
    public class Decision
    {
        public int[] atk; public float[] mean, prob; public int chosen, did; public float time;
        public string src = "designer"; public PyCtx ctx;
    }
    private class Outcome { public int atk, oid; public float tStart, finalizeAt; public bool hit, ended; }
    public Decision LastDecision { get; private set; }
    public float RuthEff { get; private set; }

    private Outcome cur;
    private int curAtk;
    private float atkStart;
    private readonly List<Outcome> lingering = new List<Outcome>();

    // ---- overlay
    private GUIStyle small, title;

    private static float[] FlatPrior()
    {
        var f = new float[NA * K];
        for (int a = 0; a < NA; a++)
            for (int k = 0; k < K; k++) f[a * K + k] = Prior[a, k];
        return f;
    }

    // ------------------------------------------------------------------ setup
    private void Awake()
    {
        boss = GetComponent<EviternoBoss>();
        py = GetComponent<EviternoPyBridge>();
        if (py == null) py = gameObject.AddComponent<EviternoPyBridge>();
        py.SetModelConstants(FlatPrior(), (float[])Dmg.Clone());
        RuthEff = ruthlessness * 0.35f;
    }

    private void OnDestroy() { Unbind(); if (py != null) py.SendSave(); }
    private void OnApplicationQuit() { if (py != null) py.SendSave(); }

    public void ResetModel()
    {
        lingering.Clear();
        cur = null;
        curAtk = 0;
        LastDecision = null;
        if (py != null) py.SendReset();
        Debug.Log("[EviternoBrain] Reset: Python forgot this player.");
    }

    private void TryBind()
    {
        if (bound) return;
        if (player == null) player = UnityEngine.Object.FindAnyObjectByType<PlayerController>();
        if (player == null) return;
        player.ActionPerformed += OnAction;
        player.InputPressed += OnInput;
        bound = true;
    }

    private void Unbind()
    {
        if (bound && player != null)
        {
            player.ActionPerformed -= OnAction;
            player.InputPressed -= OnInput;
        }
        bound = false;
    }

    // ------------------------------------------------------------------ what the player does
    private void OnAction(PlayerAction a, float v)
    {
        switch (a)
        {
            case PlayerAction.Jump: Log(3); break;
            case PlayerAction.Dash: Log(4); break;
            case PlayerAction.Teleport: Log(5); break;
            case PlayerAction.Slash:
            case PlayerAction.Overhead:
            case PlayerAction.AirAttack: Log(6); break;
            case PlayerAction.Damage: OnDamage(); break;
            case PlayerAction.Death:
                if (py != null) { py.SendClear(); py.SendSave(); }
                break;
        }
    }

    private void OnInput(string button)
    {
        if (button == "parry" || button == "ignite") Log(7);
    }

    private void Log(int c)
    {
        if (py != null) py.SendEvent(c, Time.time);   // Python does the behaviour detection from this stream
    }

    // The player was hurt. Hazards of an attack that already ended (pillars, bolts) keep hitting for a while, so while the
    // next attack is still in its first moments the hit goes to the previous one; otherwise to the attack in progress.
    private void OnDamage()
    {
        if (cur != null && (Time.time - cur.tStart > 0.6f || lingering.Count == 0)) { cur.hit = true; return; }
        for (int i = lingering.Count - 1; i >= 0; i--)
        {
            if (Time.time < lingering[i].finalizeAt) { lingering[i].hit = true; return; }
        }
        if (cur != null) cur.hit = true;
    }

    // ------------------------------------------------------------------ the situation the bandit buckets on
    private PyCtx MakePyCtx()
    {
        var c = new PyCtx();
        if (player == null || boss == null) return c;
        float dx = player.transform.position.x - boss.transform.position.x;
        c.dist = Mathf.Abs(dx);
        c.dx = dx;
        c.vx = player.Velocity.x;
        c.vy = player.Velocity.y;
        c.grounded = player.IsGrounded;
        c.dashReady = player.DashReady;
        c.teleReady = player.TeleportReady;
        c.healing = player.IsHealing;
        c.hp = player.HealthFraction;
        c.phase = boss.Phase;
        return c;
    }

    // ------------------------------------------------------------------ aim
    /// <summary>Where the player is expected to be 'seconds' from now. 'fallback' is the boss's own estimate (position + velocity * delay).</summary>
    public float PredictX(float seconds, float fallback)
    {
        if (!adaptive || player == null || boss == null || py == null) return fallback;
        float px = player.transform.position.x;
        if (py.Aim(seconds, px, player.Velocity.x, boss.arenaMinX + 1f, boss.arenaMaxX - 1f, out float ax))
            return Mathf.Lerp(fallback, Mathf.Clamp(ax, boss.arenaMinX + 1f, boss.arenaMaxX - 1f), Mathf.Clamp01(ruthlessness * 1.2f));
        return fallback;
    }

    // ------------------------------------------------------------------ choosing an attack
    /// <summary>Returns the index into 'cands'. 'baseW' are the boss's designer weights (used as the fallback and as the non-ruthless part of the mix).</summary>
    public int Choose(List<EviternoBoss.Atk> cands, List<float> baseW)
    {
        int n = cands.Count;
        TryBind();
        if (!adaptive || player == null || player.IsDead || n <= 1) return WeightedPick(baseW);

        var atks = new List<int>(n);
        foreach (var a in cands) atks.Add((int)a);
        var ctx = MakePyCtx();
        var d = new Decision { atk = atks.ToArray(), time = Time.time, ctx = ctx };

        if (py != null && py.Decide(atks, baseW, ruthlessness, ctx, out var pd))
        {
            d.mean = pd.mean; d.prob = pd.prob; d.chosen = pd.pick;
            d.src = "python-" + pd.src; d.did = pd.did;
            RuthEff = pd.ruth;
        }
        else d.chosen = WeightedPick(baseW);   // Python off, F6 off or too slow: the designer's weighted dice, as before

        LastDecision = d;
        return d.chosen;
    }

    private static int WeightedPick(List<float> w)
    {
        float total = 0f;
        foreach (float x in w) total += x;
        float r = UnityEngine.Random.value * total;
        for (int i = 0; i < w.Count; i++) { r -= w[i]; if (r <= 0f) return i; }
        return w.Count - 1;
    }

    // ------------------------------------------------------------------ attack bookkeeping
    public void BeginAttack(EviternoBoss.Atk a)
    {
        if (cur != null) DropCurrent();   // left over from a coroutine that was stopped
        int ai = Mathf.Clamp((int)a, 0, NA - 1);
        cur = new Outcome { atk = ai, tStart = Time.time };
        curAtk = ai;
        atkStart = Time.time;

        // report the situation the decision was made in (not the one 0.45 s of wind-up later), so the bandit learns the right cell
        int did = 0;
        var ctx = MakePyCtx();
        var d = LastDecision;
        if (d != null && Time.time - d.time < 4f && Array.IndexOf(d.atk, ai) >= 0)
        {
            ctx = d.ctx;
            if (d.src != null && d.src.StartsWith("python")) did = d.did;
        }
        if (py != null)
        {
            cur.oid = py.NextOid();
            py.SendBegin(cur.oid, ai, did, ctx);
        }
    }

    public void EndAttack()
    {
        if (cur == null) { curAtk = 0; return; }
        cur.ended = true;
        cur.finalizeAt = Time.time + Linger[Mathf.Clamp(cur.atk, 0, Linger.Length - 1)];
        lingering.Add(cur);
        cur = null;
        curAtk = 0;
    }

    // The fight was interrupted (phase change, death, watchdog): everything in flight is destroyed, so nothing is scored.
    public void CancelAttack()
    {
        DropCurrent();
        foreach (var o in lingering) if (py != null && o.oid > 0) py.SendCancel(o.oid);
        lingering.Clear();
    }

    private void DropCurrent()
    {
        if (cur != null && py != null && cur.oid > 0) py.SendCancel(cur.oid);
        cur = null;
        curAtk = 0;
    }

    private void FinalizeOutcomes()
    {
        for (int i = lingering.Count - 1; i >= 0; i--)
        {
            var o = lingering[i];
            if (Time.time < o.finalizeAt) continue;
            if (py != null && o.oid > 0) py.SendOutcome(o.oid, o.hit);   // the bandit's reward
            lingering.RemoveAt(i);
        }
    }

    // ------------------------------------------------------------------ update
    private void Update()
    {
        if (PauseMenu.IsPaused) return;

        var kb = Keyboard.current;
        if (kb != null)
        {
            if (kb[toggleOverlayKey].wasPressedThisFrame) showOverlay = !showOverlay;
            if (kb[resetModelKey].wasPressedThisFrame) ResetModel();
            if (kb[lessRuthlessKey].wasPressedThisFrame) ruthlessness = Mathf.Max(0f, ruthlessness - 0.1f);
            if (kb[moreRuthlessKey].wasPressedThisFrame) ruthlessness = Mathf.Min(1f, ruthlessness + 0.1f);
        }

        TryBind();
        if (boss == null || player == null) return;

        bool util = player.IsHealing || player.StateName == "Parry" || player.StateName == "Ignite";
        if (util && !wasUtility) Log(7);
        wasUtility = util;

        FinalizeOutcomes();

        if (boss.CurrentState == EviternoBoss.State.Fighting && !player.IsDead && py != null)
        {
            tickTimer += Time.deltaTime;
            if (tickTimer >= TICK)
            {
                tickTimer = 0f;
                float el = curAtk == 0 ? 0f : Time.time - atkStart;
                py.SendTick(++tickId, Time.time, player.transform.position.x, boss.transform.position.x, MakePyCtx(), curAtk, el,
                            boss.arenaMinX + 1f, boss.arenaMaxX - 1f);
            }
        }

        saveTimer += Time.deltaTime;
        if (saveTimer >= 30f) { saveTimer = 0f; if (py != null) py.SendSave(); }
    }

    // ------------------------------------------------------------------ overlay
    private void OnGUI()
    {
        if (!showOverlay || boss == null) return;
        if (small == null)
        {
            small = new GUIStyle(GUI.skin.label) { font = MenuUi.BodyFont, fontSize = 12 };
            small.normal.textColor = Color.white;
            title = new GUIStyle(GUI.skin.label) { font = MenuUi.BodyFont, fontSize = 14, fontStyle = FontStyle.Normal };
            title.normal.textColor = new Color(1f, 0.82f, 0.45f);
        }

        float x0 = 10f, y0 = 10f, w = 340f;
        Panel(new Rect(x0 - 4f, y0 - 4f, w + 8f, 330f));
        GUI.Label(new Rect(x0, y0, w, 20f), "EVITERNO ADAPTIVE BRAIN", title);
        GUI.Label(new Rect(x0, y0 + 20f, w, 18f),
            "phase " + boss.Phase + "   boss hp " + boss.CurrentHealth + "/" + boss.maxHealth + "   ruthless " + (ruthlessness * 100f).ToString("0") + "%  [ ]", small);
        string who = py == null ? "-" : (py.Driving ? "Python (bandit)" : "designer weights");
        GUI.Label(new Rect(x0, y0 + 38f, w, 18f), "attacks picked by: " + who + "    [F6 switch, F7 reset]", small);

        float y = y0 + 62f;
        bool fresh = py != null && py.LiveBlend != null && Time.realtimeSinceStartup - py.LiveBlendAt < 2f;
        GUI.Label(new Rect(x0, y, w, 18f), "Predicted next 0.7s" + (curAtk != 0 ? "  (during " + EviternoPyBridge.AtkName[curAtk] + ")" : ""), title);
        y += 20f;
        if (fresh)
        {
            var p = py.LiveBlend;
            int top = 0;
            for (int k = 1; k < K; k++) if (p[k] > p[top]) top = k;
            for (int k = 0; k < K; k++)
            {
                GUI.Label(new Rect(x0, y, 84f, 16f), Cls[k], small);
                Bar(x0 + 88f, y + 3f, 190f, 10f, p[k], k == top ? new Color(1f, 0.35f, 0.3f) : new Color(0.5f, 0.7f, 1f));
                GUI.Label(new Rect(x0 + 284f, y, 50f, 16f), (p[k] * 100f).ToString("0") + "%", small);
                y += 16f;
            }
        }
        else { GUI.Label(new Rect(x0, y, w, 18f), py != null && py.Connected ? "waiting for the fight to start..." : "Python offline", small); y += 18f; }

        y += 6f;
        var d = LastDecision;
        GUI.Label(new Rect(x0, y, w, 18f), "Last decision: chance to land / picked" + (d != null ? "  [" + d.src + "]" : ""), title);
        y += 20f;
        if (d != null)
        {
            for (int i = 0; i < d.atk.Length; i++)
            {
                bool chosen = i == d.chosen;
                GUI.color = chosen ? new Color(1f, 0.45f, 0.35f) : Color.white;
                GUI.Label(new Rect(x0, y, 100f, 16f), (chosen ? "> " : "  ") + EviternoPyBridge.AtkName[Mathf.Clamp(d.atk[i], 0, NA - 1)], small);
                GUI.color = Color.white;
                if (d.mean != null && d.prob != null)
                {
                    Bar(x0 + 102f, y + 3f, 110f, 10f, d.mean[i], new Color(0.9f, 0.6f, 0.2f));
                    GUI.Label(new Rect(x0 + 216f, y, 120f, 16f), (d.mean[i] * 100f).ToString("0") + "% land  " + (d.prob[i] * 100f).ToString("0") + "% pick", small);
                }
                else GUI.Label(new Rect(x0 + 102f, y, 230f, 16f), "(designer dice, no estimate)", small);
                y += 16f;
            }
        }
        else { GUI.Label(new Rect(x0, y, w, 18f), "-", small); y += 18f; }

        // the Python panel (Hedge weights, bandit posteriors, A/B hit rates, per-attack hit rates, aim) sits to the right
        if (py != null) py.DrawOverlay(x0 + w + 16f, y0, small, title);

        DrawAimMarker();
    }

    private void DrawAimMarker()
    {
        if (player == null || Camera.main == null) return;
        if (py != null && py.DrawAimMarkers(small, player.transform.position.y)) return;
        // Python is not aiming: show the boss's own estimate
        float vx = player.Velocity.x;
        float px = Mathf.Clamp(player.transform.position.x + vx, boss.arenaMinX + 1f, boss.arenaMaxX - 1f);
        Vector3 s = Camera.main.WorldToScreenPoint(new Vector3(px, player.transform.position.y + 1f, 0f));
        if (s.z < 0f) return;
        float sx = s.x, sy = Screen.height - s.y;
        GUI.color = new Color(1f, 0.25f, 0.2f, 0.9f);
        const float r = 18f, t = 2f;
        GUI.DrawTexture(new Rect(sx - r, sy - r, 2f * r, t), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(sx - r, sy + r - t, 2f * r, t), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(sx - r, sy - r, t, 2f * r), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(sx + r - t, sy - r, t, 2f * r), Texture2D.whiteTexture);
        GUI.color = Color.white;
        GUI.Label(new Rect(sx - 40f, sy - r - 18f, 120f, 16f), "aim +1s", small);
    }

    private static void Panel(Rect r)
    {
        GUI.color = new Color(0f, 0f, 0f, 0.72f);
        GUI.DrawTexture(r, Texture2D.whiteTexture);
        GUI.color = Color.white;
    }

    private static void Bar(float x, float y, float w, float h, float frac, Color c)
    {
        GUI.color = new Color(0f, 0f, 0f, 0.5f);
        GUI.DrawTexture(new Rect(x, y, w, h), Texture2D.whiteTexture);
        GUI.color = c;
        GUI.DrawTexture(new Rect(x, y, w * Mathf.Clamp01(frac), h), Texture2D.whiteTexture);
        GUI.color = Color.white;
    }
}

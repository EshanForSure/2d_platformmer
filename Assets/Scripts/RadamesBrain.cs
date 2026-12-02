using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;

public enum RadamesAtk { None = 0, Melee, Attack01, LowMelee, Buried, CastRocks, Charge, Melee2, PillarBurst, CastOrbs }

/// <summary>Everything the brain has learned. Static + JSON, so it survives the death/respawn reload and later sessions.</summary>
[Serializable]
public class BrainModel
{
    public int dim;
    public OnlineMLP mlp;
    public NGramPredictor ng;
    public OnlineLogit[] outcome;
    public float[] atkN, atkHit, classFreq;
    public int samples;
    public float lossM = 1.6f, lossN = 1.6f, acc = 0.125f, baseAcc = 0.3f;
}

/// <summary>
/// Radamés' adaptive brain.
///  1. Every 0.25 s it records what the fight looks like (67 numbers: distances, the player's state, cooldowns, health,
///     the boss attack in progress, the player's last three actions...).
///  2. 0.7 s later it learns what the player actually did (hold, approach, retreat, jump, dash, teleport, attack, heal/parry).
///     A small neural net and a habit (n-gram) model both learn from that, and an ensemble blends them by recent accuracy.
///  3. To pick an attack it asks "if I start this attack, what will the player do, and will it hit?" for every candidate,
///     and favours the attack with the best expected damage (ruthlessness controls how strongly).
///  4. It also aims pillars and rocks where the player is predicted to be, and punishes heals.
///  PY: when the Python process (Assets/PythonBrain/radames_server.py) is reachable it takes over steps 3 and 4 (Thompson-sampling
///      bandit + Hedge-weighted predictors + physics aim) and also watches/labels the player on its own. The net and n-gram
///      below keep learning and are fed to Python as two of its experts. If Python is not there, everything below runs as before.
/// Everything is visible in the overlay (F8). F7 resets what it has learned, [ and ] change ruthlessness, F6 flips Python on/off.
/// </summary>
[DisallowMultipleComponent]
public class RadamesBrain : MonoBehaviour
{
    [Header("Behaviour")]
    public bool adaptive = true;
    [Tooltip("0 = ignore the model (distance-based random like before). 1 = always take the attack the model expects to hurt most.")]
    [Range(0f, 1f)] public float ruthlessness = 0.85f;
    [Tooltip("At full ruthlessness the pause between attacks shrinks to this fraction.")]
    [Range(0.3f, 1f)] public float minRestFactor = 0.6f;
    [Tooltip("Keep what it has learned between play sessions (saved as JSON next to the telemetry files).")]
    public bool persistAcrossSessions = true;

    [Header("Runtime overlay")]
    public bool showOverlay = false;   // debug panel: it sits over the player's health HUD, so it stays off unless turned on by hand
    public Key toggleOverlayKey = Key.F8;
    public Key resetModelKey = Key.F7;
    public Key lessRuthlessKey = Key.LeftBracket;
    public Key moreRuthlessKey = Key.RightBracket;

    public const int DIM = 67, HID = 32, K = 8, NA = 10, OUTDIM = 16;
    private const float HORIZON = 0.7f, TICK = 0.25f;

    private static readonly string[] Cls = { "Hold", "Approach", "Retreat", "Jump", "Dash", "Teleport", "Attack", "Heal/Parry" };
    private static readonly string[] AtkName = { "-", "Slam", "Wide swing", "Low sweep", "Spikes", "Rocks", "Charge", "Claw", "Pillars", "Orbs" };
    private static readonly string[] StateNames = { "Idle", "Run", "Jump", "Fall", "Slash", "Overhead", "AirAttack", "Dash", "Teleport", "Damage", "Heal", "Parry", "Ignite" };
    private static readonly float[] Dmg = { 0f, 200f, 200f, 140f, 110f, 150f, 250f, 170f, 200f, 140f };

    // Starting belief: chance the attack hits for each player response (Hold, Approach, Retreat, Jump, Dash, Teleport, Attack, Heal/Parry).
    private static readonly float[,] Prior =
    {
        { 0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f },
        { 0.75f, 0.85f, 0.35f, 0.30f, 0.20f, 0.15f, 0.70f, 0.80f },   // Slam
        { 0.70f, 0.75f, 0.35f, 0.50f, 0.25f, 0.20f, 0.65f, 0.80f },   // Wide swing
        { 0.70f, 0.80f, 0.30f, 0.10f, 0.20f, 0.15f, 0.60f, 0.75f },   // Low sweep
        { 0.60f, 0.55f, 0.50f, 0.20f, 0.30f, 0.25f, 0.50f, 0.70f },   // Spikes
        { 0.65f, 0.50f, 0.45f, 0.50f, 0.40f, 0.35f, 0.55f, 0.60f },   // Rocks
        { 0.80f, 0.60f, 0.55f, 0.25f, 0.15f, 0.10f, 0.75f, 0.80f },   // Charge
        { 0.75f, 0.80f, 0.30f, 0.30f, 0.20f, 0.15f, 0.65f, 0.80f },   // Claw
        { 0.85f, 0.70f, 0.60f, 0.60f, 0.45f, 0.35f, 0.80f, 0.85f },   // Pillars
        { 0.70f, 0.40f, 0.55f, 0.35f, 0.30f, 0.25f, 0.50f, 0.70f },   // Orbs
    };

    // ---- shared, persistent learning state
    private static BrainModel shared;
    private static readonly List<Labeled> replay = new List<Labeled>();
    private class Labeled { public float[] x; public int y; }

    private BrainModel m;
    private RadamesBoss boss;
    private PlayerController player;
    private bool bound;

    // PY: link to the Python process
    private RadamesPyBridge py;
    private int tickId;

    // ---- recent player behaviour
    private struct ActEv { public float t; public int c; }
    private readonly List<ActEv> actLog = new List<ActEv>();
    private readonly int[] lastActs = { -1, -1, -1 };
    private float tJump = -99f, tDash = -99f, tAttack = -99f;
    private bool wasUtility;

    // ---- prediction stream
    private class Pend { public float[] x, pm, pn, pred; public float t, d0; public RadamesAtk atk; public string[] ctx; }
    private readonly Queue<Pend> pending = new Queue<Pend>();
    private float tickTimer;
    private float[] livePred;
    private RadamesAtk liveAtk;

    // ---- attack decisions and outcomes
    private class Outcome
    {
        public RadamesAtk atk; public float[] xOut; public float prior;
        public float tStart, tEnd, finalizeAt; public bool hit, done;
        public int oid;   // PY: id the Python side knows this attack by
    }
    private Outcome cur;
    private RadamesAtk curAtk;
    private float atkStart;
    private readonly List<Outcome> outcomes = new List<Outcome>();

    public class Decision
    {
        public RadamesAtk[] atk; public float[] pHit, prob; public float[][] xOut; public float[] prior;
        public float[][] dist; public int chosen; public float time; public float ruth;
        public string src = "cs";   // PY: "cs" = old C# pick, "python-thompson" / "python-base" = Python's pick
        public int did;
    }
    public Decision LastDecision { get; private set; }
    private Decision lastDecisionForOutcome;

    public float RuthEff { get; private set; }
    public bool PunishNow => adaptive && player != null && player.IsHealing && ruthlessness > 0.3f;
    public float RestFactor => adaptive ? Mathf.Lerp(1f, minRestFactor, RuthEff) : 1f;

    // ---- overlay
    private GUIStyle small, title;
    private readonly List<float> accHist = new List<float>();
    private float histTimer, saveTimer;

    // ------------------------------------------------------------------ setup
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() { shared = null; replay.Clear(); }

    private static string SaveDir
    {
        get
        {
#if UNITY_EDITOR
            return Path.Combine(Directory.GetParent(Application.dataPath).FullName, "PlayerTelemetry");
#else
            return Path.Combine(Application.persistentDataPath, "PlayerTelemetry");
#endif
        }
    }
    private static string SavePath => Path.Combine(SaveDir, "radames_player_model.json");

    private static BrainModel NewModel()
    {
        var mm = new BrainModel
        {
            dim = DIM,
            mlp = new OnlineMLP(DIM, HID, K, 1337),
            ng = new NGramPredictor { K = K },
            outcome = new OnlineLogit[NA],
            atkN = new float[NA], atkHit = new float[NA], classFreq = new float[K]
        };
        for (int i = 0; i < NA; i++) mm.outcome[i] = new OnlineLogit(OUTDIM);
        for (int k = 0; k < K; k++) mm.classFreq[k] = 1f / K;
        return mm;
    }

    // PY: the hit-belief table in the flat form Python wants (single source of truth stays here)
    private static float[] FlatPrior()
    {
        var f = new float[NA * K];
        for (int a = 0; a < NA; a++)
            for (int k = 0; k < K; k++) f[a * K + k] = Prior[a, k];
        return f;
    }

    private void Awake()
    {
        boss = GetComponent<RadamesBoss>();
        // PY: the bridge to the Python process (added automatically, like the brain itself)
        py = GetComponent<RadamesPyBridge>();
        if (py == null) py = gameObject.AddComponent<RadamesPyBridge>();
        py.SetModelConstants(FlatPrior(), (float[])Dmg.Clone());
        if (shared == null)
        {
            if (persistAcrossSessions && TryLoad(out var loaded)) shared = loaded;
            else shared = NewModel();
        }
        m = shared;
        RuthEff = ruthlessness * 0.35f;
    }

    private static bool TryLoad(out BrainModel loaded)
    {
        loaded = null;
        try
        {
            if (!File.Exists(SavePath)) return false;
            var mm = JsonUtility.FromJson<BrainModel>(File.ReadAllText(SavePath));
            if (mm == null || mm.dim != DIM || mm.mlp == null || mm.mlp.nIn != DIM || mm.mlp.nHid != HID || mm.mlp.nOut != K
                || mm.outcome == null || mm.outcome.Length != NA || mm.classFreq == null || mm.classFreq.Length != K
                || mm.atkN == null || mm.atkN.Length != NA || mm.atkHit == null || mm.atkHit.Length != NA) return false;
            foreach (var o in mm.outcome) if (o == null || o.w == null || o.w.Length != OUTDIM) return false;
            if (mm.ng == null) mm.ng = new NGramPredictor { K = K };
            loaded = mm;
            return true;
        }
        catch (Exception) { return false; }
    }

    public void SaveModel()
    {
        if (!persistAcrossSessions || m == null) return;
        try
        {
            Directory.CreateDirectory(SaveDir);
            File.WriteAllText(SavePath, JsonUtility.ToJson(m));
        }
        catch (Exception e) { Debug.LogWarning("[RadamesBrain] Could not save model: " + e.Message); }
        if (py != null) py.SendSave();   // PY
    }

    public void ResetModel()
    {
        shared = NewModel();
        m = shared;
        replay.Clear();
        pending.Clear();
        outcomes.Clear();
        accHist.Clear();
        livePred = null;
        try { if (File.Exists(SavePath)) File.Delete(SavePath); } catch (Exception) { }
        if (py != null) py.SendReset();   // PY: Python forgets the player too
        Debug.Log("[RadamesBrain] Model reset: it knows nothing about this player now.");
    }

    private void OnDestroy() { Unbind(); SaveModel(); }
    private void OnApplicationQuit() { SaveModel(); }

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
                pending.Clear();
                if (py != null) py.SendClear();   // PY
                SaveModel();
                break;
        }
    }

    private void OnInput(string button)
    {
        if (button == "parry" || button == "ignite") Log(7);
    }

    private void Log(int c)
    {
        float now = Time.time;
        actLog.Add(new ActEv { t = now, c = c });
        if (actLog.Count > 80) actLog.RemoveRange(0, actLog.Count - 80);
        lastActs[2] = lastActs[1]; lastActs[1] = lastActs[0]; lastActs[0] = c;
        if (c == 3) tJump = now;
        else if (c == 4) tDash = now;
        else if (c == 6) tAttack = now;
        if (py != null) py.SendEvent(c, now);   // PY: Python does its own behaviour detection from this stream
    }

    private void OnDamage()
    {
        if (cur != null) { cur.hit = true; return; }
        for (int i = outcomes.Count - 1; i >= 0; i--)
            if (!outcomes[i].done) { outcomes[i].hit = true; return; }
    }

    // ------------------------------------------------------------------ features
    private float[] BuildContext(RadamesAtk atk, float elapsed)
    {
        var b = new float[DIM];
        int i = 0;
        Vector3 pp = player.transform.position, bp = boss.transform.position;
        float dx = pp.x - bp.x;
        float face = boss.FacingRight ? 1f : -1f;
        Vector2 v = player.Velocity;
        float towardBoss = dx > 0f ? -1f : 1f;

        b[i++] = Mathf.Clamp(dx * face / 12f, -1f, 1f);
        b[i++] = Mathf.Clamp01(Mathf.Abs(dx) / 12f);
        b[i++] = Mathf.Clamp(v.x * towardBoss / 8f, -1.5f, 1.5f);
        b[i++] = Mathf.Clamp(v.y / 15f, -1.5f, 1.5f);
        b[i++] = player.IsGrounded ? 1f : 0f;
        string sn = player.StateName;
        for (int s = 0; s < StateNames.Length; s++) b[i++] = sn == StateNames[s] ? 1f : 0f;
        b[i++] = player.DashReady ? 1f : 0f;
        b[i++] = player.TeleportReady ? 1f : 0f;
        b[i++] = player.ParryReady ? 1f : 0f;
        b[i++] = Mathf.Clamp01(player.HealCharges / 3f);
        b[i++] = player.HealthFraction;
        b[i++] = boss.CurrentHealth / (float)Mathf.Max(1, boss.maxHealth);
        b[i++] = boss.Phase == 2 ? 1f : 0f;
        b[i++] = player.IsInvulnerable ? 1f : 0f;
        float span = Mathf.Max(1f, boss.arenaMaxX - boss.arenaMinX);
        b[i++] = Mathf.Clamp01((pp.x - boss.arenaMinX) / span);
        b[i++] = Mathf.Clamp01(Mathf.Min(pp.x - boss.arenaMinX, boss.arenaMaxX - pp.x) / 12f);
        for (int a = 0; a < NA; a++) b[i++] = (int)atk == a ? 1f : 0f;
        b[i++] = Mathf.Clamp01(elapsed / 2f);
        for (int h = 0; h < 3; h++)
            for (int k = 0; k < K; k++) b[i++] = lastActs[h] == k ? 1f : 0f;
        float now = Time.time;
        b[i++] = Mathf.Clamp01((now - tJump) / 4f);
        b[i++] = Mathf.Clamp01((now - tDash) / 4f);
        b[i++] = Mathf.Clamp01((now - tAttack) / 4f);
        b[i++] = player.FacingDirection * dx < 0f ? 1f : 0f;
        return b;
    }

    private float[] OutFeatures(float[] dist)
    {
        var o = new float[OUTDIM];
        for (int k = 0; k < K; k++) o[k] = dist[k];
        Vector3 pp = player.transform.position, bp = boss.transform.position;
        float dx = pp.x - bp.x;
        o[8] = Mathf.Clamp01(Mathf.Abs(dx) / 12f);
        o[9] = dx * (boss.FacingRight ? 1f : -1f) > 0f ? 1f : 0f;
        o[10] = player.IsGrounded ? 1f : 0f;
        o[11] = player.DashReady ? 1f : 0f;
        o[12] = player.TeleportReady ? 1f : 0f;
        o[13] = Mathf.Clamp(player.Velocity.y / 15f, -1f, 1f);
        o[14] = Mathf.Clamp01(Mathf.Min(pp.x - boss.arenaMinX, boss.arenaMaxX - pp.x) / 12f);
        o[15] = boss.CurrentHealth / (float)Mathf.Max(1, boss.maxHealth);
        return o;
    }

    private string[] Ctx(RadamesAtk atk)
    {
        string c0 = "a" + (int)atk;
        string c1 = c0 + "|" + lastActs[0];
        return new[] { c0, c1, c1 + "|" + lastActs[1] };
    }

    // PY: the situation the Python bandit buckets on (distance, grounded, dash ready) plus a few extras
    private PyCtx MakePyCtx()
    {
        var c = new PyCtx();
        if (player == null || boss == null) return c;
        float dx = player.transform.position.x - boss.transform.position.x;
        c.dist = Mathf.Abs(dx);
        c.dx = dx * (boss.FacingRight ? 1f : -1f);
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

    // ------------------------------------------------------------------ prediction
    private float[] PredictParts(float[] x, RadamesAtk atk, out float[] pm, out float[] pn)
    {
        pm = m.mlp.Predict(x);
        pn = m.ng.Predict(Ctx(atk));
        float wm = Mathf.Exp(-3f * m.lossM), wn = Mathf.Exp(-3f * m.lossN);
        float s = wm + wn, tot = 0f;
        var p = new float[K];
        for (int k = 0; k < K; k++)
        {
            p[k] = Mathf.Max(0.005f, (wm * pm[k] + wn * pn[k]) / s);
            tot += p[k];
        }
        for (int k = 0; k < K; k++) p[k] /= tot;
        return p;
    }

    private float[] PredictDist(float[] x, RadamesAtk atk)
    {
        return PredictParts(x, atk, out _, out _);
    }

    /// <summary>Where the player is expected to be 'seconds' from now. Used to aim pillars and rocks.</summary>
    public float PredictX(float seconds)
    {
        float px = player != null ? player.transform.position.x : transform.position.x;
        if (!adaptive || player == null) return px;

        // PY: physics aim from Python (position + velocity * delay, clamped to the arena). Works from the first second.
        if (py != null && py.Aim(seconds, px, player.Velocity.x, boss.arenaMinX + 1f, boss.arenaMaxX - 1f, out float ax))
            return Mathf.Lerp(px, ax, Mathf.Clamp01(ruthlessness * 1.2f));

        if (livePred == null || m.samples < 20) return px;

        float h = Mathf.Min(1f, seconds);
        float toBoss = Mathf.Sign(boss.transform.position.x - px);
        float face = player.FacingDirection;
        var disp = new float[K];
        disp[1] = toBoss * 5f * h;
        disp[2] = -toBoss * 5f * h;
        disp[4] = seconds > 0.25f ? face * 3.5f : 0f;
        disp[5] = seconds > 0.4f ? face * 6f : 0f;

        int best = 0;
        float e = 0f;
        for (int k = 0; k < K; k++) { e += livePred[k] * disp[k]; if (livePred[k] > livePred[best]) best = k; }
        float target = livePred[best] > 0.45f ? disp[best] : 0.5f * e;
        float x = px + target * Mathf.Clamp01(RuthEff * 1.2f);
        return Mathf.Clamp(x, boss.arenaMinX + 1f, boss.arenaMaxX - 1f);
    }

    // ------------------------------------------------------------------ choosing an attack
    public int Choose(List<RadamesAtk> cands, List<float> baseW)
    {
        int n = cands.Count;
        TryBind();
        if (!adaptive || player == null || player.IsDead || n <= 1) return WeightedPick(baseW);

        float trust = 1f - Mathf.Exp(-m.samples / 80f);
        RuthEff = ruthlessness * (0.35f + 0.65f * trust);

        var d = new Decision
        {
            atk = cands.ToArray(), pHit = new float[n], prob = new float[n], xOut = new float[n][],
            prior = new float[n], dist = new float[n][], time = Time.time, ruth = RuthEff
        };
        var score = new float[n];
        var pmList = new List<float[]>(n);   // PY: the net's and the n-gram's own predictions go to Python as experts
        var pnList = new List<float[]>(n);
        float maxS = -1e9f;

        for (int i = 0; i < n; i++)
        {
            RadamesAtk a = cands[i];
            var x = BuildContext(a, 0.3f);
            var dist = PredictParts(x, a, out var pm, out var pn);
            pmList.Add(pm);
            pnList.Add(pn);
            float prior = 0f;
            for (int k = 0; k < K; k++) prior += dist[k] * Prior[(int)a, k];
            if (player.IsHealing) prior = Mathf.Lerp(prior, 0.92f, 0.7f);   // a heal leaves him standing still
            var xo = OutFeatures(dist);
            float p = m.outcome[(int)a].Predict(xo, Logit(prior));
            float bonus = 0.10f / Mathf.Sqrt(1f + m.atkN[(int)a]) * (1f - trust);
            float util = Mathf.Clamp01(p + bonus) * Dmg[(int)a] / 250f;

            d.dist[i] = dist; d.xOut[i] = xo; d.prior[i] = prior; d.pHit[i] = p;
            score[i] = Mathf.Log(Mathf.Max(baseW[i], 1e-4f)) * (1f - 0.6f * RuthEff) + RuthEff * 7f * util;
            if (score[i] > maxS) maxS = score[i];
        }

        float sum = 0f;
        for (int i = 0; i < n; i++) { d.prob[i] = Mathf.Exp(score[i] - maxS); sum += d.prob[i]; }
        for (int i = 0; i < n; i++) d.prob[i] /= sum;

        float r = UnityEngine.Random.value;
        int pick = n - 1;
        for (int i = 0; i < n; i++) { r -= d.prob[i]; if (r <= 0f) { pick = i; break; } }
        d.chosen = pick;

        // PY: Python's Thompson bandit overrides the pick when it is reachable and A/B says it is in charge
        if (py != null && py.Decide(cands, baseW, pmList, pnList, ruthlessness, MakePyCtx(), out var pd))
        {
            for (int i = 0; i < n; i++) { d.pHit[i] = pd.mean[i]; d.prob[i] = pd.prob[i]; }
            d.chosen = pd.pick;
            d.src = "python-" + pd.src;
            d.did = pd.did;
            d.ruth = pd.ruth;
            RuthEff = pd.ruth;
        }

        LastDecision = d;
        lastDecisionForOutcome = d;
        return d.chosen;
    }

    private static float Logit(float p)
    {
        p = Mathf.Clamp(p, 0.03f, 0.97f);
        return Mathf.Log(p / (1f - p));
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
    public void BeginAttack(RadamesAtk a)
    {
        curAtk = a;
        atkStart = Time.time;
        cur = new Outcome { atk = a, tStart = Time.time, prior = 0.5f };
        int did = 0;
        var d = lastDecisionForOutcome;
        if (d != null && Time.time - d.time < 3f)
        {
            for (int i = 0; i < d.atk.Length; i++)
                if (d.atk[i] == a)
                {
                    cur.xOut = d.xOut[i]; cur.prior = d.prior[i];
                    if (d.src != null && d.src.StartsWith("python")) did = d.did;
                    break;
                }
        }
        if (cur.xOut == null && player != null && livePred != null) cur.xOut = OutFeatures(livePred);

        // PY: tell Python an attack started, in which situation, and whether it chose it (did > 0)
        if (py != null && player != null && boss != null)
        {
            cur.oid = py.NextOid();
            py.SendBegin(cur.oid, (int)a, did, MakePyCtx());
        }
    }

    public void EndAttack()
    {
        if (cur == null) { curAtk = RadamesAtk.None; return; }
        cur.tEnd = Time.time;
        cur.finalizeAt = Time.time + 1.2f;   // lingering hazards (pillars, crystals) can still hit after the animation ends
        outcomes.Add(cur);
        cur = null;
        curAtk = RadamesAtk.None;
    }

    public void CancelAttack()
    {
        if (cur != null && py != null) py.SendCancel(cur.oid);   // PY
        cur = null;
        curAtk = RadamesAtk.None;
    }

    private void FinalizeOutcomes()
    {
        for (int i = outcomes.Count - 1; i >= 0; i--)
        {
            var o = outcomes[i];
            if (Time.time < o.finalizeAt) continue;
            o.done = true;
            if (o.xOut != null && player != null)
            {
                int a = (int)o.atk;
                m.outcome[a].Train(o.xOut, o.hit ? 1f : 0f, Logit(o.prior), 0.08f);
                m.atkN[a] += 1f;
                if (o.hit) m.atkHit[a] += 1f;
            }
            if (py != null && o.oid > 0) py.SendOutcome(o.oid, o.hit);   // PY: this is the bandit's reward
            outcomes.RemoveAt(i);
        }
    }

    // ------------------------------------------------------------------ learning stream
    private int LabelWindow(float t0, float t1, float d0)
    {
        int[] prio = { 5, 4, 3, 7, 6 };
        foreach (int c in prio)
            for (int i = 0; i < actLog.Count; i++)
                if (actLog[i].c == c && actLog[i].t > t0 && actLog[i].t <= t1) return c;
        float d1 = Mathf.Abs(player.transform.position.x - boss.transform.position.x);
        if (d1 - d0 > 0.9f) return 2;
        if (d0 - d1 > 0.9f) return 1;
        return 0;
    }

    private void Tick()
    {
        Vector3 pp = player.transform.position, bp = boss.transform.position;
        float el = curAtk == RadamesAtk.None ? 0f : Time.time - atkStart;
        var x = BuildContext(curAtk, el);
        var pred = PredictParts(x, curAtk, out var pm, out var pn);
        livePred = pred;
        liveAtk = curAtk;
        pending.Enqueue(new Pend { x = x, pm = pm, pn = pn, pred = pred, t = Time.time, d0 = Mathf.Abs(pp.x - bp.x), atk = curAtk, ctx = Ctx(curAtk) });

        // PY: snapshot for Python's behaviour detector, Hedge experts and aim
        if (py != null)
            py.SendTick(++tickId, Time.time, pp.x, bp.x, player.Velocity, (int)curAtk, el, pm, pn, boss.arenaMinX + 1f, boss.arenaMaxX - 1f);

        while (pending.Count > 0 && pending.Peek().t + HORIZON <= Time.time)
            Learn(pending.Dequeue());
    }

    private void Learn(Pend p)
    {
        int y = LabelWindow(p.t, p.t + HORIZON, p.d0);
        m.samples++;

        for (int k = 0; k < K; k++) m.classFreq[k] = m.classFreq[k] * 0.995f + (k == y ? 0.005f : 0f);

        int top = 0;
        for (int k = 1; k < K; k++) if (p.pred[k] > p.pred[top]) top = k;
        m.acc = Mathf.Lerp(m.acc, top == y ? 1f : 0f, 0.04f);
        float baseTop = 0f;
        for (int k = 0; k < K; k++) baseTop = Mathf.Max(baseTop, m.classFreq[k]);
        m.baseAcc = baseTop;
        m.lossM = Mathf.Lerp(m.lossM, -Mathf.Log(Mathf.Max(p.pm[y], 1e-3f)), 0.05f);
        m.lossN = Mathf.Lerp(m.lossN, -Mathf.Log(Mathf.Max(p.pn[y], 1e-3f)), 0.05f);

        float w = Mathf.Clamp(Mathf.Pow(1f / (Mathf.Max(0.02f, m.classFreq[y]) * K), 0.5f), 0.5f, 3f);
        m.mlp.Train(p.x, y, w, 0.015f);
        replay.Add(new Labeled { x = p.x, y = y });
        if (replay.Count > 800) replay.RemoveAt(0);
        for (int r = 0; r < 3 && replay.Count > 10; r++)
        {
            var s = replay[UnityEngine.Random.Range(0, replay.Count)];
            m.mlp.Train(s.x, s.y, 1f, 0.012f);
        }
        m.ng.Update(p.ctx, y);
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

        if (boss.CurrentState == RadamesBoss.State.Fighting && !player.IsDead)
        {
            tickTimer += Time.deltaTime;
            if (tickTimer >= TICK) { tickTimer = 0f; Tick(); }
        }

        histTimer += Time.deltaTime;
        if (histTimer >= 1f)
        {
            histTimer = 0f;
            accHist.Add(m.acc);
            if (accHist.Count > 120) accHist.RemoveAt(0);
        }

        saveTimer += Time.deltaTime;
        if (saveTimer >= 30f) { saveTimer = 0f; SaveModel(); }
    }

    // ------------------------------------------------------------------ overlay
    private void OnGUI()
    {
        if (!showOverlay || m == null || boss == null) return;
        if (small == null)
        {
            small = new GUIStyle(GUI.skin.label) { font = MenuUi.BodyFont, fontSize = 12 };
            small.normal.textColor = Color.white;
            title = new GUIStyle(GUI.skin.label) { font = MenuUi.BodyFont, fontSize = 14, fontStyle = FontStyle.Normal };
            title.normal.textColor = new Color(1f, 0.82f, 0.45f);
        }

        float x0 = 10f, y0 = 10f, w = 340f;
        Panel(new Rect(x0 - 4f, y0 - 4f, w + 8f, 392f));
        GUI.Label(new Rect(x0, y0, w, 20f), "RADAMÉS ADAPTIVE MODEL (C# net + habits)", title);
        float trust = 1f - Mathf.Exp(-m.samples / 80f);
        GUI.Label(new Rect(x0, y0 + 20f, w, 18f),
            "samples " + m.samples + "   trust " + (trust * 100f).ToString("0") + "%   ruthless " + (ruthlessness * 100f).ToString("0") + "%  [ ]", small);
        float wm = Mathf.Exp(-3f * m.lossM), wn = Mathf.Exp(-3f * m.lossN);
        GUI.Label(new Rect(x0, y0 + 38f, w, 18f),
            "accuracy " + (m.acc * 100f).ToString("0") + "%  (always-guess-top " + (m.baseAcc * 100f).ToString("0") + "%)   net " +
            (100f * wm / (wm + wn)).ToString("0") + "% / habits " + (100f * wn / (wm + wn)).ToString("0") + "%", small);

        float y = y0 + 62f;
        GUI.Label(new Rect(x0, y, w, 18f), "Predicted next 0.7s" + (liveAtk != RadamesAtk.None ? "  (during " + AtkName[(int)liveAtk] + ")" : ""), title);
        y += 20f;
        if (livePred != null)
        {
            int top = 0;
            for (int k = 1; k < K; k++) if (livePred[k] > livePred[top]) top = k;
            for (int k = 0; k < K; k++)
            {
                GUI.Label(new Rect(x0, y, 84f, 16f), Cls[k], small);
                Bar(x0 + 88f, y + 3f, 190f, 10f, livePred[k], k == top ? new Color(1f, 0.35f, 0.3f) : new Color(0.5f, 0.7f, 1f));
                GUI.Label(new Rect(x0 + 284f, y, 50f, 16f), (livePred[k] * 100f).ToString("0") + "%", small);
                y += 16f;
            }
        }
        else { GUI.Label(new Rect(x0, y, w, 18f), "waiting for the fight to start...", small); y += 18f; }

        y += 6f;
        var d = LastDecision;
        GUI.Label(new Rect(x0, y, w, 18f), "Last decision: chance to hit / chosen" + (d != null ? "  [" + d.src + "]" : ""), title);
        y += 20f;
        if (d != null)
        {
            for (int i = 0; i < d.atk.Length; i++)
            {
                bool chosen = i == d.chosen;
                GUI.color = chosen ? new Color(1f, 0.45f, 0.35f) : Color.white;
                GUI.Label(new Rect(x0, y, 90f, 16f), (chosen ? "> " : "  ") + AtkName[(int)d.atk[i]], small);
                GUI.color = Color.white;
                Bar(x0 + 92f, y + 3f, 120f, 10f, d.pHit[i], new Color(0.9f, 0.6f, 0.2f));
                GUI.Label(new Rect(x0 + 216f, y, 120f, 16f), (d.pHit[i] * 100f).ToString("0") + "% hit  " + (d.prob[i] * 100f).ToString("0") + "% pick", small);
                y += 16f;
            }
        }
        else { GUI.Label(new Rect(x0, y, w, 18f), "-", small); y += 18f; }

        // accuracy history
        float sy = y0 + 392f - 36f;
        GUI.Label(new Rect(x0, sy - 2f, 120f, 16f), "accuracy history", small);
        Bar(x0 + 110f, sy + 4f, 226f, 1f, 1f, new Color(1f, 1f, 1f, 0.25f));
        for (int i = 0; i < accHist.Count; i++)
        {
            float px = x0 + 110f + 226f * i / 120f;
            float h = Mathf.Clamp01(accHist[i]) * 26f;
            GUI.color = new Color(0.4f, 1f, 0.5f);
            GUI.DrawTexture(new Rect(px, sy + 28f - h, 2f, Mathf.Max(1f, h)), Texture2D.whiteTexture);
        }
        GUI.color = Color.white;

        // PY: the Python brain's own panel (Hedge weights, bandit posteriors, A/B hit rates, aim) sits to the right
        if (py != null) py.DrawOverlay(x0 + w + 16f, y0, small, title);

        DrawPredictedMarker();
    }

    private void DrawPredictedMarker()
    {
        if (player == null) return;
        // PY: when Python is aiming, show its spots instead (red = where it will aim, yellow = the other spots it covers)
        if (py != null && py.DrawAimMarkers(small, player.transform.position.y)) return;
        if (livePred == null || Camera.main == null) return;
        float px = PredictX(1f);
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
        GUI.Label(new Rect(sx - 40f, sy - r - 18f, 120f, 16f), "predicted +1s", small);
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

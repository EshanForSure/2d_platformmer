using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;

// ---------------------------------------------------------------- messages (JsonUtility mirrors of what radames_server.py sends)
[Serializable] public class PyHdr { public string t; }
[Serializable] public class PyDecision { public string t, src, bucket; public int did, pick; public float ruth; public float[] theta, mean, p0, prob; }
[Serializable] public class PyAim { public float x, v; public float[] spots; }
[Serializable] public class PyAimReply { public string t; public int rid; public float x, v; public float[] spots; }
[Serializable] public class PyTickReply { public string t; public int id, top, lab; public float[] blend; public PyAim aim; }
[Serializable] public class PyExpert { public string name; public float w, cum, mp; }
[Serializable] public class PyArm { public int a, pick; public float hits, misses, mean, theta; }
[Serializable] public class PyAb { public float tsH, tsN, baseH, baseN, csH, csN; }
[Serializable]
public class PyStats
{
    public string t, bucket, bestName;
    public int samples, rounds, lastLabel, bucketN, decisions, outcomes;
    public float regret, bound, blendMp, bestMp, acc;
    public PyExpert[] experts;
    public PyArm[] arms;
    public PyAb ab;
}

/// <summary>What the fight looks like at one moment (the numbers the bandit's "situation" is built from).</summary>
public struct PyCtx
{
    public float dist, dx, vx, vy, hp;
    public bool grounded, dashReady, teleReady, healing;
    public int phase;

    public void Json(StringBuilder sb)
    {
        sb.Append("{\"d\":").Append(PyJson.F(dist)).Append(",\"dx\":").Append(PyJson.F(dx))
          .Append(",\"vx\":").Append(PyJson.F(vx)).Append(",\"vy\":").Append(PyJson.F(vy))
          .Append(",\"g\":").Append(grounded ? 1 : 0).Append(",\"dr\":").Append(dashReady ? 1 : 0)
          .Append(",\"tr\":").Append(teleReady ? 1 : 0).Append(",\"heal\":").Append(healing ? 1 : 0)
          .Append(",\"hp\":").Append(PyJson.F(hp)).Append(",\"ph\":").Append(phase).Append('}');
    }
}

public static class PyJson
{
    public static string F(float v)
    {
        if (float.IsNaN(v) || float.IsInfinity(v)) v = 0f;
        return v.ToString("0.####", CultureInfo.InvariantCulture);
    }

    public static void Arr(StringBuilder sb, float[] a)
    {
        sb.Append('[');
        if (a != null)
            for (int i = 0; i < a.Length; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(F(a[i]));
            }
        sb.Append(']');
    }

    public static string Esc(string s) { return (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\""); }
}

/// <summary>
/// Link between RadamesBrain and the Python process (Assets/PythonBrain/radames_server.py), over UDP on localhost.
/// Everything Python learns (behaviour labels, Hedge weights, bandit counts) lives in that process; if it is not
/// reachable the old C# brain keeps working, so a missing Python never breaks the fight.
/// F6 flips "Python picks attacks" on and off (Python keeps watching either way), so hit rates can be compared live.
/// </summary>
[DisallowMultipleComponent]
public class RadamesPyBridge : MonoBehaviour
{
    [Header("Python brain")]
    [Tooltip("Talk to the Python process at all. Off = pure old C# brain.")]
    public bool usePython = true;
    [Tooltip("On: Python picks attacks and aims pillars/rocks. Off: the C# brain does, Python only watches and keeps its books (A/B).")]
    public bool pythonDrivesAttacks = true;
    public Key toggleDriveKey = Key.F6;
    public int port = 47821;
    [Tooltip("Start radames_server.py by itself when nothing answers on the port (needs Python 3 on the PATH).")]
    public bool autoLaunch = true;
    public string pythonCommand = "python";
    [Tooltip("Empty = Assets/PythonBrain/radames_server.py")]
    public string scriptPath = "";
    [Range(5f, 100f)] public float decideTimeoutMs = 30f;
    [Range(5f, 100f)] public float aimTimeoutMs = 20f;

    private static readonly string[] AtkName = { "-", "Slam", "Wide swing", "Low sweep", "Spikes", "Rocks", "Charge", "Claw", "Pillars", "Orbs" };
    private static readonly string[] Cls = { "Hold", "Approach", "Retreat", "Jump", "Dash", "Teleport", "Attack", "Heal/Parry" };

    public bool Connected { get { return Time.realtimeSinceStartup - lastRx < 3.5f; } }
    public bool Driving { get { return usePython && pythonDrivesAttacks && Connected && client != null; } }
    public float LatencyMs { get; private set; }
    public int FallbackCount { get; private set; }
    public int PythonDecisions { get; private set; }
    public PyStats Stats { get; private set; }
    public PyAim LiveAim { get; private set; }
    public float LiveAimAt { get; private set; }

    private static int sid, oidCounter, didCounter, ridCounter;
    private static System.Diagnostics.Process server;

    private UdpClient client;
    private float lastRx = -100f, lastHello = -100f, startReal;
    private bool launchTried;
    private float[] modelPrior, modelDmg;
    private PyDecision decReply;
    private PyAimReply aimReply;
    private readonly StringBuilder sb = new StringBuilder(1024);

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

    // ------------------------------------------------------------------ life cycle
    private void Awake()
    {
        if (sid == 0) sid = UnityEngine.Random.Range(1, int.MaxValue);
        startReal = Time.realtimeSinceStartup;
    }

    public void SetModelConstants(float[] prior, float[] dmg) { modelPrior = prior; modelDmg = dmg; }

    private void OnDestroy() { CloseSocket(); }

    private void OpenSocket()
    {
        if (client != null) return;
        try
        {
            client = new UdpClient();
            client.Connect("127.0.0.1", port);
            try { client.Client.IOControl((IOControlCode)(-1744830452), new byte[] { 0 }, null); } catch (Exception) { }   // Windows: ignore "port unreachable" resets
        }
        catch (Exception e)
        {
            Debug.LogWarning("[RadamesPy] socket: " + e.Message);
            CloseSocket();
        }
    }

    private void CloseSocket()
    {
        try { if (client != null) client.Close(); } catch (Exception) { }
        client = null;
    }

    private void Update()
    {
        if (!usePython) return;
        OpenSocket();
        if (client == null) return;

        var kb = Keyboard.current;
        if (kb != null && kb[toggleDriveKey].wasPressedThisFrame)
        {
            pythonDrivesAttacks = !pythonDrivesAttacks;
            Debug.Log("[RadamesPy] " + (pythonDrivesAttacks ? "Python picks attacks" : "old C# brain picks attacks (Python only watching)"));
        }

        float now = Time.realtimeSinceStartup;
        if (now - lastHello >= 1f) { lastHello = now; SendHello(); }
        Poll();
        if (!Connected && autoLaunch && !launchTried && now - startReal > 0.7f) Launch();
    }

    // ------------------------------------------------------------------ starting the Python process
    private void Launch()
    {
        launchTried = true;
        if (server != null && !server.HasExited) return;
        string script = string.IsNullOrEmpty(scriptPath) ? Path.Combine(Application.dataPath, "PythonBrain", "radames_server.py") : scriptPath;
        if (!File.Exists(script))
        {
            Debug.LogWarning("[RadamesPy] server script not found: " + script + " (old C# brain stays in charge)");
            return;
        }
        string args = "\"" + script + "\" --port " + port + " --state-dir \"" + SaveDir + "\" --idle-exit 120";
        foreach (string cmd in new[] { pythonCommand, "py", "python3" })
        {
            if (string.IsNullOrEmpty(cmd)) continue;
            try
            {
                var psi = new System.Diagnostics.ProcessStartInfo(cmd, args)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WorkingDirectory = Path.GetDirectoryName(script)
                };
                server = System.Diagnostics.Process.Start(psi);
                if (server != null)
                {
                    Application.quitting -= QuitServer;
                    Application.quitting += QuitServer;
                    Debug.Log("[RadamesPy] started Python brain with '" + cmd + "'");
                    return;
                }
            }
            catch (Exception) { }
        }
        Debug.LogWarning("[RadamesPy] could not start Python ('" + pythonCommand + "', 'py', 'python3' all failed). Run radames_server.py by hand, or set pythonCommand.");
    }

    private static void QuitServer()
    {
        try
        {
            if (server == null || server.HasExited) return;
            using (var u = new UdpClient())
            {
                u.Connect("127.0.0.1", 47821);
                byte[] b = Encoding.UTF8.GetBytes("{\"t\":\"quit\"}");
                u.Send(b, b.Length);
            }
        }
        catch (Exception) { }
    }

    // ------------------------------------------------------------------ transport
    private void Send(string json)
    {
        if (client == null) return;
        try
        {
            byte[] b = Encoding.UTF8.GetBytes(json);
            client.Send(b, b.Length);
        }
        catch (Exception) { }
    }

    private void Poll()
    {
        if (client == null) return;
        try
        {
            while (client.Client.Available > 0)
            {
                var ep = new IPEndPoint(IPAddress.Any, 0);
                byte[] data = client.Receive(ref ep);
                Handle(Encoding.UTF8.GetString(data));
            }
        }
        catch (SocketException) { }
        catch (ObjectDisposedException) { }
    }

    private bool WaitFor(Func<bool> done, float ms)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (true)
        {
            Poll();
            if (done()) return true;
            if (sw.Elapsed.TotalMilliseconds >= ms) return false;
            try { client.Client.Poll(300, SelectMode.SelectRead); } catch (Exception) { return false; }
        }
    }

    private void Handle(string json)
    {
        PyHdr h;
        try { h = JsonUtility.FromJson<PyHdr>(json); } catch (Exception) { return; }
        if (h == null || string.IsNullOrEmpty(h.t)) return;
        lastRx = Time.realtimeSinceStartup;
        try
        {
            switch (h.t)
            {
                case "st": Stats = JsonUtility.FromJson<PyStats>(json); break;
                case "tk":
                    var tk = JsonUtility.FromJson<PyTickReply>(json);
                    if (tk != null && tk.aim != null) { LiveAim = tk.aim; LiveAimAt = Time.realtimeSinceStartup; }
                    break;
                case "dec": decReply = JsonUtility.FromJson<PyDecision>(json); break;
                case "aim": aimReply = JsonUtility.FromJson<PyAimReply>(json); break;
            }
        }
        catch (Exception) { }
    }

    private void SendHello()
    {
        sb.Length = 0;
        sb.Append("{\"t\":\"hello\",\"sid\":").Append(sid).Append(",\"dir\":\"").Append(PyJson.Esc(SaveDir)).Append('"');
        if (modelPrior != null) { sb.Append(",\"prior\":"); PyJson.Arr(sb, modelPrior); }
        if (modelDmg != null) { sb.Append(",\"dmg\":"); PyJson.Arr(sb, modelDmg); }
        sb.Append('}');
        Send(sb.ToString());
    }

    // ------------------------------------------------------------------ one-way streams (cheap, never wait)
    private bool CanStream { get { return usePython && client != null; } }

    public int NextOid() { return ++oidCounter; }

    public void SendTick(int id, float ts, float px, float bx, Vector2 v, int atk, float el, float[] pm, float[] pn, float amin, float amax)
    {
        if (!CanStream) return;
        sb.Length = 0;
        sb.Append("{\"t\":\"tk\",\"id\":").Append(id).Append(",\"ts\":").Append(PyJson.F(ts))
          .Append(",\"px\":").Append(PyJson.F(px)).Append(",\"bx\":").Append(PyJson.F(bx))
          .Append(",\"vx\":").Append(PyJson.F(v.x)).Append(",\"vy\":").Append(PyJson.F(v.y))
          .Append(",\"atk\":").Append(atk).Append(",\"el\":").Append(PyJson.F(el))
          .Append(",\"amin\":").Append(PyJson.F(amin)).Append(",\"amax\":").Append(PyJson.F(amax)).Append(",\"pm\":");
        PyJson.Arr(sb, pm);
        sb.Append(",\"pn\":");
        PyJson.Arr(sb, pn);
        sb.Append('}');
        Send(sb.ToString());
    }

    public void SendEvent(int c, float ts)
    {
        if (!CanStream) return;
        Send("{\"t\":\"ev\",\"c\":" + c + ",\"ts\":" + PyJson.F(ts) + "}");
    }

    public void SendBegin(int oid, int atk, int did, PyCtx ctx)
    {
        if (!CanStream) return;
        sb.Length = 0;
        sb.Append("{\"t\":\"bg\",\"oid\":").Append(oid).Append(",\"a\":").Append(atk).Append(",\"did\":").Append(did).Append(",\"ctx\":");
        ctx.Json(sb);
        sb.Append('}');
        Send(sb.ToString());
    }

    public void SendOutcome(int oid, bool hit) { if (CanStream) Send("{\"t\":\"oc\",\"oid\":" + oid + ",\"hit\":" + (hit ? 1 : 0) + "}"); }
    public void SendCancel(int oid) { if (CanStream) Send("{\"t\":\"cx\",\"oid\":" + oid + "}"); }
    public void SendClear() { if (CanStream) Send("{\"t\":\"clr\"}"); }
    public void SendSave() { if (CanStream) Send("{\"t\":\"sv\"}"); }
    public void SendReset() { if (CanStream) Send("{\"t\":\"rst\"}"); }

    // ------------------------------------------------------------------ questions Python answers right away (short wait, then fall back to C#)
    public bool Decide(List<RadamesAtk> cands, List<float> baseW, List<float[]> pm, List<float[]> pn, float ruthSlider, PyCtx ctx, out PyDecision dec)
    {
        dec = null;
        if (!Driving) return false;
        int n = cands.Count;
        int did = ++didCounter;
        sb.Length = 0;
        sb.Append("{\"t\":\"dec\",\"did\":").Append(did).Append(",\"ruth\":").Append(PyJson.F(ruthSlider)).Append(",\"ctx\":");
        ctx.Json(sb);
        sb.Append(",\"c\":[");
        for (int i = 0; i < n; i++)
        {
            if (i > 0) sb.Append(',');
            sb.Append("{\"a\":").Append((int)cands[i]).Append(",\"w\":").Append(PyJson.F(baseW[i])).Append(",\"pm\":");
            PyJson.Arr(sb, pm[i]);
            sb.Append(",\"pn\":");
            PyJson.Arr(sb, pn[i]);
            sb.Append('}');
        }
        sb.Append("]}");

        decReply = null;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        Send(sb.ToString());
        bool ok = WaitFor(() => decReply != null && decReply.did == did, decideTimeoutMs);
        if (!ok) { FallbackCount++; return false; }
        LatencyMs = Mathf.Lerp(LatencyMs, (float)sw.Elapsed.TotalMilliseconds, 0.2f);
        var d = decReply;
        if (d.mean == null || d.prob == null || d.mean.Length != n || d.prob.Length != n || d.pick < 0 || d.pick >= n)
        {
            FallbackCount++;
            return false;
        }
        dec = d;
        PythonDecisions++;
        return true;
    }

    public bool Aim(float seconds, float px, float vx, float amin, float amax, out float x)
    {
        x = px;
        if (!Driving) return false;
        int rid = ++ridCounter;
        Send("{\"t\":\"aim\",\"rid\":" + rid + ",\"sec\":" + PyJson.F(seconds) + ",\"px\":" + PyJson.F(px) + ",\"vx\":" + PyJson.F(vx)
             + ",\"amin\":" + PyJson.F(amin) + ",\"amax\":" + PyJson.F(amax) + "}");
        aimReply = null;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        if (!WaitFor(() => aimReply != null && aimReply.rid == rid, aimTimeoutMs)) { FallbackCount++; return false; }
        LatencyMs = Mathf.Lerp(LatencyMs, (float)sw.Elapsed.TotalMilliseconds, 0.2f);
        x = aimReply.x;
        return true;
    }

    // ------------------------------------------------------------------ F8 overlay
    private static string Pct(float h, float n) { return n > 0f ? (100f * h / n).ToString("0") + "% (" + h.ToString("0") + "/" + n.ToString("0") + ")" : "-"; }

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

    /// <summary>Panel drawn to the right of the C# brain's panel while F8 is on.</summary>
    public void DrawOverlay(float x0, float y0, GUIStyle small, GUIStyle title)
    {
        const float w = 410f, h = 430f;
        Panel(new Rect(x0 - 4f, y0 - 4f, w + 8f, h));
        float y = y0;
        GUI.Label(new Rect(x0, y, w, 20f), "PYTHON BRAIN   (F6 = A/B switch)", title);
        y += 20f;

        string status;
        Color col;
        if (!usePython) { status = "DISABLED - old C# brain only"; col = Color.gray; }
        else if (!Connected) { status = "OFFLINE - old C# brain is in charge" + (launchTried ? " (could not reach Python)" : " (starting...)"); col = new Color(1f, 0.35f, 0.3f); }
        else if (pythonDrivesAttacks) { status = "ONLINE - Python picks attacks and aims"; col = new Color(0.45f, 1f, 0.5f); }
        else { status = "ONLINE - watching only, C# picks attacks"; col = new Color(1f, 0.85f, 0.35f); }
        GUI.color = col;
        GUI.Label(new Rect(x0, y, w, 18f), status, small);
        GUI.color = Color.white;
        y += 18f;
        GUI.Label(new Rect(x0, y, w, 18f), "round trip " + LatencyMs.ToString("0.0") + " ms   python decisions " + PythonDecisions + "   fell back " + FallbackCount, small);
        y += 22f;

        var s = Stats;
        if (s == null || s.experts == null)
        {
            GUI.Label(new Rect(x0, y, w, 18f), usePython && Connected ? "waiting for the first stats..." : "-", small);
            return;
        }

        // ---- 1. behaviour + hedge
        GUI.Label(new Rect(x0, y, w, 18f), "Hedge: which predictor to trust", title);
        y += 18f;
        GUI.Label(new Rect(x0, y, w, 16f), "windows labelled " + s.samples + "   last seen: " + (s.lastLabel >= 0 && s.lastLabel < Cls.Length ? Cls[s.lastLabel] : "-") + "   blend top-1 " + (s.acc * 100f).ToString("0") + "%", small);
        y += 18f;
        int best = 0;
        for (int i = 0; i < s.experts.Length; i++) if (s.experts[i].w > s.experts[best].w) best = i;
        for (int i = 0; i < s.experts.Length; i++)
        {
            var e = s.experts[i];
            GUI.Label(new Rect(x0, y, 112f, 16f), e.name, small);
            Bar(x0 + 114f, y + 3f, 150f, 10f, e.w, i == best ? new Color(0.4f, 1f, 0.5f) : new Color(0.5f, 0.7f, 1f));
            GUI.Label(new Rect(x0 + 270f, y, 140f, 16f), (e.w * 100f).ToString("0") + "%   p(true) " + e.mp.ToString("0.00"), small);
            y += 16f;
        }
        GUI.Label(new Rect(x0, y, w, 16f), "blend p(true) " + s.blendMp.ToString("0.00") + "  best " + s.bestName + " " + s.bestMp.ToString("0.00"), small);
        y += 16f;
        GUI.Label(new Rect(x0, y, w, 16f), "regret " + s.regret.ToString("+0.0;-0.0") + "  (guaranteed under " + s.bound.ToString("0") + ")", small);
        y += 24f;

        // ---- 2. bandit
        GUI.Label(new Rect(x0, y, w, 18f), "Thompson bandit: attack that really lands", title);
        y += 18f;
        GUI.Label(new Rect(x0, y, w, 16f), "situation: " + s.bucket + "  (" + s.bucketN + " outcomes)", small);
        y += 18f;
        if (s.arms != null && s.arms.Length > 0)
        {
            for (int i = 0; i < s.arms.Length; i++)
            {
                var a = s.arms[i];
                string nm = a.a >= 0 && a.a < AtkName.Length ? AtkName[a.a] : "?";
                GUI.color = a.pick == 1 ? new Color(1f, 0.45f, 0.35f) : Color.white;
                GUI.Label(new Rect(x0, y, 100f, 16f), (a.pick == 1 ? "> " : "  ") + nm, small);
                GUI.color = Color.white;
                Bar(x0 + 102f, y + 3f, 110f, 10f, a.mean, new Color(0.9f, 0.6f, 0.2f));
                GUI.Label(new Rect(x0 + 216f, y, 194f, 16f), a.hits.ToString("0") + " hit / " + a.misses.ToString("0") + " miss   est " + (a.mean * 100f).ToString("0") + "%  draw " + (a.theta * 100f).ToString("0") + "%", small);
                y += 16f;
            }
        }
        else { GUI.Label(new Rect(x0, y, w, 16f), "no decision yet", small); y += 16f; }
        y += 6f;

        // ---- 3. A/B and aim
        GUI.Label(new Rect(x0, y, w, 18f), "Hit rate by who picked the attack", title);
        y += 18f;
        var ab = s.ab ?? new PyAb();
        GUI.Label(new Rect(x0, y, w, 16f), "Thompson " + Pct(ab.tsH, ab.tsN) + "    designer-weighted " + Pct(ab.baseH, ab.baseN), small);
        y += 16f;
        GUI.Label(new Rect(x0, y, w, 16f), "old C# brain " + Pct(ab.csH, ab.csN) + "    (" + s.outcomes + " outcomes in total)", small);
        y += 22f;
        GUI.Label(new Rect(x0, y, w, 18f), "Physics aim (pillars, rocks)", title);
        y += 18f;
        var aim = LiveAim;
        if (aim != null && aim.spots != null && aim.spots.Length > 0)
        {
            string sp = "";
            for (int i = 0; i < aim.spots.Length; i++) sp += (i > 0 ? " / " : "") + aim.spots[i].ToString("0.0");
            GUI.Label(new Rect(x0, y, w, 16f), "+1 s: x " + aim.x.ToString("0.0") + "   speed " + aim.v.ToString("0.0") + "   covers " + sp, small);
        }
        else GUI.Label(new Rect(x0, y, w, 16f), "waiting for the fight to start...", small);
    }

    /// <summary>Red box = where Python thinks the player will be in 1 s; yellow boxes = the other spots it covers.</summary>
    public bool DrawAimMarkers(GUIStyle small, float playerY)
    {
        if (!Driving || LiveAim == null || LiveAim.spots == null || LiveAim.spots.Length == 0) return false;
        if (Time.realtimeSinceStartup - LiveAimAt > 1.5f || Camera.main == null) return false;
        for (int i = LiveAim.spots.Length - 1; i >= 0; i--)
        {
            Vector3 sp = Camera.main.WorldToScreenPoint(new Vector3(LiveAim.spots[i], playerY + 1f, 0f));
            if (sp.z < 0f) continue;
            float sx = sp.x, sy = Screen.height - sp.y;
            float r = i == 0 ? 18f : 11f, t = 2f;
            GUI.color = i == 0 ? new Color(1f, 0.25f, 0.2f, 0.9f) : new Color(1f, 0.85f, 0.3f, 0.6f);
            GUI.DrawTexture(new Rect(sx - r, sy - r, 2f * r, t), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(sx - r, sy + r - t, 2f * r, t), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(sx - r, sy - r, t, 2f * r), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(sx + r - t, sy - r, t, 2f * r), Texture2D.whiteTexture);
            GUI.color = Color.white;
            if (i == 0) GUI.Label(new Rect(sx - 50f, sy - r - 18f, 160f, 16f), "python aim +1s", small);
        }
        GUI.color = Color.white;
        return true;
    }
}

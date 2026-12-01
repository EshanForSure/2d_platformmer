using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

// One lesson of the tutorial map. It owns a trigger zone (the stretch of corridor the lesson happens in). While the
// player is inside, it shows what to press, watches for the player actually doing it (through the same
// PlayerController.ActionPerformed events the sound and telemetry use), and then checks the lesson off with a small loading symbol.
[RequireComponent(typeof(BoxCollider2D))]
public class TutorialStation : MonoBehaviour
{
    public enum Goal { Walk, Actions, Heal, Cling, Exit }

    public static readonly List<TutorialStation> All = new List<TutorialStation>();

    [Header("What the player is told")]
    public string title = "LESSON";
    public string keys = "";
    [TextArea] public string hint = "";

    [Header("What completes it")]
    public Goal goal = Goal.Actions;
    [Tooltip("Goal.Actions: the actions that must happen, in this order (Slash x3 = three entries).")]
    public PlayerAction[] sequence = new PlayerAction[0];
    [Tooltip("Goal.Walk: how far the player has to walk inside the zone.")]
    public float walkDistance = 6f;

    [Header("When it is completed")]
    public TutorialGate[] opens = new TutorialGate[0];

    [Header("When the player arrives")]
    [Tooltip("Refill the power bar (ignite and heal both spend it).")]
    public bool topUpPower;
    [Tooltip("Hurt the player once on arrival so there is something to heal.")]
    public int damageOnEnter;
    [Tooltip("Practice enemy for the parry lesson. It is respawned if the player kills it.")]
    public GameObject enemyPrefab;
    public Vector3 enemySpawn;

    [Header("Goal.Exit")]
    public string nextScene = "SampleScene";
    [Tooltip("Goal.Exit: the lesson (and the level) ends when the player walks past this x.")]
    public float exitX = 1000000f;

    PlayerController player;
    bool inside, done, entered;
    int step;
    float walked, lastX, noticeUntil, doneAt, respawnAt;
    GameObject enemy;

    // ------------------------------------------------------------------ lifecycle
    void OnEnable() { if (!All.Contains(this)) All.Add(this); }
    void OnDisable() { All.Remove(this); }

    void Start()
    {
        player = FindFirstObjectByType<PlayerController>();
        if (player != null) player.ActionPerformed += OnAction;
    }

    void OnDestroy()
    {
        if (player != null) player.ActionPerformed -= OnAction;
    }

    bool IsPlayer(Collider2D c)
    {
        return player != null && c.GetComponentInParent<PlayerController>() == player;
    }

    void OnTriggerEnter2D(Collider2D c)
    {
        if (!IsPlayer(c)) return;
        inside = true;
        lastX = player.transform.position.x;
        if (!done) Arrive();
    }

    void OnTriggerExit2D(Collider2D c)
    {
        if (IsPlayer(c)) inside = false;
    }

    void Arrive()
    {
        if (topUpPower && player.Power < player.MaxPower) player.AddPower(player.MaxPower - player.Power);

        if (!entered)
        {
            entered = true;
            if (damageOnEnter > 0 && !player.IsDead)
            {
                int dmg = Mathf.Min(damageOnEnter, Mathf.Max(0, player.CurrentHealth - 250));
                if (dmg > 0) player.TakeDamage(dmg, 0f);
            }
        }

        if (enemyPrefab != null && enemy == null) SpawnEnemy();
    }

    void Update()
    {
        if (player == null || !inside || done) return;

        switch (goal)
        {
            case Goal.Walk:
                {
                    float x = player.transform.position.x;
                    walked += Mathf.Abs(x - lastX);
                    lastX = x;
                    if (walked >= walkDistance) Complete();
                    break;
                }
            case Goal.Heal:
                if (player.IsHealing) Complete();
                break;
            case Goal.Cling:
                if (player.IsWallClinging) Complete();
                break;
            case Goal.Exit:
                if (player.transform.position.x >= exitX) Complete();   // walking to the far end leaves, like the intro
                break;
        }

        if (enemyPrefab != null && !done) KeepEnemyAlive();
    }

    // ------------------------------------------------------------------ goals
    void OnAction(PlayerAction a, float value)
    {
        if (!inside || done || goal != Goal.Actions || sequence == null || sequence.Length == 0) return;

        // Switching ignite off again undoes the "ignite" step, otherwise the overhead swing could never happen.
        if (a == PlayerAction.Extinguish && step > 0 && sequence[step - 1] == PlayerAction.Ignite) { step--; return; }

        if (Matches(sequence[step], a))
        {
            step++;
            if (step >= sequence.Length) Complete();
        }
    }

    static bool Matches(PlayerAction want, PlayerAction got)
    {
        return want == got || (want == PlayerAction.Slash && got == PlayerAction.AirAttack);
    }

    void Complete()
    {
        if (done) return;
        done = true;
        doneAt = Time.time;
        noticeUntil = doneAt + 3.2f;
        foreach (var g in opens) if (g != null) g.Open();
        if (enemy != null) { Destroy(enemy); enemy = null; }
        if (goal == Goal.Exit) StartCoroutine(Finish());
    }

    // Leaves exactly the way the intro does: the health is carried over and the screen fades out and in through SceneTransition.
    IEnumerator Finish()
    {
        yield return null;
        if (!string.IsNullOrEmpty(nextScene) && Application.CanStreamedLevelBeLoaded(nextScene))
        {
            PlayerController.CarryHealthToNextScene(player);
            SceneTransition.Go(nextScene);
        }
    }

    // ------------------------------------------------------------------ practice enemy
    void SpawnEnemy()
    {
        enemy = Instantiate(enemyPrefab, enemySpawn, Quaternion.identity);
        enemy.name = "Flagellant (practice)";
        enemy.SetActive(true);
    }

    void KeepEnemyAlive()
    {
        FlagellantEnemy fe = enemy != null ? enemy.GetComponent<FlagellantEnemy>() : null;
        bool gone = enemy == null || (fe != null && fe.IsDead);
        if (!gone) { respawnAt = 0f; return; }

        if (respawnAt <= 0f) respawnAt = Time.time + 2.5f;
        else if (Time.time >= respawnAt)
        {
            respawnAt = 0f;
            if (enemy != null) Destroy(enemy);
            SpawnEnemy();
        }
    }

    // ------------------------------------------------------------------ on-screen text
    static Texture2D plate, goldTex, grayTex;
    static GUIStyle sTitle, sKeys, sHint, sSmall, sList;
    static readonly Color Gold = new Color(0.86f, 0.72f, 0.45f);

    static Texture2D Tex(Color c)
    {
        var t = new Texture2D(1, 1);
        t.SetPixel(0, 0, c);
        t.Apply();
        t.hideFlags = HideFlags.HideAndDontSave;
        return t;
    }

    static GUIStyle MakeStyle(TextAnchor a, FontStyle f, Color c)
    {
        var s = new GUIStyle();
        s.alignment = a;
        s.fontStyle = f;
        s.wordWrap = true;
        s.normal.textColor = c;
        return s;
    }

    static void EnsureStyles()
    {
        if (sTitle != null && plate != null) return;
        plate = Tex(new Color(0.03f, 0.025f, 0.04f, 0.86f));
        goldTex = Tex(new Color(0.78f, 0.62f, 0.34f, 1f));
        grayTex = Tex(new Color(0.45f, 0.45f, 0.5f, 0.75f));
        sTitle = MakeStyle(TextAnchor.MiddleCenter, FontStyle.Bold, Gold);
        sKeys = MakeStyle(TextAnchor.MiddleCenter, FontStyle.Bold, new Color(0.93f, 0.9f, 0.84f));
        sHint = MakeStyle(TextAnchor.UpperCenter, FontStyle.Normal, new Color(0.72f, 0.7f, 0.68f));
        sSmall = MakeStyle(TextAnchor.MiddleCenter, FontStyle.Normal, new Color(0.66f, 0.58f, 0.44f));
        sList = MakeStyle(TextAnchor.MiddleLeft, FontStyle.Normal, Color.white);
        sTitle.font = MenuUi.TitleFont;
        sKeys.font = MenuUi.BodyFont;
        sHint.font = MenuUi.BodyFont;
        sSmall.font = MenuUi.BodyFont;
        sList.font = MenuUi.BodyFont;
        sTitle.fontStyle = FontStyle.Normal;
        sKeys.fontStyle = FontStyle.Normal;
    }

    string Progress()
    {
        if (goal == Goal.Walk) return "WALKED  " + Mathf.RoundToInt(100f * Mathf.Min(1f, walked / Mathf.Max(0.01f, walkDistance))) + "%";
        if (goal == Goal.Actions && sequence != null && sequence.Length > 1) return "STEP " + Mathf.Min(step + 1, sequence.Length) + " OF " + sequence.Length;
        return "";
    }

    void OnGUI()
    {
        if (Event.current.type != EventType.Repaint) return;
        EnsureStyles();
        float u = Screen.height / 1080f;

        bool lead = true;
        foreach (var s in All) if (s != this && s.transform.position.x < transform.position.x) { lead = false; break; }

        if (lead) DrawChecklist(u);
        if (inside && !done && goal != Goal.Exit) DrawPrompt(u);
        if (Time.time < noticeUntil && goal != Goal.Exit) DrawNotice(u);
    }

    void DrawPrompt(float u)
    {
        bool hasHint = !string.IsNullOrEmpty(hint);
        float w = 860f * u, h = (hasHint ? 184f : 140f) * u;
        var r = new Rect((Screen.width - w) * 0.5f, Screen.height - h - 40f * u, w, h);
        GUI.DrawTexture(r, plate);
        GUI.DrawTexture(new Rect(r.x, r.y, w, 2f * u), goldTex);
        GUI.DrawTexture(new Rect(r.x, r.yMax - 2f * u, w, 2f * u), goldTex);

        sTitle.fontSize = Mathf.RoundToInt(34f * u);
        sKeys.fontSize = Mathf.RoundToInt(28f * u);
        sHint.fontSize = Mathf.RoundToInt(21f * u);
        sSmall.fontSize = Mathf.RoundToInt(17f * u);

        GUI.Label(new Rect(r.x, r.y + 10f * u, w, 48f * u), title, sTitle);
        GUI.Label(new Rect(r.x, r.y + 60f * u, w, 40f * u), keys, sKeys);
        if (hasHint) GUI.Label(new Rect(r.x + 36f * u, r.y + 104f * u, w - 72f * u, 50f * u), hint, sHint);
        string prog = Progress();
        if (prog.Length > 0) GUI.Label(new Rect(r.x, r.yMax - 30f * u, w, 24f * u), prog, sSmall);
    }

    static Sprite[] spinFrames;

    // The game's own loading icon (LoadingSpinningIcon, 25 frames), copied to Resources/BlasphemousHUD.
    static void EnsureIcons()
    {
        if (spinFrames != null) return;
        var all = Resources.LoadAll<Sprite>("BlasphemousHUD/LoadingSpinningIcon");
        var list = new List<Sprite>(all);
        list.Sort((a, b) => FrameNumber(a.name).CompareTo(FrameNumber(b.name)));
        spinFrames = list.ToArray();
    }

    static int FrameNumber(string n)
    {
        int i = n.LastIndexOf('_');
        int v;
        return i >= 0 && int.TryParse(n.Substring(i + 1), out v) ? v : 0;
    }

    static void DrawFrame(Sprite sp, Rect box)
    {
        if (sp == null) return;
        Rect tr = sp.textureRect;
        Texture2D tex = sp.texture;
        var uv = new Rect(tr.x / tex.width, tr.y / tex.height, tr.width / tex.width, tr.height / tex.height);
        float ih = box.height, iw = ih * tr.width / tr.height;
        GUI.DrawTextureWithTexCoords(new Rect(box.center.x - iw * 0.5f, box.y, iw, ih), tex, uv);
    }

    // A small plate with the game's loading icon spinning, which settles into the resting frame once the lesson is registered.
    void DrawNotice(float u)
    {
        EnsureIcons();
        float age = Time.time - doneAt;
        bool spinning = age < 1.5f;
        float w = 560f * u, h = 72f * u;
        var r = new Rect((Screen.width - w) * 0.5f, 70f * u, w, h);
        GUI.DrawTexture(r, plate);
        GUI.DrawTexture(new Rect(r.x, r.yMax - 2f * u, w, 2f * u), goldTex);

        if (spinFrames != null && spinFrames.Length > 0)
        {
            var sp = spinning ? spinFrames[Mathf.FloorToInt(age * 22f) % spinFrames.Length] : spinFrames[0];
            DrawFrame(sp, new Rect(r.x + 14f * u, r.y + 10f * u, 60f * u, h - 20f * u));
        }

        sTitle.fontSize = Mathf.RoundToInt(34f * u);
        GUI.Label(new Rect(r.x + 80f * u, r.y, w - 100f * u, h), spinning ? "LOADING" : "LESSON LEARNED", sTitle);
    }

    static void DrawChecklist(float u)
    {
        var list = new List<TutorialStation>();
        foreach (var s in All) if (s.goal != Goal.Exit) list.Add(s);
        list.Sort((a, b) => a.transform.position.x.CompareTo(b.transform.position.x));

        float rowH = 28f * u, w = 270f * u, h = rowH * list.Count + 58f * u;
        var box = new Rect(26f * u, 26f * u, w, h);
        GUI.DrawTexture(box, plate);
        GUI.DrawTexture(new Rect(box.x, box.y, 2f * u, h), goldTex);

        sSmall.fontSize = Mathf.RoundToInt(17f * u);
        sSmall.alignment = TextAnchor.MiddleLeft;
        GUI.Label(new Rect(box.x + 18f * u, box.y + 8f * u, w, 28f * u), "TUTORIAL", sSmall);
        sSmall.alignment = TextAnchor.MiddleCenter;

        sList.fontSize = Mathf.RoundToInt(20f * u);
        float y = box.y + 44f * u;
        foreach (var s in list)
        {
            bool cur = s.inside && !s.done;
            GUI.DrawTexture(new Rect(box.x + 20f * u, y + 8f * u, 11f * u, 11f * u), s.done ? goldTex : grayTex);
            sList.normal.textColor = s.done ? Gold : (cur ? Color.white : new Color(0.58f, 0.58f, 0.62f));
            GUI.Label(new Rect(box.x + 44f * u, y, w - 56f * u, rowH), s.title, sList);
            y += rowH;
        }
    }
}

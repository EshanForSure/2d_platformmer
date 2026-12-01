using System.Collections.Generic;
using PenitentCharacter; // shared procedural sound generator (PenitentSynth), used only as a fallback for empty slots
using UnityEngine;

/// <summary>
/// Sound effects for the player: walking, jump, landing, dash, sword slash, overhead attack,
/// air attack, teleport, taking damage, death and hitting the boss / decorations.
///
/// Each action plays its clip plus procedural "Penitent" layers in the style of Blasphemous:
/// steel armour and chains clinking on every move, a heavy body/boot thump, cape whoosh,
/// a metallic ring after sword swings, a wet crunch when a blow lands, and a stone-cathedral reverb.
///
/// Drag your own clips into the slots. Any slot left empty falls back to a built-in synthesized sound.
/// Several clips in one slot play at random (slash clips play in order through a combo).
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(PlayerController))]
public class PlayerSfx : MonoBehaviour
{
    [System.Serializable]
    public class SoundSlot
    {
        [Tooltip("Optional. Leave empty to use the built-in synthesized sound.")]
        public AudioClip[] clips;
        [Range(0f, 1f)] public float volume = 1f;
        public Vector2 pitchRange = new Vector2(0.95f, 1.05f);
    }

    [Header("Master")]
    [Range(0f, 1f)] public float masterVolume = 0.8f;
    [Min(4)] public int voices = 16;

    [Header("Penitent layers (Blasphemous-style)")]
    [Tooltip("Steel plates and chains clinking on every step, jump, landing, dodge and swing.")]
    [Range(0f, 1f)] public float armorVolume = 0.35f;
    [Tooltip("Low thump of a heavy armoured body: boots, landings, heavy blows.")]
    [Range(0f, 1f)] public float weightVolume = 0.6f;
    [Tooltip("Cloth / cape whoosh on jumps and dodges.")]
    [Range(0f, 1f)] public float clothVolume = 0.35f;
    [Tooltip("Metallic ring of the blade after each swing.")]
    [Range(0f, 1f)] public float bladeRingVolume = 0.22f;
    [Tooltip("Wet, crunchy layer when a blow connects with an enemy.")]
    [Range(0f, 1f)] public float fleshVolume = 0.55f;
    [Tooltip("Add armour/weight layers and reverb to footsteps. Off = the plain footsteps clip.")]
    public bool penitentFootsteps = false;
    [Tooltip("Add blade ring/armour layers and reverb to the left-click slash. Off = the plain sword clips.")]
    public bool penitentSlash = false;
    [Tooltip("Stone-cathedral reverb baked onto the player's sounds (applied when play starts).")]
    public bool cathedralReverb = true;
    [Range(0f, 1f)] public float reverbAmount = 0.35f;

    [Header("Movement")]
    [Tooltip("Footsteps clip (e.g. hero_run_footsteps_stone). Cut into single steps played in time with the run. Empty = synthesized steps.")]
    public AudioClip runLoop;
    [Tooltip("Cut the run clip into single footsteps (heavier and more natural). Off = play it as a loop.")]
    public bool sliceRunLoopIntoSteps = true;
    [Range(0f, 1f)] public float runLoopVolume = 0.5f;
    public SoundSlot footstep = new SoundSlot { volume = 0.5f };
    public SoundSlot jump = new SoundSlot { volume = 0.6f };
    public SoundSlot land = new SoundSlot { volume = 0.8f };
    public SoundSlot landHard = new SoundSlot { volume = 0.9f };
    public SoundSlot dash = new SoundSlot { volume = 0.8f };
    public SoundSlot teleport = new SoundSlot { volume = 0.8f };

    [Header("Attacks (ignored if the PlayerController already has its own Sword Swing Sounds)")]
    public SoundSlot slash = new SoundSlot { volume = 0.7f };
    public SoundSlot overhead = new SoundSlot { volume = 0.9f };
    public SoundSlot airAttack = new SoundSlot { volume = 0.9f };
    [Tooltip("Slashes chained within this time play the slash clips in order; after a pause the order restarts.")]
    public float comboWindow = 0.9f;

    [Header("Impacts")]
    public SoundSlot hitBoss = new SoundSlot { volume = 0.9f, pitchRange = new Vector2(0.9f, 1.1f) };
    public SoundSlot hitDecoration = new SoundSlot { volume = 0.6f, pitchRange = new Vector2(0.95f, 1.1f) };
    public SoundSlot damage = new SoundSlot { volume = 1f };
    public SoundSlot death = new SoundSlot { volume = 1f };

    [Header("Parry")]
    [Tooltip("Played when a hit is parried. Drop a real clip here; left empty it uses the built-in synthesized parry clang.")]
    public SoundSlot parrySuccess = new SoundSlot { volume = 0.95f };

    [Header("Tuning")]
    public float footstepInterval = 0.32f;
    [Tooltip("Landing with less fall speed than this plays nothing.")]
    public float minLandImpactSpeed = 1.5f;
    [Tooltip("Fall speed from which the hard landing sound is used.")]
    public float hardLandSpeed = 17f;

    private PlayerController controller;
    private AudioSource[] pool;
    private AudioSource loopSource;
    private int poolIndex;

    private AudioClip[] stepClips;      // synthesized or sliced footsteps
    private AudioClip jumpClip, landClip, dashClip, teleportClip, shimmerClip;
    private AudioClip slashClipA, slashClipB, overheadClip, airClip, hitClip;
    private AudioClip parrySuccessClip;

    // Penitent layers
    private AudioClip[] armorLight, armorHeavy, boots, cloth, rings, flesh;
    private AudioClip heavyThump, collapse;

    private readonly Dictionary<AudioClip, AudioClip> wetCache = new Dictionary<AudioClip, AudioClip>();

    private float stepTimer;
    private int lastStepIndex = -1;
    private int comboIndex;
    private float lastSlashTime = -10f;
    private int lastLayerPick;

    private void Awake()
    {
        controller = GetComponent<PlayerController>();

        var root = new GameObject("PlayerSFX");
        root.transform.SetParent(transform, false);
        pool = new AudioSource[Mathf.Max(4, voices)];
        for (int i = 0; i < pool.Length; i++)
        {
            var s = root.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.spatialBlend = 0f;
            pool[i] = s;
        }

        loopSource = root.AddComponent<AudioSource>();
        loopSource.playOnAwake = false;
        loopSource.loop = true;
        loopSource.spatialBlend = 0f;

        BuildFallbacks();
        BuildPenitentLayers();
        PrewarmReverb();
    }

    // Synthesized sounds are only generated for slots that have no real clip assigned.
    private void BuildFallbacks()
    {
        if (runLoop != null && sliceRunLoopIntoSteps) stepClips = SliceSteps(runLoop);
        if (runLoop == null || (sliceRunLoopIntoSteps && stepClips == null))
            stepClips = new[] { PenitentSynth.Footstep(0), PenitentSynth.Footstep(1), PenitentSynth.Footstep(2) };
        if (!Has(jump)) jumpClip = PenitentSynth.Jump();
        if (!Has(land) || !Has(landHard)) landClip = PenitentSynth.Land();
        if (!Has(dash)) dashClip = PenitentSynth.Dodge();
        if (!Has(teleport)) { teleportClip = PenitentSynth.Dodge(); shimmerClip = PenitentSynth.ParrySuccess(); }
        if (!Has(slash))
        {
            slashClipA = PenitentSynth.Swing("pl_slash_a", 11, 0.22f, 0.55f, 0.14f, 0f);
            slashClipB = PenitentSynth.Swing("pl_slash_b", 23, 0.20f, 0.65f, 0.18f, 0f);
        }
        if (!Has(overhead)) overheadClip = PenitentSynth.HeavySwing("pl_overhead", 51, 0.60f);
        if (!Has(airAttack)) airClip = PenitentSynth.HeavySwing("pl_air", 77, 0.48f);
        if (!Has(hitBoss) || !Has(damage) || !Has(death) || !Has(hitDecoration)) hitClip = PenitentSynth.Hit();
        if (!Has(parrySuccess)) parrySuccessClip = PenitentSynth.ParrySuccess();
    }

    private void BuildPenitentLayers()
    {
        armorLight = new AudioClip[6];
        armorHeavy = new AudioClip[4];
        for (int i = 0; i < armorLight.Length; i++) armorLight[i] = PenitentFoley.Armor(100 + i, 3, 0.05f, 1f);
        for (int i = 0; i < armorHeavy.Length; i++) armorHeavy[i] = PenitentFoley.Armor(200 + i, 7, 0.14f, 0.85f);
        boots = new AudioClip[4];
        for (int i = 0; i < boots.Length; i++) boots[i] = PenitentFoley.Boot(300 + i, 1f);
        cloth = new AudioClip[3];
        for (int i = 0; i < cloth.Length; i++) cloth[i] = PenitentFoley.Cloth(400 + i, 0.32f);
        rings = new AudioClip[3];
        for (int i = 0; i < rings.Length; i++) rings[i] = PenitentFoley.Ring(500 + i);
        flesh = new AudioClip[3];
        for (int i = 0; i < flesh.Length; i++) flesh[i] = PenitentFoley.Flesh(600 + i);
        heavyThump = PenitentFoley.Boot(700, 1.8f);
        collapse = PenitentFoley.Collapse(800);
    }

    // Bakes the reverb for every clip up front so nothing is processed in the middle of gameplay.
    private void PrewarmReverb()
    {
        if (!cathedralReverb) return;
        var all = new List<AudioClip> { runLoop, jumpClip, landClip, dashClip, teleportClip, shimmerClip, slashClipA, slashClipB, overheadClip, airClip, hitClip, parrySuccessClip, heavyThump, collapse };
        foreach (SoundSlot s in new[] { footstep, jump, land, landHard, dash, teleport, slash, overhead, airAttack, hitBoss, hitDecoration, damage, death, parrySuccess })
            if (s != null && s.clips != null) all.AddRange(s.clips);
        foreach (AudioClip[] set in new[] { stepClips, armorLight, armorHeavy, boots, cloth, rings, flesh })
            if (set != null) all.AddRange(set);
        foreach (AudioClip c in all) Wet(c);
    }

    private static bool Has(SoundSlot slot)
    {
        if (slot == null || slot.clips == null) return false;
        foreach (AudioClip c in slot.clips)
        {
            if (c != null) return true;
        }
        return false;
    }

    private void OnEnable()
    {
        if (controller == null) controller = GetComponent<PlayerController>();
        controller.ActionPerformed += OnAction;
    }

    private void OnDisable()
    {
        if (controller != null) controller.ActionPerformed -= OnAction;
        if (loopSource != null) loopSource.Stop();
    }

    private void Update()
    {
        bool running = controller.StateName == "Run" && controller.IsGrounded && Mathf.Abs(controller.Velocity.x) > 0.5f;

        // Plain looping footsteps (only when slicing is switched off)
        if (runLoop != null && (!sliceRunLoopIntoSteps || !penitentFootsteps))
        {
            if (running)
            {
                if (loopSource.clip != runLoop) loopSource.clip = runLoop;
                loopSource.volume = runLoopVolume * masterVolume;
                if (!loopSource.isPlaying) loopSource.Play();
            }
            else if (loopSource.isPlaying)
            {
                loopSource.Stop();
            }
        }

        // Single steps in time with the run: boot + armour clink on every step
        if (!running)
        {
            stepTimer = footstepInterval * 0.15f; // first step lands almost immediately
            return;
        }

        stepTimer -= Time.deltaTime;
        if (stepTimer > 0f) return;
        stepTimer += footstepInterval;

        if (runLoop == null)
        {
            int idx;
            do { idx = Random.Range(0, stepClips.Length); } while (idx == lastStepIndex && stepClips.Length > 1);
            lastStepIndex = idx;
            Play(footstep, stepClips[idx]);
        }
        else if (sliceRunLoopIntoSteps && penitentFootsteps && stepClips != null)
        {
            int idx;
            do { idx = Random.Range(0, stepClips.Length); } while (idx == lastStepIndex && stepClips.Length > 1);
            lastStepIndex = idx;
            Play(footstep, stepClips[idx], runLoopVolume / 0.5f);
        }
        if (!penitentFootsteps) return;
        Layer(Pick(boots), weightVolume * 0.4f, Random.Range(0.9f, 1.08f));
        Layer(Pick(armorLight), armorVolume * 0.45f, Random.Range(0.92f, 1.1f));
    }

    private void OnAction(PlayerAction action, float value)
    {
        switch (action)
        {
            case PlayerAction.Jump:
                Play(jump, jumpClip);
                Layer(Pick(armorLight), armorVolume * 0.8f, Random.Range(0.95f, 1.05f));
                Layer(Pick(cloth), clothVolume * 0.7f, Random.Range(1.0f, 1.15f));
                Layer(Pick(boots), weightVolume * 0.35f, 1.1f);
                break;

            case PlayerAction.Land:
            {
                if (value < minLandImpactSpeed) break;
                float k = Mathf.InverseLerp(minLandImpactSpeed, hardLandSpeed, value);
                if (value >= hardLandSpeed && Has(landHard))
                {
                    Play(landHard, landClip);
                    Layer(heavyThump, weightVolume, Random.Range(0.9f, 1f));
                    Layer(Pick(armorHeavy), armorVolume * 1.1f, Random.Range(0.9f, 1f));
                }
                else
                {
                    Play(land, landClip, Mathf.Lerp(0.5f, 1.1f, k), Has(land) ? 1f : Mathf.Lerp(1.1f, 0.85f, k));
                    Layer(Pick(boots), weightVolume * Mathf.Lerp(0.5f, 0.95f, k), Mathf.Lerp(1.05f, 0.9f, k));
                    Layer(k > 0.5f ? Pick(armorHeavy) : Pick(armorLight), armorVolume * Mathf.Lerp(0.6f, 1f, k), Random.Range(0.95f, 1.05f));
                }
                break;
            }

            case PlayerAction.Dash:
                Play(dash, dashClip);
                Layer(Pick(cloth), clothVolume, Random.Range(0.85f, 0.95f));
                Layer(Pick(armorHeavy), armorVolume * 0.7f, Random.Range(1.0f, 1.1f));
                break;

            case PlayerAction.Teleport:
                if (Has(teleport))
                {
                    Play(teleport, null);
                }
                else
                {
                    Play(teleport, teleportClip, 1f, 0.6f);
                    Play(null, shimmerClip, 0.35f, 1.4f);
                }
                Layer(Pick(cloth), clothVolume * 0.6f, 0.8f);
                break;

            case PlayerAction.Slash:
            {
                float now = Time.time;
                if (now - lastSlashTime > comboWindow) comboIndex = 0;
                lastSlashTime = now;
                bool finisher = comboIndex % 3 == 2; // every third swing of a chain hits harder

                if (!controller.HasCustomSwingSounds)
                {
                    AudioClip fallback = comboIndex % 2 == 0 ? slashClipA : slashClipB;
                    if (penitentSlash) PlayIndexed(slash, comboIndex, fallback, finisher ? 1.1f : 1f, finisher ? 0.92f : 1f);
                    else PlayIndexed(slash, comboIndex, fallback, 1f, 1f, true);
                }
                if (!penitentSlash) { comboIndex++; break; }
                Layer(Pick(rings), bladeRingVolume * (finisher ? 1.2f : 1f), Random.Range(0.94f, 1.06f));
                Layer(Pick(armorLight), armorVolume * 0.55f, Random.Range(0.95f, 1.1f));
                if (finisher) Layer(Pick(boots), weightVolume * 0.6f, 0.85f);
                comboIndex++;
                break;
            }

            case PlayerAction.Overhead:
                if (!controller.HasCustomSwingSounds) Play(overhead, overheadClip);
                Layer(Pick(armorHeavy), armorVolume * 0.9f, Random.Range(0.9f, 1f));
                Layer(Pick(cloth), clothVolume * 0.6f, 0.8f);
                Layer(Pick(rings), bladeRingVolume * 0.8f, 0.85f, 0.12f);
                break;

            case PlayerAction.AirAttack:
                if (!controller.HasCustomSwingSounds) Play(airAttack, airClip);
                Layer(Pick(armorLight), armorVolume * 0.7f, 1f);
                Layer(Pick(cloth), clothVolume * 0.7f, 0.95f);
                Layer(Pick(rings), bladeRingVolume, Random.Range(0.9f, 1f), 0.05f);
                break;

            case PlayerAction.HitBoss:
            {
                bool heavy = value >= 2f;
                Play(hitBoss, hitClip, heavy ? 1.15f : 0.95f, Has(hitBoss) ? 1f : (heavy ? 0.85f : 1f));
                Layer(Pick(flesh), fleshVolume * (heavy ? 1.15f : 1f), heavy ? Random.Range(0.8f, 0.88f) : Random.Range(0.92f, 1.08f));
                if (heavy) Layer(heavyThump, weightVolume * 0.9f, 0.9f);
                break;
            }

            case PlayerAction.HitDecoration:
                Play(hitDecoration, hitClip, 0.5f, Has(hitDecoration) ? 1f : 1.3f);
                break;

            case PlayerAction.Damage:
                Play(damage, hitClip, 1f, Has(damage) ? 1f : 0.75f);
                Layer(Pick(armorHeavy), armorVolume * 1.2f, Random.Range(0.85f, 0.95f));
                Layer(heavyThump, weightVolume * 0.7f, 1.05f);
                Layer(Pick(flesh), fleshVolume * 0.5f, 0.8f);
                break;

            case PlayerAction.ParryHit:
                Play(parrySuccess, parrySuccessClip);
                break;

            case PlayerAction.Death:
                Play(death, landClip, 1f, Has(death) ? 1f : 0.6f);
                if (!Has(death)) Play(null, hitClip, 0.9f, 0.5f);
                Layer(Pick(armorHeavy), armorVolume * 1.2f, 0.9f);
                // The armour hits the floor as he collapses.
                Layer(collapse, Mathf.Max(armorVolume, weightVolume) * 1.2f, 1f, 0.55f);
                break;
        }
    }

    private AudioClip Pick(AudioClip[] set)
    {
        if (set == null || set.Length == 0) return null;
        int i = Random.Range(0, set.Length);
        if (set.Length > 1 && i == lastLayerPick % set.Length) i = (i + 1) % set.Length;
        lastLayerPick = i;
        return set[i];
    }

    // Slash clips play in order through a combo (A, B, C...), like the PlayerController does.
    private void PlayIndexed(SoundSlot slot, int index, AudioClip fallback, float volumeMultiplier, float pitchMultiplier, bool dry = false)
    {
        AudioClip clip = fallback;
        if (Has(slot))
        {
            for (int n = 0; n < slot.clips.Length; n++)
            {
                AudioClip c = slot.clips[(index + n) % slot.clips.Length];
                if (c != null) { clip = c; break; }
            }
        }
        Emit(clip, slot, volumeMultiplier, pitchMultiplier, 0f, dry);
    }

    private void Play(SoundSlot slot, AudioClip fallback, float volumeMultiplier = 1f, float pitchMultiplier = 1f)
    {
        AudioClip clip = fallback;
        if (slot != null && slot.clips != null && slot.clips.Length > 0)
        {
            AudioClip custom = slot.clips[Random.Range(0, slot.clips.Length)];
            if (custom != null) clip = custom;
        }
        Emit(clip, slot, volumeMultiplier, pitchMultiplier, 0f);
    }

    // Extra layer on top of the main clip (no slot settings, small random pitch given by the caller).
    private void Layer(AudioClip clip, float volume, float pitch, float delay = 0f)
    {
        if (clip == null || volume <= 0.001f) return;
        AudioSource src = NextVoice();
        src.clip = Wet(clip);
        src.volume = Mathf.Clamp01(volume * masterVolume);
        src.pitch = Mathf.Max(0.1f, pitch);
        if (delay > 0f) src.PlayDelayed(delay); else src.Play();
    }

    private void Emit(AudioClip clip, SoundSlot slot, float volumeMultiplier, float pitchMultiplier, float delay, bool dry = false)
    {
        if (clip == null) return;

        float vol = (slot != null ? slot.volume : 1f) * volumeMultiplier * masterVolume;
        Vector2 pr = slot != null ? slot.pitchRange : Vector2.one;
        float pitch = Random.Range(Mathf.Min(pr.x, pr.y), Mathf.Max(pr.x, pr.y)) * pitchMultiplier;

        AudioSource src = NextVoice();
        src.clip = dry ? clip : Wet(clip);
        src.volume = Mathf.Clamp01(vol);
        src.pitch = Mathf.Max(0.1f, pitch);
        if (delay > 0f) src.PlayDelayed(delay); else src.Play();
    }

    // Prefers a voice that is free, so layers don't cut each other off.
    private AudioSource NextVoice()
    {
        for (int n = 0; n < pool.Length; n++)
        {
            AudioSource s = pool[(poolIndex + n) % pool.Length];
            if (!s.isPlaying)
            {
                poolIndex = (poolIndex + n + 1) % pool.Length;
                return s;
            }
        }
        AudioSource oldest = pool[poolIndex];
        poolIndex = (poolIndex + 1) % pool.Length;
        oldest.Stop();
        return oldest;
    }

    // ------------------------------------------------------------------ reverb

    private AudioClip Wet(AudioClip dry)
    {
        if (dry == null || !cathedralReverb || reverbAmount <= 0.001f) return dry;
        if (wetCache.TryGetValue(dry, out AudioClip wet)) return wet;
        wet = PenitentFoley.AddReverb(dry, reverbAmount) ?? dry;
        wetCache[dry] = wet;
        return wet;
    }

    // ------------------------------------------------------------------ footsteps

    // Cuts a footsteps recording into single steps (finds each step's attack), normalized and faded.
    private static AudioClip[] SliceSteps(AudioClip src)
    {
        if (src.loadType == AudioClipLoadType.Streaming) return null;
        int ch = src.channels, sr = src.frequency, frames = src.samples;
        var d = new float[frames * ch];
        if (!src.GetData(d, 0)) return null;

        float peakAll = 0f;
        for (int i = 0; i < d.Length; i++) peakAll = Mathf.Max(peakAll, Mathf.Abs(d[i]));
        if (peakAll <= 0.0001f) return null;

        float threshold = peakAll * 0.35f;
        int minGap = (int)(sr * 0.15f), pre = (int)(sr * 0.004f), len = (int)(sr * 0.14f);
        var onsets = new List<int>();
        int last = -minGap;
        for (int f = 0; f < frames; f++)
        {
            float a = 0f;
            for (int c = 0; c < ch; c++) a = Mathf.Max(a, Mathf.Abs(d[f * ch + c]));
            if (a >= threshold && f - last > minGap)
            {
                onsets.Add(Mathf.Max(0, f - pre));
                last = f;
            }
        }
        if (onsets.Count < 2) return null;

        var clips = new List<AudioClip>();
        for (int o = 0; o < onsets.Count; o++)
        {
            int start = onsets[o];
            int n = Mathf.Min(len, frames - start);
            if (n < sr * 0.03f) continue;
            var seg = new float[n * ch];
            float pk = 0f;
            for (int f = 0; f < n; f++)
            {
                float fade = f > n * 0.6f ? 1f - (f - n * 0.6f) / (n * 0.4f) : 1f;
                for (int c = 0; c < ch; c++)
                {
                    float v = d[(start + f) * ch + c] * fade;
                    seg[f * ch + c] = v;
                    pk = Mathf.Max(pk, Mathf.Abs(v));
                }
            }
            if (pk > 0f) for (int i = 0; i < seg.Length; i++) seg[i] *= 0.75f / pk;
            var clip = AudioClip.Create(src.name + "_step" + o, n, ch, sr, false);
            clip.SetData(seg, 0);
            clips.Add(clip);
        }
        return clips.Count >= 2 ? clips.ToArray() : null;
    }

    // ------------------------------------------------------------------ procedural Penitent foley

    private static class PenitentFoley
    {
        private const int SR = 44100;

        private static float[] Buf(float seconds) => new float[Mathf.CeilToInt(seconds * SR)];
        private static float Rand(System.Random r) => (float)r.NextDouble();

        private static AudioClip Make(string name, float[] d, float peak)
        {
            float m = 0f;
            for (int i = 0; i < d.Length; i++) m = Mathf.Max(m, Mathf.Abs(d[i]));
            if (m > 0f) for (int i = 0; i < d.Length; i++) d[i] *= peak / m;
            var clip = AudioClip.Create(name, d.Length, 1, SR, false);
            clip.SetData(d, 0);
            return clip;
        }

        // Decaying sine partial.
        private static void Partial(float[] d, float t0, float freq, float amp, float tau, float attack = 0.001f)
        {
            int s0 = (int)(t0 * SR);
            int n = Mathf.Min(d.Length - s0, (int)(tau * 7f * SR));
            float w = 2f * Mathf.PI * freq / SR;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SR;
                float env = (t < attack ? t / attack : 1f) * Mathf.Exp(-t / tau);
                d[s0 + i] += amp * env * Mathf.Sin(w * i);
            }
        }

        // Pitch-dropping sine: body / boot thump.
        private static void Sweep(float[] d, float t0, float f0, float f1, float amp, float tau)
        {
            int s0 = (int)(t0 * SR);
            int n = Mathf.Min(d.Length - s0, (int)(tau * 7f * SR));
            float phase = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SR;
                float f = f1 + (f0 - f1) * Mathf.Exp(-t / (tau * 0.5f));
                phase += 2f * Mathf.PI * f / SR;
                float env = Mathf.Min(1f, t / 0.002f) * Mathf.Exp(-t / tau);
                d[s0 + i] += amp * env * Mathf.Sin(phase);
            }
        }

        // Band-limited noise burst (highpass hp .. lowpass lp).
        private static void Noise(float[] d, System.Random r, float t0, float amp, float tau, float lp, float hp, float attack = 0.001f)
        {
            int s0 = (int)(t0 * SR);
            int n = Mathf.Min(d.Length - s0, (int)(tau * 7f * SR));
            float aLp = 1f - Mathf.Exp(-2f * Mathf.PI * lp / SR);
            float aHp = 1f - Mathf.Exp(-2f * Mathf.PI * hp / SR);
            float yLp = 0f, yHp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SR;
                float x = Rand(r) * 2f - 1f;
                yLp += aLp * (x - yLp);
                yHp += aHp * (yLp - yHp);
                float env = (t < attack ? t / attack : 1f) * Mathf.Exp(-t / tau);
                d[s0 + i] += amp * env * (yLp - yHp);
            }
        }

        private static void Clank(float[] d, System.Random r, float t, float amp, float bright)
        {
            float f = Mathf.Lerp(1900f, 3400f, Rand(r)) * bright;
            float tau = Mathf.Lerp(0.018f, 0.045f, Rand(r));
            Partial(d, t, f, amp, tau);
            Partial(d, t, f * 2.76f, amp * 0.5f, tau * 0.7f);
            Partial(d, t, f * 5.40f, amp * 0.25f, tau * 0.5f);
            Partial(d, t, f * 0.29f, amp * 0.35f, tau * 1.4f); // the plate itself
            Noise(d, r, t, amp * 0.5f, 0.004f, 10000f, 2500f, 0.0003f);
        }

        /// <summary>Steel plates and chain links knocking together.</summary>
        public static AudioClip Armor(int seed, int hits, float spread, float bright)
        {
            var r = new System.Random(seed);
            float[] d = Buf(spread + 0.3f);
            for (int h = 0; h < hits; h++)
            {
                float t = h == 0 ? 0f : Rand(r) * spread;
                float amp = Mathf.Lerp(1f, 0.4f, (float)h / hits) * Mathf.Lerp(0.7f, 1f, Rand(r));
                Clank(d, r, t, amp, bright);
            }
            return Make("penitent_armor_" + seed, d, 0.9f);
        }

        /// <summary>Heavy armoured boot / body hitting stone.</summary>
        public static AudioClip Boot(int seed, float weight)
        {
            var r = new System.Random(seed);
            float[] d = Buf(0.35f * weight);
            Sweep(d, 0f, Mathf.Lerp(120f, 150f, Rand(r)) / Mathf.Sqrt(weight), 42f / Mathf.Sqrt(weight), 1f, 0.05f * weight);
            Noise(d, r, 0f, 0.55f, 0.014f * weight, 700f, 60f);          // dull body
            Noise(d, r, 0.002f, 0.22f, 0.007f, 7000f, 1800f, 0.0005f);   // stone grit
            return Make("penitent_boot_" + seed, d, 0.95f);
        }

        /// <summary>Cape and cloth whoosh.</summary>
        public static AudioClip Cloth(int seed, float dur)
        {
            var r = new System.Random(seed);
            float[] d = Buf(dur);
            float aLp = 1f - Mathf.Exp(-2f * Mathf.PI * 3200f / SR);
            float aHp = 1f - Mathf.Exp(-2f * Mathf.PI * 500f / SR);
            float yLp = 0f, yHp = 0f, flutter = 1f;
            for (int i = 0; i < d.Length; i++)
            {
                float p = (float)i / d.Length;
                float env = p < 0.3f ? Mathf.SmoothStep(0f, 1f, p / 0.3f) : Mathf.Pow(1f - (p - 0.3f) / 0.7f, 2f);
                if (i % 220 == 0) flutter = Mathf.Lerp(0.55f, 1f, Rand(r));
                float x = Rand(r) * 2f - 1f;
                yLp += aLp * (x - yLp);
                yHp += aHp * (yLp - yHp);
                d[i] = (yLp - yHp) * env * flutter;
            }
            return Make("penitent_cloth_" + seed, d, 0.8f);
        }

        /// <summary>Metallic "shing" and ring of a large blade.</summary>
        public static AudioClip Ring(int seed)
        {
            var r = new System.Random(seed);
            float[] d = Buf(0.7f);
            Noise(d, r, 0f, 0.5f, 0.03f, 12000f, 4000f, 0.004f); // edge scrape
            float f = Mathf.Lerp(2500f, 3200f, Rand(r));
            float t0 = 0.02f;
            Partial(d, t0, f, 1f, 0.22f, 0.004f);
            Partial(d, t0, f * 1.004f, 0.7f, 0.22f, 0.004f); // slow beating shimmer
            Partial(d, t0, f * 1.51f, 0.5f, 0.15f, 0.004f);
            Partial(d, t0, f * 2.13f, 0.35f, 0.1f, 0.004f);
            Partial(d, t0, f * 2.98f, 0.2f, 0.07f, 0.004f);
            return Make("penitent_ring_" + seed, d, 0.7f);
        }

        /// <summary>Wet, crunchy blade-into-body impact.</summary>
        public static AudioClip Flesh(int seed)
        {
            var r = new System.Random(seed);
            float[] d = Buf(0.4f);
            Sweep(d, 0f, 100f, 38f, 0.9f, 0.07f);
            Noise(d, r, 0f, 1f, 0.05f, 1200f, 150f);
            for (int k = 0; k < 14; k++) // bone-like crackle
                Noise(d, r, Rand(r) * 0.08f, Mathf.Lerp(0.2f, 0.6f, Rand(r)), 0.003f, 5000f, 800f, 0.0002f);
            Noise(d, r, 0.015f, 0.35f, 0.09f, 600f, 120f, 0.01f); // squelch tail
            return Make("penitent_flesh_" + seed, d, 0.95f);
        }

        /// <summary>Armoured body collapsing onto the floor.</summary>
        public static AudioClip Collapse(int seed)
        {
            var r = new System.Random(seed);
            float[] d = Buf(1.1f);
            Sweep(d, 0f, 110f, 38f, 1f, 0.09f);
            Noise(d, r, 0f, 0.6f, 0.03f, 800f, 60f);
            Sweep(d, 0.22f, 95f, 35f, 0.8f, 0.1f);
            Noise(d, r, 0.22f, 0.5f, 0.03f, 700f, 60f);
            for (int h = 0; h < 12; h++)
            {
                float t = Mathf.Pow(Rand(r), 1.6f) * 0.55f;
                Clank(d, r, t, Mathf.Lerp(0.6f, 0.25f, t / 0.55f), 0.8f);
            }
            return Make("penitent_collapse_" + seed, d, 0.95f);
        }

        // ---- small Freeverb-style reverb, baked into a copy of the clip with its tail appended

        private class Comb
        {
            private readonly float[] buf; private int idx; private float store;
            private readonly float feedback, damp;
            public Comb(int len, float feedback, float damp) { buf = new float[Mathf.Max(1, len)]; this.feedback = feedback; this.damp = damp; }
            public float Process(float x)
            {
                float y = buf[idx];
                store = y * (1f - damp) + store * damp;
                buf[idx] = x + store * feedback;
                idx = (idx + 1) % buf.Length;
                return y;
            }
        }

        private class AllPass
        {
            private readonly float[] buf; private int idx;
            public AllPass(int len) { buf = new float[Mathf.Max(1, len)]; }
            public float Process(float x)
            {
                float y = buf[idx];
                buf[idx] = x + y * 0.5f;
                idx = (idx + 1) % buf.Length;
                return y - x;
            }
        }

        private static readonly int[] CombLens = { 1557, 1617, 1491, 1422, 1277, 1356 };
        private static readonly int[] AllPassLens = { 556, 441, 341 };

        public static AudioClip AddReverb(AudioClip dry, float amount)
        {
            if (dry.loadType == AudioClipLoadType.Streaming) return null;
            int ch = dry.channels, sr = dry.frequency, frames = dry.samples;
            var src = new float[frames * ch];
            if (!dry.GetData(src, 0)) return null;

            float scale = sr / 44100f;
            float tailSeconds = Mathf.Lerp(0.5f, 1.2f, amount);
            int tail = (int)(tailSeconds * sr);
            int pre = (int)(0.018f * sr);
            int outFrames = frames + tail;
            var dst = new float[outFrames * ch];
            float feedback = Mathf.Lerp(0.74f, 0.84f, amount);
            float wetGain = amount * 0.45f;

            for (int c = 0; c < ch; c++)
            {
                int spread = c * 23; // slightly different room per channel for width
                var combs = new Comb[CombLens.Length];
                for (int i = 0; i < combs.Length; i++) combs[i] = new Comb((int)((CombLens[i] + spread) * scale), feedback, 0.4f);
                var aps = new AllPass[AllPassLens.Length];
                for (int i = 0; i < aps.Length; i++) aps[i] = new AllPass((int)((AllPassLens[i] + spread) * scale));

                for (int f = 0; f < outFrames; f++)
                {
                    float x = f < frames ? src[f * ch + c] : 0f;
                    int fp = f - pre;
                    float xin = fp >= 0 && fp < frames ? src[fp * ch + c] : 0f;
                    float acc = 0f;
                    for (int i = 0; i < combs.Length; i++) acc += combs[i].Process(xin * 0.02f);
                    for (int i = 0; i < aps.Length; i++) acc = aps[i].Process(acc);
                    float fadeTail = f >= frames ? 1f - (float)(f - frames) / tail : 1f;
                    dst[f * ch + c] = x + acc * wetGain * 6f * fadeTail;
                }
            }

            float pk = 0f;
            for (int i = 0; i < dst.Length; i++) pk = Mathf.Max(pk, Mathf.Abs(dst[i]));
            if (pk > 1f) for (int i = 0; i < dst.Length; i++) dst[i] /= pk;

            var wet = AudioClip.Create(dry.name + "_cathedral", outFrames, ch, sr, false);
            wet.SetData(dst, 0);
            return wet;
        }
    }
}

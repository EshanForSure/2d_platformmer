#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Gives the Player the censer's ignition animations from the game's own art, with the teal miasma effect:
//   ignite          - lighting the censer on the ground (Q)
//   ignite_air      - lighting it in the air
//   ignition_strike - the swing round the body with the teal crescent, used as the parry (F)
// and stores the quench effect (ignite going out) on the IgniteFx component.
//
// Like the heavy attacks, the sheets share frame numbers and the feet as origin, so frame N of the body is shown together
// with frame N of the weapon and the miasma. This edits the existing Player in place.
// Menu: Tools > Penitent > Attach Ignition Animations
public static class PenitentIgniteBuilder
{
    private class Def
    {
        public string clip, body, weapon, miasma;   // sheet names relative to the _TEMP sprite folder, without ".png"
        public float duration;
        public string field;                        // the PlayerController field that plays it
        public int keyFrame, cancelFrame;
        public float blendIn;
    }

    private static readonly Def[] Defs =
    {
        new Def
        {
            clip = "ignite", field = "igniteAnim", duration = 0.9f, keyFrame = 12, cancelFrame = 24, blendIn = 0.06f,
            body = "TPO_WPN01_groundedIgnition_armor00",
            weapon = "MiasmaCenser/TPO_WPN01_groundedIgnition_censerAndMiasmaVFX",   // the censer and its teal smoke in one sheet
        },
        new Def
        {
            clip = "ignite_air", field = "igniteAirAnim", duration = 0.5f, keyFrame = 6, cancelFrame = 11, blendIn = 0.05f,
            body = "TPO_WPN01_airIgnition_armor00",
            weapon = "TPO_WPN01_airIgnition_weapon",
            miasma = "MiasmaCenser/TPO_WPN01_airIgnition_MiasmaVFX",
        },
        new Def
        {
            clip = "ignition_strike", field = "parry", duration = 0.62f, keyFrame = 8, cancelFrame = 15, blendIn = 0.04f,
            body = "TPO_WPN01_ignitionStrike_armor00",
            weapon = "TPO_WPN01_ignitionStrike_censer",
            miasma = "MiasmaCenser/TPO_WPN01_ignitionStrike_MiasmaVFX",
        },
    };

    private const string Quench = "MiasmaCenser/TPO_WPN01_ignitionStrike_quenchMiasmaVFX";

    [MenuItem("Tools/Penitent/Attach Ignition Animations")]
    public static void AttachFromMenu()
    {
        var log = new List<string>();
        Attach(log);
        Debug.Log("Ignition animations:\n" + string.Join("\n", log));
    }

    public static string Attach(List<string> log)
    {
        var anim = Object.FindFirstObjectByType<SpriteAnimator>();
        if (anim == null)
        {
            log.Add("No SpriteAnimator in the open scene - open SampleScene first.");
            return string.Join("\n", log);
        }

        MethodInfo slice = typeof(PenitentHeavyAttackBuilder).GetMethod("Slice", BindingFlags.NonPublic | BindingFlags.Static);
        if (slice == null)
        {
            log.Add("PenitentHeavyAttackBuilder.Slice not found.");
            return string.Join("\n", log);
        }

        Directory.CreateDirectory("Assets/Penitent/Baked/Heavy");
        Sprite[] Cut(string sheet, string tag) => string.IsNullOrEmpty(sheet) ? null : (Sprite[])slice.Invoke(null, new object[] { sheet, tag, log });

        var so = new SerializedObject(anim);
        EnsureTarget(so, anim, "overlayTarget", "HeavyWeapon", log);
        EnsureTarget(so, anim, "miasmaTarget", "HeavyMiasma", log);
        SerializedProperty clips = so.FindProperty("clips");

        var pc = anim.GetComponent<PlayerController>();
        var pso = pc != null ? new SerializedObject(pc) : null;

        foreach (Def d in Defs)
        {
            Sprite[] body = Cut(d.body, d.clip + "_body");
            if (body == null || body.Length == 0)
            {
                log.Add("SKIPPED " + d.clip + ": no body frames for " + d.body);
                continue;
            }

            Sprite[] weapon = Cut(d.weapon, d.clip + "_weapon");
            Sprite[] miasma = Cut(d.miasma, d.clip + "_miasma");

            SerializedProperty element = FindOrAddClip(clips, d.clip);
            element.FindPropertyRelative("name").stringValue = d.clip;
            element.FindPropertyRelative("frameTime").floatValue = d.duration / body.Length;
            SetSprites(element.FindPropertyRelative("frames"), body.ToList());
            SetSprites(element.FindPropertyRelative("overlayFrames"), Enumerable.Range(0, body.Length).Select(i => Pick(weapon, i)).ToList());
            SetSprites(element.FindPropertyRelative("fxFrames"), new List<Sprite>());   // no orange flame: the ignition look is teal
            SetSprites(element.FindPropertyRelative("miasmaFrames"), Enumerable.Range(0, body.Length).Select(i => Pick(miasma, i)).ToList());

            log.Add(d.clip + ": " + body.Length + " frames (weapon " + (weapon == null ? 0 : weapon.Count(x => x != null)) +
                    ", miasma " + (miasma == null ? 0 : miasma.Count(x => x != null)) + ")");

            if (pso != null)
            {
                SerializedProperty p = pso.FindProperty(d.field);
                if (p != null)
                {
                    p.FindPropertyRelative("clip").stringValue = d.clip;
                    p.FindPropertyRelative("startFrame").intValue = 0;
                    p.FindPropertyRelative("endFrame").intValue = body.Length - 1;
                    p.FindPropertyRelative("duration").floatValue = d.duration;
                    p.FindPropertyRelative("keyFrame").intValue = Mathf.Clamp(d.keyFrame, 0, body.Length - 1);
                    p.FindPropertyRelative("cancelFrame").intValue = Mathf.Clamp(d.cancelFrame, 0, body.Length - 1);
                    p.FindPropertyRelative("blendIn").floatValue = d.blendIn;
                    log.Add("PlayerController." + d.field + " plays '" + d.clip + "'.");
                }
                else
                {
                    log.Add("PlayerController has no field '" + d.field + "' - wait for the recompile and run this again.");
                }
            }
        }

        so.ApplyModifiedPropertiesWithoutUndo();
        if (pso != null) pso.ApplyModifiedPropertiesWithoutUndo();

        // The quench effect lives on the IgniteFx component, so the Player has to carry it in the scene.
        Sprite[] quench = Cut(Quench, "quench_miasma");
        IgniteFx fx = anim.GetComponent<IgniteFx>();
        if (fx == null) fx = anim.gameObject.AddComponent<IgniteFx>();
        var fso = new SerializedObject(fx);
        SerializedProperty q = fso.FindProperty("quenchFrames");
        if (q != null && quench != null)
        {
            var list = quench.Where(s => s != null).ToList();
            q.arraySize = list.Count;
            for (int i = 0; i < list.Count; i++) q.GetArrayElementAtIndex(i).objectReferenceValue = list[i];
            fso.ApplyModifiedPropertiesWithoutUndo();
            log.Add("IgniteFx: quench effect " + list.Count + " frames.");
        }
        else
        {
            log.Add("IgniteFx: quench effect not set (" + (quench == null ? "sheet missing" : "field missing") + ").");
        }

        EditorSceneManager.MarkSceneDirty(anim.gameObject.scene);
        EditorSceneManager.SaveScene(anim.gameObject.scene);
        AssetDatabase.SaveAssets();
        return string.Join("\n", log);
    }

    private static void EnsureTarget(SerializedObject so, SpriteAnimator anim, string field, string childName, List<string> log)
    {
        SerializedProperty prop = so.FindProperty(field);
        if (prop == null || prop.objectReferenceValue != null) return;

        Transform child = anim.transform.Find(childName);
        SpriteRenderer sr = child != null ? child.GetComponent<SpriteRenderer>() : null;
        if (sr != null)
        {
            prop.objectReferenceValue = sr;
            log.Add("Wired " + field + " to " + childName + ".");
        }
        else
        {
            log.Add("No " + childName + " child found for " + field + ".");
        }
    }

    private static Sprite Pick(Sprite[] set, int index)
    {
        return set != null && index >= 0 && index < set.Length ? set[index] : null;
    }

    private static void SetSprites(SerializedProperty array, List<Sprite> sprites)
    {
        // A layer with no sprite at all is left empty, so the animator hides it for this clip.
        bool any = sprites.Any(s => s != null);
        array.arraySize = any ? sprites.Count : 0;
        if (!any) return;

        for (int i = 0; i < sprites.Count; i++)
        {
            array.GetArrayElementAtIndex(i).objectReferenceValue = sprites[i];
        }
    }

    private static SerializedProperty FindOrAddClip(SerializedProperty clips, string name)
    {
        for (int i = 0; i < clips.arraySize; i++)
        {
            SerializedProperty e = clips.GetArrayElementAtIndex(i);
            if (e.FindPropertyRelative("name").stringValue == name) return e;
        }

        clips.arraySize++;
        return clips.GetArrayElementAtIndex(clips.arraySize - 1);
    }
}
#endif

#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Gives the Player the heal animation from the game's own art: the Penitent with the heavy weapon crushing the flask,
// with the healing VFX sheet (the red effect) playing on the flame layer.
//
// Like the heavy attacks, the sheets share frame numbers and the feet as origin, so frame N of the body is shown
// together with frame N of the weapon and of the effect. This edits the existing Player in place.
// Menu: Tools > Penitent > Attach Heal Animation
public static class PenitentHealBuilder
{
    private const string ClipName = "heal";
    private const string Body = "TPO_healingVFX_revamp_heavyWeapon_armor00";
    private const string Weapon = "TPO_healingVFX_revamp_heavyWeapon_censer";
    private const string Vfx = "TPO_healingVFX_revamp_VFX";

    private const float Duration = 1.1f;
    private const int KeyFrame = 9;      // the crush: health arrives and the red burst fires here
    private const int CancelFrame = 24;  // from here you can run, dash or attack out of the heal

    [MenuItem("Tools/Penitent/Attach Heal Animation")]
    public static void AttachFromMenu()
    {
        var log = new List<string>();
        Attach(log);
        Debug.Log("Heal animation:\n" + string.Join("\n", log));
    }

    public static string Attach(List<string> log)
    {
        var anim = Object.FindFirstObjectByType<SpriteAnimator>();
        if (anim == null)
        {
            log.Add("No SpriteAnimator in the open scene - open SampleScene first.");
            return string.Join("\n", log);
        }

        // The slicing helper of the heavy-attack builder: cuts a sheet into whole frames using its json data.
        MethodInfo slice = typeof(PenitentHeavyAttackBuilder).GetMethod("Slice", BindingFlags.NonPublic | BindingFlags.Static);
        if (slice == null)
        {
            log.Add("PenitentHeavyAttackBuilder.Slice not found.");
            return string.Join("\n", log);
        }

        Directory.CreateDirectory("Assets/Penitent/Baked/Heavy");
        Sprite[] Cut(string sheet, string tag) => (Sprite[])slice.Invoke(null, new object[] { sheet, tag, log });

        Sprite[] body = Cut(Body, "heal_body");
        if (body == null || body.Length == 0)
        {
            log.Add("SKIPPED: no body frames for " + Body);
            return string.Join("\n", log);
        }

        Sprite[] weapon = Cut(Weapon, "heal_weapon");
        Sprite[] vfx = Cut(Vfx, "heal_vfx");

        var so = new SerializedObject(anim);

        // Make sure the weapon and effect layers are wired (the heavy attacks normally did this already).
        EnsureTarget(so, anim, "overlayTarget", "HeavyWeapon", log);
        EnsureTarget(so, anim, "fxTarget", "HeavyFx", log);

        SerializedProperty clips = so.FindProperty("clips");
        SerializedProperty element = FindOrAddClip(clips, ClipName);
        element.FindPropertyRelative("name").stringValue = ClipName;
        element.FindPropertyRelative("frameTime").floatValue = Duration / body.Length;
        SetSprites(element.FindPropertyRelative("frames"), body.ToList());
        SetSprites(element.FindPropertyRelative("overlayFrames"), Enumerable.Range(0, body.Length).Select(i => Pick(weapon, i)).ToList());
        SetSprites(element.FindPropertyRelative("fxFrames"), new List<Sprite>());   // the sheet's own effect is green: only the red burst in code is used
        SetSprites(element.FindPropertyRelative("miasmaFrames"), new List<Sprite>());
        so.ApplyModifiedPropertiesWithoutUndo();

        log.Add(ClipName + ": " + body.Length + " frames (weapon " + (weapon == null ? 0 : weapon.Count(x => x != null)) +
                ", red effect " + (vfx == null ? 0 : vfx.Count(x => x != null)) + ")");

        var pc = anim.GetComponent<PlayerController>();
        if (pc != null)
        {
            var pso = new SerializedObject(pc);
            SerializedProperty p = pso.FindProperty("healAnim");
            if (p != null)
            {
                p.FindPropertyRelative("clip").stringValue = ClipName;
                p.FindPropertyRelative("startFrame").intValue = 0;
                p.FindPropertyRelative("endFrame").intValue = body.Length - 1;
                p.FindPropertyRelative("duration").floatValue = Duration;
                p.FindPropertyRelative("keyFrame").intValue = Mathf.Clamp(KeyFrame, 0, body.Length - 1);
                p.FindPropertyRelative("cancelFrame").intValue = Mathf.Clamp(CancelFrame, 0, body.Length - 1);
                p.FindPropertyRelative("blendIn").floatValue = 0.06f;
                pso.ApplyModifiedPropertiesWithoutUndo();
                log.Add("PlayerController: heal now plays the '" + ClipName + "' clip (crush on frame " + KeyFrame + ").");
            }
            else
            {
                log.Add("PlayerController has no 'healAnim' field yet - wait for the recompile and run this again.");
            }
        }

        EditorSceneManager.MarkSceneDirty(anim.gameObject.scene);
        EditorSceneManager.SaveScene(anim.gameObject.scene);
        AssetDatabase.SaveAssets();
        return string.Join("\n", log);
    }

    private static void EnsureTarget(SerializedObject so, SpriteAnimator anim, string field, string childName, List<string> log)
    {
        SerializedProperty prop = so.FindProperty(field);
        if (prop == null || prop.objectReferenceValue != null)
        {
            return;
        }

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
        if (!any)
        {
            return;
        }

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
            if (e.FindPropertyRelative("name").stringValue == name)
            {
                return e;
            }
        }

        clips.arraySize++;
        return clips.GetArrayElementAtIndex(clips.arraySize - 1);
    }
}
#endif

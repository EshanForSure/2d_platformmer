#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Gives the Player a wall-slide animation from the game's own art: the Penitent riding down a wall ("wallRide").
//
// The sheet is cut into whole frames with the json data that ships next to it (the slicing helper of the heavy-attack
// builder) and stored as one SpriteAnimator clip called "wall_slide". The PlayerController loops that clip while the
// player is hanging on a ClingWall. This edits the existing Player in place.
// Menu: Tools > Penitent > Attach Wall Slide Animation
public static class PenitentWallSlideBuilder
{
    private const string ClipName = "wall_slide";
    private const string Body = "TPO_wallRide";
    private const float FrameTime = 0.045f;   // seconds per frame while the clip loops

    [MenuItem("Tools/Penitent/Attach Wall Slide Animation")]
    public static void AttachFromMenu()
    {
        var log = new List<string>();
        Attach(log);
        Debug.Log("Wall slide animation:\n" + string.Join("\n", log));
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
        var body = (Sprite[])slice.Invoke(null, new object[] { Body, ClipName + "_body", log });
        if (body == null || body.Length == 0)
        {
            log.Add("SKIPPED: no body frames for " + Body);
            return string.Join("\n", log);
        }

        var so = new SerializedObject(anim);
        SerializedProperty clips = so.FindProperty("clips");
        SerializedProperty element = FindOrAddClip(clips, ClipName);
        element.FindPropertyRelative("name").stringValue = ClipName;
        element.FindPropertyRelative("frameTime").floatValue = FrameTime;

        SerializedProperty frames = element.FindPropertyRelative("frames");
        frames.arraySize = body.Length;
        for (int i = 0; i < body.Length; i++)
        {
            frames.GetArrayElementAtIndex(i).objectReferenceValue = body[i];
        }

        // Only the body: no weapon, flame or smoke layer, so the animator hides those while sliding (like the dash).
        element.FindPropertyRelative("overlayFrames").arraySize = 0;
        element.FindPropertyRelative("fxFrames").arraySize = 0;
        element.FindPropertyRelative("miasmaFrames").arraySize = 0;
        so.ApplyModifiedPropertiesWithoutUndo();

        log.Add(ClipName + ": " + body.Length + " frames, " + FrameTime + "s per frame.");

        EditorSceneManager.MarkSceneDirty(anim.gameObject.scene);
        EditorSceneManager.SaveScene(anim.gameObject.scene);
        AssetDatabase.SaveAssets();
        return string.Join("\n", log);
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

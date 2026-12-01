using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class AddFxClips
{
    public static string Run()
    {
        var log = new List<string>();
        EviternoSlicer.ClearCache();
        var scene = EditorSceneManager.OpenScene("Assets/Scenes/EviternoArena.unity", OpenSceneMode.Single);
        var boss = Object.FindFirstObjectByType<EviternoBoss>();
        if (boss == null) return "no EviternoBoss in scene";
        var clips = new List<EviternoBoss.Clip>();
        foreach (var k in EviternoSlicer.AllClipNames())
            clips.Add(new EviternoBoss.Clip { name = k, frames = EviternoSlicer.Get(k, log) });
        boss.clips = clips.ToArray();
        EditorUtility.SetDirty(boss);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        return string.Join("\n", log) + "\nclips on boss: " + boss.clips.Length;
    }
}

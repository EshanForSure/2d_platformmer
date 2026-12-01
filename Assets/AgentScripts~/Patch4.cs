using System.IO;
using UnityEngine;

public static class Patch4
{
    public static string Run()
    {
        string p = Application.dataPath + "/Scripts/Editor/EviternoSlicer.cs";
        string s = File.ReadAllText(p);
        string a = "imp.spriteAlignment = (int)SpriteAlignment.BottomCenter;";
        if (s.IndexOf(a) < 0) return "marker missing";
        s = s.Replace(a, "var ts = new TextureImporterSettings(); imp.ReadTextureSettings(ts); ts.spriteAlignment = (int)SpriteAlignment.BottomCenter; imp.SetTextureSettings(ts);");
        File.WriteAllText(p, s);
        return "ok";
    }
}

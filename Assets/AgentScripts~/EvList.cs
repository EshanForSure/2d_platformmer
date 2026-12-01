using System.IO;
using System.Linq;
using UnityEngine;

public static class EvList
{
    public static string Scripts()
    {
        var root = Path.Combine(Application.dataPath, "Scripts");
        var files = Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories)
            .Select(f => f.Substring(root.Length + 1).Replace('\\', '/') + " (" + new FileInfo(f).Length / 1024 + "KB)");
        var scenes = Directory.GetFiles(Path.Combine(Application.dataPath, "Scenes"), "*.unity").Select(Path.GetFileName);
        return string.Join("\n", files) + "\n--scenes--\n" + string.Join("\n", scenes);
    }
}

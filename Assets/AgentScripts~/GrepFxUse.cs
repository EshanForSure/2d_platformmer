using System.IO;
using System.Text;
using UnityEngine;

public static class GrepFxUse
{
    public static string Run()
    {
        var sb = new StringBuilder();
        var lines = File.ReadAllLines(Application.dataPath + "/Scripts/EviternoBoss.cs");
        for (int i = 0; i < lines.Length; i++)
        {
            string l = lines[i];
            if (l.Contains("Fx(\"") || l.Contains("IEnumerator ") || l.Contains("EviternoFx.") )
                sb.Append(i + 1).Append(": ").Append(l.Trim().Length > 170 ? l.Trim().Substring(0, 170) : l.Trim()).Append('\n');
        }
        return sb.ToString();
    }
}

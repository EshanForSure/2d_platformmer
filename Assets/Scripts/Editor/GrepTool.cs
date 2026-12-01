#if UNITY_EDITOR
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;

public static class GrepTool
{
    public static string Grep(string file, string pattern)
    {
        var sb = new StringBuilder();
        var lines = File.ReadAllLines(file);
        var re = new Regex(pattern);
        for (int i = 0; i < lines.Length; i++)
            if (re.IsMatch(lines[i])) sb.AppendLine((i + 1) + ": " + lines[i].Trim());
        return sb.ToString();
    }

    public static string Range(string file, int from, int to)
    {
        var sb = new StringBuilder();
        var lines = File.ReadAllLines(file);
        for (int i = from - 1; i < to && i < lines.Length; i++)
            sb.AppendLine((i + 1) + ": " + lines[i]);
        return sb.ToString();
    }

    // Replaces exactly one occurrence of 'oldText' (matched ignoring CR/LF differences) with 'newText'.
    public static string Replace(string file, string oldText, string newText)
    {
        string raw = File.ReadAllText(file);
        bool crlf = raw.Contains("\r\n");
        string text = raw.Replace("\r\n", "\n");
        string o = oldText.Replace("\r\n", "\n");
        string n = newText.Replace("\r\n", "\n");
        int idx = text.IndexOf(o);
        if (idx < 0) return "NOT FOUND";
        if (text.IndexOf(o, idx + 1) >= 0) return "NOT UNIQUE";
        text = text.Substring(0, idx) + n + text.Substring(idx + o.Length);
        if (crlf) text = text.Replace("\n", "\r\n");
        File.WriteAllText(file, text);
        AssetDatabase.Refresh();
        return "replaced";
    }
}
#endif

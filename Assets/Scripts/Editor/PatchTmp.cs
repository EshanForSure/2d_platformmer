#if UNITY_EDITOR
using System.IO;
using System.Text;
using UnityEngine;

public static class PatchTmp
{
    class Patcher
    {
        public string path, text; public StringBuilder log; public bool ok = true;
        public Patcher(string p, StringBuilder l) { path = p; log = l; text = File.ReadAllText(p).Replace("\r\n", "\n"); }
        public void R(string a, string b)
        {
            a = a.Replace("\r\n", "\n"); b = b.Replace("\r\n", "\n");
            int n = 0, i = 0;
            while ((i = text.IndexOf(a, i)) >= 0) { n++; i += a.Length; }
            if (n != 1) { ok = false; log.AppendLine(path + " COUNT " + n + ": " + a.Substring(0, System.Math.Min(70, a.Length))); return; }
            text = text.Replace(a, b);
        }
        public void Save()
        {
            if (!ok) { log.AppendLine(path + ": NOT SAVED"); return; }
            File.WriteAllText(path, text.Replace("\n", "\r\n"));
            log.AppendLine(path + ": saved");
        }
    }

    public static string Run()
    {
        var sb = new StringBuilder();

        // ---------------- DashTrail: afterimages along a path
        var d = new Patcher("Assets/Scripts/DashTrail.cs", sb);
        d.R("    private void Spawn()\n    {\n        if (body == null || body.sprite == null)",
            "    private void Spawn()\n    {\n        SpawnAt(transform.position, 0f);\n    }\n\n    /// <summary>Leaves a line of blue afterimages from 'from' to 'to' (used by the teleport, which jumps instantly).</summary>\n    public void Path(Vector3 from, Vector3 to, float step)\n    {\n        float len = Vector3.Distance(from, to);\n        int n = Mathf.Clamp(Mathf.CeilToInt(len / Mathf.Max(0.1f, step)), 2, 14);\n        for (int i = 0; i < n; i++)\n        {\n            float t = i / (float)(n - 1);\n            SpawnAt(Vector3.Lerp(from, to, t), (1f - t) * lifetime * 0.6f);   // the ones near the start are older, so they fade first\n        }\n    }\n\n    private void SpawnAt(Vector3 pos, float startAge)\n    {\n        if (body == null || body.sprite == null)");
        d.R("        a.age = 0f;\n        a.root.transform.position = transform.position;",
            "        a.age = startAge;\n        a.root.transform.position = pos;");
        d.R("sr.transform.localPosition = a.root.transform.InverseTransformPoint(src.transform.position);",
            "sr.transform.localPosition = a.root.transform.InverseTransformPoint(src.transform.position - transform.position + pos);");
        d.Save();

        // ---------------- PlayerController
        var p = new Patcher("Assets/Scripts/PlayerController.cs", sb);
        p.R("            // GROUND CHECK: the dash (slide) can only start while standing on the ground\n            StartDash(move);\n        }\n",
            "            // GROUND CHECK: the dash (slide) can only start while standing on the ground\n            StartDash(move);\n        }\n        else if (dashNow && !isGrounded && clock >= teleportReadyTime)\n        {\n            // Shift in the air = the same teleport as E, towards the direction held (or the way we face)\n            if (Mathf.Abs(move) > 0.1f) SetFacing(move > 0f);\n            StartTeleport();\n        }\n");
        p.R("                if (!isGrounded)\n                {\n                    buffered = Buffered.None; // GROUND CHECK: a dash buffered in the air is dropped\n                    return false;\n                }\n",
            "                if (!isGrounded)\n                {\n                    buffered = Buffered.None;\n                    if (clock < teleportReadyTime) return false;   // a dash pressed in the air becomes the teleport\n                    if (Mathf.Abs(move) > 0.1f) SetFacing(move > 0f);\n                    ExitAction();\n                    StartTeleport();\n                    return true;\n                }\n");
        p.R("        Vector2 target = rb.position + new Vector2(direction * distance, 0f);",
            "        Vector3 trailFrom = transform.position;\n        Vector2 target = rb.position + new Vector2(direction * distance, 0f);");
        p.R("        transform.position = new Vector3(target.x, target.y, transform.position.z);\n        Physics2D.SyncTransforms();\n    }",
            "        transform.position = new Vector3(target.x, target.y, transform.position.z);\n        Physics2D.SyncTransforms();\n        if (dashTrail != null) dashTrail.Path(trailFrom, transform.position, 0.7f);   // blue trail, like the slide\n    }");
        p.Save();
        return sb.ToString();
    }
}
#endif

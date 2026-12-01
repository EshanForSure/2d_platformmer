using System;
using System.Collections;
using System.Reflection;
using UnityEngine;

public static class EvTest
{
    const BindingFlags F = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

    public static string Status()
    {
        var b = UnityEngine.Object.FindAnyObjectByType<EviternoBoss>();
        if (b == null) return "no boss";
        var p = UnityEngine.Object.FindAnyObjectByType<PlayerController>();
        return "state=" + b.CurrentState + " phase=" + b.Phase + " hp=" + b.CurrentHealth + " bossX=" + b.transform.position.x.ToString("F1") +
               " playerX=" + (p != null ? p.transform.position.x.ToString("F1") : "none") + " timeScale=" + Time.timeScale;
    }

    // stops the boss's own loop, runs one named attack, optionally slows time so screenshots can catch it
    public static string Trigger(string method, float timeScale)
    {
        var b = UnityEngine.Object.FindAnyObjectByType<EviternoBoss>();
        if (b == null) return "no boss";
        var t = typeof(EviternoBoss);
        var mr = t.GetField("mainRoutine", F);
        var co = mr.GetValue(b) as Coroutine;
        if (co != null) b.StopCoroutine(co);
        var m = t.GetMethod(method, F);
        if (m == null) return "no method " + method;
        b.StartCoroutine((IEnumerator)m.Invoke(b, null));
        Time.timeScale = timeScale;
        return "started " + method + " at scale " + timeScale;
    }

    public static string Scale(float s) { Time.timeScale = s; return "scale " + s; }

    public static string Damage(int n)
    {
        var b = UnityEngine.Object.FindAnyObjectByType<EviternoBoss>();
        if (b == null) return "no boss";
        b.TakeDamage(n, 1f);
        return Status();
    }
}

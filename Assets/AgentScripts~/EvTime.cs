using UnityEngine;

public static class EvTime
{
    public static string Now()
    {
        var b = UnityEngine.Object.FindAnyObjectByType<EviternoBoss>();
        return "time=" + Time.time.ToString("F2") + " frame=" + Time.frameCount + " scale=" + Time.timeScale +
               " paused=" + UnityEditor.EditorApplication.isPaused + " bossState=" + (b != null ? b.CurrentState.ToString() : "none");
    }
}

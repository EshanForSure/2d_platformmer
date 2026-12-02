// Set by the title screen's level-select, read once by the level that loads next.
public static class LevelSelect
{
    public enum StartPoint { Normal, Eviterno }

    public static StartPoint Pending = StartPoint.Normal;

    // true exactly once if the player picked the Eviterno hallway
    public static bool ConsumeEviterno()
    {
        bool v = Pending == StartPoint.Eviterno;
        Pending = StartPoint.Normal;
        return v;
    }
}

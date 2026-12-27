namespace RatLab.Practice;

internal enum Course { Sprint = 1, Escape, Rescue, Capture, Sudoku, Listening, ClosingTime, Dodge, Flight, Spirit, Thunder, Layout, Swap }

internal static class TrainingRules
{
    public static bool Ready(bool host, bool localTransport, bool practice, int participants, bool inGame)
        => host && localTransport && practice && participants == 1 && inGame;

    public static int PuzzleDigit(int x, int y) => 1 + (x + 3 * y + y / 3 + 1) % 9;
    public static bool ChefCourse(Course course) => course is Course.Capture or Course.Listening or Course.ClosingTime;
    public static bool InCage(Course course, int mouse)
        => (course == Course.Rescue && (mouse == 1 || mouse == 2)) ||
           (course is Course.Sudoku or Course.Swap && mouse == 0);
}

internal sealed class ClosingTime
{
    public const int Seconds = 60;
    public const int Goal = 3;
    public int Secured { get; private set; }
    public float Elapsed { get; private set; }
    public bool Won => Secured >= Goal;
    public bool Finished => Won || Elapsed >= Seconds;
    public void Tick(float delta, int held)
    {
        if (Finished || delta <= 0)
            return;
        Elapsed = System.Math.Min(Seconds, Elapsed + delta);
        Secured = held;
    }
}

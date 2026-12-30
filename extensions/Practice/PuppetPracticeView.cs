namespace RatLab.Practice;

internal static class PuppetPracticeView
{
    internal static bool ThirdPerson { get; private set; }

    internal static void Reset() => ThirdPerson = false;

    internal static void Toggle() => ThirdPerson = !ThirdPerson;

    internal static bool Preview(RatController rat) =>
        (ThirdPerson && TrainingRules.PuppetCourse(Room.Current) || Room.Current == Course.Wisp && WispLesson.Preview) &&
        rat.IsControlled && rat == Exercises.Mice[0] && API.Round.Active;
}

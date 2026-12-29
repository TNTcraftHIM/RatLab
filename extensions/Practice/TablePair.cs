using RatLab.Advanced;

namespace RatLab.Practice;

internal static class LessonTables
{
    internal static string Caption(this TablePair pair, bool brief) => pair.Mask switch
    {
        1 => Room.Lessons["candles.long"],
        2 => Room.Lessons["candles.small"],
        3 => Room.Lessons["candles.done"],
        _ => Room.Lessons[brief ? "candles.brief" : "candles.plan"]
    };
}

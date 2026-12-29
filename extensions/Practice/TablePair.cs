using RatLab.Advanced;

namespace RatLab.Practice;

internal static class LessonTables
{
    internal static string Caption(this TablePair pair, bool chinese, bool brief) => (pair.Mask, chinese) switch
    {
        (1, true) => "还差长桌上的蜡烛  1/2",
        (2, true) => "还差双人桌上的蜡烛  1/2",
        (3, true) => "双人桌和长桌都已吹灭  2/2",
        (_, true) => brief ? "双人桌和长桌各吹一支  0/2" : "双人桌和长桌各吹灭一支蜡烛  0/2",
        (1, false) => "Blow out a candle on the long table  1/2",
        (2, false) => "Blow out a candle on a table for two  1/2",
        (3, false) => "Both candles out  2/2",
        _ => brief ? "Candles at both tables  0/2" : "Blow out a candle on a table for two and one on the long table  0/2"
    };
}

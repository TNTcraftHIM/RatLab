namespace RatLab.Practice;

// 两类桌子各有一次机会。一个物件的两个碰撞体和同桌型的第二次吹灭都不能推进。
internal enum DiningTable { Neither, Small, Long }

internal sealed class TablePair
{
    private int _mask;
    internal bool Done => _mask == 3;
    internal bool Needs(DiningTable table) => table is DiningTable.Small or DiningTable.Long && (_mask & (int)table) == 0;
    internal bool MayBlow(DiningTable table, bool revealed, bool locked, bool lit) =>
        revealed && !locked && lit && Needs(table);

    internal bool Accept(DiningTable table, bool wasLit, bool nowLit)
    {
        if (!wasLit || nowLit || !Needs(table))
            return false;
        _mask |= (int)table;
        return true;
    }

    internal string Caption(bool chinese, bool brief) => (_mask, chinese) switch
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

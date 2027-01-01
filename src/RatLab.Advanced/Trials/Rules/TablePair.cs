namespace RatLab.Advanced;

// 两类桌子各有一次机会。一个物件的两个碰撞体和同桌型的第二次吹灭都不能推进。
internal enum DiningTable { Neither, Small, Long }

internal sealed class TablePair
{
    internal int Mask { get; private set; }
    internal bool Done => Mask == 3;
    internal bool Needs(DiningTable table) => table is DiningTable.Small or DiningTable.Long && (Mask & (int)table) == 0;
    internal bool MayBlow(DiningTable table, bool revealed, bool locked, bool lit) =>
        revealed && !locked && lit && Needs(table);

    internal bool Accept(DiningTable table, bool wasLit, bool nowLit)
    {
        if (!wasLit || nowLit || !Needs(table))
            return false;
        Mask |= (int)table;
        return true;
    }
}

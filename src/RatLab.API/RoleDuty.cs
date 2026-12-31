namespace RatLab.API;

/// <summary>老鼠抽签时怎么配队，尽量每样各来一名。以后可能加值。</summary>
public enum RoleDuty
{
    /// <summary>先锋，正面牵制厨师。</summary>
    Vanguard,
    /// <summary>游侠，靠机动和情报活下来。</summary>
    Ranger,
    /// <summary>支援，帮队友或妨碍厨师。</summary>
    Support
}

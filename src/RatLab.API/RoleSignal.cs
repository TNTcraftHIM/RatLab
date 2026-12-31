namespace RatLab.API;

/// <summary>收到的一次通知。只在收到它的那次回调里用，要留下的内容自己存成字段。</summary>
public readonly struct RoleSignal
{
    private readonly IRoleWords _words;
    private readonly byte[] _data;

    internal RoleSignal(IRoleWords words, byte code, ulong ownerId, PlayerController player, byte[] data)
    {
        _words = words;
        _data = data;
        Code = code;
        OwnerId = ownerId;
        Player = player;
    }

    /// <summary>发送时写的编号，含义由作者定。</summary>
    public byte Code { get; }

    /// <summary>谁的职业发的，是他的联机编号。整局不变，死了也认得出。</summary>
    public ulong OwnerId { get; }

    /// <summary>他此刻的身体，不在场就是 null。</summary>
    public PlayerController Player { get; }

    /// <summary>读出附带的数据，类型要和发送时一样，不一样就抛异常。没带数据的通知不能读。</summary>
    public T Read<T>() where T : unmanaged => RoleData.Read<T>(_data);

    /// <summary>这个职业本局的数值，已经除以 <c>scale</c>。</summary>
    public float Number(RoleNumber number) => _words.Number(number);

    /// <summary>在本机左下角显示这个职业词表里的一行，<c>{cooldown}</c> 这样的名字会换成本局数值。</summary>
    public void Say(string key) => _words.Say(key);
}

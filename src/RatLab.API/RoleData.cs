using System;
using System.Runtime.InteropServices;

namespace RatLab.API;

// 通知附带的一小块数据。对局频道只连同一版，外部插件不同版就不进抽签，所以两端的结构总是一样。
internal static class RoleData
{
    // 作者自己定的数据，一次最多这么多字节。来源见 docs/role-api.md 的「联机」一节。
    internal const int MaxBytes = 256;

    internal static byte[] Pack<T>(in T data) where T : unmanaged
    {
        var copy = data;
        var bytes = MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(ref copy, 1));
        if (bytes.Length > MaxBytes)
            throw new ArgumentException($"{typeof(T).Name} is {bytes.Length} bytes. A role signal carries at most {MaxBytes}.");
        return bytes.ToArray();
    }

    internal static T Read<T>(byte[] bytes) where T : unmanaged
    {
        T value = default;
        var target = MemoryMarshal.AsBytes(MemoryMarshal.CreateSpan(ref value, 1));
        // 两端写的类型不一样时，字节数多半对不上。照读会得到乱数，在这里就报出来。
        if (bytes.Length != target.Length)
            throw new InvalidOperationException($"This signal carries {bytes.Length} bytes, but {typeof(T).Name} is {target.Length}.");
        bytes.CopyTo(target);
        return value;
    }
}

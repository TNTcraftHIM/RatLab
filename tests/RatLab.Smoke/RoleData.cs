using System;
using System.Runtime.InteropServices;

namespace RatLab.API;

// 模拟用的 .NET Framework 4.8 没有 MemoryMarshal。写法换成 Marshal，上限和报错照正式版。
internal static class RoleData
{
    internal const int MaxBytes = 256;

    internal static byte[] Pack<T>(in T data) where T : unmanaged
    {
        var bytes = new byte[Marshal.SizeOf<T>()];
        if (bytes.Length > MaxBytes)
            throw new ArgumentException($"{typeof(T).Name} is {bytes.Length} bytes. A role signal carries at most {MaxBytes}.");
        var pin = GCHandle.Alloc(bytes, GCHandleType.Pinned);
        try
        { Marshal.StructureToPtr(data, pin.AddrOfPinnedObject(), false); }
        finally { pin.Free(); }
        return bytes;
    }

    internal static T Read<T>(byte[] bytes) where T : unmanaged
    {
        if (bytes.Length != Marshal.SizeOf<T>())
            throw new InvalidOperationException($"This signal carries {bytes.Length} bytes, but {typeof(T).Name} is {Marshal.SizeOf<T>()}.");
        var pin = GCHandle.Alloc(bytes, GCHandleType.Pinned);
        try
        { return Marshal.PtrToStructure<T>(pin.AddrOfPinnedObject()); }
        finally { pin.Free(); }
    }
}

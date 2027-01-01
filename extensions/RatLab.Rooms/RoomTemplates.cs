using System;
using System.IO;
using System.Security;
using RatLab.MapLoader;

namespace RatLab.Rooms;

internal static partial class RoomTemplates
{
    internal const int MaxBytes = RoomLayout.MaxBytes;
    private const string HostName = "Practice";
    private const int HostRange = 0x4000_0000, SerialMask = 0x1fff_ffff;
    private static int _serial = Guid.NewGuid().GetHashCode() & SerialMask;

    // 每局使用新编号。同一文件的旧确认也不能沿用。
    internal static int NextHostCode()
    {
        _serial = (_serial + 1) & SerialMask;
        return HostRange + _serial;
    }

    internal static bool IsHostCode(int code) => code is >= HostRange and <= HostRange + SerialMask;
    internal static string HostPath(string configRoot) => Path.Combine(configRoot, "RatLab", "Layouts", HostName + ".room");

    internal static bool TryHostMap(int seed, string configRoot, out RoomPlan plan, out byte[] contents) =>
        TryHostMap(seed, configRoot, out plan, out contents, out _);

    // 每局只读一次。客机收到的是房主验证过的原始字节，文件改动留给下一局。
    internal static bool TryHostMap(int seed, string configRoot, out RoomPlan plan, out byte[] contents, out RoomImportError error)
    {
        plan = null;
        contents = null;
        if (!DirectoryReady(configRoot, out error) || !DirectoryReady(Path.Combine(configRoot, "RatLab"), out error) ||
            !RoomFile.TryLoadFile(HostPath(configRoot), out var layout, out error, HostName))
            return false;
        plan = RoomPlan.FromLayout(seed, layout);
        contents = layout.ToBytes();
        return true;
    }

    // RoomFile 已检查 Layouts 和文件自身。这里检查调用方给出的上级目录。
    private static bool DirectoryReady(string root, out RoomImportError error)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(root))
            {
                string path = Path.GetFullPath(root);
                if (path.Length > Path.GetPathRoot(path).Length)
                    path = path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                var attributes = File.GetAttributes(path);
                if ((attributes & FileAttributes.ReparsePoint) != 0)
                {
                    error = new RoomImportError(RoomImportErrorCode.ReparsePointRejected, 0, "file",
                        "The layout root cannot be a symbolic link or junction.");
                    return false;
                }
                if ((attributes & FileAttributes.Directory) != 0)
                {
                    error = null;
                    return true;
                }
            }
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException
            or ArgumentException or NotSupportedException)
        {
            error = new RoomImportError(RoomImportErrorCode.IoError, 0, "file", "Cannot read the layout directory.");
            return false;
        }
        error = new RoomImportError(RoomImportErrorCode.SourceNotFound, 0, "file", "Layout directory not found.");
        return false;
    }

    // 来源、局次和消息长度先由 RoomSync 核对。客机无需本地文件。
    internal static bool TryHostBytes(int seed, byte[] bytes, out RoomPlan plan)
    {
        plan = RoomFile.TryParseBytes(bytes, HostName, out var layout, out _) ? RoomPlan.FromLayout(seed, layout) : null;
        return plan != null;
    }

    internal static RoomPlan Decode(int seed, string name, byte[] bytes)
    {
        if (!RoomFile.TryParseBytes(bytes, name, out var layout, out var error))
            throw new InvalidDataException(error.Message);
        return RoomPlan.FromLayout(seed, layout);
    }
}

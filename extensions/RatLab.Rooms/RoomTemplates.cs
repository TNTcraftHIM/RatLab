using System;
using System.IO;
using System.Security;
using RatLab.MapLoader;

namespace RatLab.Rooms;

/// <summary>只读限制大小的纯文本布局。不含场景、可执行代码和外部资产引用。</summary>
internal static class RoomTemplates
{
    internal const int MaxBytes = RoomLayout.MaxBytes;

    public static RoomPlan Load(int seed, string name, out string warning) =>
        TryLoad(seed, name, out var plan, out warning) ? plan : RoomPlan.Generate(seed);

    internal static bool TryLoad(int seed, string name, out RoomPlan plan, out string warning, string root = null) =>
        TryRead(seed, name, root, out plan, out _, out warning, out _);

    // 仅房主读取固定文件。提议只发送这次已验证的同一份原始字节，不会再次打开路径。
    internal static bool TryHostMap(int seed, string configRoot, out RoomPlan plan, out byte[] contents) =>
        TryHostMap(seed, configRoot, out plan, out contents, out _);

    internal static bool TryHostMap(int seed, string configRoot, out RoomPlan plan, out byte[] contents, out RoomImportError error)
    {
        if (string.IsNullOrWhiteSpace(configRoot))
        {
            plan = null;
            contents = null;
            error = new RoomImportError(
                RoomImportErrorCode.SourceNotFound,
                0,
                "file",
                "Cannot locate the host config directory.");
            return false;
        }
        return TryRead(seed, "Practice", Path.Combine(configRoot, "RatLab"), out plan, out contents, out _, out error);
    }

    private static bool TryRead(
        int seed,
        string name,
        string root,
        out RoomPlan plan,
        out byte[] contents,
        out string warning,
        out RoomImportError error)
    {
        plan = null;
        contents = null;
        warning = string.Empty;
        error = null;

        if (!ValidName(name))
        {
            error = new RoomImportError(
                RoomImportErrorCode.InvalidName,
                0,
                "name",
                "Layout name must be 1 to 48 ASCII letters, digits, '_' or '-', and cannot be a Windows reserved device name (CON, NUL, PRN, AUX, COM0-COM9, LPT0-LPT9).");
            warning = error.Message;
            return false;
        }

        root ??= Path.GetDirectoryName(typeof(RoomTemplates).Assembly.Location);
        if (string.IsNullOrEmpty(root))
        {
            error = new RoomImportError(
                RoomImportErrorCode.SourceNotFound,
                0,
                "file",
                "Cannot locate the plugin directory.");
            warning = error.Message;
            return false;
        }

        string path;
        try
        {
            string fullRoot = TrimTrailingSeparators(Path.GetFullPath(root));
            var rootAttributes = File.GetAttributes(fullRoot);
            if ((rootAttributes & FileAttributes.ReparsePoint) != 0)
            {
                error = new RoomImportError(
                    RoomImportErrorCode.ReparsePointRejected,
                    0,
                    "file",
                    "Layout root directory is a symbolic link or junction. Place Layouts in a regular directory.");
                warning = error.Message;
                return false;
            }
            if ((rootAttributes & FileAttributes.Directory) == 0)
            {
                error = new RoomImportError(
                    RoomImportErrorCode.SourceNotFound,
                    0,
                    "file",
                    "Source .room file was not found.");
                warning = error.Message;
                return false;
            }

            string directory = Path.Combine(fullRoot, "Layouts");
            path = Path.Combine(directory, name + ".room");
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            error = new RoomImportError(
                RoomImportErrorCode.SourceNotFound,
                0,
                "file",
                "Source .room file was not found.");
            warning = error.Message;
            return false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException
            or ArgumentException or NotSupportedException)
        {
            error = new RoomImportError(
                RoomImportErrorCode.IoError,
                0,
                "file",
                "Cannot read the layout as a UTF-8 .room file.");
            warning = error.Message;
            return false;
        }

        if (!RoomFile.TryLoadFile(path, out var layout, out error, name))
        {
            warning = error.Message;
            return false;
        }

        plan = RoomPlan.FromLayout(seed, layout);
        contents = layout.ToBytes();
        return true;
    }

    // 客机只接收布局内容。来源、长度和时序先由 RoomSync 核对。
    internal static bool TryHostBytes(int seed, byte[] bytes, out RoomPlan plan)
    {
        if (!RoomFile.TryParseBytes(bytes, "Practice", out var layout, out _))
        {
            plan = null;
            return false;
        }
        plan = RoomPlan.FromLayout(seed, layout);
        return true;
    }

    internal static RoomPlan Decode(int seed, string name, byte[] bytes)
    {
        if (!RoomFile.TryParseBytes(bytes, name, out var layout, out var error))
            throw new InvalidDataException(error.Message);
        return RoomPlan.FromLayout(seed, layout);
    }

    private static bool ValidName(string name) => RoomFile.IsValidName(name);

    internal static RoomPlan Parse(int seed, string name, string data)
    {
        if (!RoomFile.TryParse(data, name, out var layout, out var error))
            throw new InvalidDataException(error.Message);
        return RoomPlan.FromLayout(seed, layout);
    }

    private static string TrimTrailingSeparators(string fullPath)
    {
        string pathRoot = Path.GetPathRoot(fullPath);
        int minLength = pathRoot?.Length ?? 0;
        while (fullPath.Length > minLength &&
            (fullPath[fullPath.Length - 1] == Path.DirectorySeparatorChar ||
             fullPath[fullPath.Length - 1] == Path.AltDirectorySeparatorChar))
        {
            fullPath = fullPath.Substring(0, fullPath.Length - 1);
        }
        return fullPath;
    }
}

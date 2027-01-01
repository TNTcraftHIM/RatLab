using System;
using System.IO;
using System.Security;
using System.Text;

namespace RatLab.Rooms;

/// <summary>练习副本的本地图纸。只从 Layouts 读取限长的 UTF-8 文本。</summary>
internal static class RoomTemplates
{
    internal const int MaxBytes = 1024;

    internal static bool TryLoad(int seed, string name, out RoomPlan plan, out string warning, string root)
    {
        plan = null;
        warning = string.Empty;
        try
        {
            if (!ValidName(name))
                throw new InvalidDataException("Invalid layout name.");
            if (string.IsNullOrEmpty(root))
                throw new InvalidDataException("Cannot locate the practice directory.");
            root = Path.GetFullPath(root);
            // 快捷方式传来的目录可能带末尾分隔符。检查目录本身，保留卷根的分隔符。
            if (root.Length > Path.GetPathRoot(root).Length)
                root = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string directory = Path.Combine(root, "Layouts");
            string path = Path.Combine(directory, name + ".room");
            if ((File.GetAttributes(root) & FileAttributes.ReparsePoint) != 0 ||
                (File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0 ||
                (File.GetAttributes(path) & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0)
                throw new InvalidDataException("Expected a regular file in Layouts.");

            using var reader = new BinaryReader(File.OpenRead(path));
            plan = Decode(seed, name, reader.ReadBytes(MaxBytes + 1));
            return true;
        }
        catch (InvalidDataException error)
        {
            warning = error.Message;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException
            or ArgumentException or NotSupportedException)
        {
            warning = "Cannot read the layout as a UTF-8 .room file.";
        }
        return false;
    }

    private static RoomPlan Decode(int seed, string name, byte[] bytes)
    {
        if (bytes == null || bytes.Length is <= 0 or > MaxBytes)
            throw new InvalidDataException("Expected 1 to 1024 bytes.");
        string data = new UTF8Encoding(false, true).GetString(bytes);
        if (data.Length > 0 && data[0] == '\uFEFF')
            data = data.Substring(1);
        return Parse(seed, name, data);
    }

    private static bool ValidName(string name)
    {
        if (string.IsNullOrEmpty(name) || name.Length > 48)
            return false;
        foreach (char c in name)
        {
            if (c is not (>= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '_' or '-'))
                return false;
        }
        // Windows 的设备名带文件扩展名时仍可能指向设备。
        string upper = name.ToUpperInvariant();
        return upper is not ("CON" or "NUL" or "PRN" or "AUX") &&
            !(upper.Length == 4 && upper[3] is >= '0' and <= '9' && upper.Substring(0, 3) is "COM" or "LPT");
    }

    private static RoomPlan Parse(int seed, string name, string data)
    {
        using var reader = new StringReader(data);
        if (reader.ReadLine() != "RatLab.Rooms/1")
            throw new InvalidDataException("Expected RatLab.Rooms/1.");
        var rooms = new int[RoomPlan.Count];
        for (int row = 0; row < RoomPlan.Height; row++)
        {
            string line = reader.ReadLine();
            if (line == null || line.Length != RoomPlan.Width)
                throw new InvalidDataException("Expected four rows of six cells.");
            for (int column = 0; column < RoomPlan.Width; column++)
            {
                if (line[column] is < 'A' or > 'H')
                    throw new InvalidDataException("Room IDs must be A through H.");
                rooms[row * RoomPlan.Width + column] = line[column] - 'A';
            }
        }
        int bell = Slot(reader, "bell"), valve = Slot(reader, "valve");
        var plan = new RoomPlan(seed, name, rooms, bell, valve);
        Openings(reader, "doors", RoomKind.Door, plan);
        Openings(reader, "holes", RoomKind.Hole, plan);
        if (reader.ReadLine() != null)
            throw new InvalidDataException("Unexpected data after holes.");
        string problem = plan.Problem();
        if (problem != null)
            throw new InvalidDataException(problem);
        return plan;
    }

    private static int Cell(char column, char row)
    {
        if (column is < 'A' or > 'F' || row is < '1' or > '4')
            throw new InvalidDataException("Cell must be in A1-F4.");
        return (row - '1') * RoomPlan.Width + column - 'A';
    }

    private static int Slot(StringReader reader, string key)
    {
        string line = reader.ReadLine();
        if (line == null || line.Length != key.Length + 3 || !line.StartsWith(key + " ", StringComparison.Ordinal))
            throw new InvalidDataException($"Expected {key} and one cell.");
        return Cell(line[^2], line[^1]);
    }

    private static void Openings(StringReader reader, string key, RoomKind kind, RoomPlan plan)
    {
        string[] parts = reader.ReadLine()?.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts == null || parts.Length < 2 || parts[0] != key)
            throw new InvalidDataException($"Expected {key} and at least one opening.");
        for (int i = 1; i < parts.Length; i++)
        {
            string token = parts[i];
            if (token.Length != 5 || token[2] != '-')
                throw new InvalidDataException($"Invalid opening on the {key} line.");
            int a = Cell(token[0], token[1]), b = Cell(token[3], token[4]);
            if (a > b)
                (a, b) = (b, a);
            int index = Array.FindIndex(plan.Edges, edge => edge.A == a && edge.B == b);
            if (index < 0 || plan.Edges[index].Kind != RoomKind.Wall)
                throw new InvalidDataException($"Opening {token} needs an unused boundary between rooms.");
            plan.Edges[index] = new RoomEdge(a, b, kind);
        }
    }
}

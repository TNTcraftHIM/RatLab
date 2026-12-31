using System;
using System.Collections.Generic;
using System.Globalization;

namespace RatLab.MapLoader;

/// <summary>Grid boundary kind between two orthogonally adjacent cells in a 6x4 .room layout.</summary>
public enum RoomOpeningKind
{
    Open = 0,
    Door = 1,
    Hole = 2,
    Wall = 3
}

/// <summary>One interior edge between two orthogonally adjacent cells in a 6x4 .room layout.</summary>
public readonly struct RoomBoundary : IEquatable<RoomBoundary>
{
    public int CellA { get; }
    public int CellB { get; }
    public RoomOpeningKind Kind { get; }
    public bool AlongX => CellB == CellA + 1;
    public string CellAName => RoomLayout.FormatCell(CellA);
    public string CellBName => RoomLayout.FormatCell(CellB);
    public string EdgeName => CellAName + "-" + CellBName;

    public RoomBoundary(int cellA, int cellB, RoomOpeningKind kind)
    {
        if (cellA is < 0 or >= RoomLayout.CellCount)
            throw new ArgumentOutOfRangeException(nameof(cellA), cellA, "Cell index must be between 0 (A1) and 23 (F4).");
        if (cellB is < 0 or >= RoomLayout.CellCount)
            throw new ArgumentOutOfRangeException(nameof(cellB), cellB, "Cell index must be between 0 (A1) and 23 (F4).");
        CellA = cellA;
        CellB = cellB;
        Kind = kind;
    }

    public void Deconstruct(out int cellA, out int cellB, out RoomOpeningKind kind) =>
        (cellA, cellB, kind) = (CellA, CellB, Kind);

    public bool Equals(RoomBoundary other) =>
        CellA == other.CellA && CellB == other.CellB && Kind == other.Kind;

    public override bool Equals(object obj) => obj is RoomBoundary other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(CellA, CellB, Kind);

    public static bool operator ==(RoomBoundary left, RoomBoundary right) => left.Equals(right);

    public static bool operator !=(RoomBoundary left, RoomBoundary right) => !left.Equals(right);

    public override string ToString() => EdgeName + " (" + Kind + ")";
}

/// <summary>Machine-readable error codes returned by <see cref="RoomFile"/> parsing, validation, and host import.</summary>
public enum RoomImportErrorCode
{
    None = 0,
    InvalidName,
    SourceNotFound,
    ReparsePointRejected,
    IoError,
    EmptyFile,
    FileTooLarge,
    InvalidUtf8,
    InvalidHeader,
    InvalidGridDimensions,
    InvalidRoomId,
    InvalidRoomShape,
    MissingRoomVariety,
    InvalidObjectiveLine,
    InvalidCell,
    InvalidObjectiveCell,
    InvalidOpeningLine,
    InvalidOpeningToken,
    InvalidOpeningBoundary,
    UnexpectedTrailingData,
    UnreachableFromNest,
    ChefCannotCarryToCage,
    SingleDoorBlocksObjectives,
    MissingRatHole,
    DestinationExists,
    InvalidDestination
}

/// <summary>Actionable diagnostic produced when a .room layout fails parsing, validation, or host import.</summary>
public sealed class RoomImportError
{
    public RoomImportErrorCode Code { get; }
    public int Line { get; }
    public string Field { get; }
    public string Message { get; }

    public RoomImportError(RoomImportErrorCode code, int line, string field, string message)
    {
        Code = code;
        Line = line;
        Field = field ?? string.Empty;
        Message = message ?? string.Empty;
    }

    public override string ToString()
    {
        string prefix = Line > 0
            ? "Line " + Line.ToString(CultureInfo.InvariantCulture) + " [" + Code + "]"
            : "[" + Code + "]";
        return string.IsNullOrEmpty(Field)
            ? prefix + ": " + Message
            : prefix + " (" + Field + "): " + Message;
    }
}

/// <summary>Immutable validated representation of a RatLab.Rooms/1 6x4 custom room layout.</summary>
public sealed class RoomLayout
{
    public const string FormatHeader = "RatLab.Rooms/1";
    public const int MaxBytes = 1024;
    public const int Width = 6;
    public const int Height = 4;
    public const int CellCount = Width * Height;
    public const int RoomCount = CellCount / 3;
    public const int BoundaryCount = (Width - 1) * Height + Width * (Height - 1);
    public const int NestCell = 6;
    public const int CageCell = 17;

    private static readonly string[] CellNames = BuildCellNames();

    private readonly byte[] _rawBytes;
    private readonly RoomBoundary[] _boundaries;

    public string Name { get; }
    public int BellCell { get; }
    public int ValveCell { get; }
    public string BellName => FormatCell(BellCell);
    public string ValveName => FormatCell(ValveCell);
    public IReadOnlyList<int> Rooms { get; }
    public IReadOnlyList<RoomBoundary> Boundaries { get; }
    public IReadOnlyList<RoomBoundary> Doors { get; }
    public IReadOnlyList<RoomBoundary> Holes { get; }
    public string Sha256 { get; }
    public int ByteLength => _rawBytes.Length;

    internal RoomLayout(
        string name,
        int bellCell,
        int valveCell,
        int[] rooms,
        RoomBoundary[] boundaries,
        byte[] rawBytes,
        string sha256)
    {
        Name = name;
        BellCell = bellCell;
        ValveCell = valveCell;

        var roomsCopy = new int[rooms.Length];
        Array.Copy(rooms, roomsCopy, rooms.Length);
        Rooms = Array.AsReadOnly(roomsCopy);

        _boundaries = new RoomBoundary[boundaries.Length];
        Array.Copy(boundaries, _boundaries, boundaries.Length);
        Boundaries = Array.AsReadOnly(_boundaries);

        var doors = new List<RoomBoundary>();
        var holes = new List<RoomBoundary>();
        for (int i = 0; i < _boundaries.Length; i++)
        {
            var boundary = _boundaries[i];
            if (boundary.Kind == RoomOpeningKind.Door)
                doors.Add(boundary);
            else if (boundary.Kind == RoomOpeningKind.Hole)
                holes.Add(boundary);
        }
        Doors = Array.AsReadOnly(doors.ToArray());
        Holes = Array.AsReadOnly(holes.ToArray());

        _rawBytes = new byte[rawBytes.Length];
        Buffer.BlockCopy(rawBytes, 0, _rawBytes, 0, rawBytes.Length);
        Sha256 = sha256;
    }

    /// <summary>Returns a defensive copy of the validated UTF-8 bytes.</summary>
    public byte[] ToBytes()
    {
        var copy = new byte[_rawBytes.Length];
        Buffer.BlockCopy(_rawBytes, 0, copy, 0, _rawBytes.Length);
        return copy;
    }

    /// <summary>Returns a defensive 38-element copy of boundary kinds in canonical grid order.</summary>
    public RoomOpeningKind[] ToEdgeKinds()
    {
        var kinds = new RoomOpeningKind[_boundaries.Length];
        for (int i = 0; i < _boundaries.Length; i++)
            kinds[i] = _boundaries[i].Kind;
        return kinds;
    }

    /// <summary>Formats a cell index 0..23 as an uppercase grid coordinate A1..F4.</summary>
    public static string FormatCell(int cell)
    {
        if (cell is < 0 or >= CellCount)
            throw new ArgumentOutOfRangeException(nameof(cell), cell, "Cell index must be between 0 (A1) and 23 (F4).");
        return CellNames[cell];
    }

    /// <summary>Parses an uppercase coordinate A1..F4 into a cell index 0..23.</summary>
    public static bool TryParseCell(string text, out int cell)
    {
        if (text != null && text.Length == 2 &&
            text[0] is >= 'A' and <= 'F' &&
            text[1] is >= '1' and <= '4')
        {
            cell = (text[1] - '1') * Width + (text[0] - 'A');
            return true;
        }
        cell = -1;
        return false;
    }

    /// <summary>
    /// Computes a shortest path from <paramref name="fromCell"/> to <paramref name="toCell"/> using BFS.
    /// Rats can traverse open interiors, doors, and holes; chefs (<paramref name="chefOnly"/> = true) traverse only open interiors and doors.
    /// Returns cell indices from start to goal inclusive, or an empty list if unreachable.
    /// </summary>
    public IReadOnlyList<int> FindShortestRoute(int fromCell, int toCell, bool chefOnly = false)
    {
        if (fromCell is < 0 or >= CellCount || toCell is < 0 or >= CellCount)
            return Array.Empty<int>();
        if (fromCell == toCell)
            return Array.AsReadOnly(new[] { fromCell });

        var visited = new bool[CellCount];
        var parent = new int[CellCount];
        Array.Fill(parent, -1);
        var queue = new int[CellCount];
        int head = 0, tail = 0;

        visited[fromCell] = true;
        queue[tail++] = fromCell;

        while (head < tail)
        {
            int cell = queue[head++];
            if (cell == toCell)
                break;

            for (int i = 0; i < _boundaries.Length; i++)
            {
                var edge = _boundaries[i];
                if (edge.Kind == RoomOpeningKind.Wall || (chefOnly && edge.Kind == RoomOpeningKind.Hole))
                    continue;
                int next = edge.CellA == cell ? edge.CellB : edge.CellB == cell ? edge.CellA : -1;
                if (next < 0 || visited[next])
                    continue;
                visited[next] = true;
                parent[next] = cell;
                queue[tail++] = next;
            }
        }

        if (!visited[toCell])
            return Array.Empty<int>();

        int length = 0;
        for (int cursor = toCell; cursor >= 0; cursor = parent[cursor])
            length++;

        var route = new int[length];
        for (int cursor = toCell, index = length - 1; cursor >= 0; cursor = parent[cursor], index--)
            route[index] = cursor;

        return Array.AsReadOnly(route);
    }

    private static string[] BuildCellNames()
    {
        var names = new string[CellCount];
        for (int i = 0; i < CellCount; i++)
            names[i] = new string(new[] { (char)('A' + i % Width), (char)('1' + i / Width) });
        return names;
    }
}

/// <summary>Result returned after validating and atomically installing a host Practice.room layout.</summary>
public sealed class RoomImportResult
{
    public RoomLayout Layout { get; }
    public string SourcePath { get; }
    public string DestinationPath { get; }
    public bool OverwroteExisting { get; }
    public IReadOnlyList<int> NestToValveRoute { get; }
    public IReadOnlyList<int> ValveToBellRoute { get; }
    public IReadOnlyList<int> ChefCageToNestRoute { get; }

    internal RoomImportResult(
        RoomLayout layout,
        string sourcePath,
        string destinationPath,
        bool overwroteExisting,
        IReadOnlyList<int> nestToValveRoute,
        IReadOnlyList<int> valveToBellRoute,
        IReadOnlyList<int> chefCageToNestRoute)
    {
        Layout = layout;
        SourcePath = sourcePath ?? string.Empty;
        DestinationPath = destinationPath ?? string.Empty;
        OverwroteExisting = overwroteExisting;
        NestToValveRoute = nestToValveRoute;
        ValveToBellRoute = valveToBellRoute;
        ChefCageToNestRoute = chefCageToNestRoute;
    }
}

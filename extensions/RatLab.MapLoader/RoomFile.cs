using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security;
using System.Security.Cryptography;
using System.Text;

namespace RatLab.MapLoader;

/// <summary>
/// Pure-managed parser, validator, and atomic host-map importer for RatLab.Rooms/1 (.room) layouts.
/// Shared single source of truth for offline authoring tools, external plugins, and runtime room checks.
/// </summary>
public static class RoomFile
{
    private const int BellOptionA = 4;  // E1
    private const int BellOptionB = 5;  // F1
    private const int ValveOptionA = 21; // D4
    private const int ValveOptionB = 22; // E4

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    // Anchored at the top-most, left-most cell of each 3-cell room: two straight corridors and four L-corners.
    private static readonly (int Dx1, int Dy1, int Dx2, int Dy2)[] RoomForms =
    {
        (1, 0, 2, 0), (0, 1, 0, 2),
        (1, 0, 0, 1), (1, 0, 1, 1), (0, 1, 1, 1), (-1, 1, 0, 1)
    };

    // Canonical 38-edge order matching RoomPlan: for cell i in 0..23, emit right (i, i+1) then down (i, i+6).
    private static readonly (int CellA, int CellB)[] CanonicalEdges = BuildCanonicalEdges();

    /// <summary>
    /// Validates a layout name: 1 to 48 ASCII letters, digits, '_' or '-', excluding Windows reserved device names.
    /// </summary>
    public static bool IsValidName(string name)
    {
        if (string.IsNullOrEmpty(name) || name.Length > 48)
            return false;
        foreach (char c in name)
        {
            if (c is not (>= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '_' or '-'))
                return false;
        }
        string upper = name.ToUpperInvariant();
        return upper is not ("CON" or "NUL" or "PRN" or "AUX") &&
            !(upper.Length == 4 && upper[3] is >= '0' and <= '9' && upper.Substring(0, 3) is "COM" or "LPT");
    }

    /// <summary>
    /// Validates raw 6x4 room assignments, objective cells, and 38 canonical boundary kinds
    /// against all structural and fairness rules.
    /// </summary>
    public static bool TryValidateLayout(
        int[] rooms,
        int bell,
        int valve,
        RoomOpeningKind[] edgeKinds,
        out RoomImportError error)
    {
        if (rooms == null || rooms.Length != RoomLayout.CellCount)
        {
            error = new RoomImportError(
                RoomImportErrorCode.InvalidGridDimensions,
                0,
                "grid",
                "Expected a 6x4 room grid with exactly 24 cells.");
            return false;
        }

        var counts = new int[RoomLayout.RoomCount];
        for (int i = 0; i < RoomLayout.CellCount; i++)
        {
            int room = rooms[i];
            if (room is < 0 or >= RoomLayout.RoomCount)
            {
                error = new RoomImportError(
                    RoomImportErrorCode.InvalidRoomId,
                    0,
                    "grid",
                    $"Invalid room ID {room.ToString(CultureInfo.InvariantCulture)} at {RoomLayout.FormatCell(i)}. Use room IDs 0 through 7 (A through H).");
                return false;
            }
            counts[room]++;
        }

        if (edgeKinds == null || edgeKinds.Length != RoomLayout.BoundaryCount)
        {
            error = new RoomImportError(
                RoomImportErrorCode.InvalidOpeningBoundary,
                0,
                "openings",
                "Expected exactly 38 interior cell boundaries for the 6x4 room grid.");
            return false;
        }

        for (int i = 0; i < CanonicalEdges.Length; i++)
        {
            var (a, b) = CanonicalEdges[i];
            var kind = edgeKinds[i];
            if (kind is not (RoomOpeningKind.Open or RoomOpeningKind.Door or RoomOpeningKind.Hole or RoomOpeningKind.Wall))
            {
                error = new RoomImportError(
                    RoomImportErrorCode.InvalidOpeningBoundary,
                    0,
                    "openings",
                    $"Boundary {RoomLayout.FormatCell(a)}-{RoomLayout.FormatCell(b)} has an unrecognized opening kind.");
                return false;
            }

            bool sameRoom = rooms[a] == rooms[b];
            if (sameRoom && kind != RoomOpeningKind.Open)
            {
                error = new RoomImportError(
                    RoomImportErrorCode.InvalidOpeningBoundary,
                    0,
                    "openings",
                    $"Boundary {RoomLayout.FormatCell(a)}-{RoomLayout.FormatCell(b)} is inside room {(char)('A' + rooms[a])} and must remain open.");
                return false;
            }

            if (!sameRoom && kind == RoomOpeningKind.Open)
            {
                error = new RoomImportError(
                    RoomImportErrorCode.InvalidOpeningBoundary,
                    0,
                    "openings",
                    $"Boundary {RoomLayout.FormatCell(a)}-{RoomLayout.FormatCell(b)} separates two rooms and must be a wall, door, or rat hole.");
                return false;
            }
        }

        if (bell is not (BellOptionA or BellOptionB))
        {
            string actual = bell is >= 0 and < RoomLayout.CellCount
                ? RoomLayout.FormatCell(bell)
                : bell.ToString(CultureInfo.InvariantCulture);
            error = new RoomImportError(
                RoomImportErrorCode.InvalidObjectiveCell,
                0,
                "bell",
                $"Bell cell {actual} is not allowed. Place the bell at E1 or F1.");
            return false;
        }

        if (valve is not (ValveOptionA or ValveOptionB))
        {
            string actual = valve is >= 0 and < RoomLayout.CellCount
                ? RoomLayout.FormatCell(valve)
                : valve.ToString(CultureInfo.InvariantCulture);
            error = new RoomImportError(
                RoomImportErrorCode.InvalidObjectiveCell,
                0,
                "valve",
                $"Valve cell {actual} is not allowed. Place the valve at D4 or E4.");
            return false;
        }

        int seen = 0;
        for (int room = 0; room < RoomLayout.RoomCount; room++)
        {
            char letter = (char)('A' + room);
            if (counts[room] == 0)
            {
                error = new RoomImportError(
                    RoomImportErrorCode.InvalidRoomShape,
                    0,
                    "grid",
                    $"Room {letter} is missing from the grid. Every room A-H must contain exactly 3 orthogonally connected cells.");
                return false;
            }

            if (counts[room] != 3)
            {
                error = new RoomImportError(
                    RoomImportErrorCode.InvalidRoomShape,
                    0,
                    "grid",
                    $"Room {letter} has {counts[room].ToString(CultureInfo.InvariantCulture)} cells, but every room A-H must contain exactly 3 orthogonally connected cells.");
                return false;
            }

            int first = Array.IndexOf(rooms, room);
            int match = -1;
            for (int i = 0; i < RoomForms.Length; i++)
            {
                var form = RoomForms[i];
                int b = Offset(first, form.Dx1, form.Dy1);
                int c = Offset(first, form.Dx2, form.Dy2);
                if (b >= 0 && c >= 0 && rooms[b] == room && rooms[c] == room)
                {
                    match = i;
                    break;
                }
            }

            if (match < 0)
            {
                error = new RoomImportError(
                    RoomImportErrorCode.InvalidRoomShape,
                    0,
                    "grid",
                    $"Room {letter} needs three orthogonally connected cells forming a straight or L-shaped room.");
                return false;
            }

            seen |= match < 2 ? 1 : 2;
        }

        if (seen != 3)
        {
            error = new RoomImportError(
                RoomImportErrorCode.MissingRoomVariety,
                0,
                "grid",
                seen == 1
                    ? "All 8 rooms are straight 1x3 corridors. Include at least one L-shaped corner room."
                    : "All 8 rooms are L-shaped corner rooms. Include at least one straight 1x3 corridor.");
            return false;
        }

        var reached = new bool[RoomLayout.CellCount];
        var queue = new int[RoomLayout.CellCount];

        Reach(edgeKinds, chef: false, heldBoundaryIndex: -1, reached, queue);
        int unreachableRat = Array.IndexOf(reached, false);
        if (unreachableRat >= 0)
        {
            error = new RoomImportError(
                RoomImportErrorCode.UnreachableFromNest,
                0,
                "path",
                $"Cell {RoomLayout.FormatCell(unreachableRat)} (room {(char)('A' + rooms[unreachableRat])}) is unreachable from the rat nest at A2. Add a door or rat hole connecting it.");
            return false;
        }

        Reach(edgeKinds, chef: true, heldBoundaryIndex: -1, reached, queue);
        int unreachableChef = Array.IndexOf(reached, false);
        if (unreachableChef >= 0)
        {
            error = new RoomImportError(
                RoomImportErrorCode.ChefCannotCarryToCage,
                0,
                "path",
                $"Chef cannot carry a rat between cell {RoomLayout.FormatCell(unreachableChef)} (room {(char)('A' + rooms[unreachableChef])}) and the cage at F3 without using a rat hole. Connect every room with doors.");
            return false;
        }

        for (int i = 0; i < edgeKinds.Length; i++)
        {
            if (edgeKinds[i] != RoomOpeningKind.Door)
                continue;

            Reach(edgeKinds, chef: false, heldBoundaryIndex: i, reached, queue);
            int lost = (reached[bell] ? 0 : 1) + (reached[valve] ? 0 : 1) + (reached[RoomLayout.CageCell] ? 0 : 1);
            if (lost >= 2)
            {
                var blocked = new List<string>(3);
                if (!reached[bell])
                    blocked.Add("bell (" + RoomLayout.FormatCell(bell) + ")");
                if (!reached[valve])
                    blocked.Add("valve (" + RoomLayout.FormatCell(valve) + ")");
                if (!reached[RoomLayout.CageCell])
                    blocked.Add("cage (" + RoomLayout.FormatCell(RoomLayout.CageCell) + ")");
                var (a, b) = CanonicalEdges[i];
                error = new RoomImportError(
                    RoomImportErrorCode.SingleDoorBlocksObjectives,
                    0,
                    "doors",
                    $"Guarding door {RoomLayout.FormatCell(a)}-{RoomLayout.FormatCell(b)} blocks rats from reaching {string.Join(", ", blocked)} from nest A2. Add an alternate door or rat hole bypass.");
                return false;
            }
        }

        if (!Array.Exists(edgeKinds, kind => kind == RoomOpeningKind.Hole))
        {
            error = new RoomImportError(
                RoomImportErrorCode.MissingRatHole,
                0,
                "holes",
                "At least one rat hole is required. Add at least one boundary on the 'holes' line.");
            return false;
        }

        error = null;
        return true;
    }

    /// <summary>Parses and validates a RatLab.Rooms/1 layout from text.</summary>
    public static bool TryParse(string text, string name, out RoomLayout layout, out RoomImportError error)
    {
        if (!IsValidName(name))
            return FailLayout(RoomImportErrorCode.InvalidName, 0, "name", InvalidNameMessage, out layout, out error);

        if (string.IsNullOrEmpty(text))
            return FailLayout(
                RoomImportErrorCode.EmptyFile,
                0,
                "file",
                "Layout text is empty. Provide a RatLab.Rooms/1 layout between 1 and 1024 UTF-8 bytes.",
                out layout,
                out error);

        if (text.Length > RoomLayout.MaxBytes)
            return FailLayout(
                RoomImportErrorCode.FileTooLarge,
                0,
                "file",
                $"Layout exceeds the {RoomLayout.MaxBytes.ToString(CultureInfo.InvariantCulture)}-byte limit. Keep only the RatLab.Rooms/1 header, 6x4 room grid, bell, valve, doors, and holes lines.",
                out layout,
                out error);

        byte[] bytes;
        try
        {
            bytes = StrictUtf8.GetBytes(text);
        }
        catch (EncoderFallbackException)
        {
            return FailLayout(
                RoomImportErrorCode.InvalidUtf8,
                0,
                "file",
                "Layout text contains invalid Unicode surrogate characters. Re-save as plain UTF-8 text.",
                out layout,
                out error);
        }

        return TryParseBytes(bytes, name, out layout, out error);
    }

    /// <summary>Parses and validates a RatLab.Rooms/1 layout from exact UTF-8 bytes (1 to 1024 bytes, optional UTF-8 BOM).</summary>
    public static bool TryParseBytes(byte[] bytes, string name, out RoomLayout layout, out RoomImportError error)
    {
        if (!IsValidName(name))
            return FailLayout(RoomImportErrorCode.InvalidName, 0, "name", InvalidNameMessage, out layout, out error);

        if (bytes == null || bytes.Length == 0)
            return FailLayout(
                RoomImportErrorCode.EmptyFile,
                0,
                "file",
                "Layout file is empty. Provide a RatLab.Rooms/1 layout between 1 and 1024 UTF-8 bytes.",
                out layout,
                out error);

        if (bytes.Length > RoomLayout.MaxBytes)
            return FailLayout(
                RoomImportErrorCode.FileTooLarge,
                0,
                "file",
                $"Layout exceeds the {RoomLayout.MaxBytes.ToString(CultureInfo.InvariantCulture)}-byte limit ({bytes.Length.ToString(CultureInfo.InvariantCulture)} bytes). Keep only the RatLab.Rooms/1 header, 6x4 room grid, bell, valve, doors, and holes lines.",
                out layout,
                out error);

        string data;
        try
        {
            data = StrictUtf8.GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            return FailLayout(
                RoomImportErrorCode.InvalidUtf8,
                0,
                "file",
                "Layout contains invalid UTF-8 byte sequences. Save the .room file as plain UTF-8 text.",
                out layout,
                out error);
        }

        if (data.Length > 0 && data[0] == '\uFEFF')
            data = data.Substring(1);

        using var reader = new StringReader(data);

        string header = reader.ReadLine();
        if (!string.Equals(header, RoomLayout.FormatHeader, StringComparison.Ordinal))
            return FailLayout(
                RoomImportErrorCode.InvalidHeader,
                1,
                "header",
                $"Line 1 must be the exact format header '{RoomLayout.FormatHeader}'.",
                out layout,
                out error);

        var rooms = new int[RoomLayout.CellCount];
        for (int row = 0; row < RoomLayout.Height; row++)
        {
            int lineNumber = 2 + row;
            string line = reader.ReadLine();
            if (line == null || line.Length != RoomLayout.Width)
            {
                string found = line == null
                    ? "end of file"
                    : line.Length.ToString(CultureInfo.InvariantCulture) + " characters";
                return FailLayout(
                    RoomImportErrorCode.InvalidGridDimensions,
                    lineNumber,
                    "grid",
                    $"Grid row {(row + 1).ToString(CultureInfo.InvariantCulture)} (line {lineNumber.ToString(CultureInfo.InvariantCulture)}) must contain exactly 6 room letters A-H (found {found}).",
                    out layout,
                    out error);
            }

            for (int column = 0; column < RoomLayout.Width; column++)
            {
                char c = line[column];
                if (c is < 'A' or > 'H')
                {
                    int cell = row * RoomLayout.Width + column;
                    return FailLayout(
                        RoomImportErrorCode.InvalidRoomId,
                        lineNumber,
                        "grid",
                        $"Invalid room letter '{c}' at {RoomLayout.FormatCell(cell)} (line {lineNumber.ToString(CultureInfo.InvariantCulture)}). Use only uppercase letters A through H.",
                        out layout,
                        out error);
                }
                rooms[row * RoomLayout.Width + column] = c - 'A';
            }
        }

        if (!TryReadObjective(reader, 6, "bell", BellOptionA, BellOptionB, out int bell, out error))
        {
            layout = null;
            return false;
        }

        if (!TryReadObjective(reader, 7, "valve", ValveOptionA, ValveOptionB, out int valve, out error))
        {
            layout = null;
            return false;
        }

        var edgeKinds = new RoomOpeningKind[RoomLayout.BoundaryCount];
        for (int i = 0; i < CanonicalEdges.Length; i++)
        {
            var (a, b) = CanonicalEdges[i];
            edgeKinds[i] = rooms[a] == rooms[b] ? RoomOpeningKind.Open : RoomOpeningKind.Wall;
        }

        if (!TryReadOpenings(reader, 8, "doors", RoomOpeningKind.Door, rooms, edgeKinds, out error))
        {
            layout = null;
            return false;
        }

        if (!TryReadOpenings(reader, 9, "holes", RoomOpeningKind.Hole, rooms, edgeKinds, out error))
        {
            layout = null;
            return false;
        }

        if (reader.ReadLine() != null)
            return FailLayout(
                RoomImportErrorCode.UnexpectedTrailingData,
                10,
                "trailing",
                "Unexpected extra data on line 10 after the 'holes' line. Remove trailing blank lines or extra text.",
                out layout,
                out error);

        if (!TryValidateLayout(rooms, bell, valve, edgeKinds, out error))
        {
            layout = null;
            return false;
        }

        var boundaries = new RoomBoundary[RoomLayout.BoundaryCount];
        for (int i = 0; i < CanonicalEdges.Length; i++)
        {
            var (a, b) = CanonicalEdges[i];
            boundaries[i] = new RoomBoundary(a, b, edgeKinds[i]);
        }

        string sha256 = ComputeSha256Hex(bytes);
        layout = new RoomLayout(name, bell, valve, rooms, boundaries, bytes, sha256);
        error = null;
        return true;
    }

    /// <summary>
    /// Safely reads and validates a regular .room file (rejecting symlinks/junctions, directories, and oversized files).
    /// When <paramref name="name"/> is null, the filename stem is used as the layout name.
    /// </summary>
    public static bool TryLoadFile(string path, out RoomLayout layout, out RoomImportError error, string name = null)
    {
        if (name != null && !IsValidName(name))
            return FailLayout(RoomImportErrorCode.InvalidName, 0, "name", InvalidNameMessage, out layout, out error);

        if (string.IsNullOrWhiteSpace(path))
            return FailLayout(
                RoomImportErrorCode.SourceNotFound,
                0,
                "file",
                "Source .room file path is empty. Specify the path to an existing .room file.",
                out layout,
                out error);

        string fullPath;
        try
        {
            fullPath = TrimTrailingSeparators(Path.GetFullPath(path));
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return FailLayout(
                RoomImportErrorCode.IoError,
                0,
                "file",
                "Source .room file path is invalid. Specify a valid path to a regular .room file.",
                out layout,
                out error);
        }

        try
        {
            string parentDir = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrEmpty(parentDir))
            {
                parentDir = TrimTrailingSeparators(parentDir);
                if (!TryGetAttributes(parentDir, out var parentAttrs))
                    return FailLayout(
                        RoomImportErrorCode.SourceNotFound,
                        0,
                        "file",
                        "Source .room file was not found.",
                        out layout,
                        out error);

                if ((parentAttrs & FileAttributes.ReparsePoint) != 0)
                    return FailLayout(
                        RoomImportErrorCode.ReparsePointRejected,
                        0,
                        "file",
                        "Source parent directory is a symbolic link or junction. Place the .room file in a regular directory.",
                        out layout,
                        out error);

                if ((parentAttrs & FileAttributes.Directory) == 0)
                    return FailLayout(
                        RoomImportErrorCode.SourceNotFound,
                        0,
                        "file",
                        "Source .room file was not found.",
                        out layout,
                        out error);
            }

            if (!TryGetAttributes(fullPath, out var fileAttrs))
                return FailLayout(
                    RoomImportErrorCode.SourceNotFound,
                    0,
                    "file",
                    "Source .room file was not found.",
                    out layout,
                    out error);

            if ((fileAttrs & FileAttributes.ReparsePoint) != 0)
                return FailLayout(
                    RoomImportErrorCode.ReparsePointRejected,
                    0,
                    "file",
                    "Source .room file is a symbolic link or reparse point. Provide a regular .room file.",
                    out layout,
                    out error);

            if ((fileAttrs & FileAttributes.Directory) != 0)
                return FailLayout(
                    RoomImportErrorCode.ReparsePointRejected,
                    0,
                    "file",
                    "Source path points to a directory instead of a regular .room file.",
                    out layout,
                    out error);

            string layoutName = name ?? Path.GetFileNameWithoutExtension(fullPath);
            if (!IsValidName(layoutName))
                return FailLayout(RoomImportErrorCode.InvalidName, 0, "name", InvalidNameMessage, out layout, out error);

            byte[] buffer = new byte[RoomLayout.MaxBytes + 1];
            int total = 0;
            using (var stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                while (total < buffer.Length)
                {
                    int read = stream.Read(buffer, total, buffer.Length - total);
                    if (read == 0)
                        break;
                    total += read;
                }
            }

            if (total == 0)
                return FailLayout(
                    RoomImportErrorCode.EmptyFile,
                    0,
                    "file",
                    "Layout file is empty. Provide a RatLab.Rooms/1 layout between 1 and 1024 UTF-8 bytes.",
                    out layout,
                    out error);

            if (total > RoomLayout.MaxBytes)
                return FailLayout(
                    RoomImportErrorCode.FileTooLarge,
                    0,
                    "file",
                    $"Layout file exceeds the {RoomLayout.MaxBytes.ToString(CultureInfo.InvariantCulture)}-byte limit. Keep only the RatLab.Rooms/1 header, 6x4 room grid, bell, valve, doors, and holes lines.",
                    out layout,
                    out error);

            byte[] bytes = new byte[total];
            Buffer.BlockCopy(buffer, 0, bytes, 0, total);
            return TryParseBytes(bytes, layoutName, out layout, out error);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return FailLayout(
                RoomImportErrorCode.SourceNotFound,
                0,
                "file",
                "Source .room file was not found.",
                out layout,
                out error);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException
            or ArgumentException or NotSupportedException)
        {
            return FailLayout(
                RoomImportErrorCode.IoError,
                0,
                "file",
                "Cannot read the source .room file as a regular UTF-8 file. Check file permissions and availability.",
                out layout,
                out error);
        }
    }

    /// <summary>
    /// Validates a source .room file first, then atomically installs its exact validated bytes into
    /// <c>&lt;bepInExConfigRoot&gt;/RatLab/Layouts/Practice.room</c> for host multiplayer use.
    /// Defaults to <paramref name="overwrite"/> = <see langword="false"/> and never overwrites an existing
    /// <c>Practice.room</c> unless the caller explicitly passes <c>overwrite: true</c>.
    /// </summary>
    public static bool TryImportHostMap(
        string sourcePath,
        string bepInExConfigRoot,
        out RoomImportResult result,
        out RoomImportError error,
        bool overwrite = false)
    {
        if (!TryLoadFile(sourcePath, out var layout, out error))
        {
            result = null;
            return false;
        }

        string resolvedSource = TrimTrailingSeparators(Path.GetFullPath(sourcePath));
        return InstallHostMap(layout, resolvedSource, bepInExConfigRoot, overwrite, out result, out error);
    }

    /// <summary>
    /// Validates raw UTF-8 .room bytes first, then atomically installs those exact bytes into
    /// <c>&lt;bepInExConfigRoot&gt;/RatLab/Layouts/Practice.room</c> without requiring a temporary source file.
    /// Defaults to <paramref name="overwrite"/> = <see langword="false"/> and never overwrites an existing
    /// <c>Practice.room</c> unless the caller explicitly passes <c>overwrite: true</c>.
    /// </summary>
    public static bool TryImportHostMapBytes(
        byte[] bytes,
        string name,
        string bepInExConfigRoot,
        out RoomImportResult result,
        out RoomImportError error,
        bool overwrite = false)
    {
        if (!TryParseBytes(bytes, name, out var layout, out error))
        {
            result = null;
            return false;
        }

        return InstallHostMap(layout, string.Empty, bepInExConfigRoot, overwrite, out result, out error);
    }

    private const string InvalidNameMessage =
        "Layout name must be 1 to 48 ASCII letters, digits, '_' or '-', and cannot be a Windows reserved device name (CON, NUL, PRN, AUX, COM0-COM9, LPT0-LPT9).";

    private static bool InstallHostMap(
        RoomLayout layout,
        string resolvedSourcePath,
        string bepInExConfigRoot,
        bool overwrite,
        out RoomImportResult result,
        out RoomImportError error)
    {
        if (string.IsNullOrWhiteSpace(bepInExConfigRoot))
            return FailResult(
                RoomImportErrorCode.InvalidDestination,
                0,
                "destination",
                "Host config root path is empty. Pass the path to the host's config directory.",
                out result,
                out error);

        string configRoot;
        try
        {
            configRoot = TrimTrailingSeparators(Path.GetFullPath(bepInExConfigRoot));
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return FailResult(
                RoomImportErrorCode.InvalidDestination,
                0,
                "destination",
                "Host config root path is invalid. Pass a valid directory path.",
                out result,
                out error);
        }

        try
        {
            if (!TryGetAttributes(configRoot, out var configAttrs))
                return FailResult(
                    RoomImportErrorCode.InvalidDestination,
                    0,
                    "destination",
                    "Host config directory does not exist. Point to an existing config directory.",
                    out result,
                    out error);

            if ((configAttrs & FileAttributes.ReparsePoint) != 0)
                return FailResult(
                    RoomImportErrorCode.ReparsePointRejected,
                    0,
                    "destination",
                    "Host config directory is a symbolic link or junction. Use a regular directory.",
                    out result,
                    out error);

            if ((configAttrs & FileAttributes.Directory) == 0)
                return FailResult(
                    RoomImportErrorCode.InvalidDestination,
                    0,
                    "destination",
                    "Host config path points to a file instead of a directory.",
                    out result,
                    out error);

            string ratLabDir = Path.Combine(configRoot, "RatLab");
            if (TryGetAttributes(ratLabDir, out var ratLabAttrs))
            {
                if ((ratLabAttrs & FileAttributes.ReparsePoint) != 0)
                    return FailResult(
                        RoomImportErrorCode.ReparsePointRejected,
                        0,
                        "destination",
                        "Destination directory 'RatLab' is a symbolic link or junction. Use a regular directory.",
                        out result,
                        out error);

                if ((ratLabAttrs & FileAttributes.Directory) == 0)
                    return FailResult(
                        RoomImportErrorCode.InvalidDestination,
                        0,
                        "destination",
                        "Destination path 'RatLab' is a file instead of a directory.",
                        out result,
                        out error);
            }

            string layoutsDir = Path.Combine(ratLabDir, "Layouts");
            if (TryGetAttributes(layoutsDir, out var layoutsAttrs))
            {
                if ((layoutsAttrs & FileAttributes.ReparsePoint) != 0)
                    return FailResult(
                        RoomImportErrorCode.ReparsePointRejected,
                        0,
                        "destination",
                        "Destination directory 'RatLab/Layouts' is a symbolic link or junction. Use a regular directory.",
                        out result,
                        out error);

                if ((layoutsAttrs & FileAttributes.Directory) == 0)
                    return FailResult(
                        RoomImportErrorCode.InvalidDestination,
                        0,
                        "destination",
                        "Destination path 'RatLab/Layouts' is a file instead of a directory.",
                        out result,
                        out error);
            }

            string targetPath = Path.Combine(layoutsDir, "Practice.room");
            bool existed = false;
            if (TryGetAttributes(targetPath, out var targetAttrs))
            {
                if ((targetAttrs & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0)
                    return FailResult(
                        RoomImportErrorCode.ReparsePointRejected,
                        0,
                        "destination",
                        "Destination 'RatLab/Layouts/Practice.room' is a directory or symbolic link. Remove it before importing a host map.",
                        out result,
                        out error);

                if (!overwrite)
                    return FailResult(
                        RoomImportErrorCode.DestinationExists,
                        0,
                        "destination",
                        "Host map already exists at 'RatLab/Layouts/Practice.room' and overwrite is disabled. Pass overwrite: true or back up the existing file first.",
                        out result,
                        out error);

                existed = true;
            }

            Directory.CreateDirectory(layoutsDir);

            byte[] payload = layout.ToBytes();
            string tempPath = Path.Combine(
                layoutsDir,
                ".Practice." + Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture) + ".tmp");

            bool committed = false;
            try
            {
                using (var stream = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    stream.Write(payload, 0, payload.Length);
                    stream.Flush(true);
                }

                if (existed)
                {
                    try
                    {
                        ReplaceFile(tempPath, targetPath);
                    }
                    catch (FileNotFoundException)
                    {
                        File.Move(tempPath, targetPath);
                        existed = false;
                    }
                }
                else
                {
                    try
                    {
                        File.Move(tempPath, targetPath);
                    }
                    catch (IOException) when (File.Exists(targetPath))
                    {
                        if (!overwrite)
                            return FailResult(
                                RoomImportErrorCode.DestinationExists,
                                0,
                                "destination",
                                "Host map already exists at 'RatLab/Layouts/Practice.room' and overwrite is disabled. Pass overwrite: true or back up the existing file first.",
                                out result,
                                out error);

                        if (TryGetAttributes(targetPath, out var raceAttrs) &&
                            (raceAttrs & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0)
                            return FailResult(
                                RoomImportErrorCode.ReparsePointRejected,
                                0,
                                "destination",
                                "Destination 'RatLab/Layouts/Practice.room' is a directory or symbolic link. Remove it before importing a host map.",
                                out result,
                                out error);

                        ReplaceFile(tempPath, targetPath);
                        existed = true;
                    }
                }

                committed = true;
            }
            finally
            {
                if (!committed)
                {
                    try
                    {
                        if (File.Exists(tempPath))
                            File.Delete(tempPath);
                    }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
            }

            result = new RoomImportResult(
                layout,
                resolvedSourcePath,
                targetPath,
                existed);
            error = null;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException
            or ArgumentException or NotSupportedException)
        {
            return FailResult(
                RoomImportErrorCode.IoError,
                0,
                "destination",
                "Cannot write host map to 'RatLab/Layouts/Practice.room'. Check directory permissions and ensure the target file is not locked.",
                out result,
                out error);
        }
    }

    private static void ReplaceFile(string temporaryPath, string targetPath)
    {
        try
        {
            File.Replace(temporaryPath, targetPath, null);
        }
        catch (PlatformNotSupportedException)
        {
            File.SetAttributes(targetPath, FileAttributes.Normal);
            File.SetAttributes(temporaryPath, FileAttributes.Normal);
            File.Copy(temporaryPath, targetPath, overwrite: true);
            File.Delete(temporaryPath);
        }
        catch (IOException)
        {
            // Some filesystems reject File.Replace even on the same volume. Copy the
            // completed file over and remove the temporary file as the fallback.
            File.SetAttributes(targetPath, FileAttributes.Normal);
            File.SetAttributes(temporaryPath, FileAttributes.Normal);
            File.Copy(temporaryPath, targetPath, overwrite: true);
            File.Delete(temporaryPath);
        }
        catch (UnauthorizedAccessException)
        {
            File.SetAttributes(targetPath, FileAttributes.Normal);
            File.SetAttributes(temporaryPath, FileAttributes.Normal);
            File.Copy(temporaryPath, targetPath, overwrite: true);
            File.Delete(temporaryPath);
        }
    }

    private static bool TryReadObjective(
        StringReader reader,
        int lineNumber,
        string key,
        int allowedA,
        int allowedB,
        out int cell,
        out RoomImportError error)
    {
        string allowedHint = RoomLayout.FormatCell(allowedA) + " or " + RoomLayout.FormatCell(allowedB);
        string line = reader.ReadLine();
        if (line == null || line.Length != key.Length + 3 || !line.StartsWith(key + " ", StringComparison.Ordinal))
        {
            cell = -1;
            error = new RoomImportError(
                RoomImportErrorCode.InvalidObjectiveLine,
                lineNumber,
                key,
                $"Expected '{key} <cell>' on line {lineNumber.ToString(CultureInfo.InvariantCulture)} (use {allowedHint}).");
            return false;
        }

        string token = line.Substring(key.Length + 1);
        if (!RoomLayout.TryParseCell(token, out cell))
        {
            error = new RoomImportError(
                RoomImportErrorCode.InvalidCell,
                lineNumber,
                key,
                $"Invalid cell '{token}' on the '{key}' line (line {lineNumber.ToString(CultureInfo.InvariantCulture)}). Coordinates must be uppercase A1 through F4.");
            return false;
        }

        if (cell != allowedA && cell != allowedB)
        {
            error = new RoomImportError(
                RoomImportErrorCode.InvalidObjectiveCell,
                lineNumber,
                key,
                $"Invalid {key} cell {token} on line {lineNumber.ToString(CultureInfo.InvariantCulture)}. Place the {key} at {allowedHint}.");
            return false;
        }

        error = null;
        return true;
    }

    private static bool TryReadOpenings(
        StringReader reader,
        int lineNumber,
        string key,
        RoomOpeningKind kind,
        int[] rooms,
        RoomOpeningKind[] edgeKinds,
        out RoomImportError error)
    {
        string line = reader.ReadLine();
        string[] parts = line?.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts == null || parts.Length == 0 || !string.Equals(parts[0], key, StringComparison.Ordinal))
        {
            error = new RoomImportError(
                RoomImportErrorCode.InvalidOpeningLine,
                lineNumber,
                key,
                $"Expected line {lineNumber.ToString(CultureInfo.InvariantCulture)} to start with '{key}' followed by at least one boundary like A1-B1.");
            return false;
        }

        if (parts.Length < 2)
        {
            if (kind == RoomOpeningKind.Hole)
            {
                error = new RoomImportError(
                    RoomImportErrorCode.MissingRatHole,
                    lineNumber,
                    key,
                    $"At least one rat hole is required on line {lineNumber.ToString(CultureInfo.InvariantCulture)} (for example 'holes E1-E2').");
            }
            else
            {
                error = new RoomImportError(
                    RoomImportErrorCode.InvalidOpeningLine,
                    lineNumber,
                    key,
                    $"Expected '{key}' followed by at least one boundary on line {lineNumber.ToString(CultureInfo.InvariantCulture)} (for example 'doors A1-A2').");
            }
            return false;
        }

        for (int i = 1; i < parts.Length; i++)
        {
            string token = parts[i];
            if (token.Length != 5 || token[2] != '-')
            {
                error = new RoomImportError(
                    RoomImportErrorCode.InvalidOpeningToken,
                    lineNumber,
                    key,
                    $"Invalid opening token #{i.ToString(CultureInfo.InvariantCulture)} on line {lineNumber.ToString(CultureInfo.InvariantCulture)}. Format each boundary as two cells separated by '-', such as A1-B1.");
                return false;
            }

            string firstText = token.Substring(0, 2);
            if (!RoomLayout.TryParseCell(firstText, out int a))
            {
                error = new RoomImportError(
                    RoomImportErrorCode.InvalidCell,
                    lineNumber,
                    key,
                    $"Invalid cell '{firstText}' in opening '{token}' on line {lineNumber.ToString(CultureInfo.InvariantCulture)}. Coordinates must be uppercase A1 through F4.");
                return false;
            }

            string secondText = token.Substring(3, 2);
            if (!RoomLayout.TryParseCell(secondText, out int b))
            {
                error = new RoomImportError(
                    RoomImportErrorCode.InvalidCell,
                    lineNumber,
                    key,
                    $"Invalid cell '{secondText}' in opening '{token}' on line {lineNumber.ToString(CultureInfo.InvariantCulture)}. Coordinates must be uppercase A1 through F4.");
                return false;
            }

            if (a > b)
                (a, b) = (b, a);

            int index = FindCanonicalEdgeIndex(a, b);
            if (index < 0)
            {
                error = new RoomImportError(
                    RoomImportErrorCode.InvalidOpeningBoundary,
                    lineNumber,
                    key,
                    $"Opening '{token}' on line {lineNumber.ToString(CultureInfo.InvariantCulture)} connects non-adjacent cells. Openings must join two orthogonally adjacent cells.");
                return false;
            }

            var existing = edgeKinds[index];
            if (existing == RoomOpeningKind.Open)
            {
                error = new RoomImportError(
                    RoomImportErrorCode.InvalidOpeningBoundary,
                    lineNumber,
                    key,
                    $"Opening '{token}' on line {lineNumber.ToString(CultureInfo.InvariantCulture)} is inside room {(char)('A' + rooms[a])}. Place openings only on walls between two different rooms.");
                return false;
            }

            if (existing != RoomOpeningKind.Wall)
            {
                string existingKind = existing switch
                {
                    RoomOpeningKind.Door => "door",
                    RoomOpeningKind.Hole => "rat hole",
                    _ => "opening"
                };
                error = new RoomImportError(
                    RoomImportErrorCode.InvalidOpeningBoundary,
                    lineNumber,
                    key,
                    $"Opening '{token}' on line {lineNumber.ToString(CultureInfo.InvariantCulture)} duplicates an existing {existingKind} boundary. List each room wall at most once.");
                return false;
            }

            edgeKinds[index] = kind;
        }

        error = null;
        return true;
    }

    private static void Reach(
        RoomOpeningKind[] edgeKinds,
        bool chef,
        int heldBoundaryIndex,
        bool[] reached,
        int[] queue)
    {
        Array.Clear(reached, 0, reached.Length);
        int start = chef ? RoomLayout.CageCell : RoomLayout.NestCell;
        reached[start] = true;
        int head = 0, tail = 0;
        queue[tail++] = start;

        while (head < tail)
        {
            int cell = queue[head++];
            for (int i = 0; i < CanonicalEdges.Length; i++)
            {
                var kind = edgeKinds[i];
                if (i == heldBoundaryIndex || kind == RoomOpeningKind.Wall || (chef && kind == RoomOpeningKind.Hole))
                    continue;
                var (a, b) = CanonicalEdges[i];
                int other = a == cell ? b : b == cell ? a : -1;
                if (other < 0 || reached[other])
                    continue;
                reached[other] = true;
                queue[tail++] = other;
            }
        }
    }

    private static int Offset(int start, int dx, int dy)
    {
        int column = start % RoomLayout.Width + dx;
        int row = start / RoomLayout.Width + dy;
        return column >= 0 && column < RoomLayout.Width && row >= 0 && row < RoomLayout.Height
            ? row * RoomLayout.Width + column
            : -1;
    }

    private static int FindCanonicalEdgeIndex(int a, int b)
    {
        for (int i = 0; i < CanonicalEdges.Length; i++)
        {
            if (CanonicalEdges[i].CellA == a && CanonicalEdges[i].CellB == b)
                return i;
        }
        return -1;
    }

    private static (int CellA, int CellB)[] BuildCanonicalEdges()
    {
        var edges = new (int, int)[RoomLayout.BoundaryCount];
        int next = 0;
        for (int i = 0; i < RoomLayout.CellCount; i++)
        {
            if (i % RoomLayout.Width != RoomLayout.Width - 1)
                edges[next++] = (i, i + 1);
            if (i + RoomLayout.Width < RoomLayout.CellCount)
                edges[next++] = (i, i + RoomLayout.Width);
        }
        return edges;
    }

    private static bool TryGetAttributes(string path, out FileAttributes attributes)
    {
        try
        {
            attributes = File.GetAttributes(path);
            return true;
        }
        catch (FileNotFoundException)
        {
            attributes = 0;
            return false;
        }
        catch (DirectoryNotFoundException)
        {
            attributes = 0;
            return false;
        }
    }

    private static string TrimTrailingSeparators(string fullPath)
    {
        string root = Path.GetPathRoot(fullPath);
        int minLength = root?.Length ?? 0;
        while (fullPath.Length > minLength &&
            (fullPath[fullPath.Length - 1] == Path.DirectorySeparatorChar ||
             fullPath[fullPath.Length - 1] == Path.AltDirectorySeparatorChar))
        {
            fullPath = fullPath.Substring(0, fullPath.Length - 1);
        }
        return fullPath;
    }

    private static string ComputeSha256Hex(byte[] bytes)
    {
#if NET5_0_OR_GREATER
        byte[] hash = SHA256.HashData(bytes);
#else
        byte[] hash;
        using (var sha = SHA256.Create())
            hash = sha.ComputeHash(bytes);
#endif
        const string hex = "0123456789abcdef";
        var chars = new char[hash.Length * 2];
        for (int i = 0; i < hash.Length; i++)
        {
            byte value = hash[i];
            chars[i * 2] = hex[value >> 4];
            chars[i * 2 + 1] = hex[value & 0x0F];
        }
        return new string(chars);
    }

    private static bool FailLayout(
        RoomImportErrorCode code,
        int line,
        string field,
        string message,
        out RoomLayout layout,
        out RoomImportError error)
    {
        layout = null;
        error = new RoomImportError(code, line, field, message);
        return false;
    }

    private static bool FailResult(
        RoomImportErrorCode code,
        int line,
        string field,
        string message,
        out RoomImportResult result,
        out RoomImportError error)
    {
        result = null;
        error = new RoomImportError(code, line, field, message);
        return false;
    }
}

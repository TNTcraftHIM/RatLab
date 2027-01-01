using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using RatLab.MapLoader;
using RatLab.Rooms;
using Xunit;

namespace RatLab.Tests;

public sealed class MapLoaderRoomFileTests : IDisposable
{
    private const string PrivacySentinel = "ratlab-privacy-sentinel-9f3a";

    private const string ValidLayoutText =
        "RatLab.Rooms/1\n" +
        "AABCCC\n" +
        "DABBEF\n" +
        "DGGEEF\n" +
        "DGHHHF\n" +
        "bell E1\n" +
        "valve D4\n" +
        "doors A1-A2 C1-D1 F1-F2 A2-B2 B2-B3 C2-C3 E2-F2 A3-B3 D3-D4 E3-F3 A4-B4 B4-C4 E4-F4\n" +
        "holes E1-E2 B2-C2 D2-D3 C3-D3";

    private static readonly byte[] ValidLayoutBytes = Encoding.UTF8.GetBytes(ValidLayoutText);

    private static readonly string[] RepoRoomRelativePaths =
    {
        "extensions/RatLab.Rooms/Layouts/Quayside.room",
        "extensions/RatLab.Rooms/Layouts/TwinLocks.room",
        "extensions/RatLab.Rooms/Layouts/Switchback.room",
        "extensions/RatLab.Rooms/Editor/Samples/ScreenedHatch.room",
        "extensions/RatLab.Rooms/Editor/Samples/SplitDining.room",
        "examples/CageFork/Practice.room",
        "examples/TwinTurns/Practice.room",
        "examples/CellarSplit/Practice.room"
    };

    private readonly string _tempRoot;

    public MapLoaderRoomFileTests()
    {
        _tempRoot = Path.Combine(
            Path.GetTempPath(),
            "ratlab-maploader-tests-" + Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture),
            PrivacySentinel);
        Directory.CreateDirectory(_tempRoot);
    }

    public void Dispose()
    {
        string outer = Path.GetDirectoryName(_tempRoot);
        if (!string.IsNullOrEmpty(outer) && Directory.Exists(outer))
        {
            try
            {
                Directory.Delete(outer, recursive: true);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    [Fact]
    public void AllEightRepoRoomFilesParseIdenticallyWithValidRoutesAndDistinctCellarSplit()
    {
        string repoRoot = FindRepoRoot();
        var hashes = new HashSet<string>(StringComparer.Ordinal);
        var signatures = new HashSet<string>(StringComparer.Ordinal);
        string cellarHash = null;
        string cellarSignature = null;
        var earlierHashes = new HashSet<string>(StringComparer.Ordinal);
        var earlierSignatures = new HashSet<string>(StringComparer.Ordinal);

        for (int i = 0; i < RepoRoomRelativePaths.Length; i++)
        {
            string relativePath = RepoRoomRelativePaths[i];
            string fullPath = Path.Combine(repoRoot, relativePath.Replace('/', Path.DirectorySeparatorChar));
            Assert.True(File.Exists(fullPath), "Missing repository .room file: " + relativePath);

            bool loaded = RoomFile.TryLoadFile(fullPath, out var layout, out var error);
            Assert.True(loaded, relativePath + ": " + error);
            Assert.Null(error);
            Assert.NotNull(layout);

            string expectedName = Path.GetFileNameWithoutExtension(fullPath);
            Assert.Equal(expectedName, layout.Name);

            byte[] rawBytes = File.ReadAllBytes(fullPath);
            Assert.Equal(rawBytes.Length, layout.ByteLength);
            Assert.Equal(rawBytes, layout.ToBytes());
            Assert.Equal(ComputeSha256Hex(rawBytes), layout.Sha256);

            var plan = RoomTemplates.Decode(130 + i, expectedName, rawBytes);
            Assert.NotNull(plan);
            Assert.Null(plan.Problem());
            AssertLayoutMatchesPlan(layout, plan);

            bool validated = RoomFile.TryValidateLayout(
                layout.Rooms.ToArray(),
                layout.BellCell,
                layout.ValveCell,
                layout.ToEdgeKinds(),
                out var validateError);
            Assert.True(validated, relativePath + ": " + validateError);
            Assert.Null(validateError);

            var nestToValve = layout.FindShortestRoute(RoomLayout.NestCell, layout.ValveCell, chefOnly: false);
            var valveToBell = layout.FindShortestRoute(layout.ValveCell, layout.BellCell, chefOnly: false);
            var chefCageToNest = layout.FindShortestRoute(RoomLayout.CageCell, RoomLayout.NestCell, chefOnly: true);
            AssertValidRoute(layout, nestToValve, RoomLayout.NestCell, layout.ValveCell, chefOnly: false);
            AssertValidRoute(layout, valveToBell, layout.ValveCell, layout.BellCell, chefOnly: false);
            AssertValidRoute(layout, chefCageToNest, RoomLayout.CageCell, RoomLayout.NestCell, chefOnly: true);

            string signature = BuildStructuralSignature(layout);
            hashes.Add(layout.Sha256);
            signatures.Add(signature);

            if (relativePath == "examples/CellarSplit/Practice.room")
            {
                cellarHash = layout.Sha256;
                cellarSignature = signature;
                Assert.Equal("E1", layout.BellName);
                Assert.Equal("D4", layout.ValveName);
                Assert.Equal(13, layout.Doors.Count);
                Assert.Equal(4, layout.Holes.Count);
                Assert.Equal(6, nestToValve.Count);
                Assert.Equal(5, valveToBell.Count);
                Assert.Equal(9, chefCageToNest.Count);
            }
            else
            {
                earlierHashes.Add(layout.Sha256);
                earlierSignatures.Add(signature);
            }
        }

        Assert.Equal(8, hashes.Count);
        Assert.Equal(8, signatures.Count);
        Assert.NotNull(cellarHash);
        Assert.NotNull(cellarSignature);
        Assert.DoesNotContain(cellarHash, earlierHashes);
        Assert.DoesNotContain(cellarSignature, earlierSignatures);
    }

    [Fact]
    public void ParsedLayoutKeepsItsBytesWhenInputAndExportBuffersAreReused()
    {
        byte[] input = Utf8(ValidLayoutText);
        Assert.True(RoomFile.TryParseBytes(input, "CellarSplit", out var layout, out var error), error?.ToString());

        Array.Clear(input);
        byte[] exported = layout.ToBytes();
        Assert.Equal(ValidLayoutBytes, exported);
        Array.Clear(exported);

        byte[] replay = layout.ToBytes();
        Assert.Equal(ValidLayoutBytes, replay);
        Assert.Equal(ComputeSha256Hex(replay), layout.Sha256);
        Assert.True(RoomTemplates.TryHostBytes(0x4000_0000, replay, out var plan));
        AssertLayoutMatchesPlan(layout, plan);
    }

    [Fact]
    public void Utf8BomAndExactMaxLengthBytesAreAcceptedIdenticallyByBothParsers()
    {
        byte[] crlfBytes = Encoding.UTF8.GetBytes(ValidLayoutText.Replace("\n", "\r\n", StringComparison.Ordinal) + "\r\n");
        byte[] bomBytes = new byte[3 + crlfBytes.Length];
        bomBytes[0] = 0xEF;
        bomBytes[1] = 0xBB;
        bomBytes[2] = 0xBF;
        Buffer.BlockCopy(crlfBytes, 0, bomBytes, 3, crlfBytes.Length);

        Assert.True(RoomFile.TryParseBytes(bomBytes, "BomLayout", out var bomLayout, out var bomError), bomError?.ToString());
        Assert.Null(bomError);
        Assert.NotNull(bomLayout);
        Assert.Equal(bomBytes, bomLayout.ToBytes());

        var bomPlan = RoomTemplates.Decode(130, "BomLayout", bomBytes);
        AssertLayoutMatchesPlan(bomLayout, bomPlan);

        int padLength = RoomLayout.MaxBytes - ValidLayoutBytes.Length;
        byte[] maxBytes = Encoding.UTF8.GetBytes(ValidLayoutText + new string(' ', padLength));
        Assert.Equal(RoomLayout.MaxBytes, maxBytes.Length);

        Assert.True(RoomFile.TryParseBytes(maxBytes, "MaxLayout", out var maxLayout, out var maxError), maxError?.ToString());
        Assert.Null(maxError);
        Assert.NotNull(maxLayout);
        Assert.Equal(RoomLayout.MaxBytes, maxLayout.ByteLength);

        var maxPlan = RoomTemplates.Decode(130, "MaxLayout", maxBytes);
        AssertLayoutMatchesPlan(maxLayout, maxPlan);
    }

    public static IEnumerable<object[]> BadInputCases()
    {
        byte[] oversize = Encoding.UTF8.GetBytes(ValidLayoutText + new string(' ', RoomLayout.MaxBytes - ValidLayoutBytes.Length + 1));

        yield return BadCase("EmptyBytes", "TestMap", Array.Empty<byte>(), RoomImportErrorCode.EmptyFile, 0, "file");
        yield return BadCase("NullBytes", "TestMap", null, RoomImportErrorCode.EmptyFile, 0, "file");
        yield return BadCase("FileTooLarge", "TestMap", oversize, RoomImportErrorCode.FileTooLarge, 0, "file");
        yield return BadCase("InvalidUtf8", "TestMap", new byte[] { 0xFF, 0xFE, 0x80 }, RoomImportErrorCode.InvalidUtf8, 0, "file");
        yield return BadCase("InvalidHeader", "TestMap", Utf8(ReplaceLine(0, "RatLab.Rooms/2")), RoomImportErrorCode.InvalidHeader, 1, "header");
        yield return BadCase("GridRowTooShortLine2", "TestMap", Utf8(ReplaceLine(1, "AABCC")), RoomImportErrorCode.InvalidGridDimensions, 2, "grid");
        yield return BadCase("GridRowTooLongLine4", "TestMap", Utf8(ReplaceLine(3, "DGGEEFF")), RoomImportErrorCode.InvalidGridDimensions, 4, "grid");
        yield return BadCase("GridMissingFourthRowLine5", "TestMap", Utf8("RatLab.Rooms/1\nAABCCC\nDABBEF\nDGGEEF"), RoomImportErrorCode.InvalidGridDimensions, 5, "grid");
        yield return BadCase("InvalidRoomLetterOutOfRange", "TestMap", Utf8(ReplaceLine(1, "IABCCC")), RoomImportErrorCode.InvalidRoomId, 2, "grid");
        yield return BadCase("InvalidRoomLetterLowercase", "TestMap", Utf8(ReplaceLine(2, "dABBEF")), RoomImportErrorCode.InvalidRoomId, 3, "grid");
        yield return BadCase("DisconnectedRoomShape", "TestMap", Utf8(ReplaceLines((1, "AAHCCC"), (4, "DGHHBF"))), RoomImportErrorCode.InvalidRoomShape, 0, "grid");
        yield return BadCase("WrongRoomCellCount", "TestMap", Utf8(ReplaceLine(1, "AAACCC")), RoomImportErrorCode.InvalidRoomShape, 0, "grid");
        yield return BadCase(
            "AllStraightRooms",
            "TestMap",
            Utf8(
                "RatLab.Rooms/1\n" +
                "AAABBB\n" +
                "CCCDDD\n" +
                "EEEFFF\n" +
                "GGGHHH\n" +
                "bell E1\n" +
                "valve D4\n" +
                "doors C1-D1 A1-A2 D1-D2 C2-D2 A2-A3 D2-D3 C3-D3 A3-A4 D3-D4 C4-D4\n" +
                "holes E1-E2"),
            RoomImportErrorCode.MissingRoomVariety,
            0,
            "grid");
        yield return BadCase(
            "AllCornerRooms",
            "TestMap",
            Utf8(
                "RatLab.Rooms/1\n" +
                "AABCCD\n" +
                "ABBCDD\n" +
                "EEFGGH\n" +
                "EFFGHH\n" +
                "bell E1\n" +
                "valve D4\n" +
                "doors B1-C1 C1-D1 E1-F1 A2-A3 C2-C3 D2-D3 F2-F3 B3-C3 C3-D3 E3-F3\n" +
                "holes E2-E3"),
            RoomImportErrorCode.MissingRoomVariety,
            0,
            "grid");
        yield return BadCase("BadBellSyntaxLine6", "TestMap", Utf8(ReplaceLine(5, "bellE1")), RoomImportErrorCode.InvalidObjectiveLine, 6, "bell");
        yield return BadCase("BadValveSyntaxLine7", "TestMap", Utf8(ReplaceLine(6, "valve")), RoomImportErrorCode.InvalidObjectiveLine, 7, "valve");
        yield return BadCase("InvalidCellOnBellLine6", "TestMap", Utf8(ReplaceLine(5, "bell G1")), RoomImportErrorCode.InvalidCell, 6, "bell");
        yield return BadCase("InvalidCellOnValveLine7", "TestMap", Utf8(ReplaceLine(6, "valve D5")), RoomImportErrorCode.InvalidCell, 7, "valve");
        yield return BadCase("InvalidCellOnDoorsLine8", "TestMap", Utf8(ValidLayoutText.Replace("A1-A2", "A1-G2", StringComparison.Ordinal)), RoomImportErrorCode.InvalidCell, 8, "doors");
        yield return BadCase("InvalidCellOnHolesLine9", "TestMap", Utf8(ValidLayoutText.Replace("E1-E2", "Z1-E2", StringComparison.Ordinal)), RoomImportErrorCode.InvalidCell, 9, "holes");
        yield return BadCase("BellOutsideAllowedSlots", "TestMap", Utf8(ReplaceLine(5, "bell D1")), RoomImportErrorCode.InvalidObjectiveCell, 6, "bell");
        yield return BadCase("ValveOutsideAllowedSlots", "TestMap", Utf8(ReplaceLine(6, "valve F4")), RoomImportErrorCode.InvalidObjectiveCell, 7, "valve");
        yield return BadCase("BadDoorsKeywordLine8", "TestMap", Utf8(ReplaceLine(7, "door A1-A2")), RoomImportErrorCode.InvalidOpeningLine, 8, "doors");
        yield return BadCase("EmptyDoorsLine8", "TestMap", Utf8(ReplaceLine(7, "doors")), RoomImportErrorCode.InvalidOpeningLine, 8, "doors");
        yield return BadCase("BadHolesKeywordLine9", "TestMap", Utf8(ReplaceLine(8, "vents E1-E2")), RoomImportErrorCode.InvalidOpeningLine, 9, "holes");
        yield return BadCase("BadDoorsTokenLine8", "TestMap", Utf8(ValidLayoutText.Replace("A1-A2", "A1:A2", StringComparison.Ordinal)), RoomImportErrorCode.InvalidOpeningToken, 8, "doors");
        yield return BadCase("BadHolesTokenLine9", "TestMap", Utf8(ValidLayoutText.Replace("E1-E2", "E1_E2", StringComparison.Ordinal)), RoomImportErrorCode.InvalidOpeningToken, 9, "holes");
        yield return BadCase("NonAdjacentOpeningLine8", "TestMap", Utf8(ValidLayoutText.Replace("A1-A2", "A1-B2", StringComparison.Ordinal)), RoomImportErrorCode.InvalidOpeningBoundary, 8, "doors");
        yield return BadCase("SameRoomOpeningLine8", "TestMap", Utf8(ValidLayoutText.Replace("doors ", "doors A1-B1 ", StringComparison.Ordinal)), RoomImportErrorCode.InvalidOpeningBoundary, 8, "doors");
        yield return BadCase("DuplicateDoorOpeningLine8", "TestMap", Utf8(ValidLayoutText.Replace("doors A1-A2", "doors A1-A2 A2-A1", StringComparison.Ordinal)), RoomImportErrorCode.InvalidOpeningBoundary, 8, "doors");
        yield return BadCase("HoleDuplicatesDoorLine9", "TestMap", Utf8(ValidLayoutText.Replace("holes ", "holes A1-A2 ", StringComparison.Ordinal)), RoomImportErrorCode.InvalidOpeningBoundary, 9, "holes");
        yield return BadCase("UnexpectedTrailingTextLine10", "TestMap", Utf8(ValidLayoutText + "\nextra"), RoomImportErrorCode.UnexpectedTrailingData, 10, "trailing");
        yield return BadCase("UnexpectedTrailingBlankLine10", "TestMap", Utf8(ValidLayoutText + "\n\n"), RoomImportErrorCode.UnexpectedTrailingData, 10, "trailing");
        yield return BadCase(
            "UnreachableFromNest",
            "TestMap",
            Utf8(ReplaceLines(
                (7, "doors C1-D1 F1-F2 C2-C3 E2-F2 A3-B3 D3-D4 E3-F3 A4-B4 B4-C4 E4-F4"),
                (8, "holes E1-E2 D2-D3 C3-D3"))),
            RoomImportErrorCode.UnreachableFromNest,
            0,
            "path");
        yield return BadCase(
            "ChefCannotCarryToCage",
            "TestMap",
            Utf8(ReplaceLine(7, "doors C1-D1 F1-F2 C2-C3 E2-F2 A3-B3 D3-D4 E3-F3 A4-B4 B4-C4 E4-F4")),
            RoomImportErrorCode.ChefCannotCarryToCage,
            0,
            "path");
        yield return BadCase(
            "SingleDoorBlocksObjectives",
            "TestMap",
            Utf8(ReplaceLine(7, "doors C1-D1 F1-F2 B2-B3 C2-C3 E2-F2 A3-B3 D3-D4 E3-F3 B4-C4 E4-F4")),
            RoomImportErrorCode.SingleDoorBlocksObjectives,
            0,
            "doors");
        yield return BadCase("MissingRatHoleLine9", "TestMap", Utf8(ReplaceLine(8, "holes")), RoomImportErrorCode.MissingRatHole, 9, "holes");
        yield return BadCase("InvalidNameEmpty", string.Empty, ValidLayoutBytes, RoomImportErrorCode.InvalidName, 0, "name");
        yield return BadCase("InvalidNameReservedCon", "CON", ValidLayoutBytes, RoomImportErrorCode.InvalidName, 0, "name");
        yield return BadCase("InvalidNameReservedLpt1", "LPT1", ValidLayoutBytes, RoomImportErrorCode.InvalidName, 0, "name");
        yield return BadCase("InvalidNameSlash", "bad/name", ValidLayoutBytes, RoomImportErrorCode.InvalidName, 0, "name");
        yield return BadCase("InvalidNameTooLong", new string('a', 49), ValidLayoutBytes, RoomImportErrorCode.InvalidName, 0, "name");
    }

    [Theory]
    [MemberData(nameof(BadInputCases))]
    public void BadInputsMatchBetweenRoomFileAndRoomTemplates(
        string caseName,
        string layoutName,
        byte[] payload,
        RoomImportErrorCode expectedCode,
        int expectedLine,
        string expectedField)
    {
        Assert.False(string.IsNullOrEmpty(caseName));

        bool parsed = RoomFile.TryParseBytes(payload, layoutName, out var layout, out var error);
        Assert.False(parsed);
        Assert.Null(layout);
        Assert.NotNull(error);
        Assert.Equal(expectedCode, error.Code);
        Assert.Equal(expectedLine, error.Line);
        Assert.Equal(expectedField, error.Field);
        Assert.False(string.IsNullOrWhiteSpace(error.Message));

        var exception = Assert.Throws<InvalidDataException>(() => RoomTemplates.Decode(130, layoutName, payload));
        Assert.Equal(error.Message, exception.Message);
    }

    [Fact]
    public void NameValidationAndDirectLayoutValidationEnforceReservedNamesAndHoleRequirement()
    {
        Assert.True(RoomFile.IsValidName("Practice"));
        Assert.True(RoomFile.IsValidName("Cellar_Split-01"));
        Assert.True(RoomFile.IsValidName(new string('A', 48)));

        foreach (string badName in new[]
        {
            null, string.Empty, "CON", "con", "NUL", "PRN", "AUX",
            "COM0", "LPT1", "lpt9", "bad/name", "bad\\name", "bad.room",
            "bad name", new string('a', 49)
        })
        {
            Assert.False(RoomFile.IsValidName(badName));
        }

        Assert.True(RoomFile.TryParse(ValidLayoutText, "CellarSplit", out var layout, out var parseError), parseError?.ToString());
        Assert.Null(parseError);

        var edgeKinds = layout.ToEdgeKinds();
        for (int i = 0; i < edgeKinds.Length; i++)
        {
            if (edgeKinds[i] == RoomOpeningKind.Hole)
                edgeKinds[i] = RoomOpeningKind.Door;
        }

        bool validWithoutHoles = RoomFile.TryValidateLayout(
            layout.Rooms.ToArray(),
            layout.BellCell,
            layout.ValveCell,
            edgeKinds,
            out var holeError);
        Assert.False(validWithoutHoles);
        Assert.NotNull(holeError);
        Assert.Equal(RoomImportErrorCode.MissingRatHole, holeError.Code);
        Assert.Equal(0, holeError.Line);
        Assert.Equal("holes", holeError.Field);
        Assert.False(string.IsNullOrWhiteSpace(holeError.Message));
    }

    [Fact]
    public void TryImportHostMapInstallsAtomicallyProtectsExistingFileAndReplacesCleanly()
    {
        string repoRoot = FindRepoRoot();
        byte[] quaysideBytes = File.ReadAllBytes(Path.Combine(repoRoot, "extensions", "RatLab.Rooms", "Layouts", "Quayside.room"));
        byte[] cellarBytes = File.ReadAllBytes(Path.Combine(repoRoot, "examples", "CellarSplit", "Practice.room"));

        string configRoot = Path.Combine(_tempRoot, "host-file-config");
        string sourceDir = Path.Combine(_tempRoot, "host-file-sources");
        Directory.CreateDirectory(configRoot);
        Directory.CreateDirectory(sourceDir);

        string quaysideSource = Path.Combine(sourceDir, "QuaysideCopy.room");
        string cellarSource = Path.Combine(sourceDir, "CellarSplitCopy.room");
        string badSource = Path.Combine(sourceDir, "BrokenBell.room");
        File.WriteAllBytes(quaysideSource, quaysideBytes);
        File.WriteAllBytes(cellarSource, cellarBytes);
        File.WriteAllBytes(badSource, Utf8(ReplaceLine(5, "bell D1")));

        string layoutsDir = Path.Combine(configRoot, "RatLab", "Layouts");
        string practicePath = Path.Combine(layoutsDir, "Practice.room");

        bool freshOk = RoomFile.TryImportHostMap(quaysideSource, configRoot, out var freshResult, out var freshError, overwrite: false);
        Assert.True(freshOk, freshError?.ToString());
        Assert.Null(freshError);
        Assert.NotNull(freshResult);
        Assert.False(freshResult.OverwroteExisting);
        Assert.Equal(Path.GetFullPath(quaysideSource), freshResult.SourcePath);
        Assert.Equal(practicePath, freshResult.DestinationPath);
        Assert.True(File.Exists(practicePath));
        Assert.Equal(quaysideBytes, File.ReadAllBytes(practicePath));
        Assert.Equal(ComputeSha256Hex(quaysideBytes), freshResult.Layout.Sha256);
        var nestToValve = freshResult.Layout.FindShortestRoute(RoomLayout.NestCell, freshResult.Layout.ValveCell, chefOnly: false);
        var valveToBell = freshResult.Layout.FindShortestRoute(freshResult.Layout.ValveCell, freshResult.Layout.BellCell, chefOnly: false);
        var chefCageToNest = freshResult.Layout.FindShortestRoute(RoomLayout.CageCell, RoomLayout.NestCell, chefOnly: true);
        AssertValidRoute(freshResult.Layout, nestToValve, RoomLayout.NestCell, freshResult.Layout.ValveCell, chefOnly: false);
        AssertValidRoute(freshResult.Layout, valveToBell, freshResult.Layout.ValveCell, freshResult.Layout.BellCell, chefOnly: false);
        AssertValidRoute(freshResult.Layout, chefCageToNest, RoomLayout.CageCell, RoomLayout.NestCell, chefOnly: true);

        Assert.True(RoomTemplates.TryHostMap(2_000_001, configRoot, out var hostPlan, out var hostBytes));
        Assert.Equal(quaysideBytes, hostBytes);
        AssertLayoutMatchesPlan(freshResult.Layout, hostPlan);

        bool blockedOk = RoomFile.TryImportHostMap(cellarSource, configRoot, out var blockedResult, out var blockedError, overwrite: false);
        Assert.False(blockedOk);
        Assert.Null(blockedResult);
        Assert.NotNull(blockedError);
        Assert.Equal(RoomImportErrorCode.DestinationExists, blockedError.Code);
        Assert.Equal(0, blockedError.Line);
        Assert.Equal("destination", blockedError.Field);
        Assert.Equal(quaysideBytes, File.ReadAllBytes(practicePath));

        bool invalidOk = RoomFile.TryImportHostMap(badSource, configRoot, out var invalidResult, out var invalidError, overwrite: true);
        Assert.False(invalidOk);
        Assert.Null(invalidResult);
        Assert.NotNull(invalidError);
        Assert.Equal(RoomImportErrorCode.InvalidObjectiveCell, invalidError.Code);
        Assert.Equal(6, invalidError.Line);
        Assert.Equal("bell", invalidError.Field);
        Assert.Equal(quaysideBytes, File.ReadAllBytes(practicePath));
        Assert.Equal(practicePath, Assert.Single(Directory.GetFiles(layoutsDir)));

        bool replaceOk = RoomFile.TryImportHostMap(cellarSource, configRoot, out var replaceResult, out var replaceError, overwrite: true);
        Assert.True(replaceOk, replaceError?.ToString());
        Assert.Null(replaceError);
        Assert.NotNull(replaceResult);
        Assert.True(replaceResult.OverwroteExisting);
        Assert.Equal(ComputeSha256Hex(cellarBytes), replaceResult.Layout.Sha256);
        Assert.NotEqual(freshResult.Layout.Sha256, replaceResult.Layout.Sha256);
        Assert.Equal(cellarBytes, File.ReadAllBytes(practicePath));
        Assert.Equal(practicePath, Assert.Single(Directory.GetFiles(layoutsDir)));

        Assert.True(RoomTemplates.TryHostMap(2_000_002, configRoot, out var replacedPlan, out var replacedBytes));
        Assert.Equal(cellarBytes, replacedBytes);
        AssertLayoutMatchesPlan(replaceResult.Layout, replacedPlan);
    }

    [Fact]
    public void TryImportHostMapBytesInstallsAtomicallyProtectsExistingFileAndReplacesCleanly()
    {
        string repoRoot = FindRepoRoot();
        byte[] quaysideBytes = File.ReadAllBytes(Path.Combine(repoRoot, "extensions", "RatLab.Rooms", "Layouts", "Quayside.room"));
        byte[] cellarBytes = File.ReadAllBytes(Path.Combine(repoRoot, "examples", "CellarSplit", "Practice.room"));

        string configRoot = Path.Combine(_tempRoot, "host-bytes-config");
        Directory.CreateDirectory(configRoot);
        string layoutsDir = Path.Combine(configRoot, "RatLab", "Layouts");
        string practicePath = Path.Combine(layoutsDir, "Practice.room");

        bool freshOk = RoomFile.TryImportHostMapBytes(quaysideBytes, "Quayside", configRoot, out var freshResult, out var freshError, overwrite: false);
        Assert.True(freshOk, freshError?.ToString());
        Assert.Null(freshError);
        Assert.NotNull(freshResult);
        Assert.False(freshResult.OverwroteExisting);
        Assert.Equal(string.Empty, freshResult.SourcePath);
        Assert.Equal(practicePath, freshResult.DestinationPath);
        Assert.Equal(quaysideBytes, File.ReadAllBytes(practicePath));
        Assert.Equal(ComputeSha256Hex(quaysideBytes), freshResult.Layout.Sha256);

        Assert.True(RoomTemplates.TryHostMap(2_000_011, configRoot, out var hostPlan, out var hostBytes));
        Assert.Equal(quaysideBytes, hostBytes);
        AssertLayoutMatchesPlan(freshResult.Layout, hostPlan);

        bool blockedOk = RoomFile.TryImportHostMapBytes(cellarBytes, "CellarSplit", configRoot, out var blockedResult, out var blockedError, overwrite: false);
        Assert.False(blockedOk);
        Assert.Null(blockedResult);
        Assert.NotNull(blockedError);
        Assert.Equal(RoomImportErrorCode.DestinationExists, blockedError.Code);
        Assert.Equal(quaysideBytes, File.ReadAllBytes(practicePath));

        byte[] invalidBytes = Utf8(ReplaceLine(0, "RatLab.Rooms/9"));
        bool invalidOk = RoomFile.TryImportHostMapBytes(invalidBytes, "BadHeader", configRoot, out var invalidResult, out var invalidError, overwrite: true);
        Assert.False(invalidOk);
        Assert.Null(invalidResult);
        Assert.NotNull(invalidError);
        Assert.Equal(RoomImportErrorCode.InvalidHeader, invalidError.Code);
        Assert.Equal(1, invalidError.Line);
        Assert.Equal(quaysideBytes, File.ReadAllBytes(practicePath));
        Assert.Equal(practicePath, Assert.Single(Directory.GetFiles(layoutsDir)));

        bool replaceOk = RoomFile.TryImportHostMapBytes(cellarBytes, "CellarSplit", configRoot, out var replaceResult, out var replaceError, overwrite: true);
        Assert.True(replaceOk, replaceError?.ToString());
        Assert.Null(replaceError);
        Assert.NotNull(replaceResult);
        Assert.True(replaceResult.OverwroteExisting);
        Assert.Equal(ComputeSha256Hex(cellarBytes), replaceResult.Layout.Sha256);
        Assert.NotEqual(freshResult.Layout.Sha256, replaceResult.Layout.Sha256);
        Assert.Equal(cellarBytes, File.ReadAllBytes(practicePath));
        Assert.Equal(practicePath, Assert.Single(Directory.GetFiles(layoutsDir)));

        Assert.True(RoomTemplates.TryHostMap(2_000_012, configRoot, out var updatedPlan, out var updatedBytes));
        Assert.Equal(cellarBytes, updatedBytes);
        AssertLayoutMatchesPlan(replaceResult.Layout, updatedPlan);

        var nestToValve = replaceResult.Layout.FindShortestRoute(RoomLayout.NestCell, replaceResult.Layout.ValveCell, chefOnly: false);
        var valveToBell = replaceResult.Layout.FindShortestRoute(replaceResult.Layout.ValveCell, replaceResult.Layout.BellCell, chefOnly: false);
        var chefCageToNest = replaceResult.Layout.FindShortestRoute(RoomLayout.CageCell, RoomLayout.NestCell, chefOnly: true);
        AssertValidRoute(replaceResult.Layout, nestToValve, RoomLayout.NestCell, replaceResult.Layout.ValveCell, chefOnly: false);
        AssertValidRoute(replaceResult.Layout, valveToBell, replaceResult.Layout.ValveCell, replaceResult.Layout.BellCell, chefOnly: false);
        AssertValidRoute(replaceResult.Layout, chefCageToNest, RoomLayout.CageCell, RoomLayout.NestCell, chefOnly: true);
    }

    [Fact]
    public void TryImportHostMapAndBytesDefaultToNoOverwrite()
    {
        string repoRoot = FindRepoRoot();
        byte[] quaysideBytes = File.ReadAllBytes(Path.Combine(repoRoot, "extensions", "RatLab.Rooms", "Layouts", "Quayside.room"));
        byte[] cellarBytes = File.ReadAllBytes(Path.Combine(repoRoot, "examples", "CellarSplit", "Practice.room"));

        string configRoot = Path.Combine(_tempRoot, "host-default-no-overwrite-config");
        string sourceDir = Path.Combine(_tempRoot, "host-default-no-overwrite-sources");
        Directory.CreateDirectory(configRoot);
        Directory.CreateDirectory(sourceDir);

        string quaysideSource = Path.Combine(sourceDir, "QuaysideSeed.room");
        string cellarSource = Path.Combine(sourceDir, "CellarSplitCandidate.room");
        File.WriteAllBytes(quaysideSource, quaysideBytes);
        File.WriteAllBytes(cellarSource, cellarBytes);

        string layoutsDir = Path.Combine(configRoot, "RatLab", "Layouts");
        string practicePath = Path.Combine(layoutsDir, "Practice.room");

        bool seedOk = RoomFile.TryImportHostMap(quaysideSource, configRoot, out var seedResult, out var seedError);
        Assert.True(seedOk, seedError?.ToString());
        Assert.Null(seedError);
        Assert.NotNull(seedResult);
        Assert.False(seedResult.OverwroteExisting);
        Assert.Equal(quaysideBytes, File.ReadAllBytes(practicePath));

        bool fileOk = RoomFile.TryImportHostMap(cellarSource, configRoot, out var fileResult, out var fileError);
        Assert.False(fileOk);
        Assert.Null(fileResult);
        Assert.NotNull(fileError);
        Assert.Equal(RoomImportErrorCode.DestinationExists, fileError.Code);
        Assert.Equal(0, fileError.Line);
        Assert.Equal("destination", fileError.Field);
        Assert.Equal(quaysideBytes, File.ReadAllBytes(practicePath));

        bool bytesOk = RoomFile.TryImportHostMapBytes(cellarBytes, "CellarSplit", configRoot, out var bytesResult, out var bytesError);
        Assert.False(bytesOk);
        Assert.Null(bytesResult);
        Assert.NotNull(bytesError);
        Assert.Equal(RoomImportErrorCode.DestinationExists, bytesError.Code);
        Assert.Equal(0, bytesError.Line);
        Assert.Equal("destination", bytesError.Field);
        Assert.Equal(quaysideBytes, File.ReadAllBytes(practicePath));
        Assert.Equal(practicePath, Assert.Single(Directory.GetFiles(layoutsDir)));
    }

    [Theory]
    [InlineData(FileShare.Read)]
    [InlineData(FileShare.ReadWrite)]
    public void HostImportPreservesLockedWindowsMapAndItsAttributes(FileShare share)
    {
        if (!OperatingSystem.IsWindows())
            return;

        Assert.True(RoomFile.TryImportHostMapBytes(ValidLayoutBytes, "CellarSplit", _tempRoot, out var original, out _));
        string target = original.DestinationPath;
        File.SetAttributes(target, FileAttributes.Hidden);
        var attributes = File.GetAttributes(target);

        // Neither share permits replacing the file, even if it permits in-place writes.
        using var reader = File.Open(target, FileMode.Open, FileAccess.Read, share);
        Assert.False(RoomFile.TryImportHostMapBytes(Utf8(ReplaceLine(5, "bell F1")), "MovedBell", _tempRoot,
            out var result, out var error, overwrite: true));
        Assert.Null(result);
        Assert.Equal(RoomImportErrorCode.IoError, error.Code);
        Assert.Equal("destination", error.Field);
        Assert.Equal(attributes, File.GetAttributes(target));
        Assert.Equal(ValidLayoutBytes, File.ReadAllBytes(target));
        Assert.Equal(target, Assert.Single(Directory.GetFiles(Path.GetDirectoryName(target))));
    }

    [Fact]
    public void HostImportReplacesMapWithoutChangingAnOpenReader()
    {
        Assert.True(RoomFile.TryImportHostMapBytes(ValidLayoutBytes, "CellarSplit", _tempRoot, out var original, out _));
        string target = original.DestinationPath;
        string source = Path.Combine(_tempRoot, "MovedBell.room");
        byte[] replacement = Utf8(ReplaceLine(5, "bell F1"));
        File.WriteAllBytes(source, replacement);

        using var reader = File.Open(target, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        Assert.True(RoomFile.TryImportHostMap(source, _tempRoot, out var result, out var error, overwrite: true),
            error?.ToString());
        Assert.True(result.OverwroteExisting);
        Assert.Equal(replacement, File.ReadAllBytes(target));
        using var previous = new MemoryStream();
        reader.CopyTo(previous);
        Assert.Equal(ValidLayoutBytes, previous.ToArray());
        Assert.Equal(target, Assert.Single(Directory.GetFiles(Path.GetDirectoryName(target))));
    }

    [Fact]
    public void ErrorMessagesNeverLeakSourcePathsTempRootsOrUserPrefixes()
    {
        string configRoot = Path.Combine(_tempRoot, "privacy-config");
        string sourceDir = Path.Combine(_tempRoot, "privacy-sources");
        Directory.CreateDirectory(configRoot);
        Directory.CreateDirectory(sourceDir);

        string missingFileName = "secret-missing-layout.room";
        string missingSource = Path.Combine(sourceDir, missingFileName);
        Assert.False(RoomFile.TryImportHostMap(missingSource, configRoot, out _, out var missingError));
        Assert.Equal(RoomImportErrorCode.SourceNotFound, missingError.Code);
        AssertNoPathLeak(missingError, missingSource, configRoot, missingFileName);

        string missingConfigRoot = Path.Combine(_tempRoot, "missing-config-root-dir");
        Assert.False(RoomFile.TryImportHostMapBytes(ValidLayoutBytes, "CellarSplit", missingConfigRoot, out _, out var missingDestError));
        Assert.Equal(RoomImportErrorCode.InvalidDestination, missingDestError.Code);
        AssertNoPathLeak(missingDestError, string.Empty, missingConfigRoot, "missing-config-root-dir");

        string fileAsConfigName = "not-a-config-dir.txt";
        string fileAsConfigRoot = Path.Combine(_tempRoot, fileAsConfigName);
        File.WriteAllText(fileAsConfigRoot, "placeholder");
        Assert.False(RoomFile.TryImportHostMapBytes(ValidLayoutBytes, "CellarSplit", fileAsConfigRoot, out _, out var fileDestError));
        Assert.Equal(RoomImportErrorCode.InvalidDestination, fileDestError.Code);
        AssertNoPathLeak(fileDestError, string.Empty, fileAsConfigRoot, fileAsConfigName);

        Assert.True(RoomFile.TryImportHostMapBytes(ValidLayoutBytes, "CellarSplit", configRoot, out _, out _, overwrite: true));
        string validFileName = "secret-valid-source.room";
        string validSource = Path.Combine(sourceDir, validFileName);
        File.WriteAllBytes(validSource, ValidLayoutBytes);
        Assert.False(RoomFile.TryImportHostMap(validSource, configRoot, out _, out var existsError, overwrite: false));
        Assert.Equal(RoomImportErrorCode.DestinationExists, existsError.Code);
        AssertNoPathLeak(existsError, validSource, configRoot, validFileName);

        string largeFileName = "secret-oversize-layout.room";
        string largeSource = Path.Combine(sourceDir, largeFileName);
        File.WriteAllBytes(largeSource, new byte[RoomLayout.MaxBytes + 64]);
        Assert.False(RoomFile.TryImportHostMap(largeSource, configRoot, out _, out var largeError, overwrite: true));
        Assert.Equal(RoomImportErrorCode.FileTooLarge, largeError.Code);
        AssertNoPathLeak(largeError, largeSource, configRoot, largeFileName);

        string syntaxFileName = "secret-syntax-broken.room";
        string syntaxSource = Path.Combine(sourceDir, syntaxFileName);
        File.WriteAllBytes(syntaxSource, Utf8(ReplaceLine(7, "doors A1:A2")));
        Assert.False(RoomFile.TryImportHostMap(syntaxSource, configRoot, out _, out var syntaxError, overwrite: true));
        Assert.Equal(RoomImportErrorCode.InvalidOpeningToken, syntaxError.Code);
        Assert.Equal(8, syntaxError.Line);
        AssertNoPathLeak(syntaxError, syntaxSource, configRoot, syntaxFileName);
    }

    [Fact]
    public void RoomImportErrorCodeNumericValuesArePinnedForAbiStability()
    {
        RoomImportErrorCode[] expected =
        {
            RoomImportErrorCode.None,
            RoomImportErrorCode.InvalidName,
            RoomImportErrorCode.SourceNotFound,
            RoomImportErrorCode.ReparsePointRejected,
            RoomImportErrorCode.IoError,
            RoomImportErrorCode.EmptyFile,
            RoomImportErrorCode.FileTooLarge,
            RoomImportErrorCode.InvalidUtf8,
            RoomImportErrorCode.InvalidHeader,
            RoomImportErrorCode.InvalidGridDimensions,
            RoomImportErrorCode.InvalidRoomId,
            RoomImportErrorCode.InvalidRoomShape,
            RoomImportErrorCode.MissingRoomVariety,
            RoomImportErrorCode.InvalidObjectiveLine,
            RoomImportErrorCode.InvalidCell,
            RoomImportErrorCode.InvalidObjectiveCell,
            RoomImportErrorCode.InvalidOpeningLine,
            RoomImportErrorCode.InvalidOpeningToken,
            RoomImportErrorCode.InvalidOpeningBoundary,
            RoomImportErrorCode.UnexpectedTrailingData,
            RoomImportErrorCode.UnreachableFromNest,
            RoomImportErrorCode.ChefCannotCarryToCage,
            RoomImportErrorCode.SingleDoorBlocksObjectives,
            RoomImportErrorCode.MissingRatHole,
            RoomImportErrorCode.DestinationExists,
            RoomImportErrorCode.InvalidDestination
        };

        Assert.Equal(26, expected.Length);
        Assert.Equal(expected, Enum.GetValues<RoomImportErrorCode>());
        for (int code = 0; code < expected.Length; code++)
            Assert.Equal(code, (int)expected[code]);
    }

    private void AssertNoPathLeak(RoomImportError error, string sourcePath, string configRoot, string fileName)
    {
        Assert.NotNull(error);
        Assert.False(string.IsNullOrWhiteSpace(error.Message));

        string[] surfaces = { error.Message, error.ToString() };
        string root = Path.GetPathRoot(_tempRoot);
        string drivePrefix = root != null && root.Length >= 2 && root[1] == ':' ? root.Substring(0, 2) : null;
        string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        foreach (string text in surfaces)
        {
            Assert.DoesNotContain(_tempRoot, text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(PrivacySentinel, text, StringComparison.OrdinalIgnoreCase);
            if (!string.IsNullOrEmpty(sourcePath))
                Assert.DoesNotContain(sourcePath, text, StringComparison.OrdinalIgnoreCase);
            if (!string.IsNullOrEmpty(configRoot))
                Assert.DoesNotContain(configRoot, text, StringComparison.OrdinalIgnoreCase);
            if (!string.IsNullOrEmpty(fileName))
                Assert.DoesNotContain(fileName, text, StringComparison.OrdinalIgnoreCase);
            if (!string.IsNullOrEmpty(drivePrefix))
            {
                Assert.DoesNotContain(drivePrefix + "\\", text, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain(drivePrefix + "/", text, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("\\", text, StringComparison.Ordinal);
            }
            if (!string.IsNullOrEmpty(userProfile))
                Assert.DoesNotContain(userProfile, text, StringComparison.OrdinalIgnoreCase);
        }
    }

    private static void AssertLayoutMatchesPlan(RoomLayout layout, RoomPlan plan)
    {
        Assert.Equal(layout.BellCell, plan.Bell);
        Assert.Equal(layout.ValveCell, plan.Valve);
        Assert.Equal(layout.Rooms.ToArray(), plan.Rooms);
        Assert.Equal(RoomLayout.BoundaryCount, layout.Boundaries.Count);
        Assert.Equal(RoomLayout.BoundaryCount, plan.Edges.Length);

        for (int i = 0; i < RoomLayout.BoundaryCount; i++)
        {
            var boundary = layout.Boundaries[i];
            var edge = plan.Edges[i];
            Assert.Equal(boundary.CellA, edge.A);
            Assert.Equal(boundary.CellB, edge.B);
            Assert.Equal((int)boundary.Kind, (int)edge.Kind);
        }

        var layoutDoors = layout.Doors.Select(boundary => (boundary.CellA, boundary.CellB)).ToArray();
        var planDoors = plan.Edges.Where(edge => edge.Kind == RoomKind.Door).Select(edge => (edge.A, edge.B)).ToArray();
        Assert.Equal(layoutDoors, planDoors);

        var layoutHoles = layout.Holes.Select(boundary => (boundary.CellA, boundary.CellB)).ToArray();
        var planHoles = plan.Edges.Where(edge => edge.Kind == RoomKind.Hole).Select(edge => (edge.A, edge.B)).ToArray();
        Assert.Equal(layoutHoles, planHoles);
    }

    private static void AssertValidRoute(
        RoomLayout layout,
        IReadOnlyList<int> route,
        int expectedStart,
        int expectedGoal,
        bool chefOnly)
    {
        Assert.NotNull(route);
        Assert.True(route.Count >= 2, "Expected a non-trivial route between distinct cells.");
        Assert.Equal(expectedStart, route[0]);
        Assert.Equal(expectedGoal, route[route.Count - 1]);

        for (int i = 0; i < route.Count - 1; i++)
        {
            int a = route[i];
            int b = route[i + 1];
            if (a > b)
                (a, b) = (b, a);

            var edge = Assert.Single(layout.Boundaries, boundary => boundary.CellA == a && boundary.CellB == b);
            Assert.NotEqual(RoomOpeningKind.Wall, edge.Kind);
            if (chefOnly)
                Assert.NotEqual(RoomOpeningKind.Hole, edge.Kind);
        }
    }

    private static string BuildStructuralSignature(RoomLayout layout)
    {
        var builder = new StringBuilder(RoomLayout.CellCount + RoomLayout.BoundaryCount + 16);
        builder.Append(layout.BellCell.ToString(CultureInfo.InvariantCulture));
        builder.Append(':');
        builder.Append(layout.ValveCell.ToString(CultureInfo.InvariantCulture));
        builder.Append(':');
        for (int i = 0; i < layout.Rooms.Count; i++)
            builder.Append((char)('A' + layout.Rooms[i]));
        builder.Append(':');
        for (int i = 0; i < layout.Boundaries.Count; i++)
            builder.Append((int)layout.Boundaries[i].Kind);
        return builder.ToString();
    }

    private static string FindRepoRoot([CallerFilePath] string callerFile = "")
    {
        string[] starts =
        {
            string.IsNullOrEmpty(callerFile) ? null : Path.GetDirectoryName(callerFile),
            Directory.GetCurrentDirectory(),
            AppContext.BaseDirectory
        };
        foreach (string start in starts)
        {
            if (string.IsNullOrEmpty(start) || !Directory.Exists(start))
                continue;
            var directory = new DirectoryInfo(start);
            while (directory != null)
            {
                if (File.Exists(Path.Combine(directory.FullName, "Directory.Build.props")) &&
                    Directory.Exists(Path.Combine(directory.FullName, "extensions")) &&
                    File.Exists(Path.Combine(directory.FullName, "examples", "CellarSplit", "Practice.room")))
                    return directory.FullName;
                directory = directory.Parent;
            }
        }
        throw new DirectoryNotFoundException("Could not locate repository root containing Directory.Build.props.");
    }

    private static string ComputeSha256Hex(byte[] bytes)
    {
        byte[] hash = SHA256.HashData(bytes);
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

    private static object[] BadCase(
        string caseName,
        string layoutName,
        byte[] payload,
        RoomImportErrorCode expectedCode,
        int expectedLine,
        string expectedField) =>
        new object[] { caseName, layoutName, payload, expectedCode, expectedLine, expectedField };

    private static byte[] Utf8(string text) => Encoding.UTF8.GetBytes(text);

    private static string ReplaceLine(int zeroBasedIndex, string replacement) =>
        ReplaceLines((zeroBasedIndex, replacement));

    private static string ReplaceLines(params (int Index, string Value)[] replacements)
    {
        string[] lines = ValidLayoutText.Split('\n');
        foreach (var (index, value) in replacements)
            lines[index] = value;
        return string.Join("\n", lines);
    }
}

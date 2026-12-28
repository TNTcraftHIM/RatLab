using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Text;
using BepInEx;

namespace RatLab.LocalTrio;

// 只在隔离探针中准备样例。PlayerMaps 在客机写入另一张图作为对照，其他场次不创建客机目录。
public sealed partial class TrioProbe
{
    private static int _lastGuestCode;
    private static string _ownedMap;
    private static string GuestDirectory => Path.Combine(Paths.ConfigPath, "RatLab", "Layouts");
    private static string GuestPath => Path.Combine(GuestDirectory, "Practice.room");
    // PlayerMaps 返厅时移走自己的文件，空目录可以留给同一副本的后续场次。
    private static bool NoGuestMaps => !Directory.Exists(GuestDirectory) || !Directory.EnumerateFiles(GuestDirectory, "*.room").Any();
    private static readonly UTF8Encoding GuestUtf8 = new(false, true);

    private static void WriteGuestFixture(string text)
    {
        Require((Host || PlayerMaps) && string.IsNullOrEmpty(_ownedMap) && !File.Exists(GuestPath), "fresh local fixture");
        Directory.CreateDirectory(GuestDirectory);
        byte[] data = GuestUtf8.GetBytes(text);
        using (var stream = new FileStream(GuestPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            stream.Write(data, 0, data.Length);
        _ownedMap = text;
    }

    private static void ArchiveGuestFixture()
    {
        Require((Host || PlayerMaps) && !string.IsNullOrEmpty(_ownedMap) && File.ReadAllText(GuestPath, GuestUtf8) == _ownedMap,
            "probe owns unchanged fixture");
        File.Move(GuestPath, Marker($"{Role}-input-{_round}.room"));
        _ownedMap = null;
    }

    private static string GuestInput(string name) =>
        File.ReadAllText(Path.Combine(_root, "build", "input", name + ".room"), GuestUtf8).Replace("\r\n", "\n");

    private static void PrepareGuestMap()
    {
        if (PlayerMaps)
        {
            PreparePlayerMap();
            return;
        }
        if (!Host)
        {
            Require(NoGuestMaps, "guest starts with no layout");
            return;
        }
        Require((int)Rooms("RoomsPlugin", "DrawingChoice") == 4, "host picked its own file");
        if (_round == 1)
            Require(!File.Exists(GuestPath), "isolated test has no existing map");
        if (_missing || _round == 2)
            WriteGuestFixture(GuestInput("First"));
        else if (_round > 2)
            Require(_ownedMap != null && File.ReadAllText(GuestPath, GuestUtf8) == _ownedMap, "next round uses replacement");
    }

    private static void VerifyGuestOffer()
    {
        var sync = Rooms("RoomsPlugin", "_sync");
        Require(sync != null && (byte)Read(sync, "_shortcut") == 0 && (int)Rooms("RoomSync", "Size") == 6,
            "custom map uses shuffle envelope");
        int length = (int)Read(sync, "OfferBytes");
        bool offered = (bool)Read(sync, "Offered");
        bool expected = GuestMapActive || _missing;
        Require(offered == expected && (bool)Read(sync, "InvalidHostMap") == !expected, "host file decision");
        if (offered)
        {
            int code = (int)Read(sync, "Seed");
            Require(code is >= 0x40000000 and <= 0x5fffffff && code != _lastGuestCode &&
                length == 6 + GuestUtf8.GetByteCount(_ownedMap), "fresh code and bounded map body");
            Log($"GUEST OFFER code={code} bytes={length}");
        }
        else
        {
            Require(length == 0, "no proposal on missing or invalid file");
            Log($"GUEST FALLBACK input={(_round == 1 ? "missing" : "oversize")} bytes=0");
        }
        // 在房主正式 Commit 之前将原文件移走。下一张图必须留到下一局才生效。
        if (_ownedMap != null)
            ArchiveGuestFixture();
        if (PlayerMaps)
            return;
        if (!_missing && _round == 2)
        {
            string text = GuestInput("Second");
            WriteGuestFixture(text.Replace("doors ", "doors " + new string(' ', 1024 - GuestUtf8.GetByteCount(text))));
        }
        if (!_missing && _round == 3)
            WriteGuestFixture(new string('x', 1025));
    }

    private static void VerifyGuestState()
    {
        if (!GuestMapActive)
        {
            Require(!Active && (_rooms == null || Rooms("RoomsPlugin", "_sync") == null) &&
                Game.GoalCountVar.Value == 4 && Game.RestaurantRatingVar.Value == 4, "original room after failed proposal");
            Log("GUEST ORIGINAL stars=4");
            return;
        }
        var sync = Rooms("RoomsPlugin", "_sync");
        var plan = Rooms("BranchRound", "_plan");
        int code = (int)Read(plan, "Seed"), local = (int)Rooms("RoomsPlugin", "DrawingChoice");
        int count = (int)Read(sync, "BuiltCount"), length = (int)Read(sync, "OfferBytes");
        bool first = PlayerMaps ? _round == 1 : _round == 2;
        int bell = first ? 4 : 5, sink = first || PlayerMaps ? 21 : 22;
        int expectedLength = PlayerMaps ? (first ? 168 : 180) : (first ? 174 : 1030);
        Require(code is >= 0x40000000 and <= 0x5fffffff && code != _lastGuestCode && (int)Read(sync, "Seed") == code &&
            length == expectedLength && (string)Read(plan, "LayoutName") == "Practice" &&
            (int)Read(plan, "Bell") == bell && (int)Read(plan, "Valve") == sink &&
            local == (Host ? 4 : 0) && Rooms("BranchRound", "Remix") == null && (bool)Read(sync, "Released") &&
            !Canvas.ShowLoadingScreen && count == (Host ? 2 : 1), "guest used the host snapshot, not local files");
        _lastGuestCode = code;
        if (PlayerMaps)
            VerifyPlayerBytes(code);
        Log($"GUEST LIVE code={code} bytes={length} local={local} built={count} mask=False");
        DrawingGeometry(((IEnumerable)Read(plan, "Edges")).Cast<object>(), bell, sink);
    }

    private static void CheckGuestFiles()
    {
        if (PlayerMaps && !Host)
        {
            CheckPlayerFile();
            return;
        }
        if (!Host)
        {
            Require(NoGuestMaps, "guest kept the map in memory");
            Log("GUEST NOFILE");
        }
        else if (_round == Rounds)
            Require(_ownedMap == null && !File.Exists(GuestPath), "fixture inputs archived");
    }
}

using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using BepInEx.Bootstrap;
using Unity.Netcode;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private static double Server => Net.ServerTime.Time;
    private static double LockUntil => (double)Read(Frame, "GoalLockUntil");
    private static string Stamp(double n) => BitConverter.DoubleToInt64Bits(n).ToString(CultureInfo.InvariantCulture);
    private static readonly HashSet<int> ToiletFrames = new();
    private static readonly HashSet<int> PourFrames = new();
    private static readonly List<int> RelightFrames = new();
    private static readonly HashSet<double> WireLocks = new();
    private static int _wireFrames, _wireBad;
    private static uint _observedEpoch;
    private static int _latestPacked;
    private static double _latestLock;
    private static ulong _latestActor;

    private static void ResetWire()
    {
        _wireFrames = _wireBad = _latestPacked = 0;
        _latestLock = _observedEpoch = 0;
        _latestActor = 0;
        ToiletFrames.Clear();
        PourFrames.Clear();
        RelightFrames.Clear();
        WireLocks.Clear();
    }

    private static void ObserveWire(ulong sender, FastBufferReader reader)
    {
        if (_round is not (1 or 2 or 3))
            return;
        var packet = new Packet(reader);
        if (KitchenScenario && packet.Kind == "Kitchen")
        {
            _kitchenRequests++;
            if (!Host || !IsChef || !packet.Valid || packet.Epoch != Epoch || sender != Rat.OwnerClientId ||
                packet.Get<ulong>("Actor") != Rat.NetworkObjectId || packet.Action is not (1 or 2))
                _wireBad++;
            return;
        }
        if (Host || sender != NetworkManager.ServerClientId || !packet.Valid || packet.Kind is not ("Tasks" or "State"))
        {
            Log($"unexpected wire message={packet.Kind} bytes={packet.Bytes} sender={sender} valid={packet.Valid}");
            _wireBad++;
            return;
        }
        if (packet.Kind == "State")
        {
            // An optional Off belongs to this round. Features through CageMultiplier must all be idle.
            if (packet.Epoch == 0 || packet.Epoch != _observedEpoch || packet.Name("Phase") != "Off" ||
                packet.Get<ulong>("WispActorPlusOne") != 0 || !packet.Idle("Features"))
                _wireBad++;
            return;
        }
        if (_observedEpoch == 0)
            _observedEpoch = packet.Epoch;
        _latestActor = packet.Get<ulong>("Actor");
        _latestPacked = packet.Get<int>("TaskProgress");
        _latestLock = packet.Get<double>("GoalLockUntil");
        int oven = _latestPacked & 15, relight = (_latestPacked >> 4) & 15;
        int toilet = (_latestPacked >> 8) & 255, door = (_latestPacked >> 16) & 255;
        int pour = (_latestPacked >> 24) & 255;
        if (packet.Epoch == 0 || packet.Epoch != _observedEpoch || packet.Name("Phase") != "Tasks" ||
            packet.Get<int>("Layout") != 0 || packet.Get<byte>("Features") != 0 ||
            pour != 0 || (KitchenScenario ? (door >> 4) > 2 : door != 0) ||
            !(oven is <= 4 or 9) || toilet > 25 || (!PaperRound && toilet != 0) ||
            (RelightScenario ? oven != 0 || toilet != 0 || relight > 4 : relight != 0) ||
            !(_latestLock >= 0 && _latestLock < double.PositiveInfinity))
            _wireBad++;
        if (RelightScenario && (RelightFrames.Count == 0 || RelightFrames[RelightFrames.Count - 1] != relight))
            RelightFrames.Add(relight);
        _wireFrames++;
        if (_latestLock > 0)
            WireLocks.Add(_latestLock);
        if (toilet > 0)
            ToiletFrames.Add(toilet);
        if (pour > 0)
            PourFrames.Add(pour);
    }

    private static int RoleDefault(string role, string key) =>
        Chainloader.PluginInfos["ratlab.advanced"].Instance.Config.TryGetEntry<int>(role, key, out var entry)
            ? (int)entry.DefaultValue : -1;

    private static bool CurrentFrame()
    {
        if (!Fresh)
            return false;
        var frame = Frame;
        var tuning = Read(_session.Assembly.GetType("RatLab.Advanced.Tuning", true), "Current");
        var runtime = _session.Assembly.GetType("RatLab.Advanced.RoleRuntime", true);
        ulong actor = (ulong)Read(frame, "Actor");
        // Check the expanded frame on both peers. A tasks-only round sends no settings, so both keep the defaults
        // and load no RoleSheets for migrated roles.
        return Convert.ToInt32(Read(frame, "Phase")) == 2 && (int)Read(frame, "Layout") == 0 &&
            Convert.ToByte(Read(frame, "Features")) == 0 && Progress == (int)Read(frame, "TaskProgress") &&
            Convert.ToInt32(Read(frame, "Job")) == 0 && Convert.ToInt32(Read(frame, "Style")) == 5 &&
            (float)Read(frame, "TrapMeters") == -1 &&
            (ulong)Read(frame, "WispActorPlusOne") == 0 &&
            (byte)Read(tuning, "ChefCd") == 30 &&
            (byte)Read(tuning, "CageCd") == 60 && tuning.Equals(Read(tuning.GetType(), "Defaults")) &&
            Read(runtime, "Sheet") == null &&
            ((ICollection)Read(runtime, "Sheets")).Count == 0 &&
            ((ICollection)Read(runtime, "Listed")).Count == 0 &&
            RoleDefault("gunslinger", "recall-cooldown") == 90 &&
            RoleDefault("fighter", "escape") == 8 && RoleDefault("gunslinger", "stun") == 15 &&
            RoleDefault("tarot", "cooldown") == 30 && RoleDefault("gambler", "range") == 6 &&
            RoleDefault("gambler", "time") == 6 && RoleDefault("gambler", "cooldown") == 30 &&
            (bool)Read(Read(frame, "Duel"), "Empty") && (bool)Read(Read(frame, "Exile"), "Empty") &&
            (double)Read(frame, "GunRecallUntil") == 0 && (byte)Read(frame, "CageMultiplier") == 0 &&
            actor == Game.GetControlledPlayerController().NetworkObjectId &&
            (Host || (_observedEpoch == Epoch && _latestActor == actor && _latestPacked == Progress && _latestLock == LockUntil));
    }

    private static void VerifyWire()
    {
        var expected = PaperRound ? new[] { 1, 2, 3, 4, 5, 10, 15, 20, 25 } : Array.Empty<int>();
        Log($"WIRE frames={_wireFrames} locks={WireLocks.Count} features={Convert.ToInt32(Read(_session, "Features"))} " +
            $"toilets={string.Join(",", ToiletFrames.OrderBy(n => n))} invalid={_wireBad}");
        Require(_wireBad == 0 && _latestLock == 0 && (Host ? _wireFrames == 0 :
            _wireFrames > 20 && WireLocks.Count == 2 && ToiletFrames.SetEquals(expected)),
            "raw NGO locks, toilet counters and no retired flags");
    }

    // lobby.4 may append a localization tag. Preserve the tab, path, actual value and default.
    private static string[] TaskRuleRows()
    {
        var rows = ((string)Read(_lobby, "Snapshot")).Split('\n');
        for (int i = 0; i < rows.Length; i++)
        {
            int last = rows[i].LastIndexOf('\t');
            if (last > 0 && last + 2 < rows[i].Length && rows[i][last + 1] == '@')
                rows[i] = rows[i].Substring(0, last);
        }
        return rows;
    }

    // The master switch is on Match. Task choices and the lock live on Tasks.
    private static bool TaskMenu(string[] rows, bool enabled, bool locked)
    {
        const string master = "ratlab.advanced/match/host.tasks", page = "ratlab.advanced/tasks";
        var expected = new[]
        {
            $"F\t{master}\t任务异化\t{(enabled ? 1 : 0)}\td=1",
            $"P\t{page}\t任务\tt=tasks",
            $"F\t{page}/host.expanded-goals\t扩展任务池\t1\td=1",
            $"F\t{page}/host.goals\t随机任务点\t0\td=1",
            "B\t随机复活法阵\t0\td=1", "B\t随机电话号码\t0\td=1", $"B\t任务锁定\t{(locked ? 1 : 0)}\td=1"
        };
        return rows.Where(row => row.StartsWith("F\t" + master + "\t", StringComparison.Ordinal) ||
            row.StartsWith("P\t" + page + "\t", StringComparison.Ordinal) ||
            row.StartsWith("F\t" + page + "/", StringComparison.Ordinal) ||
            row.StartsWith("B\t随机复活法阵\t", StringComparison.Ordinal) ||
            row.StartsWith("B\t随机电话号码\t", StringComparison.Ordinal) ||
            row.StartsWith("B\t任务锁定\t", StringComparison.Ordinal) ||
            row.StartsWith("N\t7 只鼠锁定（秒）\t", StringComparison.Ordinal)).SequenceEqual(expected);
    }

    // Keep the business logic untouched. Set only the same public configuration entries as the
    // native lobby, verify the published per-task flags, then let MatchVersionIssue and StartMatch decide.
    private static IEnumerable<Func<bool>> CheckPool()
    {
        var config = Chainloader.PluginInfos["ratlab.advanced"].Instance.Config;
        Require(config.TryGetEntry<bool>("Match", "GoalPriority", out var priority) &&
            priority.Value == (Host && PriorityOpening), "only the host edits the opening priority");
        // Bits 2 through 5 remain reserved for retired tasks.
        (string Key, string Title, int Bit)[] goals =
        {
            ("GoalOvens", "两台微波炉同时运转", 1),
            ("GoalToilets", "堵住男女厕马桶", 2),
            ("GoalHeist", "偷走戒指和预订牌", 64),
            ("GoalPaper", "去洗手间抽纸", 256),
            ("GoalRelight", "回头点灯", 128),
            ("GoalFlour", "割面粉袋", 512),
            ("GoalNapkins", "烧餐巾", 1024)
        };
        string[] retired = { "厨房门留缝", "两桌吹烛", "别让这杯溢了", "两边放水", "电脑题型混排", "咬线换位", "酒瓶重量变化", "保险箱缺位提示" };
        int index = 0;
        int expectedLock = KitchenScenario ? 0 : BaseLockSeconds;
        foreach (int mask in PaperRound || RelightScenario || KitchenScenario ? new[] { PoolMask } : new[] { 3, 1, 0, 2, 64, 67, PoolMask })
        {
            string key = "options-" + index++;
            yield return Gate(key + "-ready");
            if (Host)
            {
                bool save = config.SaveOnConfigSet;
                try
                {
                    config.SaveOnConfigSet = false;
                    foreach (var goal in goals)
                    {
                        if (!config.TryGetEntry<bool>("Match", goal.Key, out var entry))
                            throw new InvalidOperationException(goal.Key);
                        entry.Value = (mask & goal.Bit) != 0;
                    }
                }
                finally { config.SaveOnConfigSet = save; }
                var settings = Read(Chainloader.PluginInfos["ratlab.advanced"].Instance, "_settings");
                Require(Convert.ToInt32(Read(settings, "AllowedGoals")) == mask &&
                    (int)Read(settings, "GoalLockSeconds") == expectedLock, "configured enabled options " + key);
            }
            bool Published()
            {
                var data = TaskRuleRows();
                return !data.Any(row => retired.Any(name => row.StartsWith("B\t" + name + "\t", StringComparison.Ordinal))) &&
                    TaskMenu(data, enabled: true, locked: !KitchenScenario) &&
                    data.Contains($"B\t扩展任务优先\t{(PriorityOpening ? 1 : 0)}\td=0") &&
                    goals.All(goal => data.Contains($"B\t{goal.Title}\t{((mask & goal.Bit) != 0 ? 1 : 0)}\td=1"));
            }
            yield return Until("lobby publishes goal pool " + mask, Published, 6);
            Log($"POOL step={index} enabled={mask} lock={expectedLock} priority={(PriorityOpening ? 1 : 0)} retired=0");
            yield return Gate(key, mask.ToString());
            Require(PeerData(key) == mask.ToString(), "same lobby task options " + key);
        }
    }
}

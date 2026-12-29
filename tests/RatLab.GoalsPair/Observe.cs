using System;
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
    private static readonly HashSet<int> ToiletFrames = new(), DoorFrames = new();
    private static readonly HashSet<int> PourFrames = new();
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
        DoorFrames.Clear();
        PourFrames.Clear();
        WireLocks.Clear();
    }

    // A reader copied by value shares its cursor with NGO. Never advance the original reader.
    private static void ObserveWire(ulong sender, FastBufferReader reader)
    {
        if (Host || reader.Length - reader.Position != 300 || _round is not (1 or 2 or 3))
            return;
        var data = reader.ToArray();
        int pos = reader.Position;
        int phase = BitConverter.ToInt32(data, pos + 20);
        if (phase == 0)
            return;
        if (phase != 2 || data[pos + 233] != 7 || BitConverter.ToInt32(data, pos + 24) != 0 ||
            BitConverter.ToUInt64(data, pos + 72) != 0 ||
            BitConverter.ToInt32(data, pos + 100) != 5 || BitConverter.ToInt32(data, pos + 104) != 0 ||
            BitConverter.ToSingle(data, pos + 229) != -1 || BitConverter.ToSingle(data, pos + 88) != -1)
            _wireBad++;
        uint epoch = BitConverter.ToUInt32(data, pos);
        if (_observedEpoch == 0)
            _observedEpoch = epoch;
        _latestActor = BitConverter.ToUInt64(data, pos + 4);
        _latestPacked = BitConverter.ToInt32(data, pos + 137);
        _latestLock = BitConverter.ToDouble(data, pos + 204);
        int oven = _latestPacked & 255, toilet = (_latestPacked >> 8) & 255, door = (_latestPacked >> 16) & 255;
        int pour = data[pos + 140];
        if (sender != NetworkManager.ServerClientId || epoch == 0 || epoch != _observedEpoch ||
            (PourScenario ? pour > 117 || (oven | toilet | door) != 0 : pour != 0) || (SinkScenario && _latestPacked != 0) ||
            !(oven is <= 4 or 9) || toilet > 25 || (!PaperRound && toilet != 0) ||
            !(door is <= 3 or >= 8 and <= 90) || !(_latestLock >= 0 && _latestLock < double.PositiveInfinity))
            _wireBad++;
        _wireFrames++;
        if (_latestLock > 0)
            WireLocks.Add(_latestLock);
        if (toilet > 0)
            ToiletFrames.Add(toilet);
        if (door > 10)
            DoorFrames.Add(door);
        if (pour > 0)
            PourFrames.Add(pour);
    }

    private static bool CurrentFrame() => Fresh && Progress == (int)Read(Frame, "TaskProgress") &&
        (Host || (_observedEpoch == Epoch && _latestActor == Game.GetControlledPlayerController().NetworkObjectId &&
            _latestPacked == Progress && _latestLock == LockUntil));

    private static void VerifyWire()
    {
        var expected = PaperRound ? new[] { 1, 2, 3, 4, 5, 10, 15, 20, 25 } : Array.Empty<int>();
        Log($"WIRE frames={_wireFrames} locks={WireLocks.Count} holds={DoorFrames.Count} " +
            $"toilets={string.Join(",", ToiletFrames.OrderBy(n => n))} invalid={_wireBad}");
        Require(_wireBad == 0 && (Host ? _wireFrames == 0 :
            _wireFrames > 20 && DoorFrames.Count >= 15 && WireLocks.Count == 2 && ToiletFrames.SetEquals(expected)),
            "raw NGO lock, door and toilet frames");
    }

    // lobby.3 may append a localization tag. Keep paths, titles and setting values exact.
    private static string[] TaskRuleRows()
    {
        var rows = ((string)Read(_lobby, "Snapshot")).Split('\n');
        for (int i = 0; i < rows.Length; i++)
        {
            var fields = rows[i].Split('\t');
            int width = fields[0] switch { "B" => 3, "F" or "N" => 4, _ => 0 };
            if (width != 0 && fields.Length == width + 1 && fields[width].Length > 1 && fields[width][0] == '@')
                rows[i] = rows[i].Substring(0, rows[i].LastIndexOf('\t'));
        }
        return rows;
    }

    // Keep the business logic untouched. Set only the same public configuration entries as the
    // native lobby, verify the published per-task flags, then let AllHave and StartMatch decide.
    private static IEnumerable<Func<bool>> CheckPool()
    {
        var config = Chainloader.PluginInfos["ratlab.advanced"].Instance.Config;
        Require(config.TryGetEntry<bool>("Match", "GoalPriority", out var priority) &&
            priority.Value == (Host && PriorityOpening), "only the host edits the opening priority");
        string[] keys = { "GoalOvens", "GoalToilets", "GoalDoors", "GoalCandles", "GoalPour" };
        string[] titles = { "两台微波炉同时运转", "堵住男女厕马桶", "厨房门留缝", "两桌吹烛", "别让这杯溢了" };
        if (SinkScenario)
        {
            Require(config.TryGetEntry<bool>("Match", "GoalSinks", out var sinkOption) && sinkOption.Value == Host,
                "only the host enables both faucets");
            keys = keys.Append("GoalSinks").ToArray();
            titles = titles.Append("两边放水").ToArray();
        }
        int index = 0;
        foreach (int mask in ThirdCard || SinkScenario ? new[] { PoolMask } : PaperRound ? new[] { 7 } : new[] { 5, 4, 0, 2, 3, 7, 5 })
        {
            string key = "options-" + index++;
            yield return Gate(key + "-ready");
            if (Host)
            {
                bool save = config.SaveOnConfigSet;
                try
                {
                    config.SaveOnConfigSet = false;
                    for (int i = 0; i < keys.Length; i++)
                    {
                        if (!config.TryGetEntry<bool>("Match", keys[i], out var entry))
                            throw new InvalidOperationException(keys[i]);
                        entry.Value = (mask & 1 << i) != 0;
                    }
                }
                finally { config.SaveOnConfigSet = save; }
                var settings = Read(Chainloader.PluginInfos["ratlab.advanced"].Instance, "_settings");
                Require(Convert.ToInt32(Read(settings, "AllowedGoals")) == mask &&
                    (int)Read(settings, "GoalLockSeconds") == 3, "configured enabled options " + key);
            }
            bool Published()
            {
                var data = TaskRuleRows();
                return data.Contains("F\tratlab.advanced/host.tasks/host.expanded-goals\t扩展任务池\t1") &&
                    data.Contains($"B\t扩展任务优先\t{(PriorityOpening ? 1 : 0)}") &&
                    data.Contains("B\t任务锁定\t1") && data.Contains("N\t任务锁定（秒）\t3\t1") &&
                    titles.Select((name, i) => data.Contains($"B\t{name}\t{(mask >> i) & 1}")).All(ok => ok);
            }
            yield return Until("lobby publishes goal pool " + mask, Published, 6);
            Log($"POOL step={index} enabled={mask} lock=3" + (ThirdCard ? "" : $" priority={(PriorityOpening ? 1 : 0)}"));
            yield return Gate(key, mask.ToString());
            Require(PeerData(key) == mask.ToString(), "same lobby task options " + key);
        }
    }
}

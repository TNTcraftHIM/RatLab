using System;
using System.Linq;
using HarmonyLib;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    // Exercise the shipped route table without changing the live selection or consuming a random draw.
    private static void VerifyManualRooms()
    {
        static void Check(string name, bool ok) => Require(ok, name);
        var route = _rooms.GetType("RatLab.Rooms.ShortcutRoute", true);
        var choose = AccessTools.Method(route, "Choose");
        var layout = AccessTools.Method(route, "ReorderLayout");
        var decode = AccessTools.Method(route, "Room");
        var normalize = AccessTools.Method(route, "NormalizeRoom");
        var index = AccessTools.Method(route, "ManualIndex");
        var supports = AccessTools.Method(route, "Supports");
        var selected = AccessTools.Method(route, "Selected");
        int Choose(int room, Func<int, int, int> pick, byte previous = 0) =>
            (byte)choose.Invoke(null, new object[] { room, false, pick, previous });
        bool Accepts(int expansion, int code, int screen = 0) =>
            (bool)selected.Invoke(null, new object[] { expansion, screen, code, 0 });
        bool Manual(int room, int code, int plan) =>
            Choose(room, (_, _) => throw new InvalidOperationException("Unexpected random draw.")) == code &&
            (int)decode.Invoke(null, new object[] { code }) == room && (int)layout.Invoke(null, new object[] { code }) == plan &&
            Enumerable.Range(17, 16).All(other => Accepts(room + 1, other) == (other == code)) &&
            !Accepts(room + 1, code, 1) && !Accepts(1, code);
        var rooms = ManualRoomOrder;
        Check("all 6 manual maps keep their selection order",
            ((Array)Rooms("ShortcutRoute", "ManualMaps")).Length == rooms.Length &&
            rooms.Select((number, i) => (int)index.Invoke(null, new object[] { number }) == i).All(ok => ok));
        Check("fixed maps 17 18 20 21 23 use codes 26 27 29 30 32 and layouts 15 17 22 23 24",
            Manual(17, 26, 15) && Manual(18, 27, 17) && Manual(20, 29, 22) &&
            Manual(21, 30, 23) && Manual(23, 32, 24));
        Check("all manual layouts support 2 to 16 players",
            Enumerable.Range(17, 16).All(code => Enumerable.Range(1, 17).All(players =>
                (bool)supports.Invoke(null, new object[] { code, players }) == (code != 28 && players is >= 2 and <= 16))));

        // Exercise every draw index without advancing the game's random stream.
        bool Draws(int room, int[] pool, byte previous = 0) => pool.Select((expected, i) =>
        {
            int calls = 0;
            bool bounds = true;
            int code = Choose(room, (min, max) =>
            {
                calls++;
                bounds &= min == 0 && max == pool.Length;
                return i;
            }, previous);
            return calls == 1 && bounds && code == expected;
        }).All(ok => ok);
        (int Room, int Code, int Layout)[] variants =
        {
            (7, 17, 1), (8, 18, 2), (9, 19, 3), (10, 20, 4),
            (12, 21, 8), (13, 22, 9), (14, 23, 11), (15, 24, 12),
            (16, 25, 13), (22, 31, 16)
        };
        int[] furniture = variants.Select(v => v.Code).ToArray();
        Check("furniture codes 17 to 25 and 31 keep layouts 1 2 3 4 8 9 11 12 13 16 under room 7",
            variants.All(v =>
                (int)decode.Invoke(null, new object[] { v.Code }) == v.Room &&
                (int)normalize.Invoke(null, new object[] { v.Room }) == 7 &&
                (int)layout.Invoke(null, new object[] { v.Code }) == v.Layout &&
                (v.Room == 7 || !Accepts(v.Room + 1, v.Code)) &&
                !Accepts(8, v.Code, 1) && !Accepts(1, v.Code)) &&
            Enumerable.Range(0, 256).All(code => Accepts(8, code) == furniture.Contains(code)));
        Check("room 7 draws all ten layouts and skips the previous furniture code",
            Draws(7, furniture) && furniture.All(last =>
                Draws(7, furniture.Where(code => code != last).ToArray(), (byte)last)));
        // A previous furniture code excludes all of room 7 from the first draw.
        int[] overhauls = { 26, 17, 27, 29, 30, 32 };
        bool Overhauls(int last)
        {
            int skip = furniture.Contains(last) ? 17 : last;
            var maps = overhauls.Where(code => code != skip).ToArray();
            for (int i = 0; i < maps.Length; i++)
            {
                var variantsHere = maps[i] == 17 ? furniture : new[] { maps[i] };
                for (int j = 0; j < variantsHere.Length; j++)
                {
                    int calls = 0;
                    int Pick(int min, int max)
                    {
                        calls++;
                        int expected = calls == 1 ? maps.Length : furniture.Length;
                        if (min != 0 || max != expected || calls > 2)
                            throw new InvalidOperationException("Unexpected overhaul draw range.");
                        return calls == 1 ? i : j;
                    }
                    if (Choose(11, Pick, (byte)last) != variantsHere[j] || calls != (maps[i] == 17 ? 2 : 1))
                        return false;
                }
            }
            return true;
        }
        Check("random rooms stay in 1 to 5 and random overhaul draws six maps without repeating",
            Enumerable.Range(1, 5).All(i => Choose(0, (min, max) => min == 1 && max == 6 ? i : -1) == i + 3) &&
            Overhauls(0) && overhauls.Union(furniture).All(Overhauls) &&
            Enumerable.Range(0, 256).All(code => Accepts(12, code) == (code is >= 17 and <= 27 or >= 29 and <= 32)));
    }
}

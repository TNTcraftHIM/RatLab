using System;
using System.Linq;
using HarmonyLib;
using RatLab.Rooms;
using UnityEngine;

namespace RatLab.Practice;

// 和联机开局一样，先让原版抽物时看到隔断或供给点，等主题、笼子和任务机关就位再装配。
[HarmonyPatch]
internal static class AnnexTour
{
    private static readonly (int Room, int Screen, string Id, string Title)[] Routes =
    {
        (1, 0, "annex-stock", "rooms.store"),
        (2, 0, "annex-office", "rooms.office"),
        (3, 0, "sorting", "rooms.sorting"),
        (4, 0, "storage-turn", "rooms.turned-store"),
        (5, 0, "office-turn", "rooms.turned-office"),
        (6, 0, "pantry", "rooms.pantry"),
        (0, 2, "screen-west", "rooms.screen-west"),
        (0, 3, "screen-east", "rooms.screen-east")
    };

    private static readonly PracticeEntry[] Entries = Routes.Select((route, i) =>
        new PracticeEntry(route.Id, () => AnnexNames.Words[route.Title],
            () => Active && Index == i, () => Select(route.Room, route.Screen))).ToArray();

    internal static int Index { get; private set; } = -1;
    internal static bool Active { get; private set; }
    internal static int Screen => Index < 0 ? 0 : Routes[Index].Screen;
    internal static PracticeEntry Current => Active ? Entries[Index] : null;
    internal static bool IsEntry(PracticeEntry entry) => entry != null && Array.IndexOf(Entries, entry) >= 0;

    internal static PracticeEntry Entry(int room, int screen = 0) =>
        Entries[Array.FindIndex(Routes, r => r.Room == room && r.Screen == screen)];

    internal static string Hint(PracticeEntry entry)
    {
        var route = Routes[Array.IndexOf(Entries, entry)];
        return AnnexNames.Words[route.Screen != 0 ? "rooms.screen-note" :
            route.Room == ShortcutRoute.Pantry ? "rooms.pantry-note" : "rooms.passage"];
    }

    internal static bool Select(int room, int screen = 0) => Room.ChangeMap(Entry(room, screen));
    internal static bool Retry() => Active && Room.ChangeMap(Current);
    internal static void Next()
    {
        if (Screen != 0)
            Select(0, Screen == 2 ? 3 : 2);
        else
            Select((Index + 1) % ShortcutRoute.Rooms + 1);
    }

    [HarmonyPrefix, HarmonyPatch(typeof(GameManager), "InitializeWorld")]
    private static void BeforeWorld(GameManager __instance)
    {
        var entry = Room.PendingEntry;
        if (Index >= 0 || !IsEntry(entry) || !Room.Enabled || !__instance.InTestModeVar.Value ||
            !__instance.IsHost || __instance.NetworkManagerReal.NetworkConfig.NetworkTransport is not LocalOnly)
            return;
        Index = Array.IndexOf(Entries, entry);
        try
        {
            if (Screen != 0)
                DiningScreen.Build(Screen == 3);
            else
                NativeAnnex.ReserveSupply();
        }
        catch (Exception error)
        {
            Room.Trace($"Could not prepare {entry.Id}: {error}");
            Reset();
        }
    }

    [HarmonyPostfix, HarmonyPatch(typeof(GameManager), "InitLevel")]
    private static void AfterWorld()
    {
        if (Index < 0 || Active || Room.PendingEntry != Entries[Index])
            return;
        try
        {
            if (Screen != 0)
                DiningScreen.Place();
            else
                NativeAnnex.BuildPassage(Routes[Index].Room);
            Active = true;
        }
        catch (Exception error)
        {
            Room.Trace($"Could not place {Entries[Index].Id}: {error}");
            Reset();
        }
    }

    internal static bool Start(PracticeEntry entry)
    {
        if (Room.Ready && Active && Current == entry)
        {
            Room.Select(Course.Annex);
            if (Room.Current == Course.Annex && Active)
                return true;
        }
        Reset();
        return false;
    }

    internal static void Reset()
    {
        if (Index < 0)
            return;
        bool screen = Screen != 0;
        Index = -1;
        Active = false;
        if (screen)
            DiningScreen.Clear();
        else
        {
            try
            { NativeAnnex.Clear(); }
            finally { NativeAnnex.RestoreSupply(); }
        }
    }

    // 鼠在洞口正前方，厨师退到两排桌之间的通道，避免身体与隔断重叠。
    internal static (Vector3 Point, Vector3 Heading) ScreenApproach(bool north, bool chef)
    {
        bool east = Screen == 3;
        float x = east ? 9.80f : 7.70f;
        float z = north ? (east ? 3.16f : 2.68f) : (east ? 2.04f : 1.42f);
        var point = chef ? (north ? new Vector3(9.80f, 0, 3.20f) : new Vector3(7.70f, 0, 1.42f)) : new Vector3(x, 0, z);
        return (point, new Vector3(x, 0, 2.39f) - point);
    }
}

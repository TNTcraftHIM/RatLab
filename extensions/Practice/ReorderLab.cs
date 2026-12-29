using System;
using System.Linq;
using HarmonyLib;
using RatLab.API;
using RatLab.Rooms;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RatLab.Practice;

/// <summary>独立的原餐厅练习入口。保留原生抽签、笼位和开场，不套用课内传送或摆位。</summary>
[HarmonyPatch]
internal static class ReorderLab
{
    internal static int Choice { get; set; } = Room.Hub ? 0 : ReadLayout(Environment.GetCommandLineArgs());
    internal static bool Requested => Choice != 0;
    internal static bool Scoring => Requested && !Room.LegacyChecks && NativeReorder.Active;

    private static int ReadLayout(string[] args)
    {
        int i = Array.IndexOf(args, "-ratlab-reorder");
        if (i == -1)
            return 0;
        if (++i == args.Length || args[i].StartsWith("-", StringComparison.Ordinal))
            return 1;
        return int.TryParse(args[i], out int number) && NativeReorder.Supports(number) ? number : -1;
    }

    internal static void Theme(GameManager game)
    {
        if (Room.HasArg("-ratlab-regular"))
            game.LevelThemeVar.Value = LevelTheme.Regular;
        else if (Room.HasArg("-ratlab-holidays"))
            game.LevelThemeVar.Value = LevelTheme.Holidays;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(GameManager), "InitializeWorld")]
    private static void Begin(GameManager __instance)
    {
        if (!Requested || !Room.Enabled || !__instance.InTestModeVar.Value || !__instance.IsHost ||
            __instance.NetworkManagerReal.NetworkConfig.NetworkTransport is not LocalOnly)
            return;
        try
        {
            NativeReorder.Begin(Choice);
        }
        catch (Exception error)
        {
            Room.Trace("Reorder preparation failed: " + error);
        }
    }

    [HarmonyPostfix, HarmonyPatch(typeof(GameManager), "InitLevel")]
    private static void Place()
    {
        if (!Requested || !NativeReorder.Active)
            return;
        try
        {
            NativeReorder.Place();
        }
        catch (Exception error)
        {
            Room.Trace("Reorder initialization failed: " + error);
            NativeReorder.Reset();
        }
    }

    internal static void Bind(GameManager game)
    {
        // Exercises.Bind 会把笼子搬回厨房。在整张餐厅只登记原版已经生成的身体。
        Exercises.Mice = game.RatControllers.Where(r => r && r.IsSpawned)
            .OrderByDescending(r => r.IsControlled).Take(4).ToArray();
        Exercises.Chef = game.ChefControllers.First(c => c && c.IsSpawned);
        Room.Trace($"Reorder bound layout={NativeReorder.Layout} theme={game.LevelThemeVar.Value}.");
    }

    internal static void Tick()
    {
        if (InputController.instance && InputController.instance.GetKeyDown(Key.V))
            SwitchSide();
    }

    internal static void SwitchSide()
    {
        if (!Requested || !Round.Active || !GameCamera.instance || GameCamera.instance.InFreeModeOrEndOfGame)
            return;
        var game = GameManager.instance;
        var from = game.GetControlledPlayerController();
        PlayerController next = from is ChefController
            ? Exercises.Mice.FirstOrDefault(r => r && r.IsSpawned && r.RatStateVar.Value != RatController.RatState.Dead)
            : Exercises.Chef;
        if (!from || !next || !next.IsSpawned || !next.IsOwner || next.IsControlled)
            return;
        foreach (var interaction in from.LastInteractedInteractables)
            if (interaction && interaction.IsSpawned && interaction.InteractingPlayer == from)
                interaction.StopInteract(from);
        from.LastInteractedInteractables.Clear();
        if (from is RatController previous)
            previous.IsSprinting = false;
        from.ControllingClientIdVar.Value = GameManager.CHEF_RANDOM;
        next.ControllingClientIdVar.Value = game.NetworkManagerReal.LocalClientId;
        Exercises.SnapView();
    }
}

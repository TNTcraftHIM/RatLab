#if RATLAB_TRIALS
using System;
using UnityEngine.InputSystem;

namespace RatLab.Practice;

// 试验只借用抓鼠和救援的布场。启动参数在换课后仍在，课内操作只看本次进场。
internal static class ContentTrial
{
    internal static readonly Course? Entry = Select(Environment.GetCommandLineArgs());
    internal static bool Active { get; private set; }
    internal static bool NightShift => Active && Room.Current == Course.Capture;
    internal static bool Ram => Active && Room.Current == Course.Rescue;
    internal static string Title => NightShift ? NightShiftTrial.Title : Ram ? RamTrial.Title : null;

    internal static Course? Select(string[] args)
    {
        bool Has(string flag) => Array.IndexOf(args, flag) >= 0;
        string suffix = Has("-ratlab-verify") ? "-check" : "";
        string night = "-ratlab-night-shift" + suffix;
        string ram = "-ratlab-ram" + suffix;
        // 两项不能同时接管按键。下药专项也借用抓鼠课，不能混入它的瓶子和交互补丁。
        bool chef = Has(night);
        if (chef == Has(ram) || !Has("-ratlab-practice") || Has("-ratlab-template") || Has("-ratlab-reorder") ||
            Has("-ratlab-poison"))
            return null;
        // 夹子等专项在 RoomChecks.Run 中排得更后，混传参数时不要截走原来的检查。
        foreach (string flag in args)
            if (flag.StartsWith("-ratlab-", StringComparison.Ordinal) && flag.EndsWith("-check", StringComparison.Ordinal) &&
                flag != night && flag != ram)
                return null;
        return chef ? Course.Capture : Course.Rescue;
    }

    internal static void Start() => Room.Select(Entry.Value, contentTrial: true);

    internal static void Begin()
    {
        Active = true;
        if (NightShift)
            NightShiftTrial.Begin();
        else
            RamTrial.Begin();
    }

    internal static void End()
    {
        if (NightShift)
            NightShiftTrial.End();
        else if (Ram)
            RamTrial.End();
        Active = false;
    }

    internal static void Assist(Key key)
    {
        if (NightShift)
            NightShiftTrial.Assist(key);
        else
            RamTrial.Assist(key);
    }

    // 和 LocalView.SendAimed 一样，在原版已经更新视角和交互后读取绑定。
    internal static void Press()
    {
        var input = InputController.instance;
        bool used = NightShift
            ? input.GetSprintStarted() && NightShiftTrial.TryUse(Exercises.Chef)
            : input.GetTauntTriggered() && GameManager.instance.GetControlledPlayerController() is RatController rat &&
                RamTrial.TryUse(rat);
        if (used)
            Room.Refresh();
    }
}

internal static partial class Exercises
{
    // 换人后原操作者收不到松键。先按上次按键的清单停掉交互，移开准星的扶起也在其中。
    internal static void ReleaseTrialInputs(PlayerController from)
    {
        foreach (var interaction in from.LastInteractedInteractables)
            if (interaction && interaction.IsSpawned && interaction.InteractingPlayer == from)
                interaction.StopInteract(from);
        from.LastInteractedInteractables.Clear();
        if (from is RatController previous)
        {
            // 本机房主已同步停掉上面的读条，救援课只需补收准星下仍在进行的扶起。
            StopHelping();
            previous.IsSprinting = false;
        }
    }
}
#endif

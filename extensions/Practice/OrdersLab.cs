using System;
using System.Collections.Generic;
using HarmonyLib;
using RatLab.Advanced;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RatLab.Practice;

[HarmonyPatch]
internal static class OrdersLab
{
    private static readonly List<(Key Key, int Direction)> Keys = new();
    private static readonly string[] Labels = new string[4];
    private static GameObject _room;
    private static bool _gamepad, _memory = true;

    internal static OrdersRound Game { get; private set; }
    internal static bool Running => Game != null && ExileRound.Running;
    internal static bool Won => Game?.Won == true;
    internal static RatController Rat => ExileRound.Rat;
    internal static Vector3 Origin => ExileRound.Origin;
    internal static float Remaining => ExileRound.Remaining;
    internal static float Now => ExileRound.Seconds - Remaining;

    internal static string Goal => Game.Ended
        ? Room.Lessons.Format(Won ? "orders.win" : Game.TimedOut ? "orders.timeout" : "orders.fail",
            Mathf.RoundToInt(Rat.HungerAmountVar.Value * 100f))
        : Room.Lessons.Format(_memory ? "orders.memory" : "orders.tempo", Game.Errors, OrdersRound.Limit);
    internal static string Hint => Room.Lessons[!Running ? "orders.again" : _memory ? "orders.remember" : "orders.follow"];
    internal static string Controls => Running ? Room.Lessons["orders.keys"] : string.Empty;

    internal static void Start()
    {
        ExileRound.Start(ChefTrial.Orders);
        _room = new GameObject("RatLab · Orders");
        var center = BanishCourse.Spawn;
        TrialRoom.BuildShell(_room.transform, center, "floor (10)");
        var body = Rat.CharacterController;
        float lift = body.transform.position.y - body.bounds.min.y + .02f;
        Rat.TeleportTo(center + Vector3.up * lift, Quaternion.identity);
        Physics.SyncTransforms();
        Bind(InputController.instance);
        int seed = Environment.TickCount;
        Game = new OrdersRound(_memory, seed, 0f);
        Room.Trace($"Orders memory={_memory} seed={seed} move={string.Join("/", Labels)}");
    }

    // 只拦这只鼠的原版移动、视角和交互。进入时照常传送相机，回场时先解除限制。
    [HarmonyPostfix, HarmonyPatch(typeof(PlayerController), nameof(PlayerController.CanControlCharacter))]
    private static void Control(PlayerController __instance, ref bool __result)
    {
        if (__result && Game != null && __instance == Rat && Running)
            __result = false;
    }

    internal static void Assist(Key key)
    {
        if (key != Key.G)
            return;
        _memory = !_memory;
        Room.StartTrial(ChefTrial.Orders);
    }

    // 键盘的 Move 是组合键。分别读每个部件，避免相反两键同时按下被当成全部松开。
    private static void Bind(InputController input)
    {
        Keys.Clear();
        _gamepad = input.CurrentSchemeIsController;
        Array.Fill(Labels, _gamepad ? HudArt.Binding("Move") : NativeHud.Unbound);
        if (_gamepad)
            return;
        const string keyboard = "<Keyboard>/";
        var move = input.PlayerInput.actions["Move"];
        var bindings = move.bindings;
        for (int i = 0; i < bindings.Count; i++)
        {
            var part = bindings[i];
            string path = part.effectivePath;
            if (!part.isPartOfComposite || string.IsNullOrEmpty(path) ||
                !path.StartsWith(keyboard, StringComparison.OrdinalIgnoreCase) ||
                !Enum.TryParse<Key>(path.Substring(keyboard.Length), true, out var key))
                continue;
            int direction = part.name?.ToLowerInvariant() switch
            {
                "up" => 0,
                "down" => 1,
                "left" => 2,
                "right" => 3,
                _ => -1
            };
            if (direction < 0)
                continue;
            Keys.Add((key, direction));
            var label = move.GetBindingDisplayString(i);
            if (!string.IsNullOrWhiteSpace(label) &&
                (Labels[direction] == NativeHud.Unbound || label.Length < Labels[direction].Length))
                Labels[direction] = label;
        }
    }

    private static (int Pressed, bool Held) ReadMove(InputController input)
    {
        if (_gamepad != input.CurrentSchemeIsController)
            Bind(input);
        if (_gamepad)
        {
            var move = input.GetMove();
            float x = Mathf.Abs(move.x), y = Mathf.Abs(move.y);
            if (Mathf.Max(x, y) < .5f)
                return (-1, false);
            if (Mathf.Abs(x - y) < .15f)
                return (-1, true);
            return (y > x ? move.y > 0f ? 0 : 1 : move.x < 0f ? 2 : 3, true);
        }
        int pressed = -1;
        bool held = false;
        foreach (var (key, direction) in Keys)
        {
            bool down = input.GetKeyDown(key);
            if (!down && !input.GetKey(key))
                continue;
            if (held)
                return (-1, true);
            held = true;
            if (down)
                pressed = direction;
        }
        return (pressed, held);
    }

    internal static void Tick()
    {
        if (!Running)
            return;
        int before = Game.Errors;
        // 总时限优先，同一帧不再判漏拍或错键。
        if (ExileRound.Tick())
            Game.Timeout();
        else
        {
            var (pressed, held) = ReadMove(InputController.instance);
            Game.Tick(Now, pressed, held);
        }
        if (Game.Errors > before)
            ExileRound.Spend(Game.Errors - before);
        if (!Game.Ended)
            return;
        ExileRound.Return(Won);
        ClearRoom();
    }

    internal static void Draw()
    {
        if (Running)
            OrdersView.Draw(Game, Now, Labels);
        else
            Hide();
    }

    internal static void Hide() => OrdersView.Hide();

    private static void ClearRoom()
    {
        OrdersView.Clear();
        if (_room)
        {
            _room.SetActive(false);
            UnityEngine.Object.Destroy(_room);
            _room = null;
        }
    }

    internal static void End()
    {
        Game = null;
        ExileRound.End();
        ClearRoom();
    }
}

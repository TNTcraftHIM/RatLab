using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RatLab.Advanced;

internal static class OrdersInput
{
    private static readonly List<(Key Key, int Direction)> Keys = new();
    internal static readonly string[] Labels = new string[4];
    private static bool _gamepad;

    // 键盘的 Move 是组合键。分别读每个部件，避免相反两键同时按下被当成全部松开。
    internal static void Bind(InputController input)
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

    internal static (int Pressed, bool Held) ReadMove(InputController input)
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
}

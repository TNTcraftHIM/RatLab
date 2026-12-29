using System;
using System.Collections.Generic;
using RatLab.Advanced;
using RatLab.API;
using UnityEngine.InputSystem;
using Xunit;

namespace RatLab.Tests.Transport
{
    [Collection("Network transport")]
    public sealed class OrdersInputTests : IDisposable
    {
        public OrdersInputTests() => SokLoc.instance = new SokLoc { CurrentLanguage = "Chinese (Simplified)" };
        public void Dispose() => SokLoc.instance = null;

        [Fact]
        public void MissingDirectionsChangeLanguageWithoutSwitchingDevicesOrResettingHeldInput()
        {
            var input = new InputController { Held = Key.W };
            OrdersInput.Bind(input);
            Assert.Equal("未绑定", OrdersInput.Labels[1]);
            SokLoc.instance.CurrentLanguage = "English";
            Assert.Equal((-1, true), OrdersInput.ReadMove(input));
            Assert.Equal("Unbound", OrdersInput.Labels[1]);
            Assert.Equal("W", OrdersInput.Labels[0]);
            int renderings = input.LabelReads;
            for (int i = 0; i < 120; i++)
                Assert.Equal((-1, true), OrdersInput.ReadMove(input));
            Assert.Equal(renderings, input.LabelReads);
        }

        [Fact]
        public void ReplacingOneBindingOnTheSameKeyboardChangesBothTheKeyAndTheLabel()
        {
            var input = new InputController { Down = Key.W };
            OrdersInput.Bind(input);
            Assert.Equal((0, true), OrdersInput.ReadMove(input));
            input.bindings[0] = ("up", "<Keyboard>/I", true);
            Assert.Equal((-1, false), OrdersInput.ReadMove(input));
            Assert.Equal("I", OrdersInput.Labels[0]);
            input.Down = Key.I;
            Assert.Equal((0, true), OrdersInput.ReadMove(input));
            input.bindings.Clear();
            Assert.Equal((-1, false), OrdersInput.ReadMove(input));
            Assert.Equal("未绑定", OrdersInput.Labels[0]);
        }

        [Fact]
        public void SwitchingToAControllerAndRebindingTheStickRefreshesAllFourLabels()
        {
            var input = new InputController { Held = Key.W };
            OrdersInput.Bind(input);
            input.CurrentSchemeIsController = true;
            input.bindings[0] = ("", "<Gamepad>/leftStick", false);
            HudArt.Stick = "Left Stick";
            Assert.Equal((3, true), OrdersInput.ReadMove(input));
            Assert.All(OrdersInput.Labels, label => Assert.Equal("Left Stick", label));
            input.bindings[0] = ("", "<Gamepad>/rightStick", false);
            HudArt.Stick = "Right Stick";
            Assert.Equal((3, true), OrdersInput.ReadMove(input));
            Assert.All(OrdersInput.Labels, label => Assert.Equal("Right Stick", label));
            input.CurrentSchemeIsController = false;
            Assert.Equal((-1, false), OrdersInput.ReadMove(input));
        }
    }
}

// Move uses composite keyboard parts and a single gamepad stick. Exercise the production
// mapping and key selection with mutable bindings, without requiring a physical device.
internal sealed class InputController
{
    public readonly List<(string name, string effectivePath, bool isPartOfComposite)> bindings = new() { ("up", "<Keyboard>/W", true) };
    public InputController PlayerInput => this;
    public readonly Dictionary<string, InputController> actions = new();
    public InputController() => actions["Move"] = this;
    public bool CurrentSchemeIsController;
    public int LabelReads;
    public Key? Down, Held;
    public bool GetKeyDown(Key key) => Down == key;
    public bool GetKey(Key key) => Held == key;
    public (float x, float y) GetMove() => (1, 0);
    public string GetBindingDisplayString(int index)
    {
        LabelReads++;
        return bindings[index].effectivePath.Split('/')[1];
    }
}

namespace RatLab.Advanced
{
    internal static class NativeHud
    {
        private static readonly TextTable Text = new(typeof(NativeHud), "hud");
        internal static string Unbound => Text["binding.unbound"];
    }

    internal static class HudArt
    {
        internal static string Stick;
        internal static string Binding(string name) => name == "Move" ? Stick : throw new NotSupportedException(name);
    }
}

namespace UnityEngine.InputSystem
{
    internal enum Key { W, I }
}

namespace UnityEngine
{
    internal static class Mathf
    {
        public static float Abs(float value) => Math.Abs(value);
        public static float Max(float x, float y) => Math.Max(x, y);
    }
}

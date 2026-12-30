using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace RatLab.Advanced;

// 每个动作只保留一次判定。调用方决定何时在推进、何时重置，以及失手的后果。
internal sealed class TimingCheck
{
    private static readonly System.Random Draw = new();
    private static TimingCheck _visible;
    private TimingWindow _window;
    private RatController _actor;
    private InputActionAsset _actions;
    private bool _gamepad, _dirty;
    private ButtonControl _button;
    private string _key;

    internal bool Done => _window?.Done == true;
    internal int Elapsed => _window?.Elapsed ?? 0;

    internal static bool Ready
    {
        get
        {
            var canvas = GameCanvas.instance;
            var input = InputController.instance;
            return canvas && !canvas.ShowLoadingScreen && canvas.CurrentScreen is GameScreen screen &&
                !(canvas.ModalScreen && canvas.ModalScreen.gameObject.activeInHierarchy) &&
                !(TransitionScreen.instance && TransitionScreen.instance.InTransition) &&
                input && input.PlayerInput && !input.GetShowTodo() && !(screen.EmoteMenu && screen.EmoteMenu.IsActive);
        }
    }

    // 只在判定结束的这一帧返回 true 或 false，跳过、等待和重复调用都不产生效果。
    internal bool? Step(RatController rat, float elapsedSeconds, float durationSeconds, bool guaranteed, bool healing,
        float? activeSeconds = null, float? startSeconds = null)
    {
        if (Done)
            return null;
        var input = InputController.instance;
        if (!rat || !rat.CanControlCharacter() || rat.IsHeldByChef || rat.IsStunnedOrDead() ||
            !input || !input.PlayerInput || input.GetShowTodo())
        {
            Pause();
            return null;
        }

        if (elapsedSeconds < TimingWindow.Trigger * durationSeconds)
        {
            Pause();
            // 开笼、拆夹和包扎都有固定起点。练习推瓶到四成才抽题，不提前发声。
            if (guaranteed && startSeconds.HasValue && Time.timeScale > 0 &&
                (_window ??= new TimingWindow(healing)).TakeWarning(elapsedSeconds, durationSeconds) &&
                Ready && rat.IsOwner && rat.IsControlled && GameCamera.instance &&
                GameCanvas.instance.CurrentScreen is GameScreen screen && !screen.AlertSound.IsNull &&
                !string.IsNullOrWhiteSpace(Resolve(input.PlayerInput.actions, input.CurrentSchemeIsController).Key))
            {
                // 感叹号是空间音效。仅在本机听者位置播放，失误才走房主的真实报点。
                FMODUnity.RuntimeManager.PlayOneShot(screen.AlertSound, GameCamera.instance.transform.position);
            }
            return null;
        }
        _window ??= new TimingWindow(healing);
        bool changed = Bind(rat, input.PlayerInput.actions, input.CurrentSchemeIsController);
        // 治疗速度可以中途更换。提示点看总进度，指针只按实际操作时间走。
        float clock = activeSeconds ?? elapsedSeconds;
        float end = activeSeconds.HasValue ? clock + (durationSeconds - elapsedSeconds) : durationSeconds;
        var result = _window.Step(Mathf.RoundToInt(clock * 1000f), Mathf.RoundToInt(end * 1000f),
            guaranteed, Draw, !string.IsNullOrWhiteSpace(_key), changed, _button?.wasPressedThisFrame == true,
            startSeconds.HasValue ? Mathf.RoundToInt(startSeconds.Value * 1000f) : null);
        if (result == TimingWindow.Cue.Skip)
        {
            Pause();
            return null;
        }
        if (result == TimingWindow.Cue.Show)
        {
            _visible = this;
            TimingCheckHud.Show(_window, _key);
            return null;
        }
        Unbind();
        bool hit = result == TimingWindow.Cue.Hit;
        TimingCheckHud.Result(hit, healing);
        return hit;
    }

    // 只在提示存续期间监听改键。常规帧只读已选按钮，不反复解析整张动作表。
    private void Rebound(object source, InputActionChange change)
    {
        if (change == InputActionChange.BoundControlsChanged)
            _dirty = true;
    }

    private bool Bind(RatController rat, InputActionAsset actions, bool gamepad)
    {
        if (!_dirty && _actor == rat && _actions == actions && _gamepad == gamepad)
            return false;
        if (_actor is null)
            InputSystem.onActionChange += Rebound;
        var (button, key) = Resolve(actions, gamepad);
        bool changed = _actor != rat || _button != button;
        _actor = rat;
        _actions = actions;
        _gamepad = gamepad;
        _dirty = false;
        _button = button;
        _key = key;
        return changed;
    }

    // 预告只检查是否有可显示的空闲键。按键监听仍从真正出题的第一帧开始。
    private static (ButtonControl Button, string Key) Resolve(InputActionAsset actions, bool gamepad)
    {
        var action = actions["Prone"];
        var button = Available(action, gamepad);
        if (button == null)
        {
            action = actions["Crouch"];
            button = Available(action, gamepad);
        }
        int index = button == null ? -1 : action.GetBindingIndexForControl(button);
        return (button, index < 0 ? null : action.GetBindingDisplayString(index));
    }

    // 只借厨师的空闲姿势键。按实物控件排除主交互、副交互和投掷等动作，手柄 Y / △ 默认同时占后两项。
    private static ButtonControl Available(InputAction action, bool gamepad)
    {
        foreach (var control in action.controls)
        {
            if (control is not ButtonControl button || (control.device is Gamepad) != gamepad ||
                button is KeyControl
                {
                    keyCode: Key.H or Key.R or Key.G or Key.T or Key.Y or Key.V or
                    Key.Home or Key.Delete or Key.F1 or Key.F3 or Key.F7 or Key.F12
                })
                continue;
            if (!Busy(action.actionMap, button))
                return button;
        }
        return null;
    }

    private static bool Busy(InputActionMap map, ButtonControl button)
    {
        foreach (var other in map.actions)
        {
            if (other.name is "Prone" or "Crouch")
                continue;
            foreach (var used in other.controls)
                if (used == button)
                    return true;
        }
        return false;
    }

    private void Unbind()
    {
        if (_actor is not null)
            InputSystem.onActionChange -= Rebound;
        _actor = null;
        _actions = null;
        _button = null;
        _key = null;
    }

    internal void Pause()
    {
        if (_actor is not null)
            Unbind();
        if (_visible != this)
            return;
        _visible = null;
        TimingCheckHud.Hide();
    }

    internal void Reset()
    {
        Pause();
        _window = null;
    }
}

using RatLab.API;
using UnityEngine;

namespace RatLab.Advanced;

// 只显示 SelfCare 已裁定的操作。原生交互候选、投掷键和中间的长按进度条仍归各自的写入者。
internal static class CareHint
{
    internal static readonly TextTable Copy = new(typeof(CareHint), "traps");
    private static readonly SpareActionRow Row = new();
    private static (string Language, string Path, string Hold, string Action, string Release) _prompt;
    private static (string Language, int Percent, string Text) _progress;
    private static (string Language, int Seconds, string Text) _poison;

    internal static string Injury { get; private set; }

    internal static void Tick(bool playing)
    {
        if (!playing || GameCanvas.instance.CurrentScreen is not GameScreen screen ||
            GameManager.instance.GetControlledPlayerController() is not RatController rat)
        {
            Hide();
            return;
        }

        // 中毒的倒计时一直显示，晕着、被夹着、被抱着都看得到。
        if (rat.IsSpawned && rat.IsControlled && TrapView.Poisoned(rat) &&
            rat.RatStateVar.Value != RatController.RatState.Dead)
        {
            Row.Release();
            int seconds = Mathf.CeilToInt(TrapView.PoisonLeft(rat));
            if (_poison.Language != TextTable.Language || _poison.Seconds != seconds)
                _poison = (TextTable.Language, seconds, Copy.Format("trap.care-poison", seconds));
            Injury = _poison.Text;
            return;
        }

        var state = SelfCare.State(rat);
        if (state is not (CareState.Ready or CareState.Healing))
        {
            Row.Release();
            Injury = state switch
            {
                CareState.Hands => Copy["trap.care-drop"],
                CareState.Moving => Copy["trap.care-stop"],
                CareState.Busy => Copy["trap.care-busy"],
                _ => null
            };
            return;
        }

        string path = HudArt.Binding("Interact_Use_2", pathOnly: true);
        if (path == NativeHud.Unbound)
        {
            Row.Release();
            Injury = NativeHud.MissingBinding;
            return;
        }
        string language = TextTable.Language;
        if (_prompt.Language != language || _prompt.Path != path)
        {
            string binding = HudArt.Binding("Interact_Use_2");
            _prompt = (language, path, Copy.Format("trap.care-hold", binding), Copy["trap.care-action"],
                Copy.Format("trap.care-release", binding));
        }
        if (state == CareState.Ready && InputController.instance.PlayerInput.actions["Interact_Use_2"].IsPressed())
        {
            Row.Release();
            Injury = _prompt.Release;
            return;
        }
        Row.Show(screen, _prompt.Hold, _prompt.Action);

        // 未治好时不能提前写成 100%。松键后只要伤势仍在，显示已保留的进度。
        int percent = Mathf.Clamp(Mathf.FloorToInt(SelfCare.Progress * 100f), 0, 99);
        if (percent == 0 && state == CareState.Ready)
            Injury = Copy["trap.care-ready"];
        else
        {
            if (_progress.Language != language || _progress.Percent != percent)
                _progress = (language, percent, Copy.Format("trap.care-progress", percent));
            Injury = _progress.Text;
        }
    }

    internal static void Hide()
    {
        Row.Release();
        Injury = null;
    }

    internal static void Reset()
    {
        Hide();
        _progress = default;
        _prompt = default;
        _poison = default;
    }
}

// GameScreen.Update 已排完本帧所有原版动作。包扎、静步依次借末尾的空行，表格已满时让原版全部保留。
internal sealed class SpareActionRow
{
    private InteractElement _row;
    private string _key, _action;

    internal void Show(GameScreen screen, string key, string action)
    {
        for (int i = screen.InteractElements.Count - 1; i >= 0; i--)
        {
            var row = screen.InteractElements[i];
            if (!row || !row.ControlText || !row.InteractText || !string.IsNullOrEmpty(row.ControlName) ||
                (row.Enable && !Ours(row)))
                continue;
            if (_row != row)
                Release();
            _row = row;
            _key = key;
            _action = action;
            HudArt.Set(row.ControlText, key);
            HudArt.Set(row.InteractText, action);
            row.Enable = true;
            HudArt.Visible(row, true);
            return;
        }
        Release();
    }

    private bool Ours(InteractElement row) => row && row == _row && string.IsNullOrEmpty(row.ControlName) &&
        row.ControlText && row.ControlText.text == _key && row.InteractText && row.InteractText.text == _action;

    internal void Release()
    {
        // 切换角色或拿起物品时，这一行可能已被原版接管。
        if (Ours(_row))
        {
            _row.Enable = false;
            HudArt.Visible(_row, false);
        }
        _row = null;
        _key = _action = null;
    }
}

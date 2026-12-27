using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using RatLab.API;

namespace RatLab.QoL;

[BepInPlugin(Id, "Rat Lab QoL", Panel.Version)]
[BepInDependency(Panel.Id, Panel.Version)]
public sealed class Plugin : BaseUnityPlugin
{
    private const string Id = "ratlab.qol";
    private static ConfigEntry<bool> _rotation;
    private ConfigEntry<bool> _rescue;
    private ConfigEntry<bool> _sudoku;
    internal static bool RotateChefs => _rotation.Value;
    private static bool _roundRescue, _roundSudoku;
    internal static bool FasterRescue => Round.Active && _roundRescue;
    internal static bool Sudoku => Round.Active && _roundSudoku;

    private void Awake()
    {
        RoomSize.Bind(Config);
        _rotation = Config.Bind("Room", "ChefRotation", false, "随机选厨师时优先安排本房间当厨次数少的人，次数相同尽量不连任。手动点名照常。");
        _rescue = Config.Bind("Cage", "Rescue", false, "至少两只且达到半数的活鼠被关时，开笼耗时缩短四分之一。");
        _sudoku = Config.Bind("Cage", "Sudoku", false, "解完数独时若有活鼠被关，开门五秒。");
        Round.Started += StartRound;
        Panel.GameOptions += Draw;
        new Harmony(Id).PatchAll(typeof(Plugin).Assembly);
    }

    private void OnDestroy()
    {
        Round.Started -= StartRound;
        Panel.GameOptions -= Draw;
        Harmony.UnpatchID(Id);
        RoomSize.Unbind();
        ChefRotation.Clear();
        _rotation = null;
        _roundRescue = _roundSudoku = false;
    }

    private void StartRound(GameManager game)
    {
        _roundRescue = _rescue.Value;
        _roundSudoku = _sudoku.Value;
        ChefRotation.Record(game);
    }

    private void Draw(Panel panel)
    {
        bool rotation = panel.Toggle("厨师轮班", _rotation.Value);
        panel.Note("随机时优先选本房当厨次数少的人");
        if (rotation != _rotation.Value)
        {
            _rotation.Value = rotation;
            if (!rotation)
                ChefRotation.Clear();
        }
        bool rescue = panel.Toggle("逆风开笼", _rescue.Value);
        panel.Note("被关活鼠达半数且至少2只，开笼用时减25%");
        bool sudoku = panel.Toggle("数独开笼", _sudoku.Value);
        panel.Note("解完开门5秒，每局一次，空笼作废");
        if (rescue != _rescue.Value)
            _rescue.Value = rescue;
        if (sudoku != _sudoku.Value)
            _sudoku.Value = sudoku;
    }
}

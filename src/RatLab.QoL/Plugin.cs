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
    internal static readonly TextTable Copy = new(typeof(Plugin), "qol");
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
        _rotation = Config.Bind("Room", "ChefRotation", false, Copy["rotation.description"]);
        _rescue = Config.Bind("Cage", "Rescue", false, Copy["rescue.description"]);
        _sudoku = Config.Bind("Cage", "Sudoku", false, Copy["sudoku.description"]);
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
        bool rotation = panel.Toggle(Copy["rotation.title"], _rotation.Value);
        panel.Note(Copy["rotation.note"]);
        if (rotation != _rotation.Value)
        {
            _rotation.Value = rotation;
            if (!rotation)
                ChefRotation.Clear();
        }
        bool rescue = panel.Toggle(Copy["rescue.title"], _rescue.Value);
        panel.Note(Copy["rescue.note"]);
        bool sudoku = panel.Toggle(Copy["sudoku.title"], _sudoku.Value);
        panel.Note(Copy["sudoku.note"]);
        if (rescue != _rescue.Value)
            _rescue.Value = rescue;
        if (sudoku != _sudoku.Value)
            _sudoku.Value = sudoku;
    }
}

using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using RatLab.API;

namespace RatLab.QoL;

[BepInPlugin(Id, "Rat Lab Room & Rescue", Panel.Version)]
[BepInDependency(Panel.Id, Panel.Version)]
internal sealed class Plugin : BaseUnityPlugin
{
    private const string Id = "ratlab.qol";
    internal static readonly TextTable Copy = new(typeof(Plugin), "qol");
    private System.IDisposable _options;
    private ConfigEntry<bool> _rescue;
    private ConfigEntry<bool> _sudoku;
    private static bool _roundRescue, _roundSudoku;
    internal static bool FasterRescue => Round.Active && _roundRescue;
    internal static bool Sudoku => Round.Active && _roundSudoku;

    private void Awake() => PluginPatches.Install(this, Id, Register, Unregister);

    private void Register()
    {
        Config.BindOptions(config =>
        {
            RoomSize.Bind(config);
            _rescue = config.Bind("Cage", "Rescue", false, Copy["rescue.description"]);
            _sudoku = config.Bind("Cage", "Sudoku", false, Copy["sudoku.description"]);
        });
        _options = Panel.RegisterOptions(Id, Copy, "page.qol", Draw, versusOnly: false);
        Round.Started += StartRound;
    }

    private void OnDestroy()
    {
        Harmony.UnpatchID(Id);
        Unregister();
    }

    private void Unregister()
    {
        Round.Started -= StartRound;
        _options?.Dispose();
        RoomSize.Unbind();
        _roundRescue = _roundSudoku = false;
    }

    private void StartRound(GameManager _)
    {
        _roundRescue = _rescue.Value;
        _roundSudoku = _sudoku.Value;
    }

    private void Draw(Panel panel)
    {
        RoomSize.Draw(panel);
        if (!panel.Versus)
            return;
        bool rescue = panel.Toggle(Copy.Label("rescue.title"), _rescue.Value);
        panel.Note(Copy.Label("rescue.note"));
        bool sudoku = panel.Toggle(Copy.Label("sudoku.title"), _sudoku.Value);
        panel.Note(Copy.Label("sudoku.note"));
        if (rescue != _rescue.Value)
            _rescue.Value = rescue;
        if (sudoku != _sudoku.Value)
            _sudoku.Value = sudoku;
    }
}

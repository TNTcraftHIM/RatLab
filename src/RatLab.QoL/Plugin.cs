using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using RatLab.API;

namespace RatLab.QoL;

[BepInPlugin(Id, "Rat Lab QoL", "0.0.0")]
[BepInDependency(Panel.Id)]
public sealed class Plugin : BaseUnityPlugin
{
    private const string Id = "ratlab.qol";
    private static ConfigEntry<bool> _rotation;
    private static ConfigEntry<bool> _rescue;
    private static ConfigEntry<bool> _sudoku;
    internal static bool RotateChefs => _rotation.Value;
    internal static bool FasterRescue => _rescue.Value && Round.Active;
    internal static bool Sudoku => _sudoku.Value && Round.Active;

    private void Awake()
    {
        _rotation = Config.Bind("Room", "ChefRotation", false, "随机选厨师时优先安排本房间当厨次数少的人，次数相同尽量不连任。手动点名照常。");
        _rescue = Config.Bind("Cage", "Rescue", false, "至少两只且达到半数的活鼠被关时，开笼耗时缩短四分之一。");
        _sudoku = Config.Bind("Cage", "Sudoku", false, "解完数独时若有活鼠被关，开门五秒。");
        Panel.RoomOptions += Counts;
        Panel.GameOptions += Draw;
        new Harmony(Id).PatchAll(typeof(Plugin).Assembly);
    }

    private static void Counts(Panel panel)
    {
        if (!panel.Hosting)
            return;
        int? members = SteamNetworkManager.instance?.CurrentLobby?.MemberCount;
        panel.Note(members.HasValue ? $"已连入 {panel.Present} 人 · Steam 大厅 {members} 人" : $"已连入 {panel.Present} 人");
    }

    private static void Draw(Panel panel)
    {
        bool rotation = panel.Toggle("厨师轮班", _rotation.Value);
        if (rotation != _rotation.Value)
        {
            _rotation.Value = rotation;
            if (!rotation)
                ChefRotation.Clear();
        }
        bool rescue = panel.Toggle("逆风开笼", _rescue.Value);
        bool sudoku = panel.Toggle("数独开笼", _sudoku.Value);
        if (rescue != _rescue.Value)
            _rescue.Value = rescue;
        if (sudoku != _sudoku.Value)
            _sudoku.Value = sudoku;
    }
}

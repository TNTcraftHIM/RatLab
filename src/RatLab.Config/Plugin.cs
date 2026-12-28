using BepInEx;
using RatLab.API;

namespace RatLab.Config;

[BepInPlugin("ratlab.config", "Rat Lab Mod Config", Panel.Version)]
[BepInDependency(Panel.Id, Panel.Version)]
public sealed class Plugin : BaseUnityPlugin
{
    internal static readonly TextTable Copy = new(typeof(Plugin), "config");
    private readonly NativePanel _view = new();

    private void Awake() => Panel.Register(_view);

    private void OnDestroy() => Panel.Unregister(_view);
}

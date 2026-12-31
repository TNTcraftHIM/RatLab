using BepInEx;
using RatLab.API;

namespace RatLab.Config;

[BepInPlugin(Id, "Rat Lab Settings", Panel.Version)]
[BepInDependency(Panel.Id, Panel.Version)]
internal sealed class Plugin : BaseUnityPlugin
{
    private const string Id = "ratlab.config";
    internal static readonly TextTable Copy = new(typeof(Plugin), "config");
    private Board _view;

    private void Awake() => PluginPatches.Register(this, Id, Register, OnDestroy);

    private void Register() => Panel.RegisterView(_view ??= new Board());

    private void OnDestroy() => Panel.UnregisterView(_view);
}

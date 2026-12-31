using BepInEx;
using RatLab.API;

namespace RatLab.Config;

[BepInPlugin(Id, "Rat Lab Settings", Panel.Version)]
[BepInDependency(Panel.Id, Panel.Version)]
internal sealed class Plugin : BaseUnityPlugin
{
    private const string Id = "ratlab.config";
    internal static readonly TextTable Copy = new(typeof(Plugin), "config");
    private NativePanel _view;

    private void Awake() => PluginPatches.Register(this, Id, Register, OnDestroy);

    private void Register() => Panel.RegisterView(_view ??= new NativePanel());

    private void OnDestroy() => Panel.UnregisterView(_view);
}

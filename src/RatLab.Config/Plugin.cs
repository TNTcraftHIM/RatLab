using BepInEx;
using RatLab.API;

namespace RatLab.Config;

[BepInPlugin("ratlab.config", "Rat Lab Mod Config", Panel.Version)]
[BepInDependency(Panel.Id)]
public sealed class Plugin : BaseUnityPlugin
{
    private void Awake() => Panel.Register(new NativePanel());

    private void OnDestroy()
    {
        Panel.Register(null);
        LobbyNote.Clear();
    }
}

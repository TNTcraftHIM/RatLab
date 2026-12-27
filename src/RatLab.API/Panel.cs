using System;
using BepInEx;
using HarmonyLib;
using UnityEngine;

namespace RatLab.API;

/// <summary>房主设置面板和本地提示。绘制事件中只在值变化时写配置。</summary>
[BepInPlugin(Id, "Rat Lab Base API", "0.0.0")]
public sealed class Panel : BaseUnityPlugin
{
    public const string Id = "ratlab.api";
    public static event Action<Panel> RoomOptions;
    public static event Action<Panel> GameOptions;
    public bool Hosting { get; private set; }
    public int Present { get; private set; }

    private readonly NativePanel _view = new();
    private static string _notice;
    private static float _expires;

    private void Awake() => new Harmony(Id).PatchAll(typeof(Panel).Assembly);

    public static void Notify(string message)
    {
        _notice = message;
        _expires = Time.unscaledTime + 4f;
    }

    private void LateUpdate()
    {
        var canvas = GameCanvas.instance;
        var game = GameManager.instance;
        if (!canvas || !game || canvas.ShowLoadingScreen)
        {
            _view.Begin(false, null);
            return;
        }

        string notice = null;
        if (!string.IsNullOrEmpty(_notice) && game.CurrentGameState.Value == GameState.InGame &&
            game.GameModeVar.Value == GameMode.Versus && Time.unscaledTime < _expires)
        {
            notice = _notice;
            _notice = null;
        }

        Hosting = canvas.CurrentScreen is LobbySettingsScreen && game.IsHost
            && game.CurrentGameState.Value == GameState.InLobby;
        bool versus = !Hosting || game.GameModeVar.Value == GameMode.Versus;
        bool visible = (Hosting || canvas.CurrentScreen is StartScreen)
            && (RoomOptions != null || (versus && GameOptions != null));
        _view.Begin(visible, notice);
        if (!visible)
            return;

        Present = Hosting ? game.NetworkManager.ConnectedClientsIds.Count : 0;
        if (_view.Expanded)
        {
            RoomOptions?.Invoke(this);
            if (versus)
                GameOptions?.Invoke(this);
        }
        _view.End();
    }

    public void Note(string text) => _view.Note(text);
    public bool Toggle(string title, bool value) => _view.Toggle(title, value);
    public int Step(string title, int value, int min, int max) => _view.Step(title, value, min, max);
}

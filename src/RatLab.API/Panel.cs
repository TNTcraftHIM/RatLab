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

    private bool _expanded = true;
    private int _y;
    private int _height = 112;
    private static GUIStyle _label;
    private static string _notice;
    private static float _expires;

    private void Awake() => new Harmony(Id).PatchAll(typeof(Panel).Assembly);

    public static void Notify(string message)
    {
        _notice = message;
        _expires = Time.unscaledTime + 4f;
    }

    public static void Text(Rect area, string message)
    {
        _label ??= new GUIStyle(GUI.skin.label)
        {
            font = Font.CreateDynamicFontFromOSFont("Microsoft YaHei", 15),
            fontSize = 15,
            alignment = TextAnchor.MiddleLeft,
            richText = false
        };
        GUI.Label(area, message, _label);
    }

    private void OnGUI()
    {
        var canvas = GameCanvas.instance;
        var game = GameManager.instance;
        if (!canvas || !game || canvas.ShowLoadingScreen)
            return;

        if (Round.Active && Time.unscaledTime < _expires && !string.IsNullOrEmpty(_notice))
        {
            GUI.Box(new Rect(16, 16, 396, 36), "");
            Text(new Rect(26, 17, 378, 34), _notice);
        }

        Hosting = canvas.CurrentScreen is LobbySettingsScreen && game.IsHost
            && game.CurrentGameState.Value == GameState.InLobby;
        if (!Hosting && !(canvas.CurrentScreen is StartScreen))
            return;

        bool versus = !Hosting || game.GameModeVar.Value == GameMode.Versus;
        if (RoomOptions == null && (!versus || GameOptions == null))
            return;

        if (GUI.Button(new Rect(16, 16, 264, 30), _expanded ? "RAT LAB     - " : "RAT LAB     + "))
            _expanded = !_expanded;
        if (!_expanded)
            return;

        Present = Hosting ? game.NetworkManager.ConnectedClientsIds.Count : 0;
        GUI.Box(new Rect(16, 46, 264, _height), "");
        _y = 52;
        RoomOptions?.Invoke(this);
        if (versus)
            GameOptions?.Invoke(this);
        _height = _y - 40;
    }

    public void Note(string text)
    {
        Text(new Rect(26, _y, 246, 26), text);
        _y += 27;
    }

    public bool Toggle(string title, bool value)
    {
        Text(new Rect(26, _y, 160, 30), title);
        var previous = GUI.backgroundColor;
        if (value)
            GUI.backgroundColor = new Color(0.5f, 1f, 0.68f);
        if (GUI.Button(new Rect(194, _y, 75, 30), value ? "ON" : "OFF"))
            value = !value;
        GUI.backgroundColor = previous;
        _y += 34;
        return value;
    }

    public int Step(string title, int value, int min, int max)
    {
        Text(new Rect(26, _y, 112, 30), title);
        bool enabled = GUI.enabled;
        GUI.enabled = enabled && value > min;
        if (GUI.Button(new Rect(152, _y, 34, 30), "-"))
            value--;
        GUI.enabled = enabled;
        Text(new Rect(200, _y, 34, 30), value.ToString());
        GUI.enabled = enabled && value < max;
        if (GUI.Button(new Rect(235, _y, 34, 30), "+"))
            value++;
        GUI.enabled = enabled;
        _y += 34;
        return value;
    }
}

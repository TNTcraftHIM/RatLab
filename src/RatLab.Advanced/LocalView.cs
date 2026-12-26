using HarmonyLib;
using RatLab.API;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>本地只画自己的状态，冲刺由拥有者在原版移动前追加水平加速度。</summary>
[HarmonyPatch]
internal static class LocalView
{
    private static Frame _state;
    private static uint _epoch;
    private static float _receivedAt;
    private static double _cancelledBoost;

    private static bool Fresh => _epoch != 0 && _epoch == Session.Members.Epoch &&
        Time.unscaledTime - _receivedAt < 1.6f;

    public static void Receive(Frame frame)
    {
        if (_epoch != Session.Members.Epoch || _state.Actor != frame.Actor)
            _cancelledBoost = 0;
        _epoch = Session.Members.Epoch;
        _state = frame;
        _receivedAt = Time.unscaledTime;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(RatController), "FixedUpdate")]
    private static void Accelerate(RatController __instance)
    {
        var rat = __instance;
        if (!rat.IsOwner || !Fresh || _state.Phase != Phase.Match || _state.Job != Job.Trickster
            || rat.NetworkObjectId != _state.Actor || _state.BoostUntil <= _cancelledBoost)
            return;
        double remaining = _state.BoostUntil - rat.NetworkManager.ServerTime.Time;
        if (remaining <= 0 || remaining > Balance.BoostSeconds + 0.3)
            return;

        var game = GameManager.instance;
        if (!game || game.CurrentGameState.Value != GameState.InGame || game.GameModeVar.Value != GameMode.Versus
            || !rat.CanControlCharacter() || rat.IsStunnedOrDead() || rat.IsHeldByChef || rat.HeldObject
            || rat.EnteredObject || rat.IsInCage() || rat.GetCurrentTeleport() || !rat.IsSprinting
            || rat.SprintAmountVar.Value <= 0f)
        {
            _cancelledBoost = _state.BoostUntil;
            return;
        }

        // 不改共享 Movement，不直接改坐标。后续阻尼、碰撞和体力消耗仍走原版。
        var move = InputController.instance.GetMove().normalized;
        var camera = GameCamera.instance.transform;
        Vector3 forward = camera.forward, right = camera.right;
        forward.y = right.y = 0f;
        Vector3 direction = forward.normalized * move.y + right.normalized * move.x;
        rat.Velocity += direction * (rat.Movement.SprintAcceleration * Balance.ExtraAcceleration * Time.fixedDeltaTime);
    }

    public static void Draw()
    {
        var canvas = GameCanvas.instance;
        var game = GameManager.instance;
        if (!canvas || !game || canvas.ShowLoadingScreen)
            return;
        if (Session.Offered && game.GameModeVar.Value == GameMode.Versus)
        {
            DrawLobby(game);
            return;
        }
        if (game.CurrentGameState.Value != GameState.InGame || !(canvas.CurrentScreen is GameScreen) || !Fresh)
            return;

        if (_state.Phase == Phase.Off)
        {
            DrawBox("本局未启用进阶玩法", "有玩家未确认或参与名单发生变化。");
            return;
        }
        if (_state.Phase != Phase.Match)
            return;
        var actor = game.GetControlledPlayerController();
        if (!actor || !actor.IsSpawned || actor.NetworkObjectId != _state.Actor)
            return;

        if (_state.Job == Job.Chef)
        {
            string skill = _state.Rewind < 0 ? "回退已用完" : _state.Rewind > 0
                ? $"回退中 {_state.Rewind:P0}" : "可回退一道未完成的电脑题";
            string hint = _state.GripLock > 0 ? $"暂时无法抓鼠 · {_state.GripLock:F1} 秒" :
                "电脑旁空手关手电，蹲下 2.5 秒。输入会打断。";
            DrawBox("厨师  /  " + skill, hint);
            return;
        }
        if (_state.Job == Job.Ghost)
            return;

        string status = _state.Wait < 0 ? "已用完" : _state.Wait > 0 ? $"冷却 {Mathf.CeilToInt(_state.Wait)} 秒" : "就绪";
        string title = $"{Name(_state.Job)}  /  {status}  ·  本职业全队剩余 {_state.Charges} 次";
        string detail = _state.Guards >= 0
            ? $"侦察  ·  {Place((Location)_state.CageLocation)}笼边 4 个单位内有 {_state.Guards} 名厨师"
            : Hint(_state.Job);
        DrawBox(title, detail);
    }

    private static void DrawLobby(GameManager game)
    {
        var screen = GameCanvas.instance.CurrentScreen;
        if (!(screen is GameScreen || screen is LobbySettingsScreen || screen is CustomizationScreen))
            return;
        var frame = game.IsHost ? Session.LobbyFrame(game.NetworkManager.LocalClientId) : _state;
        bool synced = game.IsHost || (Fresh && frame.Phase == Phase.Lobby && frame.Job == Session.Preference);
        string ready = synced ? $"确认 {frame.Confirmed}/{frame.Players}" : "正在确认";
        DrawBox($"老鼠职业  /  {Name(Session.Preference)}  ·  {ready}", Hint(Session.Preference));
        if (GUI.Button(new Rect(Screen.width - 89, 22, 70, 28), "F6   >"))
            Session.Cycle();
    }

    private static void DrawBox(string title, string detail)
    {
        float left = Screen.width - 438f;
        var original = GUI.color;
        GUI.color = new Color(0.04f, 0.14f, 0.13f, 0.92f);
        GUI.DrawTexture(new Rect(left, 16, 426, 68), Texture2D.whiteTexture);
        GUI.color = new Color(1f, 0.84f, 0.45f);
        Panel.Text(new Rect(left + 12, 19, 334, 28), title);
        GUI.color = Color.white;
        Panel.Text(new Rect(left + 12, 48, 404, 28), detail);
        GUI.color = original;
    }

    private static string Name(Job value) => value switch
    {
        Job.Fighter => "格斗者",
        Job.Trickster => "诈骗师",
        _ => "侦察员"
    };

    private static string Hint(Job value) => value switch
    {
        Job.Fighter => "被抱满 0.5 秒按 F 挣脱，距笼 1.8 个单位内无效。",
        Job.Trickster => "空手冲刺中按 F，短暂加速并尝试制造假警报。",
        _ => "两只活鼠被关后，在笼外按 F 侦察守卫人数。"
    };

    private static string Place(Location area) => area switch
    {
        Location.Kitchen => "厨房",
        Location.StorageRoom => "储藏室",
        Location.MainRestaurant => "餐厅",
        _ => "鼠"
    };
}

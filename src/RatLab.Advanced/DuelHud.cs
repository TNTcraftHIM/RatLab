using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RatLab.Advanced;

internal static partial class NativeHud
{
    private static RectTransform _duelRibbon;
    private static TextMeshProUGUI _duelScore, _duelHint;
    private static string _duelLanguage;
    private static (DuelPhase Phase, bool Chef, double Left, byte Ammo, string Control) _lastDuel;
    private static (uint Epoch, ulong Actor, double Start) _lastExileReturn;

    internal static void DuelMiss()
    {
        Denied();
        Say(Text["duel.miss"], 1f);
    }

    internal static void ExileReturned(in Cast cast)
    {
        var game = GameManager.instance;
        if (!game || game.GetControlledPlayerController() is not ChefController chef ||
            !LocalView.TryGetState(chef, out var state) || !chef.IsOwner || chef.IsBotVar.Value ||
            state.Style != ChefStyle.Exile || state.Actor != cast.Actor || !GameCanvas.instance ||
            GameCanvas.instance.ShowLoadingScreen || GameCanvas.instance.CurrentScreen is not GameScreen screen)
            return;

        // 同次结算只提示一次。通关的消息没有坐标，也不播放地点警报。
        double age = chef.NetworkManager.ServerTime.Time - cast.Start;
        if (age is < -.5 or >= 3 || (_lastExileReturn.Epoch == Session.Epoch &&
            _lastExileReturn.Actor == cast.Actor && _lastExileReturn.Start >= cast.Start))
            return;
        _lastExileReturn = (Session.Epoch, cast.Actor, cast.Start);
        float left = (float)Math.Min(3, 3 - age);
        bool failed = cast.Kind == EffectKind.ExileFailed;
        if (failed)
            ReportPoint(screen, new Vector3(cast.X, cast.Y, cast.Z), $"ratlab-exile-{cast.Actor}-{cast.Start:R}", left, sound: true);
        Notify(Text[failed ? "exile.failed" : "exile.returned"], left);
    }

    private static void DrawChallenge(ChefStyle style, bool busy, bool cooling, string value, bool ongoing, bool gunRecall)
    {
        bool exile = style == ChefStyle.Exile;
        string action = null;
        string hint = exile && ongoing ? Text["exile.active"] : "";
        if (gunRecall)
        {
            hint = Text.Format("duel.recall", Tuning.Current.GunRecallCd);
            if (!cooling)
                action = Text["action.gun-recall"];
        }
        else if (!cooling)
        {
            // 房主可把冷却调得比挑战还短。结束前不能再发起下一场。
            if (ongoing)
                value = Text["blocked.unavailable"];
            else if (busy)
            {
                value = Text[exile ? "blocked.hands" : "blocked.unavailable"];
                hint = exile ? "" : Text["duel.equip"];
            }
            else
            {
                action = Text[exile ? "action.exile" : "action.duel"];
                hint = Text[exile ? "exile.aim" : "duel.aim"];
            }
        }
        string key = ActionPrompt("Sprint", action);
        _primary.Label(StyleName(style), action ?? value, key);
        HudArt.Set(_hint, key == Unbound ? MissingBinding : hint);
    }

    private static void BuildDuel()
    {
        HudArt.DestroyOwned(_duelRibbon);
        _duelRibbon = HudArt.Rect(_screen.transform, "RatLab Duel", HudArt.Top, 0, -16, 490, 56);
        HudArt.Ribbon(_screen, _duelRibbon, HudArt.Gold);
        _duelScore = HudArt.SingleLine(HudArt.Rect(_duelRibbon, "Score", HudArt.Mid, 0, 0, 458, 49),
            32, 22, HudArt.Ink, TextAlignmentOptions.Center);
        _duelHint = HudArt.SingleLine(HudArt.Rect(_duelRibbon, "Hint", HudArt.Mid, 0, -54, 800, 40),
            25, 16, Color.white, TextAlignmentOptions.Center, true);
        _duelLanguage = _language;
        _lastDuel = default;
    }

    // 身体编号可以为零。旁观者照常看自己的技能，结果只留到房主下发的截止时刻。
    private static DuelPhase DrawDuel(in Frame state, double server)
    {
        var duel = state.Duel;
        bool chef = state.Actor == duel.Chef;
        bool active = duel.Phase == DuelPhase.Active;
        if (state.Phase != Phase.Match || duel.Phase == DuelPhase.None || (!chef && state.Actor != duel.Rat) ||
            (!active && duel.Until <= server))
        {
            HudArt.Visible(_duelRibbon, false);
            return DuelPhase.None;
        }

        if (!_duelRibbon || _duelRibbon.parent != _screen.transform || _duelLanguage != _language)
            BuildDuel();
        if (_screen.transform is RectTransform canvas)
            _duelRibbon.localScale = Vector3.one * Mathf.Clamp01((canvas.rect.width - 24) / 800f);
        HudArt.Visible(_duelRibbon, true);

        // 个人帧可能稍迟于截止时刻。倒计时到零后等判定，末发命中仍可赢。
        double left = active || duel.Phase == DuelPhase.Lost
            ? Math.Min(active ? DuelState.Seconds : DuelState.StunSeconds,
                Math.Ceiling(Math.Max(0d, duel.Until - server) * 10) / 10d) : 0;
        string control = active && chef ? HudArt.Binding("Interact_LMB", true) : null;
        var current = (duel.Phase, chef, left, duel.Ammo, control);
        if (_lastDuel == current)
            return duel.Phase;
        _lastDuel = current;
        HudArt.Set(_duelScore, active ? Text.Format("duel.active", left, duel.Ammo) : Text["duel.back"]);
        string hint = duel.Phase switch
        {
            DuelPhase.Active when left == 0 => Text["duel.wait"],
            DuelPhase.Active when !chef => Text["duel.dodge"],
            DuelPhase.Active => control == Unbound ? MissingBinding : Text.Format("duel.shoot", HudArt.Binding("Interact_LMB")),
            DuelPhase.Won => Text.Format(chef ? "duel.win" : "duel.hit", DuelSupply.RewardRounds),
            DuelPhase.Lost => Text.Format(!chef ? "duel.escape" : duel.Ammo == 0 ? "duel.empty" : "duel.timeout", left),
            _ => Text["duel.cancelled"]
        };
        HudArt.Set(_duelHint, hint);
        return duel.Phase;
    }
}

/// <summary>枪手准星外的细圈，画的是激光在准星落点处有多粗。看近处大，看远处小，不探测鼠。</summary>
internal sealed class ChallengeRing : Graphic
{
    private static ChallengeRing _ring;
    // 线宽和两侧的淡出，画布像素。圈再大线也一样细。
    private const float HalfLine = .7f, Soft = 1.6f;
    // 准星扫过桌沿时距离会突变，圈每秒追上差距的这么多倍，不会一跳一跳。
    private const float Follow = 18f;

    internal static void Hide() => HudArt.Visible(_ring, false);

    internal static void Draw(GameScreen screen, ChefController chef)
    {
        var rig = GameCamera.instance;
        if (!chef || ChefChoice.Pending || Duel.State.Phase != DuelPhase.None || Exile.State.Kind != ExileKind.None ||
            !rig || !rig.Cam || !rig.Cam.isActiveAndEnabled || !chef.CanControlCharacter() || chef.IsBotVar.Value ||
            !chef.CharacterController || !chef.CharacterController.enabled || !chef.CameraPositionTransform ||
            !screen.CrosshairImage || !screen.CrosshairImage.isActiveAndEnabled || !InputController.instance)
        {
            Hide();
            return;
        }

        // 原版准星靠近交互物会变大。只跟随同一个视口中心，按实际垂直视角换算到画布。
        var cam = rig.Cam;
        var canvas = GameCanvas.instance.MyCanvas;
        if (!canvas || !canvas.isActiveAndEnabled || canvas.scaleFactor <= 0f ||
            cam.pixelHeight <= 0 || cam.fieldOfView is <= 0f or >= 180f)
        {
            Hide();
            return;
        }
        var eye = cam.transform.position;
        float spread = BeamRules.Radius(ExileAim.BodyRadius()) / DuelAim.Clear(eye, cam.transform.forward);
        float diameter = cam.pixelHeight / canvas.scaleFactor * spread / Mathf.Tan(cam.fieldOfView * .5f * Mathf.Deg2Rad);
        if (!_ring || _ring.transform.parent != screen.transform)
        {
            HudArt.DestroyOwned(_ring);
            var root = HudArt.Rect(screen.transform, "RatLab Challenge Ring", HudArt.Mid, 0, 0, diameter, diameter);
            _ring = root.gameObject.AddComponent<ChallengeRing>();
            _ring.raycastTarget = false;
        }
        var rect = _ring.rectTransform;
        var center = cam.rect.center;
        if (rect.anchorMin != center)
            rect.anchorMin = rect.anchorMax = center;
        if (_ring.gameObject.activeSelf)
            diameter = Mathf.Lerp(rect.sizeDelta.x, diameter, 1f - Mathf.Exp(-Follow * Time.unscaledDeltaTime));
        rect.sizeDelta = Vector2.one * diameter;
        HudArt.Visible(_ring, true);
    }

    // 改尺寸或重新显示时重建细环。内外各一条透明渐变，保留中心的原版准星。
    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        const int segments = 48;
        float radius = rectTransform.rect.height * .5f;
        var line = new Color32(255, 242, 219, 172);
        var edge = new Color32(25, 17, 15, 0);
        for (int i = 0; i <= segments; i++)
        {
            float angle = 2f * Mathf.PI * i / segments;
            var ray = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            mesh.AddVert(ray * (radius - HalfLine - Soft), edge, Vector2.zero);
            mesh.AddVert(ray * (radius - HalfLine), line, Vector2.zero);
            mesh.AddVert(ray * (radius + HalfLine), line, Vector2.zero);
            mesh.AddVert(ray * (radius + HalfLine + Soft), edge, Vector2.zero);
            if (i == 0)
                continue;
            for (int j = i * 4; j < i * 4 + 3; j++)
            {
                mesh.AddTriangle(j - 4, j, j + 1);
                mesh.AddTriangle(j - 4, j + 1, j - 3);
            }
        }
    }
}

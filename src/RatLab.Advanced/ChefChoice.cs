using System;

namespace RatLab.Advanced;

/// <summary>开局的单厨选择。原抽签从第一帧就有效，只有本人的有效选择才会改写它。</summary>
internal static class ChefChoice
{
    private const double Window = 8, Opening = 20;
    private const byte Ready = 4;

    // 房主保留开局时的身体和连接。读取说明页或加载过久不会在对局中途再发候选。
    private static ChefController _chef;
    private static object _client;
    private static ChefOffer _offer;
    private static double _deadline;
    private static bool _sent;

    // 备选还没过期时，初抽的枪手仍可改选。此时不能提前拿走餐厅里的枪。
    internal static bool CanChange => _chef && _chef.IsSpawned && _chef.NetworkManager.ServerTime.Time < _deadline;

    internal static bool Choosing(ulong id) => CanChange && _chef.OwnerClientId == id;

    internal static void Prepare(ChefController chef, ChefStyle first, int rats, Func<int, int> pick, Func<ChefStyle, bool> enabled)
    {
        Lock();
        if (!chef || chef.IsBotVar.Value || !chef.NetworkManager.ConnectedClients.TryGetValue(chef.OwnerClientId, out var client))
            return;
        var offer = ChefOffer.Draw(first, rats, pick, enabled);
        if (offer.Count == 0)
            return;
        _chef = chef;
        _client = client;
        _offer = offer;
        _deadline = chef.NetworkManager.ServerTime.Time + Opening;
    }

    internal static void Lock()
    {
        _chef = null;
        _client = null;
        _offer = default;
        _sent = false;
    }

    internal static bool Select(ChefController chef, byte action, out ChefStyle chosen)
    {
        chosen = ChefStyle.None;
        if (!chef || chef != _chef || chef.IsBotVar.Value ||
            !chef.NetworkManager.ConnectedClients.TryGetValue(chef.OwnerClientId, out var client) ||
            !ReferenceEquals(_client, client))
            return false;
        double now = chef.NetworkManager.ServerTime.Time;
        if (!(now < _deadline))
        {
            Lock();
            return false;
        }
        if (!_sent)
        {
            if (action != Ready)
                return false;
            _sent = true;
            _deadline = Math.Min(_deadline, now + Window);
            Session.Emit(new Cast
            {
                Kind = EffectKind.ChefChoice,
                Actor = chef.NetworkObjectId,
                Start = _deadline,
                X = RoleRuntime.Share(_offer.At(1)),
                Y = RoleRuntime.Share(_offer.At(2)),
                Z = RoleRuntime.Share(_offer.At(3))
            }, chef.OwnerClientId);
            return false;
        }
        chosen = _offer.At(action);
        if (chosen == ChefStyle.None)
            return false;
        Lock();
        return true;
    }

    // 本机只在第一份个人帧中取得选择资格。换身体、复活和重复状态帧都不能重新申请。
    private enum Prompt { Off, WaitingForControl, Requested, Open, Confirming }
    private static Prompt _prompt;
    private static ulong _actor;
    private static ChefStyle _first;
    private static ChefOffer _shown;
    private static double _until;

    internal static bool Pending => _prompt != Prompt.Off;

    internal static void Observe(in Frame frame, bool newRound)
    {
        if (newRound)
        {
            _actor = frame.Actor;
            _first = frame.Style;
            _prompt = frame.Job == Job.Chef && _first != ChefStyle.None && !GameManager.instance.InTestModeVar.Value
                ? Prompt.WaitingForControl : Prompt.Off;
        }
        // 初抽技能由房主确认后才收起候选。渐隐和首次策反不会立即产生主冷却。
        else if (frame.Job != Job.Chef || frame.Actor != _actor || frame.Style != _first || frame.Wait > 0 ||
            (frame.Style == ChefStyle.Cloak && frame.CloakActor == _actor && frame.Cloak != CloakPhase.None) ||
            (frame.Style == ChefStyle.Shepherd && frame.MoleOwnerPlusOne != 0) ||
            (RoleRuntime.Of(frame.Style) != null && frame.BoostUntil > 0))
            Dismiss();
    }

    internal static void Dismiss()
    {
        _prompt = Prompt.Off;
        _shown = default;
    }

    internal static void Receive(Cast cast)
    {
        if (_prompt != Prompt.Requested || cast.Actor != _actor || !LocalView.InMatch)
            return;
        double now = GameManager.instance.NetworkManager.ServerTime.Time;
        if (!(now < _until && now < cast.Start && cast.Start <= now + Window + 1))
            return;
        (cast.X, cast.Y, cast.Z) = (Local(cast.X), Local(cast.Y), Local(cast.Z));
        var offer = ChefOffer.Read(cast, _first);
        if (offer.Count == 0)
            return;
        _until = cast.Start;
        _shown = offer;
        _prompt = Prompt.Open;
    }

    private static float Local(float number) => (float)RoleRuntime.Shared((int)number);

    internal static byte Poll()
    {
        if (!Pending || !LocalView.InMatch)
            return 0;
        var game = GameManager.instance;
        double now = game.NetworkManager.ServerTime.Time;
        if (_prompt != Prompt.WaitingForControl && now >= _until)
        {
            Dismiss();
            return 0;
        }
        if (!GameCanvas.instance || GameCanvas.instance.ShowLoadingScreen || !InputController.instance ||
            game.GetControlledPlayerController() is not ChefController chef || !chef.IsOwner || chef.IsBotVar.Value ||
            !chef.CanControlCharacter() || !LocalView.TryGetState(chef, out var state) || state.Actor != _actor)
            return 0;
        if (_prompt == Prompt.WaitingForControl)
        {
            if (game.IsHost && _chef != chef)
            {
                Dismiss();
                return 0;
            }
            _prompt = Prompt.Requested;
            _until = now + 1.6;
            return Ready;
        }
        if (_prompt != Prompt.Open)
            return 0;
        byte slot = ChefChoiceHud.Pressed(_shown.Count);
        if (_shown.At(slot) == ChefStyle.None)
            return 0;
        // 等房主发回流派后再播报。期间仍可使用原版操作，不在客机预支技能。
        _prompt = slot == 1 ? Prompt.Off : Prompt.Confirming;
        _until = now + 1.6;
        return slot;
    }

    internal static bool Showing(ChefController chef, out ChefOffer offer, out int seconds)
    {
        offer = _shown;
        seconds = 0;
        if (_prompt != Prompt.Open || !chef || !chef.IsOwner || chef.NetworkObjectId != _actor ||
            chef.IsBotVar.Value || !chef.CanControlCharacter())
            return false;
        seconds = (int)Math.Ceiling(_until - chef.NetworkManager.ServerTime.Time);
        return seconds > 0;
    }
}

using Unity.Collections;
using Unity.Netcode;

namespace RatLab.Advanced;

internal static class RoleIcons
{
    internal static void Clear() { }
    internal static RatLab.API.Icon? Find(string key) => null;
}

internal static class HudArt
{
    internal static string Binding(string action) => "[" + action + "]";
    internal static void ClearOutlinedMaterials() => UiProbe.OutlineClears++;
    public static void Visible(InteractElement row, bool visible) => row.gameObject.SetActive(visible);
    public static void DestroyOwned(AlertMessageElement marker)
    {
        if (marker && UiProbe.HuntMarker == marker.gameObject)
            UiProbe.HuntMarker = null;
    }
}

// Only synthesize a single button press. The real choice logic decides when input is allowed.
internal static class ChefChoiceHud
{
    public static byte Pressed(int count)
    {
        byte slot = UiProbe.ChefSlot;
        UiProbe.ChefSlot = 0;
        return slot <= count ? slot : (byte)0;
    }
}

// Record only what LocalView passed to the client HUD. No font, sprite or game resources required.
internal static class NativeHud
{
    internal static readonly RatLab.API.TextTable Text = new(typeof(NativeHud), "hud");
    internal static string Unbound => Text["binding.unbound"];
    internal static string ShepherdCueKey => null;
    private static WildcardCueState _wildcardCue;
    private static float _bannerUntil;
    internal static void DrawMoleMap(bool mole) { }
    internal static void NewGrip()
    {
        UiProbe.StruggleBarVisible = false;
        if (UiProbe.BannerWhenFree)
        {
            _bannerUntil = 0;
            UiProbe.Banner = null;
            UiProbe.BannerWhenFree = false;
        }
    }
    public static void Reset()
    {
        _bannerUntil = 0;
        UiProbe.Message = null;
        UiProbe.Banner = null;
        UiProbe.BannerUrgent = UiProbe.BannerWhenFree = false;
        Hide();
        if (UiProbe.HudResetFailure is { } error)
        {
            UiProbe.HudResetFailure = null;
            throw error;
        }
    }
    public static void Hide()
    {
        UiProbe.Hud = null;
        UiProbe.ScoutVision = false;
        UiProbe.WispMeter = -1f;
    }
    public static void Off() => UiProbe.Hud = "off";
    public static void Denied() => UiProbe.Denials++;
    internal static void Refused(string text)
    {
        Denied();
        Say(text);
    }
    internal static void Announce(string text, bool urgent = false, float duration = 0f, bool whenFree = false)
    {
        float now = UnityEngine.Time.unscaledTime;
        if (!HudCueRules.CanShowBanner(urgent, now, UiProbe.BannerUrgent, _bannerUntil))
            return;
        _bannerUntil = now + (duration > 0f ? duration : HudCueRules.ReadSeconds(text, 1.5f));
        UiProbe.Banner = text;
        UiProbe.BannerUrgent = urgent;
        UiProbe.BannerWhenFree = whenFree;
    }
    internal static void Pulse(bool ready) => UiProbe.Chimes += ready ? 1 : 0;
    internal static void AnalysisStarted() => UiProbe.Analyses++;
    internal static AlertMessageElement HuntMarker(Cast cast)
    {
        if (UiProbe.HuntMarker)
            throw new System.InvalidOperationException("The previous hunt marker was not retired.");
        var marker = new AlertMessageElement { WorldPos = new UnityEngine.Vector3(cast.X, cast.Y, cast.Z) };
        UiProbe.HuntMarks.Add((cast.Actor, marker.WorldPos, cast.Start));
        UiProbe.HuntMarker = marker.gameObject;
        return marker;
    }
    internal static void DuelMiss() => UiProbe.DuelMisses++;
    // Only observe dispatch. Rendering, duration and duplicate suppression belong to the native HUD.
    internal static void ExileReturned(in Cast cast)
    {
        if (cast.Kind == EffectKind.ExileFailed)
            UiProbe.ExileFailures.Add((cast.Actor, cast.Start, new UnityEngine.Vector3(cast.X, cast.Y, cast.Z)));
        else
            UiProbe.ExileReturns.Add((cast.Actor, cast.Start));
    }
    internal static void ShepherdJumped(bool success)
    {
        if (success)
            UiProbe.ShepherdJumps++;
        else
            UiProbe.BlockedJumps++;
    }
    public static void Say(string text, float duration = 2) => UiProbe.Message = text;
    internal static void Notify(string text, float duration = 1.4f) => UiProbe.Message = text;
    public static void MoleMark(Cast cast) =>
        UiProbe.MoleMarks.Add((cast.Actor, cast.Start, cast.X, cast.Y, cast.Z, cast.Yaw));
    public static void CageMoved(int site)
    {
        UiProbe.CageNotices++;
        UiProbe.LastCageSite = site;
        RatLab.API.Panel.Notify(Text.Format("cage.moved", CageMove.Name(site)));
    }
    public static void Draw(PlayerController actor, Frame state, float age, bool? knownInCage = null)
    {
        UiProbe.CageMultiplier = HudCueRules.CageMultiplier(state, actor is RatController mouse &&
            mouse.RatStateVar.Value != RatController.RatState.Dead && !PuppetView.Watching(mouse));
        bool playing = state.Phase == Phase.Match && state.Job != Job.Ghost &&
            !(actor is GhostController && RoleRuntime.Of(state) == null) &&
            !(actor is RatController deadRat && (deadRat.RatStateVar.Value == RatController.RatState.Dead || PuppetView.Watching(deadRat)));
        double server = actor.NetworkManager.ServerTime.Time;
        var (warnWildcard, rotatedWildcard) = HudCueRules.ObserveWildcard(Session.Epoch,
            playing && state.Job != Job.Mole && state.RotationAt > 0, state.RotationAt, server, ref _wildcardCue);
        if (warnWildcard)
            UiProbe.WildcardWarnings++;
        if (rotatedWildcard)
        {
            UiProbe.WildcardRotations++;
            Announce(state.Job == Job.None ? Text["wildcard.rotated-none"]
                : Text.Format("wildcard.rotated", Words.JobName(state.Job)));
        }
        UiProbe.ChefStunLeft = actor is ChefController stunChef ? ChefStun.Left(stunChef) : 0f;
        UiProbe.ChefNoGrabLeft = actor is ChefController && !Recall.Pending(state.Actor)
            ? UnityEngine.Mathf.Max(0f, state.GripLock - age) : 0f;
        UiProbe.FighterEscapeSeconds = FighterView.EscapeSeconds;
        UiProbe.OrdinaryHalf = LocalView.OrdinaryHalf;
        UiProbe.ScoutVision = actor is RatController viewer && LocalView.Scouting(viewer, knownInCage);
        GoalLock.Hint(actor, GameCanvas.instance.GetScreen<GameScreen>(), Text);
        using var packet = new FastBufferWriter(sizeof(uint) + sizeof(byte) + FastBufferWriter.GetWriteSize<StateMessage>(), Allocator.Temp);
        packet.WriteValueSafe(Session.Epoch);
        packet.WriteByteSafe((byte)Message.State);
        packet.WriteValueSafe(new StateMessage(state));
        UiProbe.LocalFrame = packet.Data;
        UiProbe.AnalysisAvailable = Hunt.CanAnalyze;
        UiProbe.AnalysisUsed = Hunt.Analyzed;
        UiProbe.Gliding = Movement.Gliding;
        UiProbe.WispMeter = state.Job == Job.Wisp && actor is RatController rat ? Wisp.Opacity(rat) : -1f;
        UiProbe.Style = (int)state.Style;
        UiProbe.Bar = (RoleRuntime.View.Status, RoleRuntime.View.BlockedBy, RoleRuntime.View.Hint, RoleRuntime.View.Fill);
        UiProbe.TaskProgress = state.TaskProgress;
        UiProbe.Energy = state.Energy;
        UiProbe.Wait = state.Wait;
        UiProbe.MarkX = state.X;
        UiProbe.Sequence = state.Sequence;
        UiProbe.BoostUntil = state.BoostUntil;
        UiProbe.Hud = state.Phase == Phase.Tasks ? $"tasks/{actor.NetworkObjectId}" :
            $"match/{state.Job}/{state.Cue}/{actor.NetworkObjectId}";
    }
}

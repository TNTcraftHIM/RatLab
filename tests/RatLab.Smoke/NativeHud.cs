using Unity.Collections;
using Unity.Netcode;

namespace RatLab.Advanced;

// Record only what LocalView passed to the client HUD. No font, sprite or game resources required.
internal static class NativeHud
{
    public static void Reset() => Hide();
    public static void Hide() => UiProbe.Hud = null;
    public static void Off() => UiProbe.Hud = "off";
    public static void Denied() => UiProbe.Denials++;
    public static void CageMoved(int site)
    {
        UiProbe.CageNotices++;
        UiProbe.LastCageSite = site;
        RatLab.API.Panel.Notify($"鼠笼已移至{CageMove.Name(site)}");
    }
    public static void Lobby(Frame frame, bool synced) =>
        UiProbe.Hud = $"lobby/{frame.Confirmed}/{frame.Players}/{synced}";
    public static void Draw(PlayerController actor, Frame state, float age)
    {
        using var packet = new FastBufferWriter(sizeof(uint) + FastBufferWriter.GetWriteSize<Frame>(), Allocator.Temp);
        packet.WriteValueSafe(Session.Members.Epoch);
        packet.WriteValueSafe(in state);
        UiProbe.LocalFrame = packet.Data;
        UiProbe.Gliding = Movement.Gliding;
        UiProbe.Style = (int)state.Style;
        UiProbe.Ovens = (int)state.Ovens;
        UiProbe.Energy = state.Energy;
        UiProbe.Wait = state.Wait;
        UiProbe.MarkX = state.X;
        UiProbe.Sequence = state.Sequence;
        UiProbe.BoostUntil = state.BoostUntil;
        UiProbe.Hud = $"match/{state.Job}/{state.Cue}/{actor.NetworkObjectId}";
    }
}

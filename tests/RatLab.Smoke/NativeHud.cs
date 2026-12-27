namespace RatLab.Advanced;

// Record only what LocalView passed to the client HUD. No font, sprite or game resources required.
internal static class NativeHud
{
    public static void Reset() => Hide();
    public static void Hide() => UiProbe.Hud = null;
    public static void Off() => UiProbe.Hud = "off";
    public static void Denied() => UiProbe.Denials++;
    public static void Lobby(Frame frame, bool synced) =>
        UiProbe.Hud = $"lobby/{frame.Confirmed}/{frame.Players}/{synced}";
    public static void Draw(PlayerController actor, Frame state, float age)
    {
        UiProbe.Gliding = Movement.Gliding;
        UiProbe.Style = (int)state.Style;
        UiProbe.Energy = state.Energy;
        UiProbe.Wait = state.Wait;
        UiProbe.BoostUntil = state.BoostUntil;
        UiProbe.Hud = $"match/{state.Job}/{state.Cue}/{actor.NetworkObjectId}";
    }
}

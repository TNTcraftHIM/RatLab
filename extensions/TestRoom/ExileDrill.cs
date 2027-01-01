using HarmonyLib;
using RatLab.Advanced;
using RatLab.API;

namespace RatLab.Practice;

// 厨师按冲刺键走 Exiler.OnUse。圈的落点、选鼠、挑战、回场和冷却都交给 Exile。
[HarmonyPatch]
internal static class ExileDrill
{
    internal static readonly PracticeEntry Entry = new("exiler", () => NativeHud.StyleName(ChefStyle.Exile), () => Active, () =>
    {
        Room.StartHunters(ChefStyle.Exile);
        return Active;
    });

    // 陪练鼠的席位从 1300 起。命中后由鼠使用真实连接，房主仍能单独找到留在餐厅的厨师。
    internal const ulong ChefSeat = 1299;
    internal static bool Active => Room.Current == Course.Listening && Session.Style == ChefStyle.Exile;
    internal static RatController Target { get; private set; }
    internal static RatController Participant { get; private set; }
    internal static (string Goal, string Hint, string Extra) Lesson =>
        (NativeHud.Line(RoleRuntime.SheetFor(RoleRuntime.Of(ChefStyle.Exile)), "exile.use"),
            Exiler.Text["exile.tip"], "G " + PracticeTools.Copy[Exercises.Moving ? "stop" : "run"]);

    internal static void Start()
    {
        Target = Exercises.Mice[0];
        // 先练瞄准静止的鼠。G 让同一只陪练沿原跑道来回跑，可以提前把圈放在它前面。
        if (Exercises.Moving)
            Exercises.Assist(Course.Listening);
    }

    // 本机的陪练全归同一条连接，尚未接管的鼠没有独立的控制者。
    [HarmonyPrefix, HarmonyPatch(typeof(DuelAim), nameof(DuelAim.Eligible))]
    private static bool Eligible(ChefController chef, RatController rat, bool tube, ref bool __result)
    {
        if (!Active)
            return true;
        __result = chef == Exercises.Chef && DuelLab.CanTarget(rat, tube) &&
            System.Array.IndexOf(Exercises.Mice, rat) >= 0;
        return false;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(ExileGuard), nameof(ExileGuard.CanEnter))]
    private static bool CanEnter(ChefController chef, RatController rat, ref bool __result)
    {
        if (!Active)
            return true;
        __result = chef && chef.IsSpawned && chef.IsServer && !chef.IsBotVar.Value &&
            Round.ControlledPlayer(chef.OwnerClientId) == chef && Duel.State.Phase == DuelPhase.None &&
            rat.IsOwner && rat.AllVisuals && rat.FirstPersonCameraPosition && DuelGuard.CanLeave(chef, rat, tube: true);
        return false;
    }

    // Take 同时覆盖落圈命中和稍后踩入。只在房主选定并成功带走鼠后交出控制权。
    [HarmonyPostfix, HarmonyPatch(typeof(Exile), "Take")]
    private static void Enter(bool __result, RatController ____rat, ref ulong ____chefOwner)
    {
        if (!Active || !__result)
            return;
        ____chefOwner = ChefSeat;
        Participant = ____rat;
        Exercises.SwitchSide(Participant);
    }

    internal static void Watch()
    {
        if (!PracticeHub.Open && !PracticeFocus.Blocked && Exile.Watch())
            Room.Refresh();
    }

    internal static void Report(ExileReport report)
    {
        var rat = Participant;
        if (Active && rat && rat.IsControlled && report.Rat == rat.NetworkObjectId && report.Valid)
            Exile.Report(rat.OwnerClientId, report);
    }

    internal static void Tick()
    {
        // 正常结束先交还厨师再播放结果。入场失败等取消路径没有结果通知。
        if (Participant is not null && Exile.State.Kind == ExileKind.None)
            ReturnToChef();
    }

    internal static void ReturnToChef()
    {
        var rat = Participant;
        Participant = null;
        if (rat && rat.IsControlled && Exercises.Chef && !Exercises.Chef.IsControlled)
            Exercises.SwitchSide(rat);
        if (Target && Room.Ready)
            Room.Refresh();
    }

    internal static void End()
    {
        if (Target is null)
            return;
        Target = null;
        Exile.Reset();
        ReturnToChef();
        LocalView.Receive(default);
    }
}

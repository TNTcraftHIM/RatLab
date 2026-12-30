namespace RatLab.Advanced;

// 拆夹与治疗各判一次，房主分别记账。本机只为当前正在读条的动作显示一个窗口。
internal static class CareCheck
{
    private static readonly TimingCheck Window = new();
    private static RatController _patient;
    private static double _injury;
    private static bool _untrap;

    internal static bool Done(RatController patient) => TrapSnare.CueDone(patient);

    internal static void Tick(bool playing)
    {
        if (!playing)
        {
            Window.Pause();
            return;
        }
        if (GameManager.instance.GetControlledPlayerController() is not RatController helper ||
            !helper || !helper.IsSpawned || !helper.CanControlCharacter())
        {
            Interrupt();
            return;
        }
        var help = SelfCare.Active ? null : helper.GetCurrentInteractable() as RatReviveInteractable;
        var trapped = help ? TrapSnare.UntrapTarget(help) : null;
        bool untrap = trapped;
        var patient = untrap ? trapped : SelfCare.Active ? helper : help ? TrapSnare.TreatmentTarget(help) : null;
        if (!patient || !patient.IsSpawned || !TrapView.Attached(patient) ||
            (!untrap && (patient.IsStunnedOrDead() || TrapSnare.Caught(patient))))
        {
            Interrupt();
            return;
        }

        double injury = TrapView.InjuryStart(patient);
        if (_patient != patient || _injury != injury || _untrap != untrap)
        {
            Reset();
            _patient = patient;
            _injury = injury;
            _untrap = untrap;
        }
        if (Window.Done)
            return;
        if (untrap ? TrapSnare.UntrapDone(patient) : Done(patient))
        {
            // 交接时另一端的裁决可能晚到，立即撤下本机还没作答的旧窗口。
            Window.Pause();
            return;
        }

        // 拆夹沿用原生读条，不能给下一段治疗增加进度。自疗和队友接手则共享同一个操作时钟。
        float seconds = untrap ? TrapSnare.HelpSeconds : helper == patient ? SelfCare.Seconds : TrapSnare.TreatSeconds;
        float progress = untrap ? help.FillAmountVar.Value : TrapSnare.CareProgress(patient);
        float clock = untrap ? (progress - TimingWindow.Trigger) * seconds : TrapSnare.CareElapsed(patient);
        bool? hit = Window.Step(helper, progress * seconds, seconds, guaranteed: true, healing: true,
            activeSeconds: clock, startSeconds: 0f);
        // 找不到空闲键或接手时窗口过短，按无惩罚跳过处理。只有房主确认失误才播放一次痛叫。
        if (Window.Done)
            Session.RequestCare(helper.NetworkObjectId, patient.NetworkObjectId, injury,
                untrap ? CareRequest.UntrapCue : CareRequest.Cue, hit == false ? (byte)0 : (byte)1);
    }

    // 拆夹重新按下时从零读条。治疗进度记在伤鼠身上，四成前松手或换人不重复提醒。
    private static void Interrupt()
    {
        if (!_untrap && _patient && TrapView.Attached(_patient) &&
            TrapSnare.CareProgress(_patient) < TimingWindow.Trigger)
            Window.Pause();
        else
            Reset();
    }

    internal static void Reset()
    {
        if (ReferenceEquals(_patient, null))
            return;
        Window.Reset();
        _patient = null;
    }
}

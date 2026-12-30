using RatLab.Advanced;

namespace RatLab.Practice;

internal static class CareCheck
{
    private static readonly TimingCheck Check = new();
    private static (RatController Helper, RatController Patient, float Progress) _care;

    internal static void Tick(bool playing)
    {
        if (!Room.Ready || Room.Current != Course.Traps ||
            GameManager.instance.GetControlledPlayerController() is not RatController helper)
        {
            Reset();
            return;
        }
        if (SelfCare.Active)
            Step(helper, helper, SelfCare.Progress, SelfCare.Seconds, playing);
        else if (helper.GetCurrentInteractable() is RatReviveInteractable help &&
            CaughtTrap.TreatmentTarget(help) is { } patient)
            Step(helper, patient, help.FillAmountVar.Value, CaughtTrap.TreatSeconds, playing);
        else
            Reset();
    }

    private static void Step(RatController helper, RatController patient, float progress, float seconds, bool playing)
    {
        // 切人或重新起手时不能沿用上一次的判定。暂停后仍以治疗条的实际进度为准。
        if (_care.Helper != helper || _care.Patient != patient || progress < _care.Progress)
            Check.Reset();
        _care = (helper, patient, progress);
        if (!playing)
        {
            Check.Pause();
            return;
        }

        // 只借用伤鼠的原版空间音效，距离和遮挡与走动时的痛叫相同。
        if (Check.Step(helper, progress * seconds, seconds, guaranteed: true, healing: true) == false &&
            patient.CharacterController && patient.CharacterController.enabled && GameCamera.instance &&
            !patient.FallDamageSound.IsNull)
            patient.FallDamageSound.Play(patient.CharacterController.transform.position);
    }

    internal static void Reset()
    {
        if (_care.Helper is null)
            return;
        Check.Reset();
        _care = default;
    }
}

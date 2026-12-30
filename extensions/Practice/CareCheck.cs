using RatLab.Advanced;
using UnityEngine;

namespace RatLab.Practice;

// 每只伤鼠一份进度和一次判定。交接或者暂时停手只收起正在显示的提示。
internal sealed class CareCheck
{
    private static CareCheck _shown;
    private readonly TimingCheck _check = new();
    private float _elapsed;
    internal float Progress { get; private set; }

    internal static bool Done(RatController patient) => TrapSnare.CareFor(patient)?._check.Done == true;

    internal void Advance(float progress, float seconds)
    {
        progress = Mathf.Clamp01(progress);
        if (progress <= Progress)
            return;
        _elapsed += (progress - Progress) * seconds;
        Progress = progress;
    }

    internal static void Tick(bool playing)
    {
        if (!playing || !Room.Ready || Room.Current != Course.Traps ||
            GameManager.instance.GetControlledPlayerController() is not RatController helper)
        {
            Reset();
            return;
        }
        var patient = SelfCare.Active ? helper :
            helper.GetCurrentInteractable() is RatReviveInteractable help ? CaughtTrap.TreatmentTarget(help) : null;
        var care = TrapSnare.CareFor(patient);
        if (_shown != care)
            Reset();
        if (care == null)
            return;
        _shown = care;
        float seconds = helper == patient ? SelfCare.Seconds : CaughtTrap.TreatSeconds;

        // 只借用伤鼠的原版空间音效，距离和遮挡与走动时的痛叫相同。
        if (care._check.Step(helper, care.Progress * seconds, seconds, guaranteed: true, healing: true,
                activeSeconds: care._elapsed) == false &&
            patient.CharacterController && patient.CharacterController.enabled && GameCamera.instance &&
            !patient.FallDamageSound.IsNull)
            patient.FallDamageSound.Play(patient.CharacterController.transform.position);
    }

    internal static void Reset()
    {
        _shown?._check.Pause();
        _shown = null;
    }
}

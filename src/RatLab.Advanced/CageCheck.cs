using RatLab.API;
using UnityEngine;
#if RATLAB_PRACTICE
using RatLab.Practice;
#endif

namespace RatLab.Advanced;

// 只观察原版开锁。长按开始和松开均由笼门同步，判定不写进度、开门状态或救援分。
internal static class CageCheck
{
    private static readonly TimingCheck Check = new();
    private static CageDoorInteractable _door;
    private static bool _reported;
#if RATLAB_TEST_ROOM
    // 测试房也能在送笼后换到笼外的队友。提示、判定和结果文案用同一组课程。
    internal static bool CageLesson => Room.Current is Course.Rescue or Course.Capture;
    internal static bool Reported => _reported;
#endif
    private static float _last;
    // 客机首个越过 40% 的本地时刻。之后用本机经过的秒数保持判定的正计时。
    private static float _clientStart = -1f;

    private static CageDoorInteractable Door()
    {
        var cage = GameManager.instance.RatCage;
        var door = cage && cage.IsSpawned ? cage.CageDoorInteractable : null;
        if (!ReferenceEquals(door, _door))
        {
            Reset();
            _door = door;
            if (_door)
                _door.IsTimingVar.OnValueChanged += TimingChanged;
        }
        return door;
    }

    // 房主可能在同一帧收到松开和重按，不能只看每帧末尾的布尔值。
    private static void TimingChanged(bool before, bool after)
    {
        if (before != after)
            EndAttempt();
    }

    private static void EndAttempt()
    {
        _last = 0;
        _clientStart = -1f;
        _reported = false;
        Check.Reset();
    }

    internal static void Reset()
    {
        if (!ReferenceEquals(_door, null))
            _door.IsTimingVar.OnValueChanged -= TimingChanged;
        _door = null;
        EndAttempt();
    }

    private static bool Opening(CageDoorInteractable door, RatController rat) =>
        door && door.IsSpawned && door.isActiveAndEnabled && !door.IsOpenVar.Value &&
        door.IsTimingVar.Value && door.InteractingPlayer == rat && rat && rat.IsSpawned &&
        !rat.IsStunnedOrDead() && RatStatus.Free(rat) && !Puppet.IsShell(rat) &&
        !PropInteraction.Blocked(rat) && door.CanBeInteractedBy(rat);

    internal static void Tick()
    {
#if RATLAB_PRACTICE
#if RATLAB_TEST_ROOM
        if (!Room.Ready || !CageLesson || ReorderLab.Requested ||
#else
        if (!Room.Ready || Room.Current != Course.Rescue || ReorderLab.Requested ||
#endif
            !PracticeFocus.Focused || PracticeFocus.Blocked || PracticeHub.Open)
#else
        if (!LocalView.HasRoles || !Plugin.TaskEnabled(TaskFeatures.CageCheck))
#endif
        {
            Check.Pause();
            return;
        }
        var door = Door();
        if (!door || !door.IsTimingVar.Value || door.InteractingPlayer is not RatController rat ||
            !rat || !rat.IsControlled || !rat.CanControlCharacter() || rat.GetCurrentInteractable() != door ||
            !TimingCheck.Ready || !Opening(door, rat))
        {
            Check.Pause();
            return;
        }

        // 快速救援会改变分母。用原版已经推过的秒数识别客机合并收到的松开和重按。
        float duration = door.InteractionTime;
        float elapsed = door.FillAmountVar.Value * duration;
        if (elapsed + .01f < _last && !door.IsServer)
            EndAttempt();
        _last = elapsed;
        float start = duration * TimingWindow.Trigger;
        if (Check.Done || !TimingWindow.CageFits(duration) || elapsed >= duration)
        {
            if (!Check.Done)
                Check.Pause();
            return;
        }
        float? activeSeconds = null;
        float? startSeconds = start;
        if (!door.IsServer && elapsed >= start)
        {
            if (_clientStart < 0f)
                _clientStart = Time.time;
            activeSeconds = Mathf.Max(0f, Time.time - _clientStart);
            startSeconds = 0f;
        }
        bool? hit = Check.Step(rat, elapsed, duration, guaranteed: true, healing: false,
            activeSeconds: activeSeconds, startSeconds: startSeconds);
        if (!Check.Done)
            return;
        byte result = (byte)(hit switch
        {
            true => TimingWindow.Cue.Hit,
            false => TimingWindow.Cue.Miss,
            null => TimingWindow.Cue.Skip
        });
#if RATLAB_PRACTICE
        // 单人课由当前鼠直接交给本机房主复核，仍让原版决定听众。
        Report(rat.OwnerClientId, rat.NetworkObjectId, door.NetworkObjectId, result);
#else
        Session.RequestCage(rat.NetworkObjectId, door.NetworkObjectId, result);
#endif
    }

    internal static void Report(ulong sender, ulong actor, ulong door, byte result)
    {
        if (!Plugin.Active ||
#if RATLAB_TEST_ROOM
            !CageLesson || ReorderLab.Requested ||
#elif RATLAB_PRACTICE
            Room.Current != Course.Rescue || ReorderLab.Requested ||
#else
            !Session.Roles || !Plugin.TaskEnabled(TaskFeatures.CageCheck) ||
#endif
            result is < 1 or > 3 || Round.ControlledPlayer(sender) is not RatController rat ||
            !rat || rat.NetworkObjectId != actor)
            return;
        var target = Door();
        if (_reported || !Opening(target, rat) || !target.IsServer || target.NetworkObjectId != door)
            return;
        float duration = target.InteractionTime;
        float progress = target.FillAmountVar.Value;
        float elapsed = (progress - TimingWindow.Trigger) * duration * 1000f;
        // 房主看到的进度可能比操作端早，给原生读条同步和结果上报留出往返时间。
        if (!TimingWindow.CageFits(duration) || !(progress < 1f && elapsed >= 0 && elapsed <= TimingWindow.CageClose + 600) ||
            result == (byte)TimingWindow.Cue.Hit && elapsed < TimingWindow.CageOpen - 1)
            return;
        _reported = true;
        if (result == (byte)TimingWindow.Cue.Miss)
        {
            var game = GameManager.instance;
            game.ShowAlertClientRpc(game.RatCage.transform.position);
        }
    }
}

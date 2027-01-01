using HarmonyLib;
using RatLab.API;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.Advanced;

// 每局一个实例。只在原版首次检查已揭晓的任务时开始观察对应机关。
[HarmonyPatch]
internal sealed partial class ServiceGoals : System.IDisposable
{
    private static ServiceGoals _current;
    private MicrowaveTimerInteractable[] _ovens;
    private ToiletPair _toilets;
    private PlayerController _ovenActor;
    private bool _paused;
    private float _nextToiletScan;

    public OvenProgress OvenState { get; private set; }
    public bool OvenRearm { get; private set; }
    public int ToiletState => _toilets?.Status ?? 0;

    private static bool Restaurant => Round.Active && GameManager.instance.CurrentLevel.Id == LevelId.Restaurant;
    public static bool CanCook() => Restaurant && Ready(OvenPair.Find());
    public static bool CanClog() => Restaurant && ToiletPair.CanOffer();

    // 只限频重新找场景对象，不延迟已找到的机关判定。
    internal static bool ScanDue(ref float next)
    {
        float now = Time.unscaledTime;
        if (now < next)
            return false;
        next = now + .25f;
        return true;
    }

    private static bool Ready(MicrowaveTimerInteractable[] ovens) => OvenPair.Ready(ovens) &&
        ovens[0].isActiveAndEnabled && ovens[1].isActiveAndEnabled &&
        ovens[0].MicrowaveDoor.isActiveAndEnabled && ovens[1].MicrowaveDoor.isActiveAndEnabled;

    public bool Tick(GameGoal goal, out PlayerController finishedBy)
    {
        finishedBy = null;
        if (!Restaurant)
            return false;
        _current = this;
        _paused = false;
        switch (goal)
        {
            case ServiceTask.Ovens:
                _ovens ??= OvenPair.Find();
                ReadOvens(null);
                if (OvenState != OvenProgress.Done)
                    return false;
                finishedBy = Current(_ovenActor);
                return true;
            case ServiceTask.Toilets:
                if (_toilets == null && ScanDue(ref _nextToiletScan))
                {
                    _toilets = ToiletPair.Find(requireNearby: false);
                    if (_toilets != null)
                        _toilets.Delivered = Delivered;
                }
                if (_toilets == null || !_toilets.TryTick() || ToiletState != TaskProgress.ToiletsDone)
                    return false;
                finishedBy = Current(_toilets.LastDropper);
                return true;
            case ServiceTask.Relight:
                finishedBy = Current(Relight.Last);
                return Relight.Done;
            case ServiceTask.Heist:
                return ServiceHeist.Tick(out finishedBy);
            case ServiceTask.Paper:
                finishedBy = Current(PaperTask.Last);
                return PaperTask.Done;
            case ServiceTask.Flour:
                finishedBy = Current(FlourTask.Last);
                return FlourTask.Done;
            case ServiceTask.Napkins:
                NapkinTask.Tick();
                finishedBy = Current(NapkinTask.Last);
                return NapkinTask.Done;
            default:
                bool done = false;
                TickTrial(goal, ref finishedBy, ref done);
                return done;
        }
    }

    private void Delivered(ClogToiletInteractable bowl) =>
        ServiceAlerts.Report(ServiceTask.Toilets, bowl.IsMaleToilet ? ServiceAlerts.Male : ServiceAlerts.Female,
            bowl.ClogCheckCollider.bounds.center, ToiletState == TaskProgress.ToiletsDone);

    // 微波炉即时交互没有 InteractingPlayer。等原版写完开关，在接收端按发送连接记账。
    [HarmonyPostfix, HarmonyPatch(typeof(MicrowaveTimerInteractable), "__rpc_handler_2804497390")]
    private static void Turned(NetworkBehaviour target, __RpcParams rpcParams)
    {
        if (_current?._ovens is not { Length: 2 } ovens || _current._paused || !target.IsServer ||
            (target != ovens[0] && target != ovens[1]) || !Restaurant || _current.OvenState == OvenProgress.Done)
            return;
        var actor = Sender(rpcParams);
        _current.ReadOvens(actor);
        if (actor && _current.OvenState != OvenProgress.Off && OvenPair.Running((MicrowaveTimerInteractable)target))
            ServiceAlerts.Report(ServiceTask.Ovens, target == ovens[0] ? ServiceAlerts.Kitchen : ServiceAlerts.Storage,
                target.transform.position, _current.OvenState == OvenProgress.Done);
    }

    private static PlayerController Sender(__RpcParams rpcParams)
    {
        var player = Round.ControlledPlayer(rpcParams.Server.Receive.SenderClientId);
        return player is RatController or GhostController ? player : null;
    }

    // 任务各自指定交互点。鼠从控制器原点复核到该点，沿用 1.0.0 的距离上限，待试玩。
    private const float RatTaskLimit = .75f;

    internal static bool InReach(PlayerController actor, Vector3 point) => actor switch
    {
        RatController rat => RatStatus.CanLocate(rat) && rat.CharacterController &&
            Vector3.Distance(rat.CharacterController.transform.position, point) <= RatTaskLimit,
        ChefController chef => !Cloak.IsActive(chef) && chef.CameraPositionTransform &&
            Vector3.Distance(chef.CameraPositionTransform.position, point) <= chef.MaxGrabDistance + InteractionReach.ChefUseSlack,
        _ => false
    };

    // 原生请求只带一个角色引用。继续执行原版时由调用者恢复读取位置。
    internal static bool ReadAndMatchActor(FastBufferReader reader, PlayerController actor)
    {
        try
        {
            reader.ReadValueSafe(out NetworkBehaviourReference body);
            return reader.Position == reader.Length && body.Equals(new NetworkBehaviourReference(actor));
        }
        catch (System.OverflowException)
        {
            return false;
        }
    }

    // 保留队伍已完成的结果。离场、换身体后不把个人分数给其他人。
    internal static PlayerController Current(PlayerController actor) =>
        actor && Round.ControlledPlayer(actor.OwnerClientId) == actor ? actor : null;

    private void ReadOvens(PlayerController actor)
    {
        if (OvenState == OvenProgress.Done)
            return;
        if (!Ready(_ovens))
        {
            OvenRearm = false;
            OvenState = OvenProgress.Off;
            return;
        }
        bool kitchen = OvenPair.Running(_ovens[0]);
        bool storage = OvenPair.Running(_ovens[1]);
        OvenRearm = kitchen && storage && !actor;
        if (kitchen && storage && actor)
        {
            OvenState = OvenProgress.Done;
            _ovenActor = actor;
        }
        else
        {
            OvenState = kitchen && !storage ? OvenProgress.Kitchen :
                storage && !kitchen ? OvenProgress.Storage : OvenProgress.Idle;
        }
    }

    public void Pause()
    {
        _paused = true;
        PauseTrials();
    }

    partial void TickTrial(GameGoal goal, ref PlayerController finishedBy, ref bool done);
    partial void PauseTrials();

    public void Dispose()
    {
        if (ReferenceEquals(_current, this))
            _current = null;
    }
}

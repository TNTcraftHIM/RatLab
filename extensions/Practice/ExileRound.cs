using RatLab.API;
using UnityEngine;

namespace RatLab.Practice;

// 两种放逐共用同一只餐厅鼠和离场影子。跳绳即时扣饱食度，记单在回场时结算。
internal static class ExileRound
{
    internal const float Seconds = 30f;
    internal static Vector3 Origin { get; private set; }
    internal static float Remaining { get; private set; }
    internal static RatController Rat { get; private set; }
    private static Quaternion _heading;
    private static ChefTrial _trial;

    internal static bool Running => _trial != ChefTrial.None && Room.Trial == _trial && Round.Active &&
        Rat && Rat.IsSpawned && Rat.IsControlled;

    internal static void Start(ChefTrial trial)
    {
        _trial = trial;
        Rat = Exercises.Mice[0];
        Origin = Rat.CharacterController.transform.position;
        _heading = Rat.FirstPersonCameraPosition.rotation;
        Remaining = Seconds;
        Rat.HungerAmountVar.Value = .65f;
        ExileAnchor.Show(Rat);
    }

    internal static bool Tick()
    {
        if (!Running)
            return false;
        Remaining = Mathf.Max(0f, Remaining - Time.deltaTime);
        return Remaining <= 0f;
    }

    // 饱食度可以归零。原版继续累计饥饿时间，放逐不干预计时。
    internal static void Spend(float amount) =>
        Rat.HungerAmountVar.Value = Mathf.Max(0f, Rat.HungerAmountVar.Value - amount);

    internal static void Return(bool escaped)
    {
        if (!Running)
            return;

        if (_trial == ChefTrial.Orders)
        {
            if (escaped)
                Rat.HungerAmountVar.Value = 1f;
            else
                Spend(.35f);
        }
        _trial = ChefTrial.None;
        ExileAnchor.Clear();
        Rat.TeleportTo(Origin, _heading);
        Physics.SyncTransforms();
        Room.Trace($"{Room.Trial} escaped={escaped} left={Remaining:F2} hunger={Rat.HungerAmountVar.Value:F2}");
    }

    internal static void End()
    {
        _trial = ChefTrial.None;
        ExileAnchor.Clear();
        Rat = null;
        Origin = default;
        Remaining = 0f;
    }
}

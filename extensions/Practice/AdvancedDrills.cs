using RatLab.Advanced;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class Exercises
{
    // 演示和专项验收共用听声课的空地。只留一只自由鼠，避免其他陪练抢先报警。
    internal static void PrepareSentryLane()
    {
        if (Moving)
            Assist(Course.Listening);
        var cage = Cage.RatTargetTransform;
        for (int i = 1; i < Mice.Length; i++)
            Mice[i].TeleportTo(cage.position + cage.forward * ((i - 2) * .085f), Quaternion.identity);
        Physics.SyncTransforms();
    }

    internal static void SentryY()
    {
        if (!Chef.IsControlled)
        {
            SwitchSide();
            return;
        }
        Room.Select(Course.Listening);
        PrepareSentryLane();
        var home = Chef.CharacterController.transform.position;
        var front = Rat.CharacterController.transform.position;
        AimChef(front);
        if (!Room.TryChefSkill())
            return;
        // 真身看向机器厨师，两者同时出现在鼠的视野里，方便主动侦察对照。
        var side = home + Vector3.right * .7f + Vector3.forward * .85f;
        PlaceChef(side, home - side, 7);
        Rat.TeleportTo(front, Quaternion.LookRotation(home + Vector3.up * .28f - front));
        SwitchSide();
    }
}

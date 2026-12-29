using RatLab.Advanced;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class Exercises
{
    internal static void SentryY()
    {
        if (!Chef.IsControlled)
        {
            SwitchSide();
            return;
        }
        // 只留一只自由鼠，保证是玩家本人决定要不要报警。
        Room.Select(Course.Listening);
        if (Moving)
            Assist(Course.Listening);
        var cage = Cage.RatTargetTransform;
        for (int i = 1; i < Mice.Length; i++)
            Mice[i].TeleportTo(cage.position + cage.forward * ((i - 2) * .085f), Quaternion.identity);
        var home = Chef.CharacterController.transform.position;
        var front = Rat.CharacterController.transform.position;
        AimChef(front);
        if (!Room.TryChefSkill())
            return;
        var side = home + Vector3.right * 1.8f + Vector3.forward * .26f;
        PlaceChef(side, home - side, 7);
        Rat.TeleportTo(front, Quaternion.LookRotation(home + Vector3.up * .28f - front));
        SwitchSide();
    }
}

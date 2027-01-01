using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private static Func<Vector3> _aim;
    private static Interactable _target;
    private static int Mm(float distance) => Mathf.RoundToInt(distance * 1000);
    private static PlayerController Driver => IsChef ? Chef : Rat;
    private static Transform Eye => IsChef ? Chef.CameraPositionTransform : Rat.FirstPersonCameraPosition;
    private static bool Gripped => Chef.HeldRat == Rat && Rat.IsHeldByChef &&
        Rat.HeldByVar.Value.TryGet(out ChefController chef, Net) && chef == Chef;

    // Batch mode does not reliably lock the system cursor. Use the game's controller look path only while aiming.
    [HarmonyPostfix, HarmonyPatch(typeof(InputController), nameof(InputController.CurrentSchemeIsController), MethodType.Getter)]
    private static void CaptureController(ref bool __result)
    {
        if (!_stopped && _aim != null)
            __result = true;
    }

    private static Vector2 CaptureLook()
    {
        if (_stopped || _aim == null)
            return Vector2.zero;
        var settings = GameSettings.Current;
        float sensitivity = GameCamera.instance.FirstPersonSensitivity * settings.CurrentCamSettings.Sensitivity;
        bool invert = IsChef ? settings.CurrentCamSettings.InvertY : settings.KeyboardMouseCameraSettings.InvertY;
        var eye = Eye;
        var wanted = Quaternion.LookRotation(_aim() - eye.position).eulerAngles;
        var angles = eye.eulerAngles;
        float yaw = Mathf.DeltaAngle(angles.y, wanted.y);
        float pitch = Mathf.DeltaAngle(angles.x, wanted.x);
        return new Vector2(Mathf.Clamp(yaw, -22, 22), Mathf.Clamp(pitch, -16, 16) * (invert ? 1 : -1)) /
            Mathf.Max(.0001f, sensitivity);
    }

    // LocalPair supplies only the Use key edge. The original camera query must select this exact object first.
    private static bool CaptureUse()
    {
        if (_stopped || !_target)
            return false;
        var player = Driver;
        if (!player.IsOwner || !player.CanControlCharacter() ||
            !player.PossibleInteractables.Contains(_target) || !_target.CanBeInteractedBy(player))
            return false;
        _target = null;
        return true;
    }

    private static IEnumerable<Func<bool>> UseSelected(string name, Interactable target, Func<Vector3> aim)
    {
        Require(target && target.InteractionKey == InteractionKey.Use && Driver.IsOwner && Driver.IsControlled &&
            Driver.CanControlCharacter() && Game.GetControlledPlayerController() == Driver, "controlled input " + name);
        _aim = aim;
        int ticks = 0;
        yield return Until("aim at " + name, () =>
        {
            if (++ticks % 24 == 0)
                Log($"aim={name} eye={Eye.position:F3} direction={Eye.forward:F3} target={aim():F3} choices={Driver.PossibleInteractables.Count}");
            return Vector3.Angle(Eye.forward, aim() - Eye.position) < 4 && Driver.PossibleInteractables.Contains(target);
        }, 10);
        _target = target;
        yield return Until("native Use " + name, () => !_target, 4);
        Log($"INPUT use={name} owner={Driver.OwnerClientId} target={target.NetworkObjectId} ticks={ticks}");
        _aim = null;
    }

    private static int CatchScore(bool chef)
    {
        for (int i = 0; i < Game.ScoreDatas.Count; i++)
        {
            var row = Game.ScoreDatas[i];
            if (row.IsChefData == chef && row.ClientId == (chef ? Chef.OwnerClientId : Rat.OwnerClientId))
                return chef ? row.GetValue(ScoreDataField_Chef.RatsCaught) : row.GetValue(ScoreDataField_Rat.TimesTrapped);
        }
        return -1;
    }

    private static bool Free => !Chef.HeldRat && !Rat.IsHeldByChef && !Rat.IsInCage() && !Rat.IsStunnedOrDead();
}

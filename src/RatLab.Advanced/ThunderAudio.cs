using System.Collections.Generic;
using FMODUnity;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.Advanced;

[HarmonyPatch]
internal static class ThunderAudio
{
    private static readonly List<(FMOD.GUID Sound, Transform Origin)> Sources = new();
    private static (uint Epoch, double Until) _storm;

    // 原版结算时在各端直接生成定位警报，绕过房主的两条警报 RPC。
    [HarmonyPrefix, HarmonyPatch(typeof(GameManager), "TryPlayGoalAlert")]
    private static bool AllowGoalAlert() => LocalView.ChefStormUntil == 0;

    [HarmonyPrefix, HarmonyPatch(typeof(global::Extensions), nameof(global::Extensions.Play),
        new[] { typeof(EventReference), typeof(Vector3) })]
    private static bool AllowSound(EventReference reference, Vector3 pos)
    {
        var storm = (Session.Members.Epoch, Until: LocalView.ChefStormUntil);
        if (_storm != storm)
        {
            Sources.Clear();
            if (storm.Until > 0)
                CollectSources();
            _storm = storm;
        }

        // 按键会先移动再发声。只匹配机关当前坐标，保留其他地方复用的音效。
        foreach (var (sound, origin) in Sources)
            if (sound == reference.Guid && origin && origin.position.Equals(pos))
                return false;
        return true;
    }

    private static void CollectSources()
    {
        // 咬断的电线会先隐藏再播放成功音，首次建表也要能找到它。
        foreach (var source in Object.FindObjectsByType<NetworkBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            var sounds = source switch
            {
                BellInteractable bell => new[] { bell.BellSound, bell.BellCompletedSound },
                Computer pc => new[] { pc.HackingCorrectSound, pc.HackingIncorrectSound, pc.HackingCompletedSound },
                NumpadInteractable key => new[] { key.PressSound },
                ComputerSpecialKeyInteractable key => new[] { key.PressSound },
                PhoneButtonInteractable key => new[] { key.PressSound },
                SafeButtonInteractable key => new[] { key.PressSound },
                PhoneInteractable phone => new[] { phone.SuccessSound, phone.FailSound },
                SafeInteractable safe => new[] { safe.SuccessSound, safe.FailSound },
                NewAlarmInteractable alarm => new[] { alarm.SuccessSound, alarm.FailSound, alarm.CompleteSound },
                CutCableInteractable wire => new[] { wire.SuccessSound, wire.FinalSuccessSound, wire.FailSound },
                BeerTapInteractable tap => new[] { tap.TapOpen },
                SinkOverflow sink => new[] { sink.OpenSound },
                FurnaceDialInteractable dial => new[] { dial.OpenSound },
                _ => null
            };
            if (sounds == null)
                continue;
            foreach (var sound in sounds)
                if (!sound.IsNull)
                    Sources.Add((sound.Guid, source.transform));
        }
    }
}

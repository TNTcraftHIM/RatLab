using System.Collections;
using System.Linq;
using HarmonyLib;
using RatLab.Rooms;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    // 直接拨到亮场和暗场的中段，不等一整轮。
    private static IEnumerator CheckStormLight()
    {
        var root = GameObject.Find(NativeStormCycle.RootName).transform;
        var lamps = root.Find(NativeStormCycle.LightsGroupName).GetComponentsInChildren<Light>();
        root.Find(NativeStormCycle.VolumeObjectName).GetComponent<Volume>().sharedProfile.TryGet(out ColorAdjustments grade);
        IEnumerator Turn(float seconds)
        {
            AccessTools.Field(typeof(NativeStormCycle), "_animTime").SetValue(null, (double)seconds);
            yield return Delay(.3f);
        }
        bool Neutral() => grade.colorFilter.value is { r: > .9f, g: > .9f, b: > .9f } && grade.postExposure.value > 0f;

        yield return Turn(NativeStormCycle.LitDuration / 2f);
        var lit = lamps.ToDictionary(l => l, l => l.intensity);
        Check("the lit phase brightens the picture without a red sheet", Neutral());
        yield return Turn(NativeStormCycle.CycleDuration - NativeStormCycle.DarkDuration / 2f);
        Check("the dark phase brightens the picture without a red sheet", Neutral());
        Check("candles keep burning in the dark while the moon lamps drop", lamps.All(l =>
            l.name.StartsWith("Candle") ? l.intensity > .35f * lit[l] : l.intensity < .25f * lit[l]));
        // 大厅、吧台、厨房、前厅、办公室、储藏室、洗手间前室，各取人会站的一点。
        var rooms = new Vector3[] { new(8f, 0f, 0f), new(5f, 0f, -7f), new(-3f, 0f, -6f), new(-2f, 0f, 4f),
            new(-9.5f, 0f, -2f), new(-2.5f, 0f, -17f), new(9f, 0f, -13f) };
        foreach (var room in rooms)
            Check($"a candle still lights the floor at {room:F0}", lamps.Any(l => l.name.StartsWith("Candle") &&
                Vector3.Distance(l.transform.position, room) < l.range * .75f));
        yield return Turn(1f);
        yield return ReorderBookView("storm");
    }
}

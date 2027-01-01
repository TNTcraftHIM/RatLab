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
    // 直接拨到一次雷的前后，不等一整轮。
    private static IEnumerator CheckStormLight()
    {
        var root = GameObject.Find(NativeStormCycle.RootName).transform;
        var dark = root.Find(NativeStormCycle.DarkGroupName).gameObject;
        var lamps = dark.transform.Find(NativeStormCycle.LightsGroupName).GetComponentsInChildren<Light>(true);
        var candles = dark.transform.Find(NativeStormCycle.CandlesGroupName);
        dark.GetComponentInChildren<Volume>(true).sharedProfile.TryGet(out ColorAdjustments grade);
        double strike = StormClock.Strike(3);
        IEnumerator Turn(double time)
        {
            AccessTools.Field(typeof(NativeStormCycle), "_animTime").SetValue(null, time);
            yield return Delay(.3f);
        }
        // 这张图以外的每盏灯：开没开、什么颜色、多亮。雷光、鼠和厨师身上的灯自己会变，不比。
        string Restaurant() => string.Join("\n", Object.FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.InstanceID)
            .Where(l => !l.transform.IsChildOf(root) && !l.GetComponent<ThunderLight>() && !l.GetComponent<CandleFlicker>() &&
                !l.GetComponentInParent<PlayerController>(true))
            .Select(l => $"{l.name} {l.GetInstanceID()} {l.isActiveAndEnabled} {l.color} {l.intensity:F3} {l.useColorTemperature}"));

        // 平面图是另一台相机从头顶拍的。只比 62 支蜡烛所在的位置，别处的门和散件自己会动。
        Color32[] picture = null;
        var tab = MinimapCamera.instance.GetComponent<Camera>();
        IEnumerator Photograph()
        {
            MinimapCamera.instance.ScheduleMinimapUpdate();
            yield return Delay(.3f);
            var target = tab.targetTexture;
            var saved = RenderTexture.active;
            RenderTexture.active = target;
            var image = new Texture2D(target.width, target.height, TextureFormat.RGBA32, false);
            image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
            RenderTexture.active = saved;
            picture = image.GetPixels32();
            Object.Destroy(image);
        }
        byte Shade(Transform candle)
        {
            var at = tab.WorldToViewportPoint(candle.position);
            return picture[(int)(at.y * tab.pixelHeight) * tab.pixelWidth + (int)(at.x * tab.pixelWidth)].r;
        }

        yield return Turn(strike - 6);
        yield return Photograph();
        var plain = candles.Cast<Transform>().Select(Shade).ToArray();
        Check("the Tab map is the stock one with nothing drawn on it", plain.Distinct().Count() > 1 &&
            tab.transform.parent.GetComponentsInChildren<Transform>(true).All(t => !t.name.StartsWith("RatLab")));
        string before = Restaurant();
        Check("the lit phase shows nothing of ours", !dark.activeInHierarchy &&
            !lamps.Any(l => l.isActiveAndEnabled) && !candles.gameObject.activeInHierarchy);
        yield return Turn(strike + 5);
        var moon = dark.transform.Find(NativeStormCycle.MoonObjectName).GetComponent<Light>();
        Check("the strike turns the moon red and lights 62 candles", dark.activeInHierarchy && candles.childCount == 62 &&
            candles.GetComponentsInChildren<MeshRenderer>().Length >= 62 && lamps.All(l => l.isActiveAndEnabled) &&
            moon.isActiveAndEnabled && moon.color.r > 3 * moon.color.g && moon.color.r > 3 * moon.color.b);
        yield return Photograph();
        int dots = candles.Cast<Transform>().Where((candle, i) => Shade(candle) != plain[i]).Count();
        Check($"no floating candle shows on the Tab map, {dots} seen", dots == 0);
        Check("no red sheet over the picture", grade.colorFilter.value is { r: > .9f, g: > .9f, b: > .9f });
        // 大厅、吧台、厨房、前厅、办公室、储藏室、洗手间前室，各取人会站的一点。
        var rooms = new Vector3[] { new(8f, 0f, 0f), new(5f, 0f, -7f), new(-3f, 0f, -6f), new(-2f, 0f, 4f),
            new(-9.5f, 0f, -2f), new(-2.5f, 0f, -17f), new(9f, 0f, -13f) };
        foreach (var room in rooms)
            Check($"a candle lights the floor at {room:F0}", lamps.Any(l => l.name.StartsWith("Candle") &&
                Vector3.Distance(l.transform.position, room) < l.range * .75f));
        yield return Turn(strike + StormClock.Dark(3) + 1);
        string after = Restaurant();
        if (after != before)
            foreach (var line in after.Split('\n').Except(before.Split('\n')).Take(8))
                Room.Trace("Storm light changed: " + line);
        Check("every stock light comes back exactly as it was", after == before && !dark.activeInHierarchy);
        yield return ReorderBookView("storm");
    }
}

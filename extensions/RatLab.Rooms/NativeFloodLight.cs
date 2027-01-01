using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using Object = UnityEngine.Object;

namespace RatLab.Rooms;

/// <summary>
/// 沉船餐厅的光。夜里在海上：冷青色的月光从船头那排窗照进来，落在水面和湿地板上；水光映到天花板上慢慢晃。
/// 南边的干地还是原版的灯和桌烛，冷暖在水边碰头。
/// </summary>
internal static class NativeFloodLight
{
    internal const string GroupName = "RatLab · Moonlight";
    internal const string VolumeName = "RatLab · Flood moon volume";

    // 月亮在船头外偏东，从北窗斜照进来，正好落在有水的那半边。颜色和强弱都待试玩。
    internal static readonly Quaternion MoonFrom = Quaternion.Euler(24f, 205f, 0f);
    private static readonly Color MoonColor = new(.36f, .86f, 1f), SeaColor = new(.30f, .85f, .95f);
    private const float MoonStrength = 16f, MoonHaze = 1f;
    private const float SeaStrength = .12f, SeaRange = 5f;
    private const float RippleStrength = .55f, RippleRange = 3.2f, RippleSway = .6f, RippleHeight = 3.3f;
    // 北窗和东北窗里侧各一盏，把窗边的墙和窗帘染上一点冷色。
    private static readonly Vector3[] SeaSpots = { new(.5f, 2.1f, 7.7f), new(8f, 2.1f, 7.7f), new(14.8f, 2.1f, 4.9f) };
    // 两块水光贴着水上方的天花板。
    private static readonly Vector2[] RippleSpots = { new(6.2f, 5.6f), new(12.2f, 4.4f) };

    private static readonly List<Transform> Ripples = new();
    private static VolumeProfile _profile;
    private static HDShadowSettings _shadows;
    private static float _time;

    internal static void Build(IReadOnlyList<GameObject> roots, Transform parent)
    {
        var group = new GameObject(GroupName).transform;
        group.SetParent(parent, false);
        NativeMoonlight.Shine(roots, group, "RatLab · Sea moon", MoonFrom, MoonColor, MoonStrength, MoonHaze);
        foreach (var at in SeaSpots)
            Lamp(roots, group, "RatLab · Sea window", at, SeaStrength, SeaRange);
        foreach (var at in RippleSpots)
            Ripples.Add(Lamp(roots, group, "RatLab · Water glimmer", new Vector3(at.x, RippleHeight, at.y), RippleStrength, RippleRange));
        _profile = ScriptableObject.CreateInstance<VolumeProfile>();
        _profile.hideFlags = HideFlags.DontSave;
        _shadows = NativeMoonlight.Shadows(_profile);
        var volume = new GameObject(VolumeName).AddComponent<Volume>();
        volume.transform.SetParent(group, false);
        volume.isGlobal = true;
        volume.priority = 100f;
        volume.sharedProfile = _profile;
        _time = 0f;
        Tick();
    }

    // 只染色，不在水面上留倒影。波纹一弯，倒影就碎成一块块白斑，盖住水底的老鼠。
    private static Transform Lamp(IReadOnlyList<GameObject> roots, Transform group, string name, Vector3 at, float strength, float range)
    {
        var lamp = NativeMoonlight.Lamp(roots, group, name, at, SeaColor, strength, range);
        lamp.GetComponent<HDAdditionalLightData>().affectSpecular = false;
        return lamp.transform;
    }

    // 两块水光慢慢来回，一趟约 12 秒，亮度不变，不会闪。
    internal static void Tick()
    {
        _time += Time.deltaTime;
        for (int i = 0; i < Ripples.Count; i++)
        {
            var at = RippleSpots[i];
            Ripples[i].position = new Vector3(at.x + RippleSway * Mathf.Sin(_time * .52f + i * 2f), RippleHeight, at.y + RippleSway * .6f * Mathf.Cos(_time * .41f + i));
        }
    }

    internal static void Reset()
    {
        Ripples.Clear();
        if (_shadows)
            Object.Destroy(_shadows);
        if (_profile)
            Object.Destroy(_profile);
        _shadows = null;
        _profile = null;
    }
}

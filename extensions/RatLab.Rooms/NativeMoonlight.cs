using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using Object = UnityEngine.Object;

namespace RatLab.Rooms;

/// <summary>窗外照进来的月光。血月烛海、沉船餐厅和盗梦镜厅共用，各用各的颜色和强弱。</summary>
internal static class NativeMoonlight
{
    // 阴影距离要盖住整间餐厅，超出的地方月光会穿过屋顶。
    private const float ShadowDistance = 45f;
    private const int ShadowCascades = 4;

    /// <summary>
    /// 原版场景里有一盏月光，但一直关着，而且几乎从头顶直射，照不进窗。这里另放一盏，压到地平线附近，从窗户斜照进来。
    /// strength 是原版那盏照度的倍数。haze 是光柱和窗玻璃外那层雾有多亮，1 是原样。
    /// </summary>
    internal static void Shine(IReadOnlyList<GameObject> roots, Transform parent, string name, Quaternion from, Color color, float strength,
        float haze = 1f)
    {
        var stock = roots.FirstOrDefault(go => go && go.name == "Directional Moon Light");
        if (!stock)
            throw new InvalidOperationException($"Directional Moon Light not found for {name}.");
        var moon = Object.Instantiate(stock, parent).GetComponent<Light>();
        moon.name = name;
        moon.transform.rotation = from;
        moon.useColorTemperature = false;
        moon.color = color;
        moon.intensity *= strength;
        moon.enabled = true;
        // 原版只在点亮时画一次阴影，人一走动窗影就错位。
        var detail = moon.GetComponent<HDAdditionalLightData>();
        detail.shadowUpdateMode = ShadowUpdateMode.EveryFrame;
        detail.volumetricDimmer = haze;
    }

    internal static HDShadowSettings Shadows(VolumeProfile profile)
    {
        var shadows = profile.Add<HDShadowSettings>(overrides: false);
        shadows.hideFlags = HideFlags.DontSave;
        shadows.maxShadowDistance.Override(ShadowDistance);
        shadows.cascadeShadowSplitCount.Override(ShadowCascades);
        return shadows;
    }

    /// <summary>强度是原版办公室那盏点光的倍数。没有阴影，不照雾。</summary>
    internal static Light Lamp(IReadOnlyList<GameObject> roots, Transform parent, string name, Vector3 at, Color color, float strength, float range)
    {
        var donor = roots.First(go => go && go.name == "OfficePoint").GetComponent<Light>();
        var lamp = Object.Instantiate(donor, at, Quaternion.identity, parent);
        lamp.name = name;
        lamp.type = LightType.Point;
        lamp.useColorTemperature = false;
        lamp.color = color;
        lamp.intensity = donor.intensity * strength;
        lamp.range = range;
        lamp.shadows = LightShadows.None;
        var detail = lamp.GetComponent<HDAdditionalLightData>();
        detail.EnableShadows(false);
        detail.affectsVolumetric = false;
        lamp.enabled = true;
        lamp.gameObject.SetActive(true);
        return lamp;
    }
}

using System;
using TMPro;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>号码印在原便签的纸面上，子物件只负责本地化标题。整张纸随电话搬到台面后的墙上。</summary>
internal static class PhoneClue
{
    private static (Transform Paper, int Site) _pending;

    internal static bool Prepare(PhoneInteractable phone, int site)
    {
        _pending = default;
        if (site is 0 or 8)
            return true;
        if (!phone || site is not (7 or 9 or 10))
            return false;
        // 办公室布告板下也有一张同名纸，号码纸是餐厅场景的根对象。
        var note = GameObject.Find("/postit (1)");
        if (!note || note.scene != phone.gameObject.scene ||
            (note.transform.position - Restaurant.Place(8)).sqrMagnitude > 1f ||
            !note.TryGetComponent<MeshRenderer>(out var paper) || !paper.sharedMaterial ||
            !paper.sharedMaterial.name.StartsWith("postit_mom", StringComparison.Ordinal) ||
            !note.GetComponentInChildren<TextMeshPro>())
            return false;
        _pending = (note.transform, site);
        return true;
    }

    internal static void Move(Action<Transform, Vector3, Quaternion> move)
    {
        var (paper, site) = _pending;
        if (!paper)
            return;
        // 矮柜后墙离台心 29 厘米，厨房和吧台为 60 厘米。后两处避开墙裙上沿和听筒。
        // 纸面正面为局部 +Z，纸顶为 -Y。预留 5 毫米给背面的折角。
        var offset = site == 9 ? new Vector3(0, .32f, -.285f) : new Vector3(0, .43f, -.595f);
        var turn = Restaurant.Rotation(site);
        var facing = turn * Quaternion.Euler(0, 0, 178);
        move(paper, Restaurant.Place(site) + turn * offset, facing * Quaternion.Inverse(paper.rotation));
    }

    // 原件姿态和遮挡剔除由 Restaurant 统一复原。这里仅清掉准备阶段的引用。
    internal static void Restore() => _pending = default;
}

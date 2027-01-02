using System;
using TMPro;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RatLab.Advanced;

/// <summary>原纸和标题随电话搬动。号码跟随局次，换位或撤销换位都不重写。</summary>
internal static class PhoneClue
{
    private static (Transform Paper, int Site) _pending;
    private static (MeshRenderer Paper, Material Printed, Material Blank, GameObject Ink, string Number) _shown;

    internal static bool Prepare(PhoneInteractable phone, int site)
    {
        _pending = default;
        if (site is 0 or 8)
            return true;
        if (site is not (7 or 9 or 10) || !FindPaper(phone, out var paper, out _) ||
            (paper.transform.position - Restaurant.Place(8)).sqrMagnitude > 1f)
            return false;
        _pending = (paper.transform, site);
        return true;
    }

    internal static bool FindPaper(PhoneInteractable phone, out MeshRenderer paper, out TextMeshPro title)
    {
        paper = null;
        title = null;
        // 办公室布告板下也有一张同名纸，号码纸是餐厅场景的根对象。
        var note = GameObject.Find("/postit (1)");
        if (!phone || !note || note.scene != phone.gameObject.scene ||
            !note.TryGetComponent(out paper) || !paper.sharedMaterial)
            return false;
        var heading = note.transform.Find("Text (TMP)");
        return heading && heading.TryGetComponent(out title) &&
            (paper.sharedMaterial.name.StartsWith("postit_mom", StringComparison.Ordinal) ||
                (paper == _shown.Paper && paper.sharedMaterial == _shown.Blank));
    }

    internal static bool ShowNumber(PhoneInteractable phone, string number)
    {
        if (phone && _shown.Paper && _shown.Ink && _shown.Number == number &&
            _shown.Paper.gameObject.scene == phone.gameObject.scene && _shown.Paper.sharedMaterial == _shown.Blank)
            return true;
        ClearNumber();
        try
        {
            if (TryShow(phone, number))
                return true;
        }
        catch (Exception error)
        {
            Debug.LogWarning($"[RatLab] Phone note unavailable: {error}");
        }
        ClearNumber();
        return false;
    }

    private static bool TryShow(PhoneInteractable phone, string number)
    {
        if (number?.Length != 10 || !FindPaper(phone, out var paper, out var title) ||
            !title.isActiveAndEnabled || !FontManager.instance || !FontManager.instance.WorldFontMaterial ||
            !FontManager.instance.GetFont(FontType.World))
            return false;
        foreach (char digit in number)
            if (digit is < '0' or > '9')
                return false;

        // 原号烘在第一个材质槽。借同款空纸的首槽，保留折角和图钉，不改共享材质本身。
        var sample = GameObject.Find("/Prikbord/postit (2)");
        if (!sample || sample.scene != paper.gameObject.scene || !sample.TryGetComponent<MeshRenderer>(out var source) ||
            !source.sharedMaterial || source.sharedMaterial.name != "postitempty")
            return false;
        var ink = new GameObject("RatLab · Phone number", typeof(RectTransform));
        _shown = (paper, paper.sharedMaterial, source.sharedMaterial, ink, number);
        if (!Write(ink, title, number))
            return false;
        paper.sharedMaterial = _shown.Blank;
        return paper.sharedMaterial == _shown.Blank;
    }

    private static bool Write(GameObject ink, TextMeshPro title, string number)
    {
        ink.layer = title.gameObject.layer;
        ink.transform.SetParent(title.transform.parent, false);
        var text = ink.AddComponent<TextMeshPro>();
        ink.SetActive(false);
        // 原版组件在 OnEnable 及切换语言时设置世界字体和对应的深度测试材质。
        ink.AddComponent<FontSetter>().MyFontType = FontType.World;
        var rect = text.rectTransform;
        rect.localScale = title.transform.localScale;
        rect.sizeDelta = title.rectTransform.sizeDelta;
        // 原纸局部 Y 向下，正面最高 Z 为 .0000421。沿标题下沿留白，单行保留前导零。
        rect.localPosition = new Vector3(0, .00059f, .00005f);
        rect.localRotation = Quaternion.Euler(180, 0, 0);
        text.color = title.color;
        text.alignment = TextAlignmentOptions.Center;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.enableAutoSizing = true;
        text.fontSizeMin = title.fontSizeMin;
        text.fontSizeMax = title.fontSizeMax;
        text.richText = false;
        text.text = number;
        ink.SetActive(true);
        text.ForceMeshUpdate();
        if (text.textInfo.characterCount != number.Length || text.textInfo.lineCount != 1 || text.isTextOverflowing)
            return false;
        for (int i = 0; i < number.Length; i++)
        {
            var glyph = text.textInfo.characterInfo[i];
            if (!glyph.isVisible || glyph.character != number[i])
                return false;
        }
        return true;
    }

    internal static void ClearNumber()
    {
        if (_shown.Ink)
        {
            _shown.Ink.SetActive(false);
            _shown.Ink.transform.SetParent(null, false);
            Object.Destroy(_shown.Ink);
        }
        if (_shown.Paper && _shown.Printed && _shown.Paper.sharedMaterial == _shown.Blank)
            _shown.Paper.sharedMaterial = _shown.Printed;
        _shown = default;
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

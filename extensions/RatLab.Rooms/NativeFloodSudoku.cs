using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RatLab.Rooms;

/// <summary>让笼底的数独文字和纸、格线一起进入水面折射用的画面。</summary>
internal static class NativeFloodSudoku
{
    // 随游戏的 HDRP 内部常量 HDRenderQueue.Priority.PreRefraction。水面在普通透明队列 3000。
    private const int PreRefraction = 2750;
    private static readonly Dictionary<Material, Material> Copies = new();
    private static readonly List<(TextMeshPro Label, Material Original)> Digits = new();
    private static TextMeshPro _puzzleNumber;

    internal static void Build(IReadOnlyList<GameObject> roots)
    {
        var cage = roots.Single(root => root && root.name == "RatCage");
        var board = cage.GetComponentInChildren<SudokuObject>(true);
        // 原版把空格的文字停用，填数时再启用。让 TMP 重新挂网格时仍用同一份副本。
        foreach (var cell in board.GetComponentsInChildren<SudokuNumberInteractable>(true))
        {
            var label = cell.NumberText;
            var original = label.fontSharedMaterial;
            var ink = BeforeWater(original);
            Digits.Add((label, original));
            label.fontSharedMaterial = ink;
        }
        _puzzleNumber = board.PuzzleNumberText;
        Tick();
    }

    private static Material BeforeWater(Material original)
    {
        if (!Copies.TryGetValue(original, out var copy))
        {
            copy = new Material(original) { hideFlags = HideFlags.DontSave, renderQueue = PreRefraction };
            Copies.Add(original, copy);
        }
        return copy;
    }

    // 只有题号挂了 FontSetter，它每帧给 TMP 指定原材质。保留这个引用，只替换渲染器上的材质。
    internal static void Tick()
    {
        if (!_puzzleNumber)
            return;
        var original = _puzzleNumber.fontSharedMaterial;
        var ink = BeforeWater(original);
        // 切语言时 FontManager 会在原材质上换字库贴图，材质引用不变。
        if (ink.mainTexture != original.mainTexture)
        {
            ink.CopyPropertiesFromMaterial(original);
            ink.renderQueue = PreRefraction;
        }
        var renderer = _puzzleNumber.renderer;
        if (renderer.sharedMaterial != ink)
            renderer.sharedMaterial = ink;
    }

    internal static void Reset()
    {
        foreach (var (label, original) in Digits)
            if (label && label.fontSharedMaterial == Copies[original])
                label.fontSharedMaterial = original;
        Digits.Clear();
        if (_puzzleNumber && Copies.ContainsValue(_puzzleNumber.renderer.sharedMaterial))
            _puzzleNumber.renderer.sharedMaterial = _puzzleNumber.fontSharedMaterial;
        _puzzleNumber = null;
        foreach (var copy in Copies.Values)
            Object.Destroy(copy);
        Copies.Clear();
    }
}

using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace RatLab.API;

public sealed partial class TextTable
{
    private TMP_FontAsset _preparedFont;

    partial void PrepareFont()
    {
        // 词表可能早于标题页初始化。等原版字体就绪后，每张表对同一字体只补一次。
        var manager = FontManager.instance;
        if (manager is null || ReferenceEquals(manager.ChineseSimplifiedFontAsset, _preparedFont))
            return;
        var font = manager.ChineseSimplifiedFontAsset;
        if (!manager || !font)
            return;
        _preparedFont = font;
        if (font.atlasPopulationMode != AtlasPopulationMode.Dynamic)
            return;

        try
        {
            var needed = new HashSet<char>();
            foreach (var row in _rows.Values)
                foreach (char c in row[_column])
                    if (c > 127 && !char.IsSurrogate(c) && !font.HasCharacter(c))
                        needed.Add(c);
            if (needed.Count == 0)
                return;

            // 原版简中图集可能已满。仅在补入本表用字时允许 TMP 从原字体扩页。
            bool multiAtlas = font.isMultiAtlasTexturesEnabled;
            try
            {
                font.isMultiAtlasTexturesEnabled = true;
                if (!font.TryAddCharacters(string.Concat(needed), out string missing) && !string.IsNullOrEmpty(missing))
                    Debug.LogWarning($"[RatLab] {Name} missing {missing.Length} glyph(s), first U+{(int)missing[0]:X4}.");
            }
            finally
            {
                font.isMultiAtlasTexturesEnabled = multiAtlas;
            }
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            Debug.LogWarning($"[RatLab] Could not prepare {Name} glyphs ({error.GetType().Name}).");
        }
    }
}

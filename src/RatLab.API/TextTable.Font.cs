using System;
using System.Collections.Generic;
using System.Text;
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
            // 数字、键名和控件上的固定文字可能不在模板里。原版简中图集连 7、+、W 也未预置。
            // 只收可打印 ASCII、固定符号和当前列的文字，不扫描格式化后的昵称或其他运行时参数。
            var glyphs = new HashSet<char>("·×–—…•−");
            for (char c = '!'; c <= '~'; c++)
                glyphs.Add(c);
            foreach (var row in _rows.Values)
                foreach (char c in row[_column].Length == 0 ? row[_english] : row[_column])
                    if (c > '~' && !char.IsControl(c) && !char.IsSurrogate(c) && !char.IsWhiteSpace(c))
                        glyphs.Add(c);

            var needed = new StringBuilder();
            foreach (char c in glyphs)
                if (!font.HasCharacter(c))
                    needed.Append(c);
            if (needed.Length == 0)
                return;

            // 原版简中图集可能已满。仅在补入本表用字时允许 TMP 从原字体扩页。
            bool multiAtlas = font.isMultiAtlasTexturesEnabled;
            try
            {
                font.isMultiAtlasTexturesEnabled = true;
                if (!font.TryAddCharacters(needed.ToString(), out string missing) && !string.IsNullOrEmpty(missing))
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

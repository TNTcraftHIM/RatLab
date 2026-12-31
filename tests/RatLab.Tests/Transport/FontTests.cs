using System;
using System.Collections.Generic;
using System.Linq;
using RatLab.API;
using TMPro;
using UnityEngine;
using Xunit;

namespace RatLab.Tests.Transport
{
    [Collection("Network transport")]
    public sealed class FontTests : IDisposable
    {
        private readonly TMP_FontAsset _font = new();
        private readonly TextTable _rooms = new(typeof(FontTests), "rooms");
        private readonly TextTable _hud = new(typeof(FontTests), "hud");

        public FontTests()
        {
            SokLoc.instance = new SokLoc { CurrentLanguage = "Chinese (Simplified)" };
            FontManager.instance = new FontManager { ChineseSimplifiedFontAsset = _font };
        }

        public void Dispose()
        {
            SokLoc.instance = null;
            FontManager.instance = null;
            Debug.Warnings.Clear();
        }

        [Fact]
        public void FullAtlasAddsOnlyMissingTableGlyphsAndLeavesPlayerNamesAlone()
        {
            Assert.Equal("就绪", _hud["meter.ready"]);
            Assert.DoesNotContain('绪', _font.Missing);
            Assert.Equal("绪", Assert.Single(_font.Requests));
            Assert.False(_font.isMultiAtlasTexturesEnabled);

            var medium = new TextTable(typeof(FontTests), "medium");
            // The return prompt and room labels share 绕. Only the first table should request it.
            Assert.Contains("绕", medium["medium.blocked"]);
            Assert.Equal("绕", _font.Requests.Last());

            Assert.StartsWith("龘", _rooms.Format("rooms.bell-complete", "龘"));
            Assert.StartsWith("麤", _rooms.Format("rooms.sink-complete", "麤"));
            Assert.Equal("货拣".Order(), _font.Requests.Last().Order());
            Assert.Equal("龘麤".Order(), _font.Missing.Order());
            Assert.False(_font.isMultiAtlasTexturesEnabled);
            Assert.Empty(Debug.Warnings);
        }

        [Fact]
        public void FirstIntroPreparesNumbersKeysAndFixedControlsWithoutScanningArguments()
        {
            var intro = new TextTable(typeof(FontTests), "intro");
            const string controls = "7+W,×—";
            _font.Missing.Clear();
            _font.Missing.UnionWith(controls + "笼夹龘麤\t\n");
            Assert.Contains("W", intro.Format("job.none", "W", "龘"));
            Assert.Equal((controls + "笼").Order(), Assert.Single(_font.Requests).Order());
            Assert.Equal("夹龘麤\t\n".Order(), _font.Missing.Order());
            Assert.False(_font.isMultiAtlasTexturesEnabled);

            int checks = _font.Checks;
            Assert.Contains("麤", intro.Format("job.none", "W", "麤"));
            Assert.Equal(checks, _font.Checks);
            Assert.Contains("7", _hud.Format("meter.cooldown", 7));
            Assert.Contains("+7%", _hud.Format("hunt.faster", 7));
            Assert.Equal("鼠夹响了", _hud["trap.source"]);
            Assert.Equal(2, _font.Requests.Count);
            Assert.Equal("夹", _font.Requests.Last());
        }

        [Fact]
        public void CommonControlsFollowTheExistingLanguageAndFontLifetime()
        {
            _font.Missing.UnionWith("7+W×");
            SokLoc.instance.CurrentLanguage = "English";
            Assert.Contains("+7%", _hud.Format("hunt.faster", 7));
            Assert.Empty(_font.Requests);
            SokLoc.instance.CurrentLanguage = "Chinese (Traditional)";
            Assert.Contains("+7%", _hud.Format("hunt.faster", 7));
            Assert.Contains("7", Assert.Single(_font.Requests));

            var next = new TMP_FontAsset();
            next.Missing.Clear();
            next.Missing.UnionWith("7+W×");
            FontManager.instance.ChineseSimplifiedFontAsset = next;
            SokLoc.instance.CurrentLanguage = "Chinese (Simplified)";
            Assert.Equal("就绪", _hud["meter.ready"]);
            Assert.Equal("7+W×".Order(), Assert.Single(next.Requests).Order());
            Assert.False(next.isMultiAtlasTexturesEnabled);
        }

        [Fact]
        public void GuestPreparesRoleNamesEvenWhenTheOnlyReferenceIsInsideANote()
        {
            var settings = new TextTable(typeof(FontTests), "settings");
            var roles = new TextTable(typeof(FontTests), "roles");
            var tables = new Dictionary<string, TextTable> { [""] = settings, ["roles"] = roles };
            SokLoc.instance.CurrentLanguage = "English";
            var host = settings.Label("rats.repeat", roles.Label("duty.ranger"), roles.Label("job.chef"), roles.Label("job.none"));
            string tag = host.Tag(settings);
            _font.Missing.Add('侠');
            SokLoc.instance.CurrentLanguage = "Chinese (Traditional)";
            Assert.Null(Caption.Localize(tables, tag, "wrong", true));
            Assert.Contains('侠', _font.Missing);
            string line = Caption.Localize(tables, tag, host.Value, true);
            Assert.Contains("游侠", line);
            Assert.DoesNotContain('侠', _font.Missing);
            int checks = _font.Checks;
            Assert.Equal(line, Caption.Localize(tables, tag, host.Value, true));
            Assert.Equal(checks, _font.Checks);
            Assert.False(_font.isMultiAtlasTexturesEnabled);
        }

        [Fact]
        public void LookupBeforeFontInitializationRetriesAndTracksReplacedAssets()
        {
            FontManager.instance = null;
            Assert.Equal("备货间", _rooms["rooms.store"]);
            FontManager.instance = new FontManager();
            Assert.Equal("分拣间", _rooms["rooms.sorting"]);
            FontManager.instance.ChineseSimplifiedFontAsset = _font;
            Assert.Contains('绕', _rooms["rooms.screen-note"]);
            Assert.Equal("货绕拣".Order(), Assert.Single(_font.Requests).Order());
            Assert.Contains('绪', _font.Missing); // Only the HUD uses this glyph.
            Assert.Equal("就绪", _hud["meter.ready"]);
            Assert.Equal("绪", _font.Requests.Last());

            var replacement = new TMP_FontAsset { isMultiAtlasTexturesEnabled = true };
            FontManager.instance.ChineseSimplifiedFontAsset = replacement;
            Assert.Equal("备货间", _rooms["rooms.store"]);
            Assert.DoesNotContain('货', replacement.Missing);
            Assert.True(replacement.isMultiAtlasTexturesEnabled);
        }

        [Fact]
        public void OnlyChineseColumnsPrepareGlyphsAndRepeatedLookupsSkipTheScan()
        {
            SokLoc.instance = null;
            Assert.Equal("Ready", _hud["meter.ready"]);
            SokLoc.instance = new SokLoc { CurrentLanguage = "English" };
            Assert.Equal("Ready", _hud["meter.ready"]);
            SokLoc.instance.CurrentLanguage = "Japanese";
            Assert.Equal("Ready", _hud["meter.ready"]);
            Assert.Equal(0, _font.Checks);
            Assert.Empty(_font.Requests);

            SokLoc.instance.CurrentLanguage = "Chinese (Traditional)";
            Assert.Equal("就绪", _hud["meter.ready"]);
            Assert.DoesNotContain('绪', _font.Missing);
            int checks = _font.Checks;
            SokLoc.instance.CurrentLanguage = "English";
            Assert.Equal("Ready", _hud["meter.ready"]);
            SokLoc.instance.CurrentLanguage = "Chinese (Simplified)";
            Assert.Equal("就绪", _hud["meter.ready"]);
            Assert.Equal(checks, _font.Checks);
            Assert.Single(_font.Requests);
        }

        [Fact]
        public void StaticFontsAreLeftAlone()
        {
            _font.atlasPopulationMode = AtlasPopulationMode.Static;
            _font.Missing.UnionWith("7+W×");
            Assert.Equal("就绪", _hud["meter.ready"]);
            Assert.Equal(0, _font.Checks);
            Assert.Empty(_font.Requests);
            Assert.False(_font.isMultiAtlasTexturesEnabled);
            Assert.Empty(Debug.Warnings);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void MissingOrThrowingGlyphRestoresAtlasAndWarnsOnce(bool throws)
        {
            _font.ThrowOnAdd = throws;
            _font.Unsupported = '拣';
            Assert.Equal("分拣间", _rooms["rooms.sorting"]);
            Assert.False(_font.isMultiAtlasTexturesEnabled);
            Assert.Equal("分拣间", _rooms["rooms.sorting"]);
            Assert.Contains('拣', _font.Missing);
            Assert.Single(_font.Requests);
            Assert.Contains("rooms", Assert.Single(Debug.Warnings));
        }
    }
}

internal sealed class FontManager : TestObject
{
    public static FontManager instance;
    public TMP_FontAsset ChineseSimplifiedFontAsset;
}

namespace TMPro
{
    internal enum AtlasPopulationMode { Static, Dynamic }

    // Build 27255890 的 NotoSansSC-Medium SDF 是动态单页。假设首页已满，
    // 缺日志中的四字和两个昵称用字。只有临时允许扩页才能补字。
    internal sealed class TMP_FontAsset : TestObject
    {
        public AtlasPopulationMode atlasPopulationMode = AtlasPopulationMode.Dynamic;
        public bool isMultiAtlasTexturesEnabled;
        internal readonly HashSet<char> Missing = new("货绕拣绪龘麤");
        internal readonly List<string> Requests = new();
        internal int Checks;
        internal char Unsupported;
        internal bool ThrowOnAdd;

        public bool HasCharacter(char character, bool searchFallbacks = false, bool tryAddCharacter = false)
        {
            Checks++;
            return !Missing.Contains(character);
        }

        public bool TryAddCharacters(string characters, out string missingCharacters, bool includeFontFeatures = false)
        {
            Requests.Add(characters);
            if (ThrowOnAdd)
                throw new InvalidOperationException();
            if (isMultiAtlasTexturesEnabled && atlasPopulationMode == AtlasPopulationMode.Dynamic)
                foreach (char c in characters)
                    if (c != Unsupported)
                        Missing.Remove(c);
            missingCharacters = string.Concat(characters.Where(Missing.Contains));
            return missingCharacters.Length == 0;
        }
    }
}

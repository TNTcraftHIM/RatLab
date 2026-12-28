using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using BepInEx;
using BepInEx.Bootstrap;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private static Type _sync, _panel;
    private static int _writes;
    private static string _baseline;
    private static string LocalModules => string.Join("|", Chainloader.PluginInfos
        .Where(p => p.Key.StartsWith("ratlab.", StringComparison.Ordinal) && p.Value.Instance)
        .OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => p.Key + "=" + p.Value.Metadata.Version));
    private static string Expected(bool host) => string.Join("|",
        (host || !_missing ? new[] { "advanced", "api", "config", "qol" } : new[] { "api", "config" })
        .Select(name => "ratlab." + name + "=" + ProbeBuild.Version));
    private static void InspectPlugins()
    {
        Require(LocalModules == Expected(Host), "runtime plugins and versions");
        var api = Chainloader.PluginInfos["ratlab.api"].Instance.GetType().Assembly;
        _sync = api.GetType("RatLab.API.LobbySync", true);
        _panel = api.GetType("RatLab.API.Panel", true);
        Require((string)AccessTools.Field(_sync, "Channel").GetRawConstantValue() == "ratlab.lobby.1", "lobby channel");
    }

    private static string Snapshot => (string)AccessTools.Property(_sync, "Snapshot").GetValue(null);
    private static string Local => (string)AccessTools.Property(_sync, "Local").GetValue(null);
    private static bool ReadOnly => (bool)AccessTools.Property(_panel, "ReadOnly").GetValue(null);
    private static IReadOnlyDictionary<ulong, string> Reports =>
        (IReadOnlyDictionary<ulong, string>)AccessTools.Property(_sync, "Reports").GetValue(null);
    private static string Digest(string text)
    {
        using var sha = SHA256.Create();
        return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(text))).Replace("-", "");
    }
    private static string RecordSnapshot(string stage)
    {
        string rules = Snapshot;
        string hash = Digest(rules);
        Put("rules-" + stage + ".txt", rules);
        Log($"snapshot={stage} sha256={hash} bytes={Encoding.UTF8.GetByteCount(rules)}");
        return hash;
    }
    private static bool HasRules(bool cloak)
    {
        if (string.IsNullOrEmpty(Snapshot))
            return false;
        string[] lines = Snapshot.Replace("\r", "").Split('\n');
        return lines.Contains("B\t进阶对抗\t1") && lines.Contains("B\t魔术师\t0") &&
            lines.Contains("B\t强化鼠夹\t0") && lines.Contains("B\t隐行者\t" + (cloak ? "1" : "0")) &&
            lines.Contains("N\t稻草人时长\t13\t1") && lines.Contains("N\t总人数\t12\t1");
    }

    private static T Setting<T>(string plugin, string section, string key)
    {
        if (!Chainloader.PluginInfos["ratlab." + plugin].Instance.Config.TryGetEntry<T>(section, key, out var value))
            throw new InvalidOperationException("setting " + section + "/" + key);
        return value.Value;
    }

    private static string FilesFingerprint()
    {
        var files = Directory.GetFiles(Paths.ConfigPath, "ratlab.*.cfg").OrderBy(path => path, StringComparer.Ordinal);
        return string.Join("|", files.Select(path => Path.GetFileName(path) + ":" +
            File.GetLastWriteTimeUtc(path).Ticks + ":" + Digest(Convert.ToBase64String(File.ReadAllBytes(path)))));
    }
    private static bool ConfigDefaults() => !Host && _missing
        ? !File.Exists(Path.Combine(Paths.ConfigPath, "ratlab.advanced.cfg")) &&
            !File.Exists(Path.Combine(Paths.ConfigPath, "ratlab.qol.cfg"))
        : Setting<bool>("advanced", "Match", "Enabled") == Host &&
            Setting<bool>("advanced", "Match", "Traps") != Host &&
            Setting<bool>("advanced", "Rats", "Magician") != Host &&
            Setting<bool>("advanced", "Chef", "Cloak") != Host &&
            Setting<int>("advanced", "Skills", "Scarecrow") == (Host ? 13 : 6) &&
            Setting<int>("qol", "Room", "Players") == (Host ? 12 : 9);
    private static void GuardConfig()
    {
        Require(ConfigDefaults(), "deliberately different local settings");
        if (Host)
            return;
        _baseline = FilesFingerprint();
        Put("config-before.txt", _baseline);
        foreach (var plugin in Chainloader.PluginInfos.Where(p => p.Key.StartsWith("ratlab.", StringComparison.Ordinal)))
            plugin.Value.Instance.Config.SettingChanged += (_, _) => _writes++;
    }
    private static void VerifyConfig()
    {
        if (Host)
        {
            Require(ConfigDefaults(), "host changes reverted");
            return;
        }
        string after = FilesFingerprint();
        Put("config-after.txt", after);
        Log($"guest writes={_writes} baseline={Digest(_baseline)} final={Digest(after)}");
        Require(ConfigDefaults() && _writes == 0 && _baseline == after, "guest config unchanged writes=0");
    }

    private static bool Wall()
    {
        var nest = Object.FindAnyObjectByType<TestModeEnabler>();
        if (!nest || !nest.TestModePostit)
            return false;
        var note = nest.TestModePostit.transform.parent.Find("RatLab · 模组设置");
        if (!note || !note.gameObject.activeInHierarchy)
            return false;
        var mesh = note.GetComponent<MeshRenderer>();
        return mesh && mesh.enabled && !note.GetComponentInChildren<Collider>(true) && note.GetComponentsInChildren<TextMeshPro>()
            .Any(label => label.isActiveAndEnabled && label.color.a > .01f && label.text == (Host ? "模组设置" : "Mod settings"));
    }
    private static Transform Body => Canvas && Canvas.CurrentScreen ?
        Canvas.CurrentScreen.transform.Find("RatLab/Options") : null;
    private static IEnumerable<Transform> Rows => Body ? Body.Cast<Transform>().Where(t => t.gameObject.activeInHierarchy) :
        Enumerable.Empty<Transform>();
    private static bool Visible(TextMeshProUGUI label) => label && label.isActiveAndEnabled && label.gameObject.activeInHierarchy &&
        label.transform.lossyScale.sqrMagnitude > .0001f && label.color.a > .01f && !string.IsNullOrWhiteSpace(label.text);
    private static string[] Texts(Transform t) => t.GetComponentsInChildren<TextMeshProUGUI>().Where(Visible).Select(l => l.text).ToArray();
    private static Transform FindRow(string type, string caption) => Rows.FirstOrDefault(r => r.name == type && Texts(r).Contains(caption));
    private static bool Value(string title, string amount, bool numeric = false)
    {
        var row = FindRow(Host ? numeric ? "Step" : "Toggle" : "Value", title);
        if (!row || !Texts(row).Contains(amount))
            return false;
        return row.GetComponentsInChildren<CustomButton>().Length == (Host ? numeric ? 2 : 1 : 0);
    }
    private static string ToggleText(bool on) => Host ? on ? "开启" : "关闭" : on ? "On" : "Off";
    private static void Dump(string stage)
    {
        string text = string.Join(" | ", Rows.Select(r => r.name + "=" + string.Join("/", Texts(r))));
        Log($"view={stage} active=[{text.Replace('\r', ' ').Replace('\n', ' ')}]");
    }
    private static void NavigationOnly(bool values)
    {
        if (Host)
            return;
        var buttons = Body.GetComponentsInChildren<CustomButton>();
        bool valid = ReadOnly && !Rows.Any(row => row.name is "Toggle" or "Step") &&
            (!values || Rows.Any(row => row.name == "Value")) &&
            Rows.Where(row => row.name == "Value").All(row => Texts(row).Length == 2 && row.GetComponentsInChildren<CustomButton>().Length == 0) &&
            buttons.Length > 0 && buttons.All(b => b.transform.parent.name == "Button" &&
                !Texts(b.transform).Any(t => t == "恢复本页默认" || t == "Reset this page" || t == "+" || t == "-"));
        if (!valid)
            throw new InvalidOperationException("guest has editable controls");
    }
    private static void Click(Transform row)
    {
        if (!row)
            throw new InvalidOperationException("missing active row");
        var button = row.GetComponentsInChildren<CustomButton>().Single();
        if (!button.ButtonEnabled || !button.isActiveAndEnabled || !button.interactable || Busy)
            throw new InvalidOperationException("disabled button " + string.Join("/", Texts(row)));
        var evt = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };
        button.OnPointerEnter(evt);
        button.OnPointerDown(evt);
        button.OnPointerUp(evt);
        button.OnPointerExit(evt);
    }
    private static string Status => Host ? "模组状态" : "Mod status";
    private static bool Home() => FindRow("Button", Status) && Value("进阶对抗", ToggleText(true)) && Value("总人数", "12", true);
    private static Func<bool> Open(string page, Func<bool> visible)
    {
        Click(FindRow("Button", page));
        return Until("navigation " + page, visible);
    }
    private static Func<bool> Back()
    {
        var back = Rows.FirstOrDefault(r => r.name == "Button" && Texts(r).Any(t =>
            t.StartsWith("返回", StringComparison.Ordinal) || t.StartsWith("Back", StringComparison.OrdinalIgnoreCase)));
        Click(back);
        return Until("back to lobby panel", Home);
    }
    private static bool HasRoster()
    {
        var labels = Rows.SelectMany(Texts).ToList();
        string match = Host ? "一致" : "Match";
        string peer = !_missing ? match : Host ? "缺少" : "Missing";
        bool Member(string name, string status) => labels.Any(s => s.Contains(name) && s.Contains(status));
        string self = Host ? "你" : "You";
        // Returning from module details repaints the body one frame before the back button.
        return FindRow("Button", Host ? "返回房间规则" : "Back to room rules") &&
            Member("host", match) && Member("one", peer) && Member(Role, self) &&
            labels.Count(s => s.Contains(ProbeBuild.Version)) >= 2 &&
            (!_missing || labels.Any(s => s.Contains("one") && s.Contains("advanced", StringComparison.OrdinalIgnoreCase)));
    }

    private static bool Details(bool host)
    {
        int page = host ? 1 : 2;
        string name = host ? "host" : "one";
        string title = Host ? $"第 {page}/2 人 · {name}" : $"Player {page}/2 · {name}";
        var notes = Rows.Where(r => r.name == "Note").SelectMany(Texts).ToArray();
        if (!FindRow("Title", title))
            return false;
        foreach (string module in new[] { "api", "config", "advanced", "qol" })
        {
            bool absent = _missing && !host && (module == "advanced" || module == "qol");
            string value = absent ? Host ? "缺少" : "Missing" : ProbeBuild.Version;
            if (!notes.Any(line => line.StartsWith(module + " ", StringComparison.Ordinal) && line.Substring(module.Length).Trim() == value))
                return false;
        }
        return true;
    }

    private static IEnumerable<Func<bool>> ExerciseView()
    {
        yield return Until("home data", Home);
        if (!Host)
            Require(GuestMenuIsolated(), "original pause controls hidden");
        var tab = Body.parent.Find("Control/Label").GetComponent<TextMeshProUGUI>();
        Require(Visible(tab) && (Host || tab.text.Contains("read-only")), "tab identifies access");
        Require(Home(), "home enabled");
        NavigationOnly(true);
        Dump("home");
        Picture("home");
        yield return Open(Status, HasRoster);
        NavigationOnly(false);
        Dump("roster");
        Log($"roster host=match one={(_missing ? "missing" : "match")} names=host,one version={ProbeBuild.Version}");
        Picture("roster");
        yield return Open(Host ? "模块详情" : "Module details", () => Details(true));
        NavigationOnly(false);
        Dump("modules-host");
        Require(Details(true), "host module details");
        yield return Open(Host ? "下一页" : "Next", () => Details(false));
        NavigationOnly(false);
        Dump("modules-one");
        Require(Details(false), "guest module details");
        Picture("modules");
        yield return Open(Host ? "上一页" : "Previous", () => Details(true));
        yield return Open(Host ? "返回模组状态" : "Back to mod status", HasRoster);
        yield return Back();
        yield return Open("老鼠职业", () => Value("魔术师", ToggleText(false)));
        NavigationOnly(true);
        Require(Value("魔术师", ToggleText(false)), "rats magician off");
        yield return Back();
        yield return Open("地图与任务", () => Value("强化鼠夹", ToggleText(false)));
        NavigationOnly(true);
        Require(Value("强化鼠夹", ToggleText(false)), "map traps off");
        yield return Back();
        yield return Open("厨师参数", () => Value("稻草人时长", "13", true));
        NavigationOnly(true);
        Require(Value("稻草人时长", "13", true), "chef skills scarecrow 13");
        Dump("chef-skills");
        yield return Back();
        yield return Open("厨师流派", () => Value("隐行者", ToggleText(false)));
        NavigationOnly(true);
        Require(Value("隐行者", ToggleText(false)), "chef cloak off");
        Dump("chef");
        Picture("chef");
        foreach (bool on in new[] { true, false })
        {
            string edge = on ? "on" : "restored";
            yield return Delay(.75f);
            yield return Gate("arm-" + edge);
            if (Host)
            {
                var button = FindRow("Toggle", "隐行者");
                long tick = Stopwatch.GetTimestamp();
                Click(button);
                Put("tick-" + edge, tick.ToString(CultureInfo.InvariantCulture));
            }
            yield return Until("refresh " + edge, () => Value("隐行者", ToggleText(on)) && HasRules(on), 5);
            if (!Host)
            {
                long received = Stopwatch.GetTimestamp();
                yield return Until("timestamp " + edge, () => Has("host-tick-" + edge));
                long changed = long.Parse(PeerData("tick-" + edge), CultureInfo.InvariantCulture);
                double ms = (received - changed) * 1000d / Stopwatch.Frequency;
                Log($"sync={edge} elapsedMs={(long)Math.Ceiling(ms)}");
                Require(ms >= 0 && ms <= 500, "live refresh within 500ms " + edge);
                NavigationOnly(true);
            }
            else
                Require(Setting<bool>("advanced", "Chef", "Cloak") == on, "local click reached real config " + edge);
            Require(Value("隐行者", ToggleText(on)), "chef cloak " + edge);
            yield return Gate("sync-" + edge, RecordSnapshot(edge));
            Require(PeerData("sync-" + edge) == Digest(Snapshot), "snapshot agreed " + edge);
        }
        if (!Host)
            Require(ReadOnly && _writes == 0 && ConfigDefaults(), "guest controls navigation only");
        yield return Back();
    }

    private static void Picture(string stage)
    {
        if (!_pictures)
            return;
        // Off-screen HDRP request, like the practice-room probe. Restore camera and canvas in the same frame.
        var cam = GameCamera.instance.Cam;
        var ui = Canvas.MyCanvas;
        var mode = ui.renderMode;
        var previous = ui.worldCamera;
        float distance = ui.planeDistance;
        int layers = cam.cullingMask;
        var active = RenderTexture.active;
        var target = RenderTexture.GetTemporary(1024, 576, 24);
        var texture = new Texture2D(1024, 576, TextureFormat.RGBA32, false);
        try
        {
            ui.renderMode = RenderMode.ScreenSpaceCamera;
            ui.worldCamera = cam;
            ui.planeDistance = Mathf.Max(cam.fieldOfView < 65f ? .34f : .06f, cam.nearClipPlane + .04f);
            cam.cullingMask |= 1 << 5;
            UnityEngine.Canvas.ForceUpdateCanvases();
            RenderPipeline.SubmitRenderRequest(cam, new RenderPipeline.StandardRequest { destination = target });
            RenderTexture.active = target;
            texture.ReadPixels(new Rect(0, 0, texture.width, texture.height), 0, 0);
            byte[] jpeg = texture.EncodeToJPG(86);
            File.WriteAllBytes(Marker(Role + "-" + stage + ".jpg"), jpeg);
            Log($"preview={stage} bytes={jpeg.Length}");
        }
        finally
        {
            cam.cullingMask = layers;
            ui.renderMode = mode;
            ui.worldCamera = previous;
            ui.planeDistance = distance;
            RenderTexture.active = active;
            RenderTexture.ReleaseTemporary(target);
            Object.Destroy(texture);
            UnityEngine.Canvas.ForceUpdateCanvases();
        }
    }
}

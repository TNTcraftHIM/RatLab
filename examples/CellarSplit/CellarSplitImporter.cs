using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using BepInEx;
using BepInEx.Configuration;
using RatLab.API;
using RatLab.MapLoader;
using UnityEngine;

namespace Example;

/// <summary>
/// 演示外部作者如何通过 RatLab.MapLoader 公开接口手动导入房主自制图，并订阅对局快照。
/// 启动与启用阶段绝不自动写入或覆盖现有 Practice.room，仅在房主于 F8 面板明确点击时执行。
/// </summary>
[BepInPlugin(Id, "Cellar Split Map Sample", "1.0.0")]
[BepInDependency(Panel.Id, Panel.Version)]
[BepInDependency(Map.Id, Map.Version)]
public sealed class CellarSplitImporter : BaseUnityPlugin
{
    public const string Id = "example.cellarsplit";
    private const string ResourceName = "CellarSplit.Practice.room";
    private const string SampleName = "CellarSplit";

    private IDisposable _page;
    private ConfigEntry<bool> _overwrite;
    private ConfigEntry<string> _sourceFile;
    private string _lastImportNote = "未执行导入；仅在房主点击按钮后写入 Practice.room。";
    private string _lastSnapshotNote = "等待房主普通对抗快照。";
    private int _observedRound;

    private void Awake()
    {
        Config.BindOptions(config =>
        {
            _overwrite = config.Bind("Import", "AllowOverwrite", false,
                "允许覆盖已有的 BepInEx/config/RatLab/Layouts/Practice.room（默认关闭以防误覆写）");
            _sourceFile = config.Bind("Import", "SourceRoomFile", string.Empty,
                "可选：用户手动指定的本地 .room 文件路径，用于演示 RoomFile.TryImportHostMap");
        });

        Map.Changed += ObserveMap;
        if (Map.Current != null)
            ObserveMap(Map.Current);
    }

    private void OnEnable()
    {
        _page?.Dispose();
        _page = Panel.RegisterOptions(Id, "地窖双廊示例", DrawPage);
    }

    private void OnDisable()
    {
        _page?.Dispose();
        _page = null;
    }

    private void OnDestroy()
    {
        Map.Changed -= ObserveMap;
        _page?.Dispose();
        _page = null;
    }

    private void DrawPage(Panel panel)
    {
        bool overwrite = panel.Toggle("允许覆盖已有 Practice.room", _overwrite.Value);
        if (overwrite != _overwrite.Value)
            _overwrite.Value = overwrite;

        if (panel.Hosting)
        {
            if (panel.Button("导入内嵌样例（地窖双廊）"))
                ImportEmbeddedSample();
            if (panel.Button("导入已选 .room 文件"))
                ImportSelectedFile();
        }
        else
        {
            panel.Note("仅房主在大厅按 F8 后可手动点击导入；装上示例不会自动改动旧图。");
        }

        // 说明文本会同步到客机只读面板，不放任何本机文件路径。
        panel.Note(_lastImportNote);
        panel.Note(_lastSnapshotNote);
    }

    private void ImportEmbeddedSample()
    {
        byte[] bytes = ReadEmbeddedSample();
        if (bytes == null)
        {
            _lastImportNote = "导入失败 · 缺少内嵌样例资源";
            Debug.LogError($"[CellarSplit] Missing embedded resource: {ResourceName}");
            return;
        }

        if (RoomFile.TryImportHostMapBytes(bytes, SampleName, Paths.ConfigPath,
                out RoomImportResult result, out RoomImportError error, _overwrite.Value))
        {
            RecordImportSuccess("内嵌样例", result);
            return;
        }

        RecordImportFailure("内嵌样例", error);
    }

    private void ImportSelectedFile()
    {
        string sourcePath = (_sourceFile.Value ?? string.Empty).Trim();
        if (sourcePath.Length == 0)
        {
            _lastImportNote = "未选择文件 · 请先在 example.cellarsplit.cfg 填写 [Import] SourceRoomFile";
            Debug.LogWarning("[CellarSplit] SourceRoomFile is empty; set a user-chosen .room file before importing.");
            return;
        }

        if (RoomFile.TryImportHostMap(sourcePath, Paths.ConfigPath,
                out RoomImportResult result, out RoomImportError error, _overwrite.Value))
        {
            RecordImportSuccess("自选文件", result);
            return;
        }

        RecordImportFailure("自选文件", error);
    }

    private void RecordImportSuccess(string sourceLabel, RoomImportResult result)
    {
        string shaPrefix = ShortHash(result.Layout.Sha256);
        int nestToValve = result.NestToValveRoute.Count;
        int valveToBell = result.ValveToBellRoute.Count;
        _lastImportNote = $"{sourceLabel}导入成功 · SHA {shaPrefix} · 窝→槽 {nestToValve} 格 · 槽→铃 {valveToBell} 格";
        Debug.Log($"[CellarSplit] Imported ({sourceLabel}) dest=RatLab/Layouts/Practice.room " +
            $"sha256={shaPrefix} nestToValve={nestToValve} valveToBell={valveToBell}");
    }

    private void RecordImportFailure(string sourceLabel, RoomImportError error)
    {
        string lineNote = error.Line > 0 ? $" 第 {error.Line} 行" : string.Empty;
        string fieldLog = string.IsNullOrEmpty(error.Field) ? "none" : error.Field;
        _lastImportNote = $"{sourceLabel}未导入 · {error.Code}{lineNote} · {error.Message}";
        Debug.LogWarning($"[CellarSplit] Import rejected ({sourceLabel}) code={error.Code} " +
            $"line={error.Line} field={fieldLog} message={error.Message}");
    }

    private static byte[] ReadEmbeddedSample()
    {
        using Stream stream = typeof(CellarSplitImporter).Assembly.GetManifestResourceStream(ResourceName);
        if (stream == null)
            return null;
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }

    private static string ShortHash(string sha256)
    {
        if (string.IsNullOrEmpty(sha256))
            return "none";
        return sha256.Length <= 8 ? sha256 : sha256.Substring(0, 8);
    }

    private void ObserveMap(MapSnapshot map)
    {
        if (map == null)
        {
            if (_observedRound != 0)
                Debug.Log($"[CellarSplit] Snapshot cleared round={_observedRound}");
            _observedRound = 0;
            _lastSnapshotNote = "当前无有效对局快照。";
            return;
        }

        _observedRound = map.RoundId;
        string goals = FormatGoals(map.Goals);
        string firstLandmark = map.Landmarks.Count > 0 ? FormatLandmark(map.Landmarks[0]) : "none";
        string firstInteractable = map.Interactables.Count > 0 ? FormatInteractable(map.Interactables[0]) : "none";
        _lastSnapshotNote = $"对局 #{map.RoundId} · 目标 {map.Goals.Count} · 地标 {map.Landmarks.Count} · 交互 {map.Interactables.Count}";
        Debug.Log($"[CellarSplit] Snapshot round={map.RoundId} scene={map.SceneName} level={map.Level} " +
            $"cage={map.CageLocation} goals={map.Goals.Count} [{goals}] landmarks={map.Landmarks.Count} " +
            $"firstLandmark={firstLandmark} interactables={map.Interactables.Count} firstInteractable={firstInteractable}");
    }

    private static string FormatGoals(IReadOnlyList<GoalSnapshot> goals)
    {
        if (goals.Count == 0)
            return "none";
        string[] entries = new string[goals.Count];
        for (int i = 0; i < goals.Count; i++)
        {
            GoalSnapshot goal = goals[i];
            entries[i] = $"{goal.Goal}@{goal.Location}";
        }
        return string.Join(", ", entries);
    }

    private static string FormatLandmark(LandmarkSnapshot landmark) =>
        string.Format(CultureInfo.InvariantCulture, "{0}@{1}#{2}({3:F1},{4:F1})",
            landmark.Type, landmark.Location, landmark.Id, landmark.Position.x, landmark.Position.z);

    private static string FormatInteractable(InteractableSnapshot interactable) =>
        string.Format(CultureInfo.InvariantCulture, "{0}#{1}({2:F1},{3:F1})",
            interactable.Type, interactable.Id, interactable.Position.x, interactable.Position.z);
}

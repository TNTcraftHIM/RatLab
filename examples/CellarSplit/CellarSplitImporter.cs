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
/// 演示外部作者如何通过 RatLab.MapLoader 公开接口手动导入房主自制图、订阅对局快照，并使用双语 TextTable。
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

    private static readonly TextTable Copy = new(typeof(CellarSplitImporter), "cellarsplit");

    private enum ImportState
    {
        Idle = 0,
        MissingResource = 1,
        NoFile = 2,
        Imported = 3,
        Failed = 4
    }

    private enum SnapshotState
    {
        Waiting = 0,
        Cleared = 1,
        Active = 2
    }

    private IDisposable _page;
    private ConfigEntry<bool> _overwrite;
    private ConfigEntry<string> _sourceFile;
    private ImportState _importState;
    private bool _lastImportFromFile;
    private string _lastShaPrefix = string.Empty;
    private int _lastNestToValveCells;
    private int _lastValveToBellCells;
    private RoomImportErrorCode _lastErrorCode;
    private int _lastErrorLine;
    private SnapshotState _snapshotState;
    private int _observedRound;
    private int _observedGoals;
    private int _observedLandmarks;
    private int _observedInteractables;

    private void Awake()
    {
        Config.BindOptions(config =>
        {
            _overwrite = config.Bind("Import", "AllowOverwrite", false, Copy["config.overwrite"]);
            _sourceFile = config.Bind("Import", "SourceRoomFile", string.Empty, Copy["config.source-file"]);
        });

        Map.Changed += ObserveMap;
        if (Map.Current != null)
            ObserveMap(Map.Current);
    }

    private void OnEnable()
    {
        _page?.Dispose();
        _page = Panel.RegisterOptions(Id, Copy, "menu.title", DrawOptions, versusOnly: false);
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

    private void DrawOptions(Panel panel)
    {
        bool overwrite = panel.Toggle(Copy.Label("option.overwrite"), _overwrite.Value);
        if (overwrite != _overwrite.Value)
            _overwrite.Value = overwrite;

        if (panel.Hosting)
        {
            if (panel.Button(Copy["button.import-embedded"]))
                ImportEmbeddedSample();
            if (panel.Button(Copy["button.import-file"]))
                ImportSelectedFile();
        }
        else
        {
            panel.Note(Copy.Label("note.host-only"));
        }

        // 说明文本会同步到客机只读面板，不放本机路径或原始错误详情。
        DrawImportNote(panel);
        DrawSnapshotNote(panel);
    }

    private void DrawImportNote(Panel panel)
    {
        switch (_importState)
        {
            case ImportState.Idle:
                panel.Note(Copy.Label("status.idle"));
                break;
            case ImportState.MissingResource:
                panel.Note(Copy.Label("status.missing-resource"));
                break;
            case ImportState.NoFile:
                panel.Note(Copy.Label("status.no-file"));
                break;
            case ImportState.Imported:
                string importedSource = _lastImportFromFile ? Copy["source.file"] : Copy["source.embedded"];
                panel.Note(Copy.Format(
                    "status.imported",
                    importedSource,
                    _lastShaPrefix,
                    _lastNestToValveCells,
                    _lastValveToBellCells));
                break;
            case ImportState.Failed:
                Caption failedSource = Copy.Label(_lastImportFromFile ? "source.file" : "source.embedded");
                Caption failedReason = Copy.Label(ErrorReasonKey(_lastErrorCode));
                panel.Note(_lastErrorLine > 0
                    ? Copy.Label("status.import-failed-line", failedSource, failedReason, _lastErrorLine)
                    : Copy.Label("status.import-failed", failedSource, failedReason));
                break;
        }
    }

    private void DrawSnapshotNote(Panel panel)
    {
        switch (_snapshotState)
        {
            case SnapshotState.Waiting:
                panel.Note(Copy.Label("snapshot.waiting"));
                break;
            case SnapshotState.Cleared:
                panel.Note(Copy.Label("snapshot.none"));
                break;
            case SnapshotState.Active:
                panel.Note(Copy.Format(
                    "snapshot.active",
                    _observedRound,
                    _observedGoals,
                    _observedLandmarks,
                    _observedInteractables));
                break;
        }
    }

    private void ImportEmbeddedSample()
    {
        byte[] bytes = ReadEmbeddedSample();
        if (bytes == null)
        {
            _importState = ImportState.MissingResource;
            Debug.LogError($"[CellarSplit] Missing embedded resource: {ResourceName}");
            return;
        }

        if (RoomFile.TryImportHostMapBytes(bytes, SampleName, Paths.ConfigPath,
                out RoomImportResult result, out RoomImportError error, overwrite: _overwrite.Value))
        {
            RecordImportSuccess(fromFile: false, result);
            return;
        }

        RecordImportFailure(fromFile: false, error);
    }

    private void ImportSelectedFile()
    {
        string sourcePath = (_sourceFile.Value ?? string.Empty).Trim();
        if (sourcePath.Length == 0)
        {
            _importState = ImportState.NoFile;
            Debug.LogWarning("[CellarSplit] SourceRoomFile is empty; set a user-chosen .room file before importing.");
            return;
        }

        if (RoomFile.TryImportHostMap(sourcePath, Paths.ConfigPath,
                out RoomImportResult result, out RoomImportError error, overwrite: _overwrite.Value))
        {
            RecordImportSuccess(fromFile: true, result);
            return;
        }

        RecordImportFailure(fromFile: true, error);
    }

    private void RecordImportSuccess(bool fromFile, RoomImportResult result)
    {
        string shaPrefix = ShortHash(result.Layout.Sha256);
        int nestToValve = result.Layout.FindShortestRoute(RoomLayout.NestCell, result.Layout.ValveCell).Count;
        int valveToBell = result.Layout.FindShortestRoute(result.Layout.ValveCell, result.Layout.BellCell).Count;

        _importState = ImportState.Imported;
        _lastImportFromFile = fromFile;
        _lastShaPrefix = shaPrefix;
        _lastNestToValveCells = nestToValve;
        _lastValveToBellCells = valveToBell;

        string sourceTag = fromFile ? "file" : "embedded";
        Debug.Log($"[CellarSplit] Imported source={sourceTag} dest=RatLab/Layouts/Practice.room " +
            $"sha256={shaPrefix} overwrote={result.OverwroteExisting} " +
            $"nestToValve={nestToValve} valveToBell={valveToBell}");
    }

    private void RecordImportFailure(bool fromFile, RoomImportError error)
    {
        _importState = ImportState.Failed;
        _lastImportFromFile = fromFile;
        _lastErrorCode = error.Code;
        _lastErrorLine = error.Line;

        string sourceTag = fromFile ? "file" : "embedded";
        string fieldLog = string.IsNullOrEmpty(error.Field) ? "none" : error.Field;
        Debug.LogWarning($"[CellarSplit] Import rejected source={sourceTag} code={error.Code} " +
            $"line={error.Line} field={fieldLog} message={error.Message}");
    }

    private static string ErrorReasonKey(RoomImportErrorCode code) => code switch
    {
        RoomImportErrorCode.DestinationExists => "error.destination-exists",
        RoomImportErrorCode.SourceNotFound => "error.source-not-found",
        RoomImportErrorCode.InvalidName => "error.invalid-name",
        RoomImportErrorCode.ReparsePointRejected => "error.reparse-point",
        RoomImportErrorCode.IoError => "error.io",
        RoomImportErrorCode.EmptyFile => "error.empty-file",
        RoomImportErrorCode.FileTooLarge => "error.file-too-large",
        RoomImportErrorCode.InvalidUtf8 => "error.invalid-utf8",
        RoomImportErrorCode.InvalidHeader => "error.invalid-header",
        RoomImportErrorCode.InvalidDestination => "error.invalid-destination",
        _ => "error.invalid-layout"
    };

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
            _observedGoals = 0;
            _observedLandmarks = 0;
            _observedInteractables = 0;
            _snapshotState = SnapshotState.Cleared;
            return;
        }

        _observedRound = map.RoundId;
        _observedGoals = map.Goals.Count;
        _observedLandmarks = map.Landmarks.Count;
        _observedInteractables = map.Interactables.Count;
        _snapshotState = SnapshotState.Active;

        string goals = FormatGoals(map.Goals);
        string firstLandmark = map.Landmarks.Count > 0 ? FormatLandmark(map.Landmarks[0]) : "none";
        string firstInteractable = map.Interactables.Count > 0 ? FormatInteractable(map.Interactables[0]) : "none";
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

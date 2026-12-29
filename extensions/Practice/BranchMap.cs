using RatLab.Advanced;
using RatLab.API;
using RatLab.Rooms;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RatLab.Practice;

/// <summary>北向固定。底图随方案、语言与字体更新，箭头只读本机正在操控的身体。</summary>
internal static class BranchMap
{
    private const float Pitch = 58, Scale = Pitch / RoomPlan.Step;
    private const float Width = RoomPlan.Width * Pitch, Height = RoomPlan.Height * Pitch;
    private static readonly Color32 Ink = new(40, 33, 40, 255), Door = new(255, 197, 64, 255),
        Hole = new(58, 234, 241, 255), Done = new(132, 239, 171, 255);
    private static RectTransform _root, _arrow, _hiddenTodo;
    private static readonly RectTransform[] Symbols = new RectTransform[RoomPlan.Count];
    private static TextMeshProUGUI _title, _rings, _level;
    private static RoomPlan _plan;
    private static string _language;
    private static int _cell, _lastRings, _lastLevel, _needed;
    private static bool _chef, _running, _expanded;

    public static void Clear()
    {
        if (_root)
        {
            HudArt.Visible(_root, false);
            Object.Destroy(_root.gameObject);
        }
        if (_hiddenTodo)
            HudArt.Visible(_hiddenTodo, true);
        _root = _arrow = _hiddenTodo = null;
        System.Array.Clear(Symbols, 0, Symbols.Length);
        _title = _rings = _level = null;
        _plan = null;
    }

    public static void Draw(bool visible, bool expanded = false)
    {
        if (!visible && !expanded)
        {
            HudArt.Visible(_root, false);
            return;
        }
        var plan = BranchLab.Plan;
        var canvas = GameCanvas.instance;
        var game = GameManager.instance;
        if (plan == null || !game || !canvas || canvas.CurrentScreen is not GameScreen screen ||
            canvas.ShowLoadingScreen || !GameCamera.instance || GameCamera.instance.InFreeModeOrEndOfGame)
        {
            HudArt.Visible(_root, false);
            return;
        }
        var actor = game.GetControlledPlayerController();
        if (!actor || !actor.IsSpawned || !actor.IsControlled || !actor.CharacterController ||
            actor is not (RatController or ChefController))
        {
            HudArt.Visible(_root, false);
            return;
        }
        Vector3 position = actor.CharacterController.transform.position;
        Vector2 point = Project(position.x, position.z);
        int col = Mathf.FloorToInt((point.x + Width / 2) / Pitch);
        int row = Mathf.FloorToInt((Height / 2 - point.y) / Pitch);
        if (col < 0 || row < 0 || col >= RoomPlan.Width || row >= RoomPlan.Height)
        {
            HudArt.Visible(_root, false);
            return;
        }

        bool build = !_root || _plan != plan || _root.parent != screen.transform ||
            _language != TextTable.Language || _title.font != FontManager.instance.GetFont(FontType.Regular);
        if (build)
            Build(screen, plan);
        // 原版任务书收起时仍有弹簧动画。只隐藏这个界面，保留任务和动画，退出分店时恢复。
        if (screen.TodoList && screen.TodoList.gameObject.activeSelf)
        {
            _hiddenTodo = screen.TodoList;
            HudArt.Visible(_hiddenTodo, false);
        }
        if (build || expanded != _expanded)
        {
            _expanded = expanded;
            _root.anchorMin = _root.anchorMax = _root.pivot = expanded ? HudArt.Mid : Vector2.one;
            if (expanded)
                _root.anchoredPosition = Vector2.zero;
            float zoom = 1.1f;
            if (expanded)
            {
                var area = ((RectTransform)screen.transform).rect;
                zoom = Mathf.Min(2.8f, Mathf.Min(.8f * area.width / _root.sizeDelta.x, .76f * area.height / _root.sizeDelta.y));
            }
            _root.localScale = Vector3.one * zoom;
        }
        if (!expanded)
        {
            // 原生送笼消息从右上角叠放。只把小地图下移，任务书大图仍保持居中。
            int messages = screen.GameMessageParent ? Mathf.Min(screen.GameMessageParent.childCount, 4) : 0;
            _root.anchoredPosition = new Vector2(-24, -24 - 62 * messages);
        }
        HudArt.Visible(_root, true);
        int cell = row * RoomPlan.Width + col;
        bool chef = actor is ChefController;
        if (cell != _cell || chef != _chef)
        {
            if (_cell >= 0)
                HudArt.Visible(Symbols[_cell], true);
            _cell = cell;
            _chef = chef;
            string here = cell == RoomPlan.Nest ? "map.nest" : cell == RoomPlan.Cage ? "map.cage" :
                cell == plan.Bell ? "map.bell" : cell == plan.Valve ? "map.sink" : chef ? "map.chef" : "map.rat";
            HudArt.Set(_title, Room.Lessons.Format("map.here", (char)('A' + plan.Rooms[cell]), Room.Lessons[here]));
        }
        // 踩在标记上时由标题接替说明，避免箭头压在文字上。
        var symbol = Symbols[cell];
        if (symbol)
            HudArt.Visible(symbol, (symbol.anchoredPosition - point).sqrMagnitude > 29f * 29f);
        _arrow.anchoredPosition = point;
        var look = actor switch
        {
            ChefController cook => cook.CameraPositionTransform,
            RatController rat when rat.InFirstPersonVar.Value => rat.FirstPersonCameraPosition,
            _ => GameCamera.instance.transform
        };
        _arrow.localRotation = Quaternion.Euler(0, 0, -look.eulerAngles.y);
        UpdateTasks();
    }

    private static void UpdateTasks()
    {
        var bell = RoomStations.Bell;
        var sink = RoomStations.Sink;
        int rings = bell && bell.IsSpawned ? Mathf.Min(bell.RingTimesVar.Value, _needed) : -1;
        if (rings != _lastRings)
        {
            _lastRings = rings;
            _rings.color = rings == _needed ? Done : HudArt.Milk;
            HudArt.Set(_rings, rings < 0 ? Room.Lessons["map.bell-off"] : rings == _needed ?
                Room.Lessons["map.bell-done"] : Room.Lessons.Format("map.bell-count", rings, _needed));
        }
        bool ready = sink && sink.IsSpawned;
        int level = !ready ? -1 : sink.IsCompleted ? 100 : Mathf.Clamp(Mathf.RoundToInt(sink.FillAmountVar.Value * 100), 0, 99);
        bool running = ready && sink.IsOpenVar.Value;
        if (level == _lastLevel && running == _running)
            return;
        _lastLevel = level;
        _running = running;
        _level.color = level == 100 ? Done : HudArt.Milk;
        HudArt.Set(_level, level < 0 ? Room.Lessons["map.sink-off"] : level == 100 ? Room.Lessons["map.sink-done"] :
            running ? Room.Lessons.Format("map.filling", level) : Room.Lessons.Format("map.level", level));
    }

    private static Vector2 Project(float x, float z) =>
        new((x - RoomPlan.CenterX) * Scale, (z - RoomPlan.CenterZ) * Scale);

    private static Vector2 Center(int cell) => Project(RoomPlan.X(cell), RoomPlan.Z(cell));

    private static TextMeshProUGUI Label(RectTransform parent, string name, string text, Vector2 center,
        float width, float size, Color color)
    {
        var rect = HudArt.Rect(parent, name, HudArt.Mid, center.x, center.y, width, size + 10);
        var label = HudArt.Label(rect, size, color, TextAlignmentOptions.Center);
        label.fontStyle = FontStyles.Normal;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.fontSizeMax = size;
        label.fontSizeMin = name == "Pin" ? 12 : size - 5;
        label.enableAutoSizing = true;
        HudArt.Set(label, text);
        return label;
    }

    private static void Build(GameScreen screen, RoomPlan plan)
    {
        Clear();
        _plan = plan;
        _language = TextTable.Language;
        _cell = _lastRings = _lastLevel = -2;
        _needed = GameDifficultySettings.Current.BellRingAmount;
        _root = HudArt.Rect(screen.transform, "Branch map", Vector2.one, -24, -24, Width + 36, Height + 94);
        HudArt.Ribbon(screen, _root, Ink);
        const float top = Height / 2 + 22;
        _title = Label(_root, "Here", "", new Vector2(-88, top), 180, 22, HudArt.Gold);
        HudArt.Paint(HudArt.Rect(_root, "Door key", HudArt.Mid, 21, top, 28, 7), null, Door);
        Label(_root, "Door", Room.Lessons["map.door"], new Vector2(64, top), 52, 21, Color.white);
        HudArt.Paint(HudArt.Rect(_root, "Hole key", HudArt.Mid, 102, top, 12, 12), null, Hole);
        Label(_root, "Hole", Room.Lessons["map.hole"], new Vector2(144, top), 56, 21, Color.white);
        _rings = Label(_root, "Bell progress", "", new Vector2(-91, -top), 160, 22, HudArt.Milk);
        _level = Label(_root, "Water progress", "", new Vector2(85, -top), 178, 22, HudArt.Milk);

        var board = HudArt.Rect(_root, "Floor plan", HudArt.Mid, 0, 0, Width, Height);
        var ink = board.gameObject.AddComponent<FloorPlan>();
        ink.raycastTarget = false;
        ink.Plan = plan;

        // 每间房只写一次门牌，优先选三格中间的空格，给四处地标让位。
        for (int room = 0; room < RoomPlan.Count / 3; room++)
        {
            int best = -1, score = -1;
            for (int i = 0; i < RoomPlan.Count; i++)
            {
                if (plan.Rooms[i] != room || i == RoomPlan.Nest || i == RoomPlan.Cage || i == plan.Bell || i == plan.Valve)
                    continue;
                int adjacent = 0;
                foreach (var edge in plan.Edges)
                    if (edge.Kind == RoomKind.Open && (edge.A == i || edge.B == i))
                        adjacent++;
                if (adjacent > score)
                    (best, score) = (i, adjacent);
            }
            if (best >= 0)
                Symbols[best] = Label(board, "Room", ((char)('A' + room)).ToString(), Center(best), 35, 21,
                    new Color32(73, 62, 59, 255)).rectTransform;
        }

        Landmark("起", Room.Lessons["map.pin-nest"], RoomPlan.Nest);
        Landmark("笼", Room.Lessons["map.pin-cage"], RoomPlan.Cage, GameManager.instance.RatCage);
        Landmark("铃", Room.Lessons["map.pin-bell"], plan.Bell, RoomStations.Bell);
        Landmark("水", Room.Lessons["map.pin-sink"], plan.Valve, RoomStations.Sink);
        _arrow = HudArt.Rect(board, "You", HudArt.Mid, 0, 0, 32, 32);
        _arrow.gameObject.AddComponent<Pointer>().raycastTarget = false;

        void Landmark(string name, string text, int cell, Component station = null)
        {
            var at = Center(cell);
            if (station)
            {
                var p = station.transform.position;
                // 靠外墙的机关向格内收半个字，让标签不压住外框和图例。
                at += Vector2.ClampMagnitude(Project(p.x, p.z) - at, 10);
            }
            var tag = Symbols[cell] = HudArt.Rect(board, name, HudArt.Mid, at.x, at.y, 36, 34);
            HudArt.Paint(tag, null, Ink);
            Label(tag, "Pin", text, Vector2.zero, 34, 24, Color.white);
        }
    }

    // 整张底图共用一个 UI 网格。房间同色连成一片，通道的中心和宽度与场景共用一份数据。
    private sealed class FloorPlan : MaskableGraphic
    {
        internal RoomPlan Plan;
        private static readonly Color32[] Rooms =
        {
            new(255, 217, 173, 255), new(200, 228, 203, 255), new(193, 219, 225, 255), new(255, 193, 132, 255),
            new(227, 231, 167, 255), new(244, 206, 119, 255), new(186, 222, 217, 255), new(231, 183, 170, 255)
        };

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (Plan == null)
                return;
            for (int i = 0; i < RoomPlan.Count; i++)
                Box(Center(i), Pitch, Pitch, Rooms[Plan.Rooms[i]]);
            foreach (var edge in Plan.Edges)
            {
                if (edge.Kind == RoomKind.Open)
                    continue;
                var center = Project(edge.X, edge.Z);
                Band(Pitch + 5, 6, Ink);
                if (edge.Kind == RoomKind.Door)
                    Band(RoomPlan.DoorWidth * Scale, 7, Door);
                else if (edge.Kind == RoomKind.Hole)
                    Band(RoomPlan.HoleWidth * Scale, 12, Hole);

                void Band(float length, float depth, Color32 color) =>
                    Box(center, edge.AlongX ? depth : length, edge.AlongX ? length : depth, color);
            }

            void Box(Vector2 p, float w, float h, Color32 color)
            {
                int first = mesh.currentVertCount;
                w *= .5f;
                h *= .5f;
                mesh.AddVert(new Vector3(p.x - w, p.y - h), color, Vector2.zero);
                mesh.AddVert(new Vector3(p.x - w, p.y + h), color, Vector2.zero);
                mesh.AddVert(new Vector3(p.x + w, p.y + h), color, Vector2.zero);
                mesh.AddVert(new Vector3(p.x + w, p.y - h), color, Vector2.zero);
                mesh.AddTriangle(first, first + 1, first + 2);
                mesh.AddTriangle(first, first + 2, first + 3);
            }
        }
    }

    private sealed class Pointer : MaskableGraphic
    {
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Arrow(1, Ink);
            Arrow(.83f, Color.white);
            Arrow(.62f, new Color32(230, 49, 46, 255));

            void Arrow(float scale, Color32 color)
            {
                int first = mesh.currentVertCount;
                mesh.AddVert(new Vector3(0, 16) * scale, color, Vector2.zero);
                mesh.AddVert(new Vector3(12, -12) * scale, color, Vector2.zero);
                mesh.AddVert(new Vector3(0, -7) * scale, color, Vector2.zero);
                mesh.AddVert(new Vector3(-12, -12) * scale, color, Vector2.zero);
                mesh.AddTriangle(first, first + 1, first + 2);
                mesh.AddTriangle(first, first + 2, first + 3);
            }
        }
    }
}

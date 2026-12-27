using System.Linq;
using Unity.Netcode;
using UnityEngine;
using RatLab.API;
using RatLab.Advanced;

namespace RatLab.Practice;

internal static class Exercises
{
    private static GameManager _game;
    internal static RatController[] Mice;
    internal static ChefController Chef;
    internal static SudokuObject Board;
    internal static PickUpInteractable Snack { get; private set; }
    internal static CageDoorInteractable Door => _game.RatCage.CageDoorInteractable;
    private static TrapRatInteractable Cage => _game.RatCage;
    private static bool _wasOpen;
    private static int _attempted;
    private static Vector3 _center, _forward;
    private static float _autoListen;
    private static Vector3 _runOrigin;
    private static float _runDirection;
    public static bool Moving { get; private set; }
    private static Vector3 _aimPoint;
    private static float _aimUntil;
    private static ClosingTime _challenge;
    private static float _best = float.PositiveInfinity;
    private static float _nextCensus;
    private static int _latestCount;
    private static Vector3 _exit;
    private static float _openedAt;
    private static int _table;
    internal static string Station { get; private set; }
    internal static string ChallengeText
    {
        get
        {
            if (_challenge == null)
                return "";
            if (_challenge.Won)
                return $"完成 · {_challenge.Elapsed:F1} 秒    最快 {_best:F1} 秒";
            if (_challenge.Finished)
                return $"时间到 · 已关 {_challenge.Secured} 只   R 重试";
            return $"剩余 {Mathf.CeilToInt(ClosingTime.Seconds - _challenge.Elapsed)} 秒    已关 {_challenge.Secured} / {ClosingTime.Goal}";
        }
    }
    internal static int Trapped => Cage ? Cage.GetRatReport().CaughtCount : 0;
    internal static string LiveStatus { get; private set; }
    private static RatController Rat => Mice[0];

    internal static void Bind(GameManager game)
    {
        _game = game;
        Mice = game.RatControllers.Where(r => r && r.IsSpawned).OrderByDescending(r => r.IsControlled).Take(4).ToArray();
        Chef = game.ChefControllers.First(c => c && c.IsSpawned);
        Board = Object.FindAnyObjectByType<SudokuObject>();
        // A stable, open side of the kitchen makes retries comparable.
        var anchor = Object.FindObjectsByType<CageSpawn>(FindObjectsSortMode.None)
            .FirstOrDefault(s => s.Location == Location.Kitchen);
        if (anchor)
        {
            Cage.transform.SetPositionAndRotation(anchor.transform.position, Quaternion.Euler(0f, -30f, 0f));
            Cage.LocationVar.Value = anchor.Location;
        }
        Physics.SyncTransforms();
        _exit = Outside(.75f);
        var spawn = game.GetChefSpawnPoint();
        _center = Floor(spawn.position);
        _forward = Vector3.ProjectOnPlane(spawn.forward, Vector3.up).normalized;
        if (_forward.sqrMagnitude < 0.5f)
            _forward = Vector3.forward;
        Room.Trace($"Locations spawn={_center} forward={_forward} cage={Cage.transform.position} target={Cage.RatTargetTransform.position} door={DoorPoint()}");
    }

    private static Vector3 Floor(Vector3 pos)
    {
        var origin = new Vector3(pos.x, 1.85f, pos.z);
        if (Physics.Raycast(origin, Vector3.down, out var hit, 5f,
            LayerMask.GetMask("Default", "DontPush"), QueryTriggerInteraction.Ignore))
            return hit.point + Vector3.up * 0.035f;
        return new Vector3(pos.x, 0.08f, pos.z);
    }

    private static Vector3 DoorPoint()
    {
        var collider = Door.GetComponent<Collider>();
        return collider ? collider.bounds.center : Door.transform.position;
    }

    private static Vector3 Outside(float distance)
    {
        Vector3 door = DoorPoint();
        Vector3 normal = Vector3.ProjectOnPlane(door - Cage.transform.position, Vector3.up).normalized;
        if (normal.sqrMagnitude < .5f)
            normal = -Cage.transform.right;
        return Floor(door + normal * distance);
    }

    private static void FaceRat(RatController rat, Vector3 pos, Vector3 target)
    {
        var direction = target - (pos + Vector3.up * .085f);
        rat.TeleportTo(pos, Quaternion.LookRotation(direction.sqrMagnitude > .0001f ? direction : _forward));
    }

    private static void FaceChef(Vector3 pos, Vector3 target)
    {
        var heading = Vector3.ProjectOnPlane(target - pos, Vector3.up);
        if (heading.sqrMagnitude < .001f)
            heading = _forward;
        float feet = Chef.CharacterController.height * .5f - Chef.CharacterController.center.y;
        Chef.TeleportTo(pos + Vector3.up * feet, Quaternion.LookRotation(heading));
        var angle = Mathf.Atan2(pos.y + 1.48f - target.y, heading.magnitude) * Mathf.Rad2Deg;
        Chef.CameraPositionTransform.localEulerAngles = new Vector3(Mathf.Clamp(angle, -65f, 70f), 0, 0);
        _aimPoint = target;
        _aimUntil = Time.time + .32f;
    }

    internal static void Reset(Course course)
    {
        if (Cage.LocationVar.Value != Location.Kitchen)
            Bind(_game);
        _wasOpen = false;
        Moving = course == Course.Listening;
        _autoListen = course == Course.Dodge ? Time.time + 3f : 0f;
        _attempted = -1;
        LiveStatus = "";
        GameCamera.instance.InFreeMode = false;
        if (Chef.HeldRat)
        {
            var held = Chef.HeldRat;
            held.GetComponentInChildren<RatPickupInteractable>().DropRatServerRpc(new(held), new(Chef));
        }

        bool chefMode = TrainingRules.ChefCourse(course);
        _challenge = course == Course.ClosingTime ? new ClosingTime() : null;
        _nextCensus = _openedAt = 0;
        foreach (var actor in _game.AllPlayerControllers.ToArray())
        {
            if (!actor || !actor.IsSpawned)
                continue;
            if (actor.HeldObject)
                actor.HeldObject.Drop(actor);
            actor.ControllingClientIdVar.Value = 999;
            if (actor is GhostController && actor.IsOwner)
                actor.NetworkObject.Despawn();
        }
        PlayerController focus = chefMode ? Chef : Rat;
        focus.ControllingClientIdVar.Value = _game.NetworkManagerReal.LocalClientId;
        Chef.FlashlightOnVar.Value = true;
        Chef.MovementStateVar.Value = ChefMovementState.Default;
        Chef.UserNameVar.Value = "练习厨师";
        if (Door.IsOpenVar.Value)
            Door.CloseCageServerRpc();
        Door.IsTimingVar.Value = false;
        Door.FillAmountVar.Value = 0f;
        _game.CageOpenTimeVar.Value = 4f;
        CleanBoard();
        foreach (var r in Mice)
        {
            if (r.EnteredObject)
                r.EnteredObject.LetRatLeaveServerRpc();
            r.Health = 1;
            r.StunTimer = r.PoisonTimer = 0;
            r.IsPoisoned = r.IsSprinting = false;
            r.RatStateVar.Value = RatController.RatState.Normal;
            r.HungerAmountVar.Value = r.SprintAmountVar.Value = 1;
            r.DrunkAmountVar.Value = 0;
            r.EmoteIndexVar.Value = -1;
            r.InFirstPersonVar.Value = true;
            r.GetComponentInChildren<RatPickupInteractable>().CanDropVar.Value = true;
        }

        var side = Vector3.Cross(Vector3.up, _forward);
        for (int i = 0; i < Mice.Length; i++)
        {
            var r = Mice[i];
            r.UserNameVar.Value = i == 0 ? "小米" : "陪练 " + i;
            if (TrainingRules.InCage(course, i))
            {
                var dest = Cage.RatTargetTransform.position + Cage.transform.forward * (i == 0 ? 0 : (i == 1 ? .085f : -.085f));
                if (course == Course.Sudoku && Board)
                    dest = Vector3.MoveTowards(dest, Board.transform.position, .16f);
                FaceRat(r, dest, Board ? Board.transform.position : DoorPoint());
            }
            else
            {
                Vector3 pos = Floor(_center + side * (i == 0 ? 0 : .32f * i) + _forward * (i == 0 ? 1.03f : 1.6f));
                if (course == Course.Sprint && i == 0)
                    FaceRat(r, pos, new Vector3(-3.5f, pos.y + .12f, -5.5f));
                else
                    FaceRat(r, pos, _center + _forward * 5f + Vector3.up * .1f);
            }
        }
        FaceChef(_center, Rat.CharacterController.transform.position);
        if (course == Course.Flight)
            FaceRat(Rat, Floor(new Vector3(-5.1f, 0, -5.6f)), new Vector3(-2f, .2f, -5.6f));
        if (course == Course.Spirit)
        {
            Snack = Object.FindObjectsByType<PickUpInteractable>(FindObjectsSortMode.None)
                .Where(item => item.IsSpawned && !item.HeldBy && item.HoldableByGhost && item.ItemId == "cheese")
                .OrderBy(item => item.HoldRadius).FirstOrDefault();
            if (Snack)
            {
                var point = Floor(_center + _forward * 1.28f);
                Snack.transform.position = point;
                var body = Snack.GetComponent<Rigidbody>();
                if (body)
                {
                    body.position = point;
                    if (!body.isKinematic)
                        body.linearVelocity = Vector3.zero;
                    body.WakeUp();
                }
                Room.Trace($"Practice target: {Snack.name} at {point}");
            }
        }
        if (course == Course.Sprint)
            FaceChef(Floor(_center + side * 1.2f), Rat.CharacterController.transform.position);
        if (course == Course.ClosingTime)
        {
            // Four reachable floor positions around the kitchen cage (Build 27255890).
            Vector3 anchor = Cage.transform.position;
            var spots = new[] { new Vector3(-1.4f, 0, -2.28f), new Vector3(1.1f, 0, -2.18f),
                new Vector3(1.12f, 0, 1.65f), new Vector3(-1.5f, 0, 1.92f) };
            for (int i = 0; i < Mice.Length; i++)
            {
                var spot = Floor(anchor + spots[i]);
                FaceRat(Mice[i], spot, anchor + Vector3.up * .1f);
            }
            FaceChef(Floor(anchor + new Vector3(-1.4f, 0, -1.25f)), Rat.CharacterController.transform.position);
        }
        if (course == Course.Escape)
        {
            var pick = Rat.GetComponentInChildren<RatPickupInteractable>();
            pick.PickUpRatServerRpc(new NetworkBehaviourReference(Rat), new NetworkBehaviourReference(Chef));
        }
        if (course == Course.Rescue)
        {
            var edge = Outside(.19f);
            FaceRat(Rat, edge, DoorPoint());
            FaceChef(Outside(2.45f), DoorPoint());
        }
        if (course == Course.Layout)
        {
            _table = -1;
            NextTable();
        }
        if (course == Course.Listening)
        {
            _runOrigin = Floor(_center + Vector3.right * 1.4f + Vector3.back * .66f);
            _runDirection = 1;
            FaceRat(Rat, _runOrigin, _runOrigin + Vector3.right);
            FaceChef(Floor(_center + Vector3.left * 1.35f), _runOrigin);
        }
        Physics.SyncTransforms();
        GameCamera.instance.HardsetPosition();
        GameCanvas.instance.GetScreen<GameScreen>().ClearMessages();
    }

    private static void CleanBoard()
    {
        if (!Board)
            return;
        Board.IsCompletedVar.Value = false;
        var value = Board.SudokuStateVar.Value;
        for (int y = 0; y < 9; y++)
            for (int x = 0; x < 9; x++)
            {
                bool last = x == 4 && y == 4;
                value[x, y] = last ? 0 : TrainingRules.PuzzleDigit(x, y);
                value.SetLocked(x, y, !last);
            }
        Board.SudokuStateVar.Value = value;
        Board.SudokuStateVar.SetDirty(true);
        Board.UpdateSudokuClientRpc(false);
    }

    public static void Wall()
    {
        Vector3 eye = new(-8.3f, .115f, -2.7f);
        Vector3 behind = new(-3.65f, 1.25f, -2.7f);
        Rat.TeleportTo(eye, Quaternion.LookRotation(behind - eye));
        Rat.FirstPersonCameraPosition.rotation = Quaternion.LookRotation(behind - eye);
        Chef.TeleportTo(behind, Quaternion.LookRotation(eye - behind));
        _aimUntil = 0;
        GameCamera.instance.HardsetPosition();
    }

    public static void NextTable()
    {
        _table = (_table + 1) % Seating.Objects;
        int site = Seating.Site(Restaurant.Layout, _table);
        var point = Restaurant.Place(site);
        var side = Restaurant.Rotation(site) * Vector3.right;
        FaceRat(Rat, point + side * .87f + Vector3.up * .125f, point + Vector3.up * .07f);
        string item = _table switch { 0 => "复活法阵", 1 => "服务铃", 2 => "电话", 3 => "戒指", _ => "电脑" };
        Station = $"{item}  ·  {CageMove.Name((int)Restaurant.Room(site))}    T 下一站    G 重排";
        GameCamera.instance.HardsetPosition();
    }

    public static void ToCage()
    {
        if (Chef.IsControlled)
            FaceChef(Outside(.85f), Cage.RatTargetTransform.position);
        else if (!Rat.IsHeldByChef)
            FaceRat(Rat, Outside(.19f), DoorPoint());
        GameCamera.instance.HardsetPosition();
        Room.Toast("已来到笼门前");
    }

    public static void GiveCheese()
    {
        if (Chef.IsHoldingItem)
            return;
        var cheese = Object.FindObjectsByType<PickUpInteractable>(FindObjectsSortMode.None)
            .First(item => item.IsSpawned && !item.HeldBy && item.HoldableByChef && item.ItemId == "cheese");
        cheese.StartInteract(Chef);
    }

    public static void Assist(Course course)
    {
        if (course == Course.Escape)
        {
            if (Chef.HeldRat)
                Rat.GetComponentInChildren<RatPickupInteractable>().DropRatServerRpc(new(Rat), new(Chef));
            Rat.Velocity = Vector3.zero;
            var start = Floor(_center + _forward);
            FaceChef(Floor(start + _forward), start);
            FaceRat(Rat, start, Chef.CharacterController.transform.position);
            Rat.FirstPersonCameraPosition.rotation = Quaternion.LookRotation(_forward);
            GameCamera.instance.HardsetPosition();
            return;
        }
        if (course == Course.Flight)
        {
            FaceRat(Rat, new Vector3(-3.6f, 1.8f, -5f), new Vector3(-1f, .9f, -5f));
            return;
        }
        if (course == Course.Spirit && Projection.Active)
        {
            var hands = Rat.GetComponentInChildren<RatPickupInteractable>();
            if (Chef.HeldRat == Rat)
                hands.DropRatServerRpc(new(Rat), new(Chef));
            else if (!Chef.IsHoldingItem)
                hands.PickUpRatServerRpc(new(Rat), new(Chef));
            return;
        }
        if (course == Course.Listening)
        {
            if (Listening.CageDistance(Chef) <= Balance.CageMoveReach)
            {
                if (!CageMove.TryMove(Chef))
                    Room.Toast("需要关好的空笼，且搬笼已冷却");
                return;
            }
            Moving = !Moving;
            Room.Toast(Moving ? "陪练开始跑动" : "陪练已停下");
            return;
        }
        if (course == Course.Sudoku && Board && !Board.IsCompletedVar.Value)
        {
            var grid = Board.SudokuStateVar.Value;
            grid[4, 4] = 1;
            Board.SudokuStateVar.Value = grid;
        }
        else if (course == Course.Capture)
        {
            if (Chef.HeldRat)
            {
                ToCage();
                Cage.CompleteInstantInteraction(Chef);
            }
            else
            {
                var target = Mice.FirstOrDefault(r => !r.IsInCage() && !r.IsHeldByChef);
                if (target)
                    target.GetComponentInChildren<RatPickupInteractable>().CompleteInstantInteraction(Chef);
            }
        }
        else if (course == Course.Rescue && !Door.IsOpenVar.Value && Trapped > 0)
        {
            Door.CompleteStatusInteraction(Rat);
        }
    }

    public static void Observe()
    {
        if (_attempted == Time.frameCount)
            return;
        _attempted = Time.frameCount;
        bool open = Door.IsOpenVar.Value;
        if (open && !_wasOpen)
            _openedAt = Time.time;
        _wasOpen = open;
        if (Room.Current == Course.Rescue && open)
        {
            for (int i = 1; i <= 2; i++)
            {
                var mouse = Mice[i];
                if (mouse.IsControlled || mouse.IsHeldByChef || Time.time - _openedAt < .30f + .28f * i)
                    continue;
                var pos = mouse.CharacterController.transform.position;
                var goal = _exit + Cage.transform.forward * (i == 1 ? .2f : -.2f);
                var move = Vector3.ProjectOnPlane(goal - pos, Vector3.up);
                if (move.sqrMagnitude > .005f)
                    mouse.CharacterController.Move(Vector3.ClampMagnitude(move, Time.deltaTime * 1.6f));
            }
        }
        if (Time.time < _aimUntil)
        {
            if (Chef.IsControlled)
            {
                var eye = Chef.CameraPositionTransform;
                var target = Room.Current is Course.Capture or Course.ClosingTime && !Chef.HeldRat
                    ? Rat.CharacterController.transform.position : _aimPoint;
                if ((target - eye.position).sqrMagnitude > .001f)
                    eye.rotation = Quaternion.LookRotation(target - eye.position);
            }
            else if (Room.Current is Course.Sudoku or Course.Rescue)
            {
                Vector3 goal = Room.Current == Course.Rescue ? DoorPoint() : Board.transform.position;
                if (Room.Current == Course.Sudoku)
                {
                    var cell = Board.GetComponentsInChildren<SudokuNumberInteractable>()
                        .FirstOrDefault(x => x.GridX == 4 && x.GridY == 4);
                    if (cell)
                        goal = cell.transform.position;
                }
                Rat.FirstPersonCameraPosition.rotation = Quaternion.LookRotation(goal - Rat.FirstPersonCameraPosition.position);
            }
        }
        if (Time.time >= _nextCensus)
        {
            _nextCensus = Time.time + .08f;
            int count = _latestCount = Trapped;
            LiveStatus = $"笼内 {count}  ·  {(open ? "门已开" : "门已关")}  ·  {(Room.Quick ? "开锁 3 秒" : "开锁 4 秒")}";
        }
        if (_challenge != null && !_challenge.Finished && Application.isFocused)
        {
            _challenge.Tick(Time.deltaTime, _latestCount);
            if (_challenge.Won)
                _best = Mathf.Min(_best, _challenge.Elapsed);
            if (_challenge.Finished)
                Room.Toast(ChallengeText);
        }
        if (_autoListen > 0 && Time.time >= _autoListen)
        {
            _autoListen = 0;
            Room.TryListen();
        }
    }

    // Use the same friction, collisions and horizontal velocity report as a normal player.
    internal static void MoveDummy(RatController rat)
    {
        if (Room.Current != Course.Listening || !Moving || Mice == null || rat != Rat ||
            rat.IsControlled || rat.IsHeldByChef || rat.IsInCage() || rat.IsStunnedOrDead())
            return;
        float offset = rat.CharacterController.transform.position.x - _runOrigin.x;
        if (Mathf.Abs(offset) > 1.35f)
            _runDirection = -Mathf.Sign(offset);
        rat.Velocity += Vector3.right * (_runDirection * rat.Movement.Acceleration * Time.fixedDeltaTime);
        rat.FirstPersonCameraPosition.rotation = Quaternion.LookRotation(Vector3.right * _runDirection);
    }
}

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
    internal static Computer Computer;
    internal static SudokuObject Board;
    internal static CageDoorInteractable Door => _game.RatCage.CageDoorInteractable;
    private static TrapRatInteractable Cage => _game.RatCage;
    private static LightSwitchInteractable _light;
    private static bool _wasOpen, _occupied, _blackoutUsed;
    private static int _attempted;
    private static Vector3 _center, _forward;
    private static bool _gotComputer;
    private static Vector3 _aimPoint;
    private static float _aimUntil;
    private static ClosingTime _challenge;
    private static float _best = float.PositiveInfinity;
    private static float _nextCensus;
    private static int _latestCount;
    private static Vector3 _exit;
    private static float _openedAt;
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
    internal static bool LightOut => _light && !_light.LightOnVar.Value;
    internal static int Trapped => Cage ? Cage.GetRatReport().CaughtCount : 0;
    internal static string LiveStatus { get; private set; }
    private static RatController Rat => Mice[0];

    internal static void Bind(GameManager game)
    {
        _game = game;
        Mice = game.RatControllers.Where(r => r && r.IsSpawned).OrderByDescending(r => r.IsControlled).Take(4).ToArray();
        Chef = game.ChefControllers.First(c => c && c.IsSpawned);
        Computer = Object.FindAnyObjectByType<Computer>();
        Board = Object.FindAnyObjectByType<SudokuObject>();
        // A stable, open side of the kitchen makes retries comparable.
        var anchor = Object.FindObjectsByType<CageSpawn>(FindObjectsSortMode.None)
            .FirstOrDefault(s => s.Location == Location.Kitchen);
        if (anchor)
            Cage.transform.SetPositionAndRotation(anchor.transform.position, Quaternion.Euler(0f, -30f, 0f));
        Physics.SyncTransforms();
        _exit = Outside(.75f);
        var spawn = game.GetChefSpawnPoint();
        _center = Floor(spawn.position);
        _forward = Vector3.ProjectOnPlane(spawn.forward, Vector3.up).normalized;
        if (_forward.sqrMagnitude < 0.5f)
            _forward = Vector3.forward;
        _light = Object.FindObjectsByType<LightSwitchInteractable>(FindObjectsSortMode.None)
            .Where(x => x.IsSpawned).OrderBy(x => Vector3.Distance(x.transform.position, Cage.transform.position)).FirstOrDefault();
        Room.Trace($"Locations spawn={_center} forward={_forward} cage={Cage.transform.position} target={Cage.RatTargetTransform.position} door={DoorPoint()} lamp={_light?.name} pc={Computer?.transform.position}");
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
        _blackoutUsed = _wasOpen = _occupied = _gotComputer = false;
        _attempted = -1;
        LiveStatus = "";
        if (_light)
            _light.LightOnVar.Value = true;
        GameCamera.instance.InFreeMode = false;
        if (Chef.HeldRat)
        {
            var held = Chef.HeldRat;
            held.GetComponentInChildren<RatPickupInteractable>().DropRatServerRpc(new(held), new(Chef));
        }

        bool chefMode = TrainingRules.ChefCourse(course);
        _challenge = course == Course.ClosingTime ? new ClosingTime() : null;
        _nextCensus = _openedAt = 0;
        foreach (var actor in _game.AllPlayerControllers)
        {
            if (!actor || !actor.IsSpawned)
                continue;
            if (actor.HeldObject)
                actor.HeldObject.Drop(actor);
            actor.ControllingClientIdVar.Value = 999;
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
        if (course == Course.Computer && Computer)
        {
            var pc = Computer.transform;
            var pos = Floor(pc.position - pc.forward * 1.05f);
            FaceChef(pos, pc.position);
            Computer.CurrentPuzzleIndexVar.Value = 1;
            Computer.CurrentInputVar.Value = "";
            Computer.IsBeingHackedVar.Value = true;
            Computer.IsCompletedVar.Value = false;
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

    public static void ToCage()
    {
        if (Chef.IsControlled)
            FaceChef(Outside(.85f), Cage.RatTargetTransform.position);
        else if (!Rat.IsHeldByChef)
            FaceRat(Rat, Outside(.19f), DoorPoint());
        GameCamera.instance.HardsetPosition();
        Room.Toast("已来到笼门前");
    }

    public static void Assist(Course course)
    {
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
        if (!_wasOpen && open && _occupied && Room.Blackout && !_blackoutUsed && _light)
        {
            _light.LightOnVar.Value = false;
            _blackoutUsed = true;
            Room.Toast("熄灯越狱 · 笼门已开，附近一组灯已关闭");
        }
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
            _occupied = count > 0;
            LiveStatus = $"笼内 {count}  ·  {(open ? "门已开" : "门已关")}  ·  {(Room.Blackout ? "熄灯联动开" : "熄灯联动关")}";
        }
        if (_challenge != null && !_challenge.Finished && Application.isFocused)
        {
            _challenge.Tick(Time.deltaTime, _latestCount);
            if (_challenge.Won)
                _best = Mathf.Min(_best, _challenge.Elapsed);
            if (_challenge.Finished)
                Room.Toast(ChallengeText);
        }
        if (Room.Current == Course.Computer && !_gotComputer && ComputerCounter.Progress < 0f)
        {
            _gotComputer = true;
            Room.Toast("反制成功 · 破解进度已回退一题");
        }
    }
}

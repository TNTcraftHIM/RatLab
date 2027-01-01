using System.Linq;
using Unity.Netcode;
using UnityEngine;
using RatLab.API;
using RatLab.Advanced;

namespace RatLab.Practice;

internal static partial class Exercises
{
    private static GameManager _game;
    internal static readonly Vector3 GlideDrop = new(-3.6f, 1.8f, -5f);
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
    internal static RescueRelay Relay { get; private set; }
    internal static bool OtherApproach;
    internal static int SwapScene = 1;
    internal static bool HoldCheese;
    internal static bool AlternateCounter;
    internal static bool CounterMouse => Room.Current == Course.PrepCounter && Rat.IsControlled;
    private static Vector3 _approach, _doorstep, _chefStart;
    internal static string RelayText
    {
        get
        {
            if (Relay.Won)
                return Room.Lessons.Format("relay.escaped", Relay.Elapsed);
            if (Relay.Finished)
                return Relay.Traded ? Room.Lessons["relay.late"] : Room.Lessons["relay.failed"];
            string action = Relay.Traded ? (Door.IsOpenVar.Value ? Room.Lessons["relay.leave"] :
                Room.Lessons["relay.rescue"]) : Room.Lessons["relay.approach"];
            int left = Mathf.CeilToInt(RescueRelay.Seconds - Relay.Elapsed);
            return Room.Lessons.Format("relay.timer", left, action);
        }
    }
    private static float _best = float.PositiveInfinity;
    private static float _nextCensus;
    private static int _latestCount;
    private static Vector3 _exit;
    private static float _openedAt;
    private static int _table;
    internal static string ChallengeText
    {
        get
        {
            if (_challenge == null)
                return "";
            if (_challenge.Won)
                return Room.Lessons.Format("challenge.best", _challenge.Elapsed, _best);
            if (_challenge.Finished)
                return Room.Lessons.Format("challenge.failed", _challenge.Secured);
            return Room.Lessons.Format("challenge.progress", Mathf.CeilToInt(ClosingTime.Seconds - _challenge.Elapsed),
                _challenge.Secured, ClosingTime.Goal);
        }
    }
    internal static int Trapped => Cage ? Cage.GetRatReport().CaughtCount : 0;
    // 只有课程提示、抓鼠工具和打烊挑战需要定期查询。判定即时结果时仍直接读取 Trapped。
    internal static int CageCount
    {
        get
        {
            if (Time.time >= _nextCensus)
            {
                _nextCensus = Time.time + .08f;
                _latestCount = Trapped;
            }
            return _latestCount;
        }
    }

    internal static Computer PracticeComputer { get; private set; }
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

    // 前两只各走一侧，第三只从中间出笼。
    private static Vector3 CageOffset(int mouse, float spacing) =>
        Cage.transform.forward * (mouse == 1 ? spacing : mouse == 2 ? -spacing : 0f);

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

    internal static void FaceChef(Vector3 pos, Vector3 target)
    {
        var heading = Vector3.ProjectOnPlane(target - pos, Vector3.up);
        if (heading.sqrMagnitude < .001f)
            heading = _forward;
        float feet = Chef.CharacterController.height * .5f - Chef.CharacterController.center.y;
        var angle = Mathf.Atan2(pos.y + 1.48f - target.y, heading.magnitude) * Mathf.Rad2Deg;
        PlaceChef(pos + Vector3.up * feet, heading, angle);
        BeginAim(target);
    }

    internal static void PlaceChef(Vector3 position, Vector3 direction, float pitch)
    {
        _aimUntil = 0;
        var flat = Vector3.ProjectOnPlane(direction, Vector3.up);
        var rotation = Quaternion.LookRotation(flat.sqrMagnitude > .0001f ? flat : _forward);
        Chef.TeleportTo(position, rotation);
        // 原版只传送碰撞体，眼睛在另一个平滑跟随的分支上。
        Chef.Visuals.SetPositionAndRotation(position, rotation);
        SetChefPitch(pitch);
        if (Chef.IsControlled)
            SnapView();
    }

    private static void SetChefPitch(float pitch)
    {
        var camera = GameCamera.instance;
        Chef.CameraPositionTransform.localRotation =
            Quaternion.Euler(Mathf.Clamp(pitch, camera.ChefAngleMin, camera.ChefAngleMax), 0, 0);
    }

    // 原版 HardsetPosition 只处理鼠和幽灵。厨师切回第一人称时从当前眼位起步。
    internal static void SnapView()
    {
        var camera = GameCamera.instance;
        if (!Chef.IsControlled)
        {
            camera.HardsetPosition();
            return;
        }
        if (camera.InFreeModeOrEndOfGame)
            return;
        var eye = Chef.CameraPositionTransform;
        camera.transform.SetPositionAndRotation(eye.position, eye.rotation);
    }

    private static void BeginAim(Vector3 target)
    {
        _aimPoint = target;
        _aimUntil = Time.time + .32f;
    }

    private static bool Steering()
    {
        var input = InputController.instance;
        return input.GetLook().sqrMagnitude > .0001f || input.GetMove().sqrMagnitude > .0001f;
    }

    private static void AimChef(Vector3 target)
    {
        // WASD 取碰撞体的水平轴。只转眼睛会把局部偏航永久留给下一次鼠标转向。
        var body = Chef.CharacterController.transform;
        var heading = Vector3.ProjectOnPlane(target - body.position, Vector3.up);
        if (heading.sqrMagnitude > .0001f)
            body.rotation = Quaternion.LookRotation(heading);
        Chef.Visuals.rotation = body.rotation;
        var delta = target - Chef.CameraPositionTransform.position;
        var flat = Vector3.ProjectOnPlane(delta, Vector3.up);
        SetChefPitch(Mathf.Atan2(-delta.y, flat.magnitude) * Mathf.Rad2Deg);
        SnapView();
    }

    internal static void LeaveRestaurant()
    {
        // 返厅会销毁本局的身体和机关。先归还临时持物、任务卡与观察视角。
        RestorePracticeProp(keepKind: false);
        foreach (var actor in _game.AllPlayerControllers.ToArray())
            if (actor && actor.IsSpawned && actor.HeldObject)
                actor.HeldObject.Drop(actor);
        ResetPuppetTarget();
        ClearPracticeBodies();
        ClearMoleFood();
        ClearTraps();
#if !RATLAB_TEST_ROOM
        ClearToilets();
#endif
        PracticeComputer = null;
        Mole = null;
        Relay = null;
        _challenge = null;
        Moving = false;
    }

    internal static void Reset(Course course, bool counterMouse = false, TaskFeatures variant = TaskFeatures.None,
        bool phoneRelay = false)
    {
        RestorePracticeProp(keepKind: course == Course.PuppetProp);
        ResetPuppetTarget();
        ClearPracticeBodies();
        if (Cage.LocationVar.Value != Location.Kitchen)
            Bind(_game);
        _wasOpen = false;
        Moving = course == Course.Listening && Session.Style is not (ChefStyle.Cloak or ChefStyle.Gambler) &&
            !TrainingRules.HunterCourse(course, Session.Style);
        _autoListen = course == Course.Dodge ? Time.time + 3f : 0f;
        _attempted = -1;
        GameCamera.instance.InFreeMode = false;
        if (Chef.HeldRat)
        {
            var held = Chef.HeldRat;
            held.GetComponentInChildren<RatPickupInteractable>(true).DropRatServerRpc(new(held), new(Chef));
        }

        bool chefMode = TrainingRules.ChefCourse(course) && !(course == Course.PrepCounter && counterMouse);
        _challenge = course == Course.ClosingTime ? new ClosingTime() : null;
        Relay = course == Course.RescueRelay ? new RescueRelay() : null;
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
        Mole = null;
        ClearMoleFood();
        ClearTraps();
#if !RATLAB_TEST_ROOM
        ClearToilets();
#endif
        // 离开电脑课时归零原版会话，下一次巡览办公室仍可直接操作键盘。
        if (PracticeComputer && course != Course.Computer)
        {
            ClearComputer(PracticeComputer);
            PracticeComputer = null;
        }
        PlayerController focus = chefMode ? Chef : Rat;
        focus.ControllingClientIdVar.Value = _game.NetworkManagerReal.LocalClientId;
        Chef.FlashlightOnVar.Value = true;
        Chef.MovementStateVar.Value = ChefMovementState.Default;
        SetPracticeNames();
        if (Door.IsOpenVar.Value)
            Door.CloseCageServerRpc();
        // 原版关门后仍会逐帧旋转门板。重练时先复位，再从碰撞体取本轮落点。
        Door.DoorTransform.localEulerAngles = Door.ClosedAngle;
        Physics.SyncTransforms();
        _exit = Outside(.75f);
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
            // 退碗立即清空占用，原版到下一帧才重新显示鼠身和它下面的抓取器。
            r.GetComponentInChildren<RatPickupInteractable>(true).CanDropVar.Value = true;
        }

        var side = Vector3.Cross(Vector3.up, _forward);
        for (int i = 0; i < Mice.Length; i++)
        {
            var r = Mice[i];
            // 戒指课核对盒内原物后才把主鼠放到柜前地面。
            if (course == Course.Ring && i == 0)
                continue;
            if (TrainingRules.InCage(course, i))
            {
                var dest = Cage.RatTargetTransform.position + CageOffset(i, course == Course.LockTrap ? .2f : .085f);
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
        if (course is Course.Spirit or Course.Wildcard)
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
        if (TrainingRules.PuppetCourse(course))
            PreparePuppetTarget(course == Course.PuppetCorpse);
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
        if (course == Course.Swap && SwapScene != 0)
        {
            // 让其他候选同在笼里，沿用正式对局的选人和抓持交换。
            for (int i = 1; i < Mice.Length; i++)
                FaceRat(Mice[i], Cage.RatTargetTransform.position + Cage.transform.forward * (.2f * (i - 2)), DoorPoint());
            Hold(SwapScene == 1 ? Mice[3] : Rat);
        }
        if (course == Course.Thunder)
        {
            FaceChef(Floor(_center + side * 1.2f), Rat.CharacterController.transform.position);
            FaceRat(Rat, Floor(_center + _forward * 1.5f), Chef.CameraPositionTransform.position);
            if (HoldCheese)
                GiveCheese();
            else
                Hold(Mice[1]);
        }
        if (course == Course.Escape)
            Hold(Rat);
        if (course is Course.Rescue or Course.Wisp)
        {
            if (_game.ChosenGoals.Count == 0)
            {
                _game.ChosenGoals.Add((int)GameGoal.RingBell);
                _game.ChosenGoals.Add((int)GameGoal.PrankCall);
            }
            var edge = Outside(.19f);
            FaceRat(Rat, edge, DoorPoint());
            FaceChef(Outside(2.45f), DoorPoint());
        }
        if (course == Course.RescueRelay)
        {
            // 从厨房笼前两条不同的空地折返。只有 3 号陪练在笼外，仍走真实随机换位。
            var anchor = Cage.transform.position;
            _approach = Floor(anchor + (OtherApproach
                ? new Vector3(-2.7f, 0, .15f) : new Vector3(-1.1f, 0, -2.5f)));
            _doorstep = Outside(.19f);
            _chefStart = Floor(anchor + new Vector3(-.45f, 0, -3.6f));
            FaceRat(Mice[3], _approach, DoorPoint());
            var middle = Cage.RatTargetTransform.position;
            var back = Cage.transform.right * .32f;
            FaceRat(Mice[1], middle + back + Cage.transform.forward * .22f, DoorPoint());
            FaceRat(Mice[2], middle + back - Cage.transform.forward * .22f, DoorPoint());
            FaceRat(Rat, middle - back, _exit + Vector3.up * .12f);
            FaceChef(_chefStart, _doorstep);
        }
#if RATLAB_TRIALS
        if (course == Course.Layout && variant != TaskFeatures.None)
            VariantLesson.Begin(variant);
        else
#endif
        if (course == Course.Layout && !phoneRelay)
        {
            RoomChecks.PrepareSafeNotes();
            _table = -1;
            NextTable();
        }
        if (course == Course.Struggle)
            PrepareStruggle();
        if (course == Course.Escort)
            PrepareEscort();
        if (course == Course.Traps)
            PrepareTraps();
        if (course == Course.LockTrap)
        {
            var door = DoorPoint();
            FaceRat(Rat, Outside(.19f), door);
            FaceChef(Outside(.85f), door);
            GiveTrap();
        }
#if !RATLAB_TEST_ROOM
        if (course == Course.Toilets)
            PrepareToilets();
#endif
        if (course == Course.Computer)
        {
            PracticeComputer = Object.FindAnyObjectByType<Computer>();
            if (PracticeComputer)
            {
                ResetComputer(PracticeComputer);
                FocusStation(4);
            }
            else
                Room.Toast(Room.Lessons["computer.missing"]);
        }
        if (course == Course.TwinOvens)
        {
            TwinOvens.Bind();
            TwinOvens.Begin();
        }
        if (course == Course.PrepCounter && PrepCounter.Root)
        {
            var target = PrepCounter.Root.transform.position + Vector3.up * .84f;
            FaceChef(Floor(new Vector3(-3.4f, 0, 1.8f)), target);
            FaceRat(Rat, Floor(new Vector3(-.5f, 0, -1f)), target);
        }
        if (course == Course.Cloak || course == Course.Rescue && !Room.LegacyChecks)
        {
            // 先让侦察员处在厨师视野里，G 去书柜后对照遮挡。观摩隐身时让手电稍稍偏离镜头。
            var cook = Floor(_center + Vector3.left * 1.35f);
            var observer = Floor(_center + Vector3.right * 1.8f + Vector3.back * .66f);
            FaceChef(cook, course == Course.Rescue ? observer + Vector3.up * .1f :
                observer + Vector3.forward * .85f + Vector3.up * .5f);
            FaceRat(Rat, observer, cook + Vector3.up * 1.1f);
            _aimUntil = 0;
        }
        if (course == Course.Tarot)
            PrepareTarot();
        else if (Room.GamblerLesson)
            PrepareGambler();
        else if (TrainingRules.HunterCourse(course, Session.Style))
            PrepareHunter();
        else if (course == Course.Listening)
        {
            if (Session.Style == ChefStyle.Scarecrow)
                foreach (var rat in Mice)
                    rat.ControllingClientIdVar.Value = VesselSeat;
            _runDirection = 1;
            // 隐行者沿用抓鼠课的起点，方便比较显形键和下一次抓取。
            _runOrigin = Rat.CharacterController.transform.position;
            if (Moving)
            {
                _runOrigin = Floor(_center + Vector3.right * 1.4f + Vector3.back * .66f);
                FaceRat(Rat, _runOrigin, _runOrigin + Vector3.right);
                FaceChef(Floor(_center + Vector3.left * 1.35f), _runOrigin);
            }
        }
        Physics.SyncTransforms();
        GameCamera.instance.HardsetPosition();
        GameCanvas.instance.GetScreen<GameScreen>().ClearMessages();
    }

    internal static void ResetComputer(Computer pc)
    {
        ClearComputer(pc);
        pc.GeneratePuzzles();
    }

    private static void ClearComputer(Computer pc)
    {
        pc.CurrentPuzzleIndexVar.Value = 0;
        pc.CurrentInputVar.Value = "";
        pc.IsCompletedVar.Value = false;
        pc.IsBeingHackedVar.Value = false;
        pc.CompletedBy = null;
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

    // 从厨房空地起步，避免正式六鼠刚放出就撞墙。镜像专项也使用这一位置。
    internal static void PlaceDecoyTrial(RatController rat)
    {
        rat.TeleportTo(new Vector3(-2.13f, .105f, .19f), Quaternion.identity);
        Physics.SyncTransforms();
        GameCamera.instance.HardsetPosition();
    }

    public static void Wall()
    {
        Vector3 eye = new(-8.3f, .115f, -2.7f);
        Vector3 behind = new(-3.65f, 1.25f, -2.7f);
        Rat.TeleportTo(eye, Quaternion.LookRotation(behind - eye));
        Rat.FirstPersonCameraPosition.rotation = Quaternion.LookRotation(behind - eye);
        PlaceChef(behind, eye - behind, Quaternion.LookRotation(eye - behind).eulerAngles.x);
        GameCamera.instance.HardsetPosition();
    }

    public static void NextTable() => FocusStation((_table + 1) % Seating.Objects);

    internal static void FocusStation(int station)
    {
        _table = station;
        // 单独练电脑不改任务布局，仍从办公室原键盘一侧开始。
        int site = Room.Current == Course.Computer ? 14 : Seating.Site(Restaurant.Layout, _table);
        if (site == 0)
        {
            SetStation(station, site);
            return;
        }
        if (LayoutDrills.TryFocus(Rat, site))
        {
            LabelWall(station, site);
            return;
        }
        var point = Restaurant.Place(site);
        // 练习入口也要落在原生窄台面上。办公室电脑沿原键盘方向接近。
        var turn = Restaurant.Rotation(site);
        var offset = site switch
        {
            1 => new Vector3(.76f, 0, 0),
            9 when _table == 2 => new Vector3(-.17f, .11f, .11f),
            9 => new Vector3(-.23f, 0, .08f),
            12 => new Vector3(-.37f, 0, .025f),
            14 => turn * new Vector3(-.24f, 0, .75f),
            _ => turn * Vector3.forward * (_table == 0 ? .76f : .35f)
        };
        // 茶几朝向最近的烛台。电话尽量把按键和背墙上的号码便签一起收入视野。
        var aim = site switch
        {
            1 => new Vector3(.5449f, .0256f, -.0155f),
            7 or 10 when _table == 2 => Vector3.up * .19f,
            9 when _table == 2 => new Vector3(-.05f, .242f, -.07f),
            9 when _table == 3 => Vector3.up * .085f,
            _ => Vector3.up * .07f
        };
        FaceRat(Rat, point + offset + Vector3.up * .125f, point + aim);
        SetStation(station, site);
        GameCamera.instance.HardsetPosition();
    }

    public static void ToCage()
    {
        if (Chef.IsControlled)
            FaceChef(Outside(.85f), Room.Current == Course.Listening && !Chef.HeldRat
                ? DoorPoint() : Cage.RatTargetTransform.position);
        else if (!Rat.IsHeldByChef)
            FaceRat(Rat, Outside(.19f), DoorPoint());
        GameCamera.instance.HardsetPosition();
        if (Room.Current != Course.Listening)
            Room.Toast(Room.Lessons["cage.arrived"]);
    }

    internal static void FaceInjuredPartner(RatController partner)
    {
        // 沿用鼠夹课救援者的站距，给两只鼠留出碰撞间隙。
        var spot = Floor(_center + Vector3.right * 1.4f + Vector3.back * .66f);
        FaceRat(partner, spot, spot + Vector3.forward);
        partner.StunTimer = 30f;
        partner.RatStateVar.Value = RatController.RatState.Stunned;
        Physics.SyncTransforms();
        var goal = partner.CharacterController.bounds.center;
        FaceRat(Rat, Floor(goal + Vector3.forward * (Rat.MaxInteractDistance * .94f)), goal);
        BeginAim(goal);
        SnapView();
    }

    private static void Hold(RatController rat)
    {
        if (rat.EnteredObject)
            return;
        rat.GetComponentInChildren<RatPickupInteractable>(true).PickUpRatServerRpc(new(rat), new(Chef));
    }

    internal static void TradeBody()
    {
        if (!Projection.Active)
            return;
        var helper = Mice[3];
        FaceRat(helper, Floor(new Vector3(-3.65f, 0, -2.7f)), _center);
        if (Swap.Exchange(helper, Rat))
            Room.Toast(Room.Lessons["swap.body"]);
    }

    internal static void GiveCheese()
    {
        if (Chef.IsHoldingItem)
            return;
        var cheese = Object.FindObjectsByType<PickUpInteractable>(FindObjectsSortMode.None)
            .First(item => item.IsSpawned && !item.HeldBy && item.HoldableByChef && item.ItemId == "cheese");
        cheese.StartInteract(Chef);
    }

    public static void Assist(Course course)
    {
        if (TrainingRules.PuppetCourse(course))
        {
            TryPuppetGrab();
            return;
        }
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
            FaceRat(Rat, GlideDrop, new Vector3(-1f, 1.8f, -5f));
            if (Room.Current == Course.Flight)
                FlightPitchCourse.ResetLaunch(Rat, airborne: true);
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
            Moving = !Moving;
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

    private static void MoveOnFloor(CharacterController controller, Vector3 point, float speed)
    {
        var move = Vector3.ProjectOnPlane(point - controller.transform.position, Vector3.up);
        controller.Move(Vector3.ClampMagnitude(move, Time.deltaTime * speed));
    }

    private static void ObserveRelay(bool open)
    {
        if (Relay.Finished)
            return;
        var helper = Mice[3];
        Relay.Tick(Time.deltaTime, !Rat.IsInCage() && !Rat.IsHeldByChef, helper.IsInCage(), open);
        if (Relay.Finished)
        {
            Room.Toast(Relay.Won ? Room.Lessons["relay.won"] : Room.Lessons["relay.chef"]);
            return;
        }
        if (!Relay.Traded && !helper.IsInCage())
        {
            // 从正面靠近门锁，在门口稍停，沿原路折返。
            float time = Mathf.PingPong(Relay.Elapsed, 2.6f);
            var point = time < 1.6f ? Vector3.Lerp(_approach, _exit, time / 1.6f)
                : Vector3.Lerp(_exit, _doorstep, (time - 1.6f) / .5f);
            MoveOnFloor(helper.CharacterController, point, 1.6f);
        }
        if (Relay.Traded && open && Time.time - _openedAt >= .3f)
            MoveOnFloor(helper.CharacterController, _exit, 1.6f);

        // 陪练只负责标出追兵接近，不替真人执行抓取，也不改变技能和计分。
        var target = Vector3.Lerp(_chefStart, _doorstep, Relay.Elapsed / RescueRelay.Seconds);
        MoveOnFloor(Chef.CharacterController, target, 1f);
    }

    internal static void SwitchSide() => SwitchSide(Rat);

    internal static void SwitchSide(RatController mouse)
    {
        PlayerController from = Chef.IsControlled ? Chef : mouse;
        PlayerController to = from == Chef ? mouse : Chef;
        // 切回厨师只交还输入，仍在本局的陪练保留自己的练习席位。
        from.ControllingClientIdVar.Value = Room.SeparateSeats && from == mouse ? VesselSeat : RatStatus.Parked;
        to.ControllingClientIdVar.Value = _game.NetworkManagerReal.LocalClientId;
        if (from == Chef)
            _aimUntil = 0;
        SnapView();
    }

    // 练习鼠的头顶名字和原版完成通知都读 UserNameVar。切语言时只更新本机假名。
    private static string _nameLanguage;
    private static void SetPracticeNames()
    {
        _nameLanguage = TextTable.Language;
        Chef.UserNameVar.Value = Room.Lessons["actor.chef"];
        for (int i = 0; i < Mice.Length; i++)
            if (Mice[i] && Mice[i].IsSpawned)
                Mice[i].UserNameVar.Value = i == 0 ? Room.Lessons["actor.millet"] : Room.Lessons.Format("actor.partner", i);
        if (Vessel && Vessel.IsSpawned)
            Vessel.UserNameVar.Value = Room.Lessons["actor.ally"];
        foreach (var body in OldBodies)
            if (body && body.IsSpawned)
                body.UserNameVar.Value = Room.Lessons["actor.millet"];
    }

    public static void Observe(bool playing)
    {
        if (_attempted == Time.frameCount)
            return;
        _attempted = Time.frameCount;
        if (_nameLanguage != TextTable.Language)
            SetPracticeNames();
        if (playing && Room.Current == Course.TwinOvens)
            TwinOvens.Tick();
        if (playing && Room.Current == Course.Escort)
            ObserveEscort();
#if RATLAB_TEST_ROOM
        if (playing && Room.Current == Course.Capture)
            RescueDrill.Observe();
#endif
        if (playing && Room.Current == Course.Traps)
            ObserveTraps();
        bool open = Door.IsOpenVar.Value;
        if (open && !_wasOpen)
            _openedAt = Time.time;
        _wasOpen = open;
        if (Relay != null && playing)
            ObserveRelay(open);
        if (open && Room.Current is Course.Rescue or Course.Wisp or Course.LockTrap)
        {
            for (int i = 1; i < Mice.Length; i++)
            {
                var mouse = Mice[i];
                if (!TrainingRules.InCage(Room.Current, i) || mouse.IsControlled || mouse.IsHeldByChef ||
                    Time.time - _openedAt < .30f + .28f * i)
                    continue;
                var goal = _exit + CageOffset(i, .2f);
                MoveOnFloor(mouse.CharacterController, goal, 1.6f);
            }
        }
        if (Time.time < _aimUntil)
        {
            if (!playing || Steering())
                _aimUntil = 0;
            else if (Chef.IsControlled)
            {
                var target = Room.Current is Course.Capture or Course.ClosingTime && !Chef.HeldRat
                    ? Rat.CharacterController.transform.position : _aimPoint;
                AimChef(target);
            }
            else if (Room.Current is Course.Sudoku or Course.Rescue or Course.Wisp)
            {
                Vector3 goal = Room.Current switch
                {
                    Course.Rescue => DoorPoint(),
                    Course.Wisp => _aimPoint,
                    _ => Board.transform.position
                };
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
        if (_challenge != null && !_challenge.Finished && Application.isFocused)
        {
            _challenge.Tick(Time.deltaTime, CageCount);
            if (_challenge.Won)
                _best = Mathf.Min(_best, _challenge.Elapsed);
            if (_challenge.Finished)
                Room.Toast(ChallengeText);
        }
        if (_autoListen > 0 && Time.time >= _autoListen)
        {
            _autoListen = 0;
            bool first = Jobs.State(Chef).Cue != Cue.Heard;
            if (Room.TryChefSkill() && first)
                _autoListen = Time.time + RoleRuntime.Number(ChefStyle.Listen, EchoChef.Warning) + RoleRuntime.Number(ChefStyle.Listen, EchoChef.Scan) + 1.25f;
        }
    }

    // Use the same friction, collisions and horizontal velocity report as a normal player.
    internal static void MoveDummy(RatController rat)
    {
        if (Room.Current != Course.Listening || !Moving || Mice == null || rat != Rat ||
            rat.IsControlled || rat.IsHeldByChef || rat.IsInCage() || rat.IsStunnedOrDead())
            return;
        if (Jobs.State(rat).Cue == Cue.Rooted)
        {
            rat.Velocity.x = rat.Velocity.z = 0;
            return;
        }
        float offset = rat.CharacterController.transform.position.x - _runOrigin.x;
        if (Mathf.Abs(offset) > 1.35f)
            _runDirection = -Mathf.Sign(offset);
        rat.Velocity += Vector3.right * (_runDirection * rat.Movement.Acceleration * Time.fixedDeltaTime);
        rat.FirstPersonCameraPosition.rotation = Quaternion.LookRotation(Vector3.right * _runDirection);
    }
}

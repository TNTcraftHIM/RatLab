using RatLab.Rooms;
using UnityEngine;

namespace RatLab.Practice;

internal static class AnnexLab
{
    internal static int Index { get; private set; }
    private static bool _store;
#if RATLAB_TEST_ROOM
    public static string Title => AnnexTour.Current.Title;
    public static (string Goal, string Hint) Lesson => (Title, AnnexTour.Hint(AnnexTour.Current));

    internal static void Start()
    {
        if (!AnnexTour.Active)
            throw new System.InvalidOperationException("The selected annex or divider was not built.");
        Index = AnnexTour.Index;
        _store = false;
        Position();
    }

    public static void Select(int index, int spot) => AnnexTour.Select(index + 1);
    public static void Next() => AnnexTour.Next();
#else
    private static int _spot;
    private static readonly int[] Previous = { -1, -1 };
    private static (int Count, float At, PlayerController Who) _before;
    private static int Passage => Index >= 2 ? Index + 1 : 0;
    public static string Title => Passage switch
    {
        3 => Room.Lessons["annex.sorting"],
        4 => Room.Lessons["annex.rotated-stock"],
        5 => Room.Lessons["annex.rotated-office"],
        _ => Index == 0 ? Room.Lessons["annex.stock"] : Room.Lessons["annex.office"]
    };
    public static (string Goal, string Hint) Lesson
    {
        get
        {
            bool chef = Exercises.Chef.IsControlled;
            string hint = chef ? Room.Lessons["annex.chef"] : Passage != 0 ?
                Room.Lessons["annex.rat"] : Room.Lessons["annex.bell"];
            if (Passage == 3)
                return (chef ? Room.Lessons["annex.switch"] : Room.Lessons["annex.duck"], hint);
            if (Passage != 0)
                return (Passage == 4 ? Room.Lessons["annex.detour"] : Room.Lessons["annex.desk-route"], hint);
            if (chef)
                return (Room.Lessons["annex.intercept"], hint);
            var bell = RoomStations.Bell;
            return (bell.IsCompleted ? Room.Lessons["annex.return"] :
                Vector3.Distance(Exercises.Mice[0].CharacterController.transform.position, bell.transform.position) < .45f
                    ? Room.Lessons.Prompt("bell.ring", PracticeHud.UseKey) :
                Index == 0 ? Room.Lessons["annex.low"] :
                _spot == 0 ? Room.Lessons["annex.table"] : _spot == 1 ? Room.Lessons["annex.cabinet"] : Room.Lessons["annex.desk"], hint);
        }
    }

    internal static void Start()
    {
        _store = false;
        if (Passage != 0)
        {
            NativeAnnex.BuildPassage(Passage);
            Room.Trace($"Annex {Passage} · {Title} · original bell");
            Position();
            return;
        }
        NativeAnnex.Build(Index == 1, _spot);
        Room.Trace($"Annex {Index + 1} · {Title} · bell {_spot}");
        Previous[Index] = _spot;
        var bell = RoomStations.Bell;
        _before = (bell.RingTimesVar.Value, bell.LastRingTimeVar.Value, bell.CompletedBy);
        bell.RingTimesVar.Value = 0;
        bell.LastRingTimeVar.Value = 0f;
        bell.CompletedBy = null;
        Position();
    }

    public static void Select(int index, int spot)
    {
        Index = index;
        _spot = spot;
        Room.Select(Course.Annex);
    }

    public static void Next()
    {
        // 练习时换一种房间，落点只从该房已经验过的家具中抽。
        int room = (Index + 1) % 5;
        if (room >= 2)
        {
            Select(room, 0);
            return;
        }
        int last = Previous[room];
        int spot = last < 0 ? Random.Range(0, NativeAnnex.Slots) :
            (last + Random.Range(1, NativeAnnex.Slots)) % NativeAnnex.Slots;
        Select(room, spot);
    }
#endif

    public static void Focus()
    {
        _store = !_store;
        Position();
    }

    public static void SwitchSide()
    {
        Exercises.SwitchSide();
        Position();
    }

    private static void Position()
    {
        var center = _store ? NativeDoorways.Store : NativeDoorways.Office;
        var heading = _store ? Vector3.left : Vector3.back;
        var rat = Exercises.Mice[0];
        var chef = Exercises.Chef;
        var pos = center - heading * 1.45f;
#if RATLAB_TEST_ROOM
        if (AnnexTour.Screen != 0)
        {
            (pos, heading) = AnnexTour.ScreenApproach(_store, chef.IsControlled);
            heading.Normalize();
        }
#endif
        if (chef.IsControlled)
        {
            if (!rat.IsHeldByChef && !rat.EnteredObject && !rat.IsInCage())
                rat.TeleportTo(new Vector3(-3f, .125f, -8.5f), Quaternion.identity);
            float feet = chef.CharacterController.height * .5f - chef.CharacterController.center.y;
            Exercises.PlaceChef(pos + Vector3.up * (feet + .04f), heading, 7);
        }
        else
        {
            Exercises.PlaceChef(new Vector3(-3, 1.25f, -8.5f), Vector3.forward, 0);
            if (!rat.IsInCage() && !rat.IsHeldByChef && !rat.EnteredObject)
                rat.TeleportTo(pos + Vector3.up * .125f, Quaternion.LookRotation(heading + Vector3.up * .09f));
        }
        Physics.SyncTransforms();
        GameCamera.instance.HardsetPosition();
    }

    public static void Bell()
    {
        var rat = Exercises.Mice[0];
        if (Index >= 2 || NativeAnnex.Spot < 0 || !RoomStations.Bell || !rat.IsControlled ||
            rat.IsInCage() || rat.IsHeldByChef || rat.EnteredObject)
            return;
        var point = RoomStations.Bell.transform.position;
        var face = NativeAnnex.Approach(Index, NativeAnnex.Spot);
        rat.TeleportTo(point - face * .245f + Vector3.up * .124f, Quaternion.LookRotation(face + Vector3.down * .3f));
        GameCamera.instance.HardsetPosition();
    }

#if RATLAB_TEST_ROOM
    internal static void End() => AnnexTour.Reset();
#else
    internal static void End()
    {
        var bell = RoomStations.Bell;
        if (bell && bell.IsSpawned && bell.IsServer)
        {
            bell.RingTimesVar.Value = _before.Count;
            bell.LastRingTimeVar.Value = _before.At;
            bell.CompletedBy = _before.Who;
        }
        NativeAnnex.Clear();
    }
#endif
}

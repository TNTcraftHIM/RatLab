using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RatLab.Advanced;

/// <summary>房主只在纸面上采样。撕票事件沿用放置者与放置时间，不带触发者或坐标。</summary>
internal static class Ticket
{
    private const float Reach = .8f;
    private const double Rejected = -1;
    private static readonly int Walls = LayerMask.GetMask("Default", "DontPush", "Cage");
    private static readonly int Ground = LayerMask.GetMask("Default", "DontPush");
    private static readonly RaycastHit[] Floors = new RaycastHit[16];
    private static readonly HashSet<ulong> Touching = new();
    private static Collider[] _hits = new Collider[64];
    private static TicketRules _ticket = new();
    private static GameObject _paper;
    private static Vector3 _center;
    private static Quaternion _rotation;

    public static bool Begin(ChefController chef)
    {
        if (!chef || !chef.IsServer || !chef.IsSpawned || chef.IsHoldingItem || !chef.CharacterController)
            return false;
        double now = chef.NetworkManager.ServerTime.Time;
        float yaw = chef.CharacterController.transform.eulerAngles.y;
        if (!TryFloor(chef.CharacterController, Quaternion.Euler(0, yaw, 0), out var point))
        {
            Session.Emit(new Cast { Kind = EffectKind.Ticket, Actor = chef.NetworkObjectId, Start = Rejected },
                chef.OwnerClientId);
            return false;
        }
        Session.Emit(new Cast
        {
            Kind = EffectKind.Ticket,
            Actor = chef.NetworkObjectId,
            Start = now,
            X = point.x,
            Y = point.y,
            Z = point.z,
            Yaw = yaw
        });
        return _ticket.Open && _ticket.Start == now && _ticket.Actor == chef.NetworkObjectId;
    }

    public static void Apply(Cast cast)
    {
        var game = GameManager.instance;
        if (!game)
            return;
        if (cast.Kind == EffectKind.Torn)
        {
            if (!_ticket.End(cast.Actor, cast.Start))
                return;
            RemovePaper();
            if (IsLocalChef(cast.Actor))
                NativeHud.Say(Words.Events["ticket.trip"], 2f);
            return;
        }
        if (cast.Kind != EffectKind.Ticket)
            return;
        if (cast.Start == Rejected)
        {
            if (IsLocalChef(cast.Actor))
                NativeHud.Say(Words.Events["ticket.flat"]);
            return;
        }
        if (!_ticket.Place(cast.Actor, cast.Start, game.NetworkManager.ServerTime.Time))
            return;

        RemovePaper();
        _center = new Vector3(cast.X, cast.Y, cast.Z);
        _rotation = Quaternion.Euler(0, cast.Yaw, 0);
        if (game.IsServer)
        {
            Sample(game);
            _ticket.Seed(Touching);
        }
        _paper = TicketPaper.Show(_center, _rotation, cast.Start + TicketRules.Seconds);
        if (IsLocalChef(cast.Actor))
            NativeHud.Say(Words.Events["ticket.ok"]);
    }

    private static bool IsLocalChef(ulong actor) =>
        GameManager.instance.GetControlledPlayerController() is ChefController chef &&
        chef.IsOwner && chef.IsSpawned && chef.NetworkObjectId == actor;

    public static bool Tick()
    {
        if (!_ticket.Open)
            return false;
        var game = GameManager.instance;
        if (!game || !game.IsServer)
            return false;
        double now = game.NetworkManager.ServerTime.Time;
        if (_ticket.Expired(now))
        {
            _ticket.End(_ticket.Actor, _ticket.Start);
            RemovePaper();
            return false;
        }
        Sample(game);
        if (!_ticket.NewContact(Touching, now))
            return false;
        Session.Emit(new Cast { Kind = EffectKind.Torn, Actor = _ticket.Actor, Start = _ticket.Start });
        return true;
    }

    public static void Reset()
    {
        RemovePaper();
        _ticket = new TicketRules();
        Touching.Clear();
        System.Array.Clear(_hits, 0, _hits.Length);
    }

    private static void RemovePaper()
    {
        if (_paper)
        {
            _paper.SetActive(false);
            Object.Destroy(_paper);
        }
        _paper = null;
    }

    private static void Sample(GameManager game)
    {
        Touching.Clear();
        var inverse = Quaternion.Inverse(_rotation);
        foreach (var rat in game.RatControllers)
        {
            if (!rat || !rat.CharacterController)
                continue;
            var body = rat.CharacterController;
            var scale = body.transform.lossyScale;
            var foot = inverse * (Foot(body) - _center);
            float radius = body.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
            if (TicketRules.Foot(foot.x, foot.y, foot.z, radius) && RatStatus.CanLocate(rat))
                Touching.Add(rat.NetworkObjectId);
        }
        int count = Overlap(_center + Vector3.up * .018f,
            new Vector3(TicketRules.HalfWidth, .025f, TicketRules.HalfDepth), _rotation, Physics.AllLayers);
        for (int i = 0; i < count; i++)
        {
            var body = _hits[i].attachedRigidbody;
            if (body && body.TryGetComponent<PickUpInteractable>(out var item) && item.IsSpawned && !item.HeldBy)
                Touching.Add(item.NetworkObjectId);
        }
    }

    private static Vector3 Foot(CharacterController body)
    {
        var point = body.transform.TransformPoint(body.center);
        point.y -= body.height * Mathf.Abs(body.transform.lossyScale.y) * .5f;
        return point;
    }

    private static bool TryFloor(CharacterController body, Quaternion rotation, out Vector3 center)
    {
        center = Foot(body);
        if (!Floor(center, out var origin))
            return false;
        var forward = rotation * Vector3.forward;
        var right = rotation * Vector3.right;
        center = origin + forward * Reach;
        // 只在起手探路。脚下、前方及纸的两条长边须连续等高，墙角和断台都不跨。
        for (int i = 1; i <= 8; i++)
            if (!Level(origin + forward * (Reach * i / 8)))
                return false;
        for (int i = -8; i <= 8; i++)
        {
            var p = center + right * (TicketRules.HalfWidth * i / 8);
            if (!Level(p + forward * TicketRules.HalfDepth) || !Level(p - forward * TicketRules.HalfDepth))
                return false;
        }
        return Clear((origin + center) * .5f, new Vector3(.075f, .1f, Reach * .5f), rotation) &&
            Clear(center, new Vector3(TicketRules.HalfWidth, .1f, TicketRules.HalfDepth), rotation);
    }

    private static bool Clear(Vector3 center, Vector3 half, Quaternion rotation)
    {
        int count = Overlap(center + Vector3.up * (half.y + .012f), half, rotation, Walls);
        for (int i = 0; i < count; i++)
        {
            var hit = _hits[i];
            if (!hit.GetComponentInParent<PickUpInteractable>() && !hit.GetComponentInParent<PlayerController>())
                return false;
        }
        return true;
    }

    private static int Overlap(Vector3 center, Vector3 half, Quaternion rotation, int mask)
    {
        int count;
        while ((count = Physics.OverlapBoxNonAlloc(center, half, _hits, rotation, mask,
            QueryTriggerInteraction.Ignore)) == _hits.Length)
            System.Array.Resize(ref _hits, _hits.Length * 2);
        return count;
    }

    private static bool Level(Vector3 p) => Floor(p, out var ground) && Mathf.Abs(p.y - ground.y) <= .008f;

    private static bool Floor(Vector3 point, out Vector3 floor)
    {
        int count = Physics.RaycastNonAlloc(point + Vector3.up * .12f, Vector3.down, Floors, .25f,
            Ground, QueryTriggerInteraction.Ignore);
        floor = point;
        float nearest = float.PositiveInfinity;
        for (int i = 0; i < count; i++)
        {
            var hit = Floors[i];
            if (hit.rigidbody || hit.normal.y < .995f || hit.distance >= nearest)
                continue;
            floor = hit.point;
            nearest = hit.distance;
        }
        return nearest < float.PositiveInfinity;
    }
}

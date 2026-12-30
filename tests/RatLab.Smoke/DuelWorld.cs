using System;
using System.Runtime.CompilerServices;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

// Independent sphere contacts along an arbitrary ray. Return them in scene order, as Unity
// does not guarantee nearest-first ordering for Physics.RaycastNonAlloc.
public static class GunRange
{
    public const int Layer = 1 << 8;
    public static Collider[] Objects;

    public static int Cast(Vector3 origin, Vector3 direction, RaycastHit[] hits, float distance, int mask,
        QueryTriggerInteraction triggers, float sweep = 0)
    {
        int count = 0;
        var dir = direction.normalized;
        foreach (var obj in Objects)
        {
            if ((mask & (1 << obj.gameObject.layer)) == 0 || obj.isTrigger && triggers == QueryTriggerInteraction.Ignore)
                continue;
            var delta = obj.bounds.center - origin;
            float projection = Vector3.Dot(delta, dir);
            float radius = obj.bounds.extents.x + sweep;
            float square = radius * radius - (delta.sqrMagnitude - projection * projection);
            if (square < 0)
                continue;
            float entry = projection - Mathf.Sqrt(square);
            if (entry < 0 || entry > distance)
                continue;
            var center = origin + dir * entry;
            var normal = (center - obj.bounds.center).normalized;
            hits[count++] = new RaycastHit { collider = obj, distance = entry, point = center - normal * sweep, normal = normal };
            if (count == hits.Length)
                break;
        }
        return count;
    }
}

public sealed class PrefabManager : Component
{
    public static readonly PrefabManager instance = new();
    public GameObject SmokeEatParticlesPrefab = new("SmokeEatParticles");
    public readonly GunInteractable GunPrefab = new();
    public readonly BulletInteractable BulletPrefab = new();
    public readonly NetworkObject RatObject = new();
}

// The pickup, shooting and reload scripts share one native network object. Mirror the calls
// from the stock GunInteractable and count entry to the lethal/score-awarding server path.
public sealed class GunInteractable : Interactable
{
    public static GunInteractable[] InScene = Array.Empty<GunInteractable>();
    public readonly V<int> BulletCountVar = new();
    public LayerMask ShootMask = new() { value = GunRange.Layer };
    private readonly PickUpInteractable myPickupInteractable;
    private PlayerController lastHeldBy;
    public PickUpInteractable Pickup => myPickupInteractable;
    public readonly ReloadGunInteractable Reload;
    public readonly Rigidbody Body;
    public readonly NetworkTransform Sync;
    public int StockShots, Effects, EquipAwards;
    public Transform MuzzleflashTransform = new(), GunFront = new();
    public Light MuzzleflashLight = new();
    public LineRenderer GunTrailRenderer = new() { positionCount = 2 };
    public FMODUnity.EventReference ShootSound = FMODUnity.RuntimeManager.GunShot;
    private Material gunTrailMaterial = new();
    private float muzzleTime;
    public float MuzzleTime => muzzleTime;
    public float TrailAlpha => gunTrailMaterial.color.a;

    // Finish the visual fade without making the next replay inherit a lit muzzle from the host.
    public void Fade()
    {
        muzzleTime = MuzzleflashLight.intensity = 0;
        MuzzleflashTransform.localScale = Vector3.zero;
        var color = gunTrailMaterial.color;
        color.a = 0;
        gunTrailMaterial.color = color;
    }

    public GunInteractable(ulong id = 0)
    {
        NetworkObjectId = id;
        myPickupInteractable = new PickUpInteractable { NetworkObjectId = id, Gun = this, transform = transform };
        Reload = new ReloadGunInteractable { NetworkObjectId = id, Gun = this, transform = transform };
        Body = new Rigidbody { transform = transform };
        Sync = new NetworkTransform { Owner = transform, CanCommitToTransform = true };
    }

    public void SetOwner(ulong id)
    {
        OwnerClientId = Reload.OwnerClientId = Pickup.OwnerClientId = id;
        IsOwner = Reload.IsOwner = Pickup.IsOwner = id == NetworkManager.LocalClientId;
        Sync.CanCommitToTransform = IsOwner;
    }

    public bool TryGetComponent<T>(out T value) where T : class => (value = Pickup as T ?? Reload as T) != null;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public void Update()
    {
        if (IsOwner && Pickup.HeldBy != lastHeldBy && Pickup.HeldBy == GameManager.instance.GetControlledPlayerController())
            EquipAwards++;
        lastHeldBy = Pickup.HeldBy;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public override string GetText(PlayerController po) => "interact_shoot".Translate(LocParam.Plural("amount", BulletCountVar.Value));

    [MethodImpl(MethodImplOptions.NoInlining)]
    public override void CompleteInstantInteraction(PlayerController po)
    {
        if (BulletCountVar.Value > 0)
        {
            var ray = GameCamera.instance.Cam.ViewportPointToRay(new Vector3(.5f, .5f));
            ShootServerRpc(ray.origin, ray.direction, po.OwnerClientId);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public void ShootServerRpc(Vector3 origin, Vector3 direction, ulong clientId)
    {
        StockShots++;
        if (IsServer)
            BulletCountVar.Value--;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public void GunEffectClientRpc(Vector3 hitTarget)
    {
        Effects++;
        // The stock client RPC writes the trail, timer, light, shake and shot sound in one call.
        muzzleTime = .05f;
        MuzzleflashLight.intensity = 30;
        GunTrailRenderer.SetPosition(0, GunFront.position);
        GunTrailRenderer.SetPosition(1, hitTarget);
        var color = gunTrailMaterial.color;
        color.a = 1;
        gunTrailMaterial.color = color;
        GameCamera.instance.Screenshake = .3f;
        ShootSound.Play(GunFront.position);
    }
}

public sealed class ReloadGunInteractable : Interactable
{
    public GameObject gameObject => Gun.Pickup.gameObject;
    public GunInteractable Gun;
    public int Loads;
    public void PlayLoadGunSoundClientRpc() => Loads++;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public void LoadGunServerRpc(NetworkBehaviourReference bulletReference)
    {
        if (!IsServer || !bulletReference.TryGet(out PickUpInteractable bullet))
            return;
        Gun.BulletCountVar.Value++;
        if (bullet.HeldBy)
            bullet.Drop(bullet.HeldBy);
        bullet.IsSpawned = false;
        PlayLoadGunSoundClientRpc();
    }
}

public sealed class BulletInteractable : Interactable
{
    public static readonly System.Collections.Generic.List<BulletInteractable> Spawned = new();
    public readonly GameObject gameObject = new();
    private readonly PickUpInteractable _pickup = new();
    public T GetComponent<T>() where T : class => _pickup as T;
    public BulletInteractable NetworkObject => this;
    public void Spawn(bool destroyWithScene)
    {
        Spawned.Add(this);
        IsSpawned = true;
        _pickup.transform = transform;
    }
}

public sealed class RatEnterable : Interactable
{
    public readonly PickUpInteractable Pickup = new();
    public RatEnterable() => Pickup.Bowl = this;
    public Vector3 HoldOffset;
    public RatController EnteredBy { get; set; }
    public int LeaveCalls;

    public static RatEnterable Spawn(ulong id, Vector3 point)
    {
        var bowl = new RatEnterable { NetworkObjectId = id };
        bowl.transform.position = point;
        bowl.Pickup.transform = bowl.transform;
        bowl.Pickup.ItemId = "bowl";
        bowl.Pickup.NetworkObjectId = id;
        bowl.NetworkManager.SpawnManager.SpawnedObjects.Add(id, new NetworkObject { Child = bowl });
        return bowl;
    }

    public override bool CanBeInteractedBy(PlayerController po) => po is RatController rat &&
        !Pickup.HeldBy && (!EnteredBy || EnteredBy == rat) && !rat.HeldObject;

    // The native RPCs update both links and transfer the container itself.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void LetRatEnterServerRpc(NetworkBehaviourReference ratReference)
    {
        if (!IsServer || !ratReference.TryGet(out RatController rat))
            return;
        rat.EnteredObject = this;
        EnteredBy = rat;
        OwnerClientId = rat.OwnerClientId;
        Pickup.OwnerClientId = OwnerClientId;
        IsOwner = OwnerClientId == NetworkManager.LocalClientId;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public void LetRatLeaveServerRpc()
    {
        LeaveCalls++;
        if (!IsServer || !EnteredBy)
            return;
        EnteredBy.EnteredObject = null;
        EnteredBy = null;
        OwnerClientId = NetworkManager.ServerClientId;
        Pickup.OwnerClientId = OwnerClientId;
        IsOwner = OwnerClientId == NetworkManager.LocalClientId;
    }
}

using System;
using System.Collections.Generic;
using BepInEx;
using RatLab.API;
using UnityEngine;

namespace Example.VehicleBase;

/// <summary>外部载具扩展注册时提供的最小规格说明。</summary>
public sealed class VehicleSpec
{
    private readonly Func<string> _getTitle;

    public VehicleSpec(string id, Func<string> getTitle, Func<bool> isEnabled, Func<int> rideSeconds)
    {
        if (string.IsNullOrWhiteSpace(id))
            throw new ArgumentException("Provide a non-empty vehicle ID.", nameof(id));

        Id = id;
        _getTitle = getTitle ?? throw new ArgumentNullException(nameof(getTitle));
        IsEnabled = isEnabled ?? throw new ArgumentNullException(nameof(isEnabled));
        RideSeconds = rideSeconds ?? throw new ArgumentNullException(nameof(rideSeconds));
    }

    public string Id { get; }
    public string Title => _getTitle();
    public Func<bool> IsEnabled { get; }
    public Func<int> RideSeconds { get; }
}

/// <summary>供外部载具扩展登记，并在房主端通过 <see cref="Round.Occupy"/> 管理乘车占用。</summary>
public static class Vehicles
{
    private const Situation BlockedSituations =
        Situation.Away | Situation.Held | Situation.Caged | Situation.Trapped | Situation.Ghost;

    private static readonly List<Entry> Entries = new();
    private static readonly List<Seat> Seats = new();

    private static object _host;
    private static Func<bool> _enabled;
    private static Func<int> _maxSeconds;
    private static Action<string> _log;

    internal static int Count
    {
        get
        {
            int count = 0;
            for (int i = 0; i < Entries.Count; i++)
                if (Entries[i].Plugin && Entries[i].Plugin.isActiveAndEnabled)
                    count++;
            return count;
        }
    }

    internal static void Attach(object host, Func<bool> enabled, Func<int> maxSeconds, Action<string> log)
    {
        _host = host;
        _enabled = enabled;
        _maxSeconds = maxSeconds;
        _log = log;
    }

    internal static void Detach(object host)
    {
        if (!ReferenceEquals(_host, host))
            return;
        _host = null;
        _enabled = null;
        _maxSeconds = null;
        _log = null;
        DismountAll();
    }

    /// <summary>注册一辆外部载具。释放返回的句柄会注销该载具并让车上的老鼠下车。</summary>
    public static IDisposable Register(BaseUnityPlugin plugin, VehicleSpec spec)
    {
        if (!plugin)
            throw new ArgumentNullException(nameof(plugin));
        if (spec == null)
            throw new ArgumentNullException(nameof(spec));
        if (Entries.Exists(entry => string.Equals(entry.Spec.Id, spec.Id, StringComparison.Ordinal)))
            throw new InvalidOperationException($"Vehicle '{spec.Id}' is already registered.");

        var entry = new Entry(plugin, spec);
        Entries.Add(entry);
        return new Registration(entry);
    }

    /// <summary>
    /// 房主端让老鼠上车，并调用 <see cref="Round.Occupy"/> 标记为 <see cref="Situation.Away"/>。
    /// 乘车期间该鼠无法施放职业技能，其他职业也无法选中它。
    /// </summary>
    public static bool TryBoard(RatController rat, string vehicleId, float? seconds = null)
    {
        if (!Round.Active || !rat || !rat.IsSpawned || rat.IsStunnedOrDead())
            return false;
        if (string.IsNullOrEmpty(vehicleId) || _enabled == null || !_enabled())
            return false;

        Entry entry = FindEntry(vehicleId);
        if (entry == null || !IsEntryActive(entry))
            return false;

        if (IsSeated(rat) || (Round.SituationOf(rat) & BlockedSituations) != 0)
            return false;

        float requested = seconds ?? entry.Spec.RideSeconds();
        if (float.IsNaN(requested) || float.IsInfinity(requested) || requested <= 0f)
            return false;

        int cap = _maxSeconds?.Invoke() ?? VehicleBasePlugin.DefaultMaxRideSeconds;
        float duration = cap > 0 ? Mathf.Min(requested, cap) : requested;

        // 上方已校验 rat 非空且在场，满足 Round.Occupy 对空参抛异常的约束。
        IDisposable occupation = Round.Occupy(rat);
        Seats.Add(new Seat(rat, entry.Spec.Id, occupation, Time.time + duration));
        _log?.Invoke(VehicleBasePlugin.FormatBoard(rat.OwnerClientId, entry.Spec.Title, duration));
        return true;
    }

    /// <summary>让老鼠下车，释放保存的 <see cref="Round.Occupy"/> 句柄并移除座位记录。</summary>
    public static bool Dismount(RatController rat)
    {
        if (rat is null)
            return false;
        for (int i = Seats.Count - 1; i >= 0; i--)
        {
            if (!ReferenceEquals(Seats[i].Rat, rat))
                continue;
            DismountAt(i);
            return true;
        }
        return false;
    }

    public static bool IsSeated(PlayerController player) => SeatedVehicle(player) != null;

    public static string SeatedVehicle(PlayerController player)
    {
        if (!player || !player.IsSpawned)
            return null;
        for (int i = 0; i < Seats.Count; i++)
            if (ReferenceEquals(Seats[i].Rat, player))
                return Seats[i].VehicleId;
        return null;
    }

    internal static VehicleSpec FirstEnabled()
    {
        for (int i = 0; i < Entries.Count; i++)
            if (IsEntryActive(Entries[i]))
                return Entries[i].Spec;
        return null;
    }

    internal static void Tick()
    {
        if (Seats.Count == 0)
            return;
        float now = Time.time;
        for (int i = Seats.Count - 1; i >= 0; i--)
        {
            Seat seat = Seats[i];
            RatController rat = seat.Rat;
            if (!rat || !rat.IsSpawned || rat.IsStunnedOrDead() || rat.IsHeldByChef || rat.IsInCage() || now >= seat.ExpiresAt)
                Dismount(rat);
        }
    }

    internal static void DismountAll()
    {
        for (int i = Seats.Count - 1; i >= 0; i--)
            DismountAt(i);
    }

    private static void DismountVehicle(string vehicleId)
    {
        for (int i = Seats.Count - 1; i >= 0; i--)
            if (string.Equals(Seats[i].VehicleId, vehicleId, StringComparison.Ordinal))
                DismountAt(i);
    }

    private static void DismountAt(int index)
    {
        Seat seat = Seats[index];
        Seats.RemoveAt(index);
        try
        {
            seat.Occupation.Dispose();
        }
        finally
        {
            _log?.Invoke(VehicleBasePlugin.FormatDismount(seat.ClientId, seat.VehicleId));
        }
    }

    private static Entry FindEntry(string vehicleId)
    {
        for (int i = 0; i < Entries.Count; i++)
            if (string.Equals(Entries[i].Spec.Id, vehicleId, StringComparison.Ordinal))
                return Entries[i];
        return null;
    }

    private static bool IsEntryActive(Entry entry) =>
        entry.Plugin && entry.Plugin.isActiveAndEnabled && entry.Spec.IsEnabled();

    private sealed class Entry
    {
        public readonly BaseUnityPlugin Plugin;
        public readonly VehicleSpec Spec;

        public Entry(BaseUnityPlugin plugin, VehicleSpec spec)
        {
            Plugin = plugin;
            Spec = spec;
        }
    }

    private sealed class Seat
    {
        public readonly RatController Rat;
        public readonly ulong ClientId;
        public readonly string VehicleId;
        public readonly IDisposable Occupation;
        public readonly float ExpiresAt;

        public Seat(RatController rat, string vehicleId, IDisposable occupation, float expiresAt)
        {
            Rat = rat;
            ClientId = rat.OwnerClientId;
            VehicleId = vehicleId;
            Occupation = occupation;
            ExpiresAt = expiresAt;
        }
    }

    private sealed class Registration : IDisposable
    {
        private readonly Entry _entry;

        public Registration(Entry entry) => _entry = entry;

        public void Dispose()
        {
            if (Entries.Remove(_entry))
                DismountVehicle(_entry.Spec.Id);
        }
    }
}

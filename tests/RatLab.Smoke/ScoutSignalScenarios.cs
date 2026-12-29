using System;
using System.Linq;
using System.Reflection;
using RatLab.Advanced;
using Unity.Netcode;
using UnityEngine;

internal static partial class Scenarios
{
    // The viewport and glow need Unity. Exercise the actual report, routing and receiver handoff.
    private static void CheckScoutSignals()
    {
        var report = _advanced.GetType().Assembly.GetType("RatLab.Advanced.Session", throwOnError: true)
            .GetMethod("ReportSight", BindingFlags.Static | BindingFlags.Public);
        void Send(ulong chef, ulong rat, double at, bool seen) => report.Invoke(null, new object[] { chef, rat, at, seen });
        byte[] Signal(ulong chef, ulong rat, double at, byte seen = 1) =>
            BitConverter.GetBytes(_epoch).Concat(BitConverter.GetBytes(chef)).Concat(BitConverter.GetBytes(rat))
                .Concat(BitConverter.GetBytes(at)).Concat(new[] { seen }).ToArray();

        EnterLobby(Time.time + 1);
        SeatPlayers(4, 4);
        StartRound(Time.time + 1, new[] { Job.Scout, Job.Scout, Job.None, Job.None }, ChefStyle.Listen);
        var observer = Snapshot(Fighter);
        var chefFrame = Snapshot(Chef);
        ulong chef = Chef.NetworkObjectId, recipient = Fighter.NetworkObjectId;
        double now = Net.ServerTime.Time;
        var sample = Signal(chef, recipient, now);
        int local = UiProbe.ScoutSight.Count, before = Bus.Sent.Count;
        Bus.Inject(1, sample);
        Bus.Inject(4, sample, TestProtocol.PreviousChannel);
        Bus.Inject(4, sample.Take(28).ToArray());
        Bus.Inject(4, Signal(chef + 1, recipient, now));
        Bus.Inject(4, Signal(chef, Scout.NetworkObjectId, now));
        Bus.Inject(4, Signal(chef, recipient, now, 2));
        foreach (double invalid in new[] { double.NaN, double.PositiveInfinity, -1, now - .35, now + .125 })
            Bus.Inject(4, Signal(chef, recipient, invalid));
        Chef.IsBotVar.Value = true;
        Bus.Inject(4, sample);
        Chef.IsBotVar.Value = false;
        Fighter.ControllingClientIdVar.Value = 999;
        Bus.Inject(4, sample);
        Fighter.ControllingClientIdVar.Value = Fighter.OwnerClientId;
        Require(Bus.Sent.Count == before && UiProbe.ScoutSight.Count == local,
            "the host rejects forged, stale, future, unassigned and uncontrolled sight reports");

        Bus.Inject(4, sample);
        Bus.Inject(4, sample);
        Bus.Inject(4, Signal(chef, Runner.NetworkObjectId, now));
        var relay = Bus.Sent.Skip(before).Single();
        Require(relay.Id == Fighter.OwnerClientId && relay.Bytes.Length == 29 && relay.Bytes.SequenceEqual(sample) &&
            relay.Channel == TestProtocol.Channel && relay.Delivery == NetworkDelivery.ReliableSequenced,
            "one 29-byte signal reaches only the controlled remote Scout and preserves the sender's time");
        Require(UiProbe.ScoutSight.Count == local + 1 && UiProbe.ScoutSight.Last() == (chef, Runner.NetworkObjectId, now, true),
            "a different Scout on the host receives the same instant independently without a loopback packet");
        Time.time += .125f;
        var dark = Signal(chef, recipient, Net.ServerTime.Time, 0);
        Bus.Inject(4, dark);
        Bus.Inject(4, sample);
        Require(Bus.Sent.Count == before + 2 && Bus.Sent.Last().Bytes.SequenceEqual(dark),
            "a later loss of sight suppresses delayed positive samples still inside the time window");

        AsGuest(Fighter, messages =>
        {
            int delivered = UiProbe.ScoutSight.Count;
            messages.Inject(4, sample);
            messages.Inject(0, Signal(chef, recipient, now - .5));
            Require(UiProbe.ScoutSight.Count == delivered, "only the current server can deliver a fresh observation");
            messages.Inject(0, relay.Bytes);
            messages.Inject(0, dark);
            Require(UiProbe.ScoutSight.Count == delivered + 2 && UiProbe.ScoutSight.Last() ==
                (chef, recipient, NetworkManager.Singleton.ServerTime.Time, false) && messages.Sent.Count == 0,
                "the Scout receives both transitions without sending a receipt or new ability action");
        }, observer, messages =>
        {
            int delivered = UiProbe.ScoutSight.Count;
            messages.Inject(0, sample);
            Require(UiProbe.ScoutSight.Count == delivered, "an observation cannot start a guest session");
        });

        AsGuest(Chef, messages =>
        {
            Send(chef, recipient, now, true);
            var outbound = messages.Sent.Single();
            Require(outbound.Id == NetworkManager.ServerClientId && outbound.Bytes.SequenceEqual(sample) &&
                outbound.Delivery == NetworkDelivery.ReliableSequenced,
                "the guest chef sends the host exactly the independently constructed observation");
        }, chefFrame);

        EnterLobby(Time.time + 1);
        SeatPlayers(3, 0);
        StartRound(Time.time + 1, new[] { Job.Scout, Job.None, Job.None }, ChefStyle.Listen);
        before = Bus.Sent.Count;
        now = Net.ServerTime.Time;
        Send(Chef.NetworkObjectId, Fighter.NetworkObjectId, now, true);
        Send(Chef.NetworkObjectId, Runner.NetworkObjectId, now, true);
        var host = Bus.Sent.Skip(before).Single();
        Require(host.Id == Runner.OwnerClientId && host.Bytes.SequenceEqual(Signal(Chef.NetworkObjectId, Runner.NetworkObjectId, now)),
            "the host chef applies the same role filter and sends no data to an ordinary rat");
        var old = host.Bytes;
        StartRound(Time.time + .0625f, new[] { Job.Scout, Job.None, Job.None }, ChefStyle.Listen);
        AsGuest(Runner, messages =>
        {
            int delivered = UiProbe.ScoutSight.Count;
            messages.Inject(0, old);
            Require(UiProbe.ScoutSight.Count == delivered, "a still-fresh observation from the last epoch cannot light the new round");
        });
    }
}

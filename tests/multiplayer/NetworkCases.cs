using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using MegaCrit.Sts2.Core.Multiplayer.Transport;
using SurpriseRaven.Hooks.Raven;
using static SurpriseRaven.Hooks.Raven.RavenSharedRecovery;

internal static class NetworkCases
{
    internal static void Run()
    {
        WireRoundTrip();
        DuplicateRequests();
        RejoinCheckpoints();
        RestoredDrag();
        PickupFence();
    }

    private static void WireRoundTrip()
    {
        var saved = new RavenSharedState { OpportunityId = 4, Round = 2, Revision = 19, CommandSequence = 3 };
        var command = new RavenSharedCommand(3, RavenSharedEffect.Obtain, 77, -1, LampFixture.Relic("RETURN"));
        saved.Command = command;
        var snap = new RavenSharedSnapshot(saved, new() { [77] = 4 }, [command], new() { [3] = "after" }, 2);
        var original = new RavenSharedMessageHooks
        {
            Epoch = Guid.NewGuid().ToString("N"), Token = Guid.NewGuid().ToString("N"), Kind = RavenSharedPacket.Snapshot,
            Serial = saved.Revision, Flag = true, Body = RavenSharedWireHooks.Encode(snap)
        };
        var writer = new PacketWriter { WarnOnGrow = false };
        original.Serialize(writer);
        var reader = new PacketReader();
        reader.Reset(writer.Buffer[..writer.BytePosition]);
        var copy = new RavenSharedMessageHooks();
        copy.Deserialize(reader);
        Program.Check(copy.Epoch == original.Epoch && copy.Token == original.Token && copy.Kind == original.Kind
            && copy.Flag && copy.Serial == original.Serial, "Native packet preserves host epoch, peer session and serial");
        Program.Check(copy.ShouldBuffer && !copy.ShouldBroadcast && copy.Mode == NetTransferMode.Reliable,
            "Requests buffer on load and stop at the host");
        var result = RavenSharedWireHooks.Decode<RavenSharedSnapshot>(copy.Body ?? throw new Exception("Missing payload"));
        Program.Check(result.Pickups[77] == 4 && result.State.Round == 2 && result.State.Command!.Sequence == 3
            && result.Missed.Single().Relic.Id?.Entry == "RETURN" && result.CompletedFingerprints[3] == "after" && result.ConfirmedPickup == 2,
            "Inventory payload, pickup counts and post-effect receipt survive the native wire");
    }

    private static void DuplicateRequests()
    {
        var receiver = new RavenSharedSession.Peer("token", 0);
        int calls = 0;
        bool Issue() { calls++; return calls == 1; }
        Program.Check(receiver.Answer(0, Issue) is null && calls == 0, "Invalid serial cannot perform an action");
        Program.Check(receiver.Answer(1, Issue) == true && receiver.Answer(1, Issue) == true && calls == 1,
            "Duplicate request reuses accepted answer");
        Program.Check(receiver.Answer(2, Issue) == false && receiver.Answer(2, Issue) == false && calls == 2,
            "Duplicate rejected request stays rejected");
        Program.Check(receiver.Answer(1, Issue) is null && calls == 2, "Late action cannot claim a newer round");
        var rebound = new RavenSharedSession.Peer("different", 3);
        Program.Check(rebound.Answer(1, () => true) == true && rebound.Applied == 3,
            "Rejoin starts a fresh request serial while keeping the native inventory cursor");
    }

    private static void RejoinCheckpoints()
    {
        static RavenSharedRecovery Replay(long cursor, long started, long seq, string image, string? end, bool host) =>
            RavenSharedRecoveryHooks.Check(cursor, started, seq, image, "before", end, host);
        Program.Check(Replay(7, 0, 8, "old", null, false) == Apply, "One missed command applies");
        Program.Check(Replay(8, 0, 8, "after", "after", true) == Uncertain, "Consumed sequence cannot replay");
        Program.Check(Replay(7, 8, 8, "before", null, false) == Apply, "Saved pre-effect inventory can resume");
        Program.Check(Replay(7, 8, 8, "after", null, false) == Wait, "Mid-effect rejoin waits for host receipt");
        Program.Check(Replay(7, 8, 8, "after", "after", false) == Confirmed, "Completed native effect is acknowledged once");
        Program.Check(Replay(7, 8, 8, "before", "before", false) == Confirmed, "Host receipt takes precedence if native snapshots compare equal");
        Program.Check(Replay(7, 8, 8, "partial", "after", false) == Uncertain, "Partial secondary effects cannot be repeated");
        Program.Check(Replay(6, 0, 8, "before", null, true) == Uncertain, "A missing sequence cannot be skipped");
        Program.Check(Replay(7, 9, 8, "before", null, true) == Uncertain, "A conflicting in-flight command is retained");
    }

    private static void RestoredDrag()
    {
        var f = new LampFixture(2);
        Program.Check(f.Drag(2), "Client owns a drag at save time");
        var restored = RavenSharedWireHooks.Decode<RavenSharedState>(RavenSharedWireHooks.Encode(f.State));
        Program.Check(RavenSharedRecoveryHooks.ReleaseRestoredDrag(restored, f) && restored.Owner is null
            && restored.StakeIndex == -1 && restored.StakeId == "" && restored.Phase == RavenSharedPhase.Open,
            "Fresh host discards the pointer lease from the previous process");
        Program.Check(restored.OpportunityId == f.State.OpportunityId && restored.Lights == f.State.Lights
            && restored.Round == f.State.Round && restored.Queue.Count == f.State.Queue.Count && f.Draws == 0
            && !RavenSharedRecoveryHooks.ReleaseRestoredDrag(restored, f), "Restoring a drag preserves the turn and queued opportunities");
        Program.Check(f.Submit(2) && !RavenSharedRecoveryHooks.ReleaseRestoredDrag(f.State, f)
            && f.State.Command is not null, "Committed stakes survive loading");
    }

    private static void PickupFence()
    {
        var fence = new RavenSharedPickupFenceHooks();
        fence.Observe("treasure");
        fence.Confirm(1);
        Program.Check(fence.Blocks("treasure") && fence.TakeRequest("treasure") == 1 && fence.TakeRequest("treasure") == 0,
            "Pickup before welcome is confirmed only by a matching host reply");
        fence.Observe("treasure");
        fence.Confirm(1);
        Program.Check(fence.Blocks("treasure") && !fence.Blocks("next") && fence.TakeRequest("treasure") == 2,
            "An earlier snapshot cannot release the gate for a later pickup, and the gate is room-local");
        fence.Confirm(2);
        Program.Check(!fence.Blocks("treasure"), "Authoritative reply releases the speculative gate independent of pickup count");
    }
}

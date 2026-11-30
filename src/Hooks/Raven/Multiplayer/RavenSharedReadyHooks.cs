using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Runs;

namespace SurpriseRaven.Hooks.Raven;

internal sealed partial class RavenSharedSession
{
    private (long Revision, string Room, bool Ready)? _lastReady;

    private void UpdatePickupFences()
    {
        if (RavenAcquisitionHooks.HasPendingSharedAcquisition) return;
        if (!IsHost)
        {
            long serial = _pickupFence.TakeRequest(RavenServiceHooks.RoomKey(Local));
            if (serial != 0) Send(RavenSharedPacket.PickupFence, serial);
            return;
        }
        foreach (var (id, peer) in _peers)
        {
            if (peer.PendingPickup <= peer.ConfirmedPickup) continue;
            peer.ConfirmedPickup = peer.PendingPickup;
            SnapshotTo(id);
        }
    }

    private void UpdateReadiness()
    {
        var state = Save.State;
        if (state.Phase != RavenSharedPhase.Idle || state.Queue.Count == 0)
        {
            _lastReady = null;
            return;
        }
        string room = RavenServiceHooks.RoomKey(Local);
        var manager = RunManager.Instance;
        var combat = CombatManager.Instance;
        bool ready = Run.BaseRoom is not null && !Net.IsGameLoading && !RavenAcquisitionHooks.HasPendingSharedAcquisition
            && !combat.IsInProgress && !combat.IsStarting && !combat.IsEnding && manager.ActionExecutor?.IsRunning != true
            && manager.ActionQueueSet?.IsEmpty != false && RavenSharedOverlayHooks.CanEnter();
        if (IsHost)
        {
            if (ready && Online.All(id => id == Local.NetId || _peers.TryGetValue(id, out var peer)
                && peer.ReadyRevision == state.Revision && peer.ReadyRoom == room)
                && RavenSharedRulesHooks.OpenNext(state, room)) Publish();
        }
        else if (_lastReady != (state.Revision, room, ready))
        {
            _lastReady = (state.Revision, room, ready);
            Send(RavenSharedPacket.Ready, state.Revision, ready, room);
        }
    }
}

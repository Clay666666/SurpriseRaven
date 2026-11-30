namespace SurpriseRaven.Hooks.Raven;

internal sealed partial class RavenSharedSession
{
    private bool _applying, _failed;
    private long _acknowledged, _waitingForProof;

    private void PumpCommands()
    {
        if (_applying || _failed || !Synchronized || Save.State.Phase == RavenSharedPhase.Faulted) return;
        // A returning client may have been serialized just before a transaction completed.
        var command = Save.Applied < Save.State.CommandSequence ? Save.History.FirstOrDefault(c => c.Sequence > Save.Applied) : null;
        if (command is null)
        {
            if (IsHost) FinishIfAcknowledged();
            else if (Save.Applied > _acknowledged)
            {
                Send(RavenSharedPacket.Applied, Save.Applied, true);
                _acknowledged = Save.Applied;
            }
            return;
        }
        string? after = Save.CompletedFingerprints.GetValueOrDefault(command.Sequence);
        if (_waitingForProof == command.Sequence && after is null) return;
        var fingerprint = RavenSharedRecoveryHooks.Fingerprint(Run);
        var recovery = RavenSharedRecoveryHooks.Check(Save.Applied, Save.Started, command.Sequence, fingerprint,
            Save.Before, after, IsHost);
        if (recovery == RavenSharedRecovery.Wait) { _waitingForProof = command.Sequence; return; }
        if (recovery == RavenSharedRecovery.Confirmed)
        {
            MarkApplied(command.Sequence);
            return;
        }
        if (recovery == RavenSharedRecovery.Uncertain)
        {
            // A saved partial native effect may include a player choice. Replaying it could grant
            // that effect twice; freeze the shared transaction and retain evidence for recovery.
            Fail(command.Sequence, $"inventory cursor {Save.Applied}, pending {Save.Started}");
            return;
        }
        _applying = true;
        Save.Started = command.Sequence;
        Save.Before = fingerprint;
        Persist();
        _ = ApplyAsync(command);
    }

    private async Task ApplyAsync(RavenSharedCommand command)
    {
        try
        {
            await RavenSharedInventoryHooks.ApplyAsync(command, Run);
            Dispatch(() =>
            {
                if (IsHost) Save.CompletedFingerprints[command.Sequence] = RavenSharedRecoveryHooks.Fingerprint(Run);
                MarkApplied(command.Sequence);
            });
        }
        catch (Exception error) { Dispatch(() => Fail(command.Sequence, error.ToString())); }
    }

    private void MarkApplied(long sequence)
    {
        _applying = false;
        Save.Applied = sequence;
        _waitingForProof = 0;
        Save.Started = 0;
        Save.Before = "";
        Persist();
        Logger.Log($"[Raven MP] Replica {Local.NetId} committed inventory command {sequence}.");
        if (IsHost)
        {
            // A peer which rejoined mid-effect may be waiting for its authoritative post-image.
            foreach (var id in _peers.Keys.Where(id => _peers[id].Applied < sequence).ToArray()) SnapshotTo(id);
            FinishIfAcknowledged();
        }
        else
        {
            Send(RavenSharedPacket.Applied, sequence, true);
            _acknowledged = sequence;
        }
    }

    private void ReceiveApplied(Peer peer, long sequence, bool success)
    {
        if (sequence <= peer.Applied || sequence > Save.State.CommandSequence) return;
        if (!success) { Fail(sequence, "a replica could not verify its inventory"); return; }
        peer.Applied = sequence;
        FinishIfAcknowledged();
    }

    private void FinishIfAcknowledged()
    {
        if (Save.State.Phase != RavenSharedPhase.Settling || Save.State.Command is not { } command
            || Save.Applied < command.Sequence || Online.Any(id => id != Local.NetId
                && (!_peers.TryGetValue(id, out var p) || p.Applied < command.Sequence))) return;
        if (RavenSharedRulesHooks.CompleteCommand(Save.State, command.Sequence, true)) Publish();
    }

    private void Fail(long sequence, string cause)
    {
        _failed = true;
        _applying = false;
        Logger.Log($"[Raven MP] Inventory command {sequence} paused: {cause}.");
        if (!IsHost) { Send(RavenSharedPacket.Applied, sequence, false); return; }
        if (!RavenSharedRulesHooks.CompleteCommand(Save.State, sequence, false))
        {
            Save.State.Phase = RavenSharedPhase.Faulted;
            Save.State.PhaseRevision = ++Save.State.Revision;
        }
        Publish();
    }
}

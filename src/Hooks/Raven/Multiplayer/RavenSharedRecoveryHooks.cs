using System.Security.Cryptography;
using System.Text;
using MegaCrit.Sts2.Core.Runs;

namespace SurpriseRaven.Hooks.Raven;

internal enum RavenSharedRecovery { Apply, Confirmed, Wait, Uncertain }

internal static class RavenSharedRecoveryHooks
{
    internal static bool ReleaseRestoredDrag(RavenSharedState state, IRavenSharedRuntime runtime)
    {
        if (state.Phase != RavenSharedPhase.Dragging || state.Owner is not { } owner) return false;
        var cancel = new RavenSharedAction(RavenSharedActionKind.CancelDrag, state.OpportunityId, state.Round);
        return RavenSharedRulesHooks.Act(state, owner, cancel, [owner], 0, runtime);
    }

    internal static RavenSharedRecovery Check(long applied, long started, long sequence,
        string current, string before, string? after, bool authority)
    {
        if (sequence != applied + 1 || started != 0 && started != sequence) return RavenSharedRecovery.Uncertain;
        if (started == 0) return RavenSharedRecovery.Apply;
        if (after == current) return RavenSharedRecovery.Confirmed;
        if (before.Length != 0 && before == current) return RavenSharedRecovery.Apply;
        return after is null && !authority ? RavenSharedRecovery.Wait : RavenSharedRecovery.Uncertain;
    }

    // Capture native persisted player state, including secondary pickup effects such as card
    // choices. Comparing only the relic id would treat a half-completed reward as settled.
    internal static string Fingerprint(IRunState run)
    {
        var players = run.Players.OrderBy(p => p.NetId).Select(p => p.ToSerializable()).ToArray();
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(RavenSharedWireHooks.Encode(players))));
    }
}

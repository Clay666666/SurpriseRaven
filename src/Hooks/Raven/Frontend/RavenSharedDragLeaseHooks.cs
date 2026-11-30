using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;

namespace SurpriseRaven.Hooks.Raven;

// Keep a released pointer's request alive until the host answers. A late grant must
// be returned even when the overlay that originally requested it has been removed.
internal sealed class RavenSharedDragLeaseHooks(Player player)
{
    private int _index = -1;
    private string _relic = "";
    private (long, long) _session;
    private bool _waiting, _cancelled;
    internal (long, long) Identity => RavenSharedNetworkHooks.State is { } state
        ? (state.Round, state.OpportunityId) : (-1, -1);

    internal bool Granted => !_waiting && !_cancelled && MatchesGrant;
    private bool MatchesGrant => _index >= 0 && ReferenceEquals(player, RavenSharedNetworkHooks.LocalPlayer)
        && Identity == _session && RavenSharedNetworkHooks.State is { Phase: RavenSharedPhase.Dragging } state
        && state.Owner == player.NetId && state.StakeIndex == _index && state.StakeId == _relic;

    internal bool CanStake(RelicModel relic) => RavenSharedNetworkHooks.State is { } state
        && RavenStakeEligibilityHooks.CanStake(relic) && !RavenSharedRulesHooks.IsBlocked(state, player.NetId, relic.Id.ToString())
        && (state.Phase != RavenSharedPhase.Dragging || (!_cancelled && MatchesGrant && player.Relics.ElementAtOrDefault(_index) == relic));

    internal void Request(RelicModel relic)
    {
        if (_waiting || RavenSharedNetworkHooks.State?.Phase != RavenSharedPhase.Open) return;
        _index = player.Relics.ToList().IndexOf(relic);
        if (_index < 0) return;
        _session = Identity;
        _relic = relic.Id.ToString();
        _waiting = true;
        _cancelled = false;
        RavenSharedNetworkHooks.Answered += Answer;
        RavenSharedNetworkHooks.Request("beginDrag", _index, _relic);
    }

    private void Answer(string action, bool accepted)
    {
        if (action != "beginDrag") return;
        RavenSharedNetworkHooks.Answered -= Answer;
        _waiting = false;
        if (!accepted) _index = -1;
        else if (_cancelled) Cancel();
    }

    internal void Cancel()
    {
        _cancelled = true;
        if (_waiting) return;
        if (MatchesGrant) RavenSharedNetworkHooks.Request("cancelDrag", _index, _relic);
        _index = -1;
    }

    internal void Submit()
    {
        if (Granted) RavenSharedNetworkHooks.Request("submit", _index, _relic);
        _index = -1;
    }
}

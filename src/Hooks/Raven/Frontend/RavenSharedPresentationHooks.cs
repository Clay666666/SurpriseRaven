namespace SurpriseRaven.Hooks.Raven;

internal enum RavenSharedOfferView { None, Fly, Restore }
internal readonly record struct RavenSharedViewChange(bool NewRound, bool Intro, RavenSharedOfferView Offer);

// A local view cursor. Only a panel that observed this round before its result plays the flight.
internal sealed class RavenSharedPresentationHooks
{
    private (long Opportunity, int Round) _round = (-1, -1);
    private bool _presented;
    internal long Opportunity => _round.Opportunity;

    internal RavenSharedViewChange Observe(RavenSharedState state)
    {
        var key = (state.OpportunityId, state.Round);
        bool entering = Opportunity != key.OpportunityId;
        bool newRound = _round != key;
        if (newRound)
        {
            _round = key;
            _presented = false;
        }
        bool intro = entering && state.Phase is RavenSharedPhase.Open or RavenSharedPhase.Dragging;
        bool swallowed = state.Phase == RavenSharedPhase.Idle && state.LastOutcome == RavenOutcome.Swallow;
        if (_presented || state.Phase == RavenSharedPhase.Faulted || state.Offer is null && !swallowed)
            return new(newRound, intro, RavenSharedOfferView.None);
        _presented = true;
        return new(newRound, intro, newRound ? RavenSharedOfferView.Restore : RavenSharedOfferView.Fly);
    }
}

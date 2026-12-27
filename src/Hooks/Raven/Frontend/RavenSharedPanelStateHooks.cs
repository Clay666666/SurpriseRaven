using Godot;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes;

namespace SurpriseRaven.Hooks.Raven;

internal sealed partial class RavenSharedPanelHooks
{
    internal void Sync()
    {
        if (_closed || !_stage.Hud.IsInsideTree() || RavenSharedNetworkHooks.State is not { } state) return;
        RavenPageLayoutHooks.Apply(_page, Size, RavenPageLayoutHooks.NativeTop(this));
        var inventory = NRun.Instance?.GlobalUi.RelicInventory;
        if (inventory is not null && GodotObject.IsInstanceValid(inventory))
            _stage.Hud.PlaceInfoBelowRelics(RavenPageLayoutHooks.RelicBottom(this, _stage.Hud,
                inventory.RelicNodes.Where(GodotObject.IsInstanceValid).Select(holder => holder.Relic?.Icon)));
        if (_revision == state.Revision) return;
        _revision = state.Revision;
        var change = _view.Observe(state);
        if (change.NewRound)
        {
            _presentation = null;
            _draggedStake = null;
            _stage.StopSharedFlight();
            if (change.Intro) RavenBirdCuesHooks.Intro(_stage.Bird.Motion);
        }
        if (state.Phase == RavenSharedPhase.Faulted && _presentation is not null)
        {
            _stage.StopSharedFlight();
            _presentation = null;
        }
        if (state.Phase == RavenSharedPhase.Dragging)
        {
            var owner = _player.RunState.Players.FirstOrDefault(p => p.NetId == state.Owner);
            var relic = owner?.Relics.ElementAtOrDefault(state.StakeIndex);
            _draggedStake = relic?.Id.ToString() == state.StakeId ? relic : null;
        }
        else if (state.Phase == RavenSharedPhase.Open) _draggedStake = null;
        if (change.Offer != RavenSharedOfferView.None)
        {
            // The removal and its acknowledgements can finish within one frame of a swallow.
            _presentation = state.Offer is { } offer ? BuildPlan(state, offer) :
                new(RavenOutcome.Swallow, _draggedStake?.Title.GetFormattedText() == state.LastStakeTitle ? _draggedStake : null,
                    [], default, state.Lights, state.Lights);
            if (change.Offer == RavenSharedOfferView.Fly) _stage.StartSharedFlight(_presentation);
            else if (state.Offer is not null) _stage.Rewards.ShowRewards(_presentation.Rewards, null,
                _presentation.OriginalReturn, _presentation.Outcome == RavenOutcome.Bonus);
        }
        bool visibleOffer = state.Offer is not null && _presentation is not null && !_stage.WaitingForSharedDrop;
        _stage.Hud.SetInfo(state.Round, state.Lights, state.Phase == RavenSharedPhase.Idle);
        if (state.LastOutcome == RavenOutcome.Swallow && state.Phase == RavenSharedPhase.Idle && !_stage.WaitingForSharedDrop)
            _stage.ExtinguishAll();
        else if (!_stage.WaitingForSharedDrop) _stage.SetCandles(state.Offer?.NextLights ?? state.Lights);

        ulong me = _player.NetId;
        bool first = state.Phase == RavenSharedPhase.Priority && state.Owner == me;
        bool winner = state.Phase == RavenSharedPhase.WinnerChoice && state.Winner == me;
        bool publicVote = state.Phase == RavenSharedPhase.Public && state.Eligible.Contains(me)
            && !state.Want.Contains(me) && !state.Passed.Contains(me);
        int[] choices = [];
        if (visibleOffer && _awaiting is null && (first || winner || publicVote))
            choices = first && state.Offer?.Outcome == RavenOutcome.Keep ? [0] :
                state.CandidateIndices.GetValueOrDefault(me)?.ToArray() ?? [];
        _stage.Rewards.SetSharedChoices(choices);
        _skip.Visible = state.Phase == RavenSharedPhase.Open && !state.Skipped.Contains(me);
        _release.Visible = first && state.Offer?.Outcome != RavenOutcome.Keep && visibleOffer;
        _want.Visible = _pass.Visible = publicVote && visibleOffer;
        foreach (var button in _actions.GetChildren().OfType<Button>()) button.Disabled = _awaiting is not null;

        string message = state.Offer?.Notice ?? "";
        if (state.Offer?.Outcome == RavenOutcome.Bonus) message = "原遗物已返还投入者。";
        if (state.LastFight.Length > 0) message = state.LastFight;
        _stage.Hud.SetMessage(message);
        if (CanInput()) RavenFocusHooks.FocusDefault(this, DefaultFocusedControl, preserveExisting: !HasFocus());
    }

    private RavenRoundPlan BuildPlan(RavenSharedState state, RavenPendingRound offer)
    {
        var owner = _player.RunState.Players.FirstOrDefault(p => p.NetId == state.Owner) ?? _player;
        RelicModel? stake = offer.StakeSnapshot is { } snapshot ? RelicModel.FromSerializable(snapshot) : null;
        if (stake is not null) stake.Owner = owner;
        var candidates = offer.Candidates.Select(snapshot =>
        {
            var relic = RelicModel.FromSerializable(snapshot);
            relic.Owner = _player;
            return relic;
        }).ToList();
        if (offer.Outcome == RavenOutcome.Keep && stake is not null) candidates.Add(stake);
        return new(offer.Outcome, stake, candidates, offer.Target, state.Lights, offer.NextLights,
            offer.Outcome == RavenOutcome.Bonus ? stake : null) { Notice = offer.Notice };
    }

    private void SelectReward(RavenPickupRequest request)
    {
        if (request.Kind == RavenPickupKind.Original || RavenSharedNetworkHooks.State is not { } state) return;
        if (state.Phase == RavenSharedPhase.Public) Send("voteWant");
        else Send("claim", request.CandidateIndex);
    }
}

using Godot;

namespace SurpriseRaven.Hooks.Raven;

internal sealed partial class RavenStageHooks
{
    private void ShowRoundStake(RavenTimeline timeline, Texture2D? icon, Vector2 from, double duration)
    {
        _rewards.ShowStake(icon, from, duration, () =>
        {
            // A queued tween may finish after a snapshot has replaced this round.
            if (!ReferenceEquals(_timeline, timeline)) return;
            timeline.StakeSettled();
            if (!timeline.GazeLocked) return;
            _bird.Motion.SetOfferingGaze(true);
            _bird.QueueRedraw();
        });
    }

    private void ApplyBirdCue(RavenCue cue, RavenRoundPlan plan)
    {
        RavenBirdCuesHooks.Apply(_bird.Motion, cue, RavenFrontendConfigHooks.Current.Timings);
        switch (cue)
        {
            case RavenCue.Grab:
                _rewards.HideStake();
                _bird.Carry(plan.Stake?.Icon);
                break;
            case RavenCue.Gone:
                _bird.Carry(null);
                break;
            case RavenCue.ReturnStart:
                // The carried item is the first object to leave the beak, including an original plus three offers.
                _bird.Carry((plan.OriginalReturn ?? plan.Rewards.FirstOrDefault())?.Icon);
                break;
        }
    }

    private void ReleaseRewards(RavenRoundPlan? plan)
    {
        var from = _bird.CarryPosition;
        RavenHeldIcon? held = _bird.HeldTexture is { } texture ? new(texture, _bird.HeldWidth) : null;
        _bird.Carry(null);
        if (plan is null) return;
        _rewards.ShowRewards(plan.Rewards, from, plan.OriginalReturn, plan.Outcome == RavenOutcome.Bonus,
            ReducedMotion, RavenFrontendConfigHooks.Current.Timings.DropFall, held);
        if (plan.OriginalReturn is not null || plan.Rewards.Count > 0) _timeline?.RewardProduced();
    }
}

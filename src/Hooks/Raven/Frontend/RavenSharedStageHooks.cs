namespace SurpriseRaven.Hooks.Raven;

internal sealed partial class RavenStageHooks
{
    internal bool WaitingForSharedDrop { get; private set; }
    internal event Action? SharedDrop;

    internal void StartSharedFlight(RavenRoundPlan plan)
    {
        _plan = plan;
        SacrificeTarget.Accept(ReducedMotion);
        WaitingForSharedDrop = true;
        _timeline = new RavenTimeline(RavenFrontendConfigHooks.Current.Timings, plan.Outcome == RavenOutcome.Swallow,
            plan.LightsAfter > plan.LightsBefore, plan.DisplayOutcome == RavenOutcome.Swap);
        _rewards.Clear();
        ShowRoundStake(_timeline, plan.Stake?.Icon, RavenRewardDeliveryHooks.OfferingCenter, 0);
    }

    internal void StopSharedFlight()
    {
        _timeline = null;
        _plan = null;
        WaitingForSharedDrop = false;
        _rewards.Clear();
        _bird.Motion.SetOfferingGaze(false);
        _bird.ResetToPerch();
    }

    private void OnSharedCue(RavenCue cue, RavenRoundPlan plan)
    {
        ApplyBirdCue(cue, plan);
        switch (cue)
        {
            case RavenCue.Ignite: IgniteEarnedCandles(plan); break;
            case RavenCue.SwapSound: _playAudio("reward.swap"); break;
            case RavenCue.Drop:
                ReleaseRewards(plan);
                WaitingForSharedDrop = false;
                SharedDrop?.Invoke();
                break;
            case RavenCue.Reveal:
                PlayResultAudio(plan.DisplayOutcome);
                var (title, color) = PopText(plan);
                Hud.Pop(title, color, !ReducedMotion);
                break;
            case RavenCue.Extinguish: ExtinguishAll(true); break;
            case RavenCue.SwallowVoice:
                PlayResultAudio(RavenOutcome.Swallow);
                Hud.Pop("渡鸦带走了物品", RavenStyleHooks.Cream, !ReducedMotion);
                break;
            case RavenCue.Finish:
                _timeline = null;
                WaitingForSharedDrop = false;
                SharedDrop?.Invoke();
                break;
        }
    }
}

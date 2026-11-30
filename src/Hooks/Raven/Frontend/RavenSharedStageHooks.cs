using Godot;
using MegaCrit.Sts2.Core.Models;

namespace SurpriseRaven.Hooks.Raven;

internal sealed partial class RavenStageHooks
{
    internal bool WaitingForSharedDrop { get; private set; }
    internal event Action? SharedDrop;

    internal void StartSharedFlight(RavenRoundPlan plan)
    {
        _plan = plan;
        WaitingForSharedDrop = true;
        _timeline = new RavenTimeline(RavenFrontendConfigHooks.Current.Timings, plan.Outcome == RavenOutcome.Swallow,
            plan.LightsAfter > plan.LightsBefore, plan.DisplayOutcome == RavenOutcome.Swap);
        _rewards.Clear();
        _rewards.ShowStake(plan.Stake?.Icon, RavenLayout.Altar, 0);
    }

    internal void StopSharedFlight()
    {
        _timeline = null;
        _plan = null;
        WaitingForSharedDrop = false;
        _rewards.Clear();
        _bird.Carry(null);
        _bird.Perch();
    }

    private void OnSharedCue(RavenCue cue, RavenRoundPlan plan)
    {
        RavenBirdCuesHooks.Apply(_bird.Motion, cue, RavenFrontendConfigHooks.Current.Timings);
        switch (cue)
        {
            case RavenCue.Grab:
                _rewards.HideStake();
                _bird.Carry(plan.Stake?.Icon);
                break;
            case RavenCue.Gone: _bird.Carry(null); break;
            case RavenCue.Ignite: IgniteEarnedCandles(plan); break;
            case RavenCue.ReturnStart: _bird.Carry(plan.Rewards.FirstOrDefault()?.Icon); break;
            case RavenCue.SwapSound: _playAudio("reward.swap"); break;
            case RavenCue.Drop:
                _bird.Carry(null);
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

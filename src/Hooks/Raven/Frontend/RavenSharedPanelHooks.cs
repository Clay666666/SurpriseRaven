using Godot;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.Debug;
using MegaCrit.Sts2.Core.Nodes.Screens.Capstones;
using MegaCrit.Sts2.Core.Nodes.Screens.Map;
using MegaCrit.Sts2.Core.Nodes.Screens.Overlays;
using MegaCrit.Sts2.Core.Nodes.Screens.ScreenContext;

namespace SurpriseRaven.Hooks.Raven;

// A native overlay on each peer shows the same host snapshot, with local controls
// derived only from this player's eligibility. Inventory mutations belong to the network.
internal sealed partial class RavenSharedPanelHooks : Control, IOverlayScreen
{
    private readonly Player _player;
    private readonly Control _page = new() { MouseFilter = MouseFilterEnum.Ignore, ClipContents = true };
    private readonly RavenStageHooks _stage;
    private readonly RavenSharedDragLeaseHooks _lease;
    internal const int ActionWidth = 270, ActionRight = 40, ActionBottom = 52;
    private readonly VBoxContainer _actions = new();
    private readonly Button _skip, _release, _want, _pass;
    private RavenNativeDragHooks? _drag;
    private RavenPanelInputHooks? _shortcuts;
    private bool _closed;
    private long _revision = -1;
    private readonly RavenSharedPresentationHooks _view = new();
    private RavenRoundPlan? _presentation;
    private RelicModel? _draggedStake;
    private string? _awaiting;
    internal long OpportunityId => _view.Opportunity;
    internal bool PlayingSwallow => _presentation?.Outcome == RavenOutcome.Swallow && _stage.WaitingForSharedDrop;
    public NetScreenType ScreenType => NetScreenType.Rewards;
    public bool UseSharedBackstop => true;
    public Control DefaultFocusedControl => _actions.GetChildren().OfType<Button>().FirstOrDefault(b => b.Visible)
        ?? _stage.Rewards.FirstSlot ?? this;
    public Control FocusedControlFromTopBar => DefaultFocusedControl;

    internal RavenSharedPanelHooks(Player player)
    {
        _player = player;
        _lease = new(player);
        Name = "RavenSharedLamp";
        MouseFilter = MouseFilterEnum.Stop;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(_page);
        _stage = new RavenStageHooks(player, null, CanInput, shared: true);
        _stage.Hud.ExitControl.Hide();
        _page.AddChild(_stage);
        _stage.SharedDrop += Invalidate;
        _stage.Rewards.PickupRequested += SelectReward;
        _actions.AnchorLeft = _actions.AnchorRight = 1;
        _actions.AnchorTop = _actions.AnchorBottom = 1;
        _actions.GrowVertical = GrowDirection.Begin;
        _actions.OffsetLeft = -ActionRight - ActionWidth;
        _actions.OffsetRight = -ActionRight;
        _actions.OffsetTop = _actions.OffsetBottom = -ActionBottom;
        _actions.MouseFilter = MouseFilterEnum.Ignore;
        _page.AddChild(_actions);
        _skip = ActionButton("跳过本场", "skip");
        _release = ActionButton("放弃优先", "releasePriority");
        _want = ActionButton("想要", "voteWant");
        _pass = ActionButton("跳过奖励", "votePass");
        FocusMode = FocusModeEnum.All;
        TreeEntered += Attach;
        TreeExiting += Detach;
    }

    private Button ActionButton(string label, string action)
    {
        var button = RavenStyleHooks.Button(label, () => Send(action));
        button.Hide();
        _actions.AddChild(button);
        return button;
    }

    private void Send(string action, int index = -1)
    {
        if (!CanInput() || _awaiting is not null || RavenSharedNetworkHooks.State?.Revision != _revision) return;
        _awaiting = action;
        RavenSharedNetworkHooks.Request(action, index);
        Invalidate();
    }

    private bool CanInput() => !_closed && IsInsideTree() && IsVisibleInTree()
        && NOverlayStack.Instance is { ScreenCount: > 0 } stack && ReferenceEquals(stack.Peek(), this)
        && ActiveScreenContext.Instance.IsCurrent(this) && NModalContainer.Instance?.OpenModal is null
        && NMapScreen.Instance?.IsOpen != true && NCapstoneContainer.Instance?.InUse != true
        && NGame.Instance?.Transition.InTransition != true && !NDevConsole.IsConsoleVisible && NGame.IsGameFocusedWindow();

    private bool CanDrag() => CanInput() && RavenSharedNetworkHooks.State is { } state
        && !state.Skipped.Contains(_player.NetId) && _awaiting is null
        && (state.Phase == RavenSharedPhase.Open || state.Phase == RavenSharedPhase.Dragging && state.Owner == _player.NetId);

    private void Attach()
    {
        _drag = new RavenNativeDragHooks(_player, this, _stage.SacrificeTarget, CanDrag, (_, _, _) => _lease.Submit(), _lease);
        _shortcuts = new RavenPanelInputHooks(this, CanInput, _stage.PickupHovered, () =>
        {
            if (_drag.Cancel()) return;
            if (_skip.Visible) Send("skip"); else if (_pass.Visible) Send("votePass");
        }, nativeBack: false);
        RavenSharedNetworkHooks.Answered += Answer;
        Sync();
    }

    private void Answer(string action, bool accepted)
    {
        if (action == _awaiting) _awaiting = null;
        if (!accepted && IsVisibleInTree()) _stage.Hud.Toast(action == "beginDrag" ? "本轮献祭位已被占用或遗物不可投入。" : "当前选择已变化。");
        Invalidate();
    }

    private void Invalidate() => _revision = -1;
    private void Detach()
    {
        RavenSharedNetworkHooks.Answered -= Answer;
        _drag?.Dispose();
        _drag = null;
        _shortcuts?.Dispose();
        _shortcuts = null;
    }

    public void AfterOverlayOpened() => RavenAudioHooks.Play("entry");
    public void AfterOverlayShown()
    {
        Show();
        _stage.OnShown();
        _stage.Hud.ExitControl.Hide();
        Invalidate();
    }
    public void AfterOverlayHidden() { _drag?.Cancel(); _stage.OnHidden(); Hide(); }
    public void AfterOverlayClosed()
    {
        if (_closed) return;
        _closed = true;
        Detach();
        _stage.Shutdown();
        GetParent()?.RemoveChild(this);
        QueueFree();
    }
}

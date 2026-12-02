using Godot;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Screens.TreasureRoomRelic;
using MegaCrit.Sts2.Core.Runs;
using static SurpriseRaven.Hooks.Raven.RavenStyleHooks;

namespace SurpriseRaven.Hooks.Raven;

internal readonly record struct RavenHeldIcon(Texture2D Texture, float Width);

// Original returns and candidate rewards are independent groups of native chest holders.
internal sealed partial class RavenRewardsHooks : Control
{
    private readonly List<RavenRewardEntryHooks> _entries = [];
    private readonly IRunState? _runState;
    private readonly Func<NTreasureRoomRelicHolder?>? _nativeFactory;
    private TextureRect? _stake;
    private RavenRewardEntryHooks? _hovered;
    private bool _interactive;
    private IReadOnlyCollection<int>? _sharedChoices;

    internal RavenRewardsHooks(IRunState? runState = null, Func<NTreasureRoomRelicHolder?>? nativeFactory = null)
    {
        _runState = runState;
        _nativeFactory = nativeFactory;
        Name = "Rewards";
        Size = Design;
        MouseFilter = MouseFilterEnum.Ignore;
        TreeExiting += Clear;
    }

    internal event Action<RavenPickupRequest>? PickupRequested;
    internal Func<bool> CanInteract { get; set; } = () => true;
    internal bool Interactive
    {
        get => _interactive;
        set
        {
            _interactive = value;
            foreach (var entry in _entries) entry.Slot.Interactive = value;
        }
    }
    internal int Count => _entries.Count;
    internal int HoveredIndex => _hovered is null ? -1 : _entries.IndexOf(_hovered);
    internal RavenPickupRequest? HoveredRequest => _hovered?.Request;
    internal Control? FirstSlot => _entries.FirstOrDefault(EligibleSlot)?.Slot.Button;

    internal void ShowRewards(IReadOnlyList<RelicModel> relics, Vector2? dropFrom,
        RelicModel? originalReturn = null, bool bonus = false, bool reducedMotion = false, double dropFall = 0.45,
        RavenHeldIcon? held = null)
    {
        // A synchronous refresh keeps existing controls enabled and preserves valid focus.
        HideStake();
        List<RavenRewardEntryHooks> next = [];
        if (originalReturn is not null)
            Add(originalReturn, new RavenPickupRequest(RavenPickupKind.Original), 0);
        for (int i = 0; i < relics.Count && i < 3; i++)
            Add(relics[i], new RavenPickupRequest(RavenPickupKind.Candidate, i), i);
        foreach (var old in _entries.Except(next)) old.Remove();
        _entries.Clear();
        _entries.AddRange(next);
        if (_hovered is not null && !_entries.Contains(_hovered)) _hovered = null;
        RefreshNavigation();

        void Add(RelicModel relic, RavenPickupRequest request, int index)
        {
            var entry = _entries.FirstOrDefault(e => e.Request.Kind == request.Kind && e.RelicId == relic.Id);
            bool created = entry is null;
            entry ??= new RavenRewardEntryHooks(relic, request, _runState, RequestPickup, Hover, _nativeFactory);
            entry.Request = request;
            var home = RavenRewardEntryHooks.Home(relics.Count, index, bonus, request.Kind == RavenPickupKind.Original);
            if (created)
            {
                entry.Slot.Root.Name = request.Kind == RavenPickupKind.Original ? "OriginalReturn" : $"Reward{index}";
                AddChild(entry.Slot.Root);
            }
            entry.Place(home, created ? dropFrom : null, next.Count, reducedMotion, dropFall,
                next.Count == 0 && !reducedMotion ? held : null);
            next.Add(entry);
        }
    }

    private void RefreshNavigation()
    {
        if (!IsInsideTree() || _entries.Count == 0) return;
        var available = _entries.Where(EligibleSlot).ToList();
        for (int i = 0; i < available.Count; i++)
        {
            var button = available[i].Slot.Button;
            button.FocusNeighborLeft = available[(i + available.Count - 1) % available.Count].Slot.Button.GetPath();
            button.FocusNeighborRight = available[(i + 1) % available.Count].Slot.Button.GetPath();
        }
    }

    private bool EligibleSlot(RavenRewardEntryHooks entry) => _sharedChoices is null ||
        entry.Request.Kind == RavenPickupKind.Candidate && _sharedChoices.Contains(entry.Request.CandidateIndex);

    private void Hover(RavenRewardEntryHooks entry, bool on)
    {
        if (on) _hovered = entry;
        else if (ReferenceEquals(_hovered, entry)) _hovered = null;
    }

    internal void PickupHovered() { if (_hovered is not null) RequestPickup(_hovered); }

    internal void SetSharedChoices(IReadOnlyCollection<int> choices)
    {
        bool changed = _sharedChoices is null || !_sharedChoices.SequenceEqual(choices);
        _sharedChoices = choices;
        _interactive = choices.Count > 0;
        foreach (var entry in _entries) entry.Slot.Interactive = EligibleSlot(entry);
        if (changed) RefreshNavigation();
    }

    internal void ClearHoverTips()
    {
        foreach (var entry in _entries) entry.Slot.ClearHover();
        _hovered = null;
    }

    private void RequestPickup(RavenRewardEntryHooks entry)
    {
        if (!Interactive || !IsVisibleInTree() || !CanInteract() || !_entries.Contains(entry)) return;
        if (_sharedChoices is not null && (entry.Request.Kind != RavenPickupKind.Candidate
            || !_sharedChoices.Contains(entry.Request.CandidateIndex))) return;
        Interactive = false;
        PickupRequested?.Invoke(entry.Request);
    }

    internal void ShowStake(Texture2D? icon, Vector2 from, double duration, Action settled)
    {
        HideStake();
        _stake = new TextureRect
        {
            Texture = icon, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            Size = new Vector2(96, 96), Position = from - new Vector2(48, 48), MouseFilter = MouseFilterEnum.Ignore
        };
        AddChild(_stake);
        _stake.PivotOffset = _stake.Size / 2;
        var home = RavenRewardDeliveryHooks.OfferingCenter - _stake.PivotOffset;
        var settledScale = Vector2.One * 0.64f;
        if (IsInsideTree() && duration > 0)
        {
            var settle = _stake.CreateTween();
            settle.TweenProperty(_stake, "position", home, duration).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
            settle.Parallel().TweenProperty(_stake, "scale", settledScale, duration);
            settle.TweenCallback(Callable.From(settled));
        }
        else
        {
            _stake.Position = home;
            _stake.Scale = settledScale;
            settled();
        }
    }

    internal void HideStake()
    {
        _stake?.Hide();
        _stake?.QueueFree();
        _stake = null;
    }

    internal void Clear()
    {
        Interactive = false;
        foreach (var entry in _entries) entry.Remove();
        _entries.Clear();
        _sharedChoices = null;
        _hovered = null;
        HideStake();
    }

    internal void Update(double time) { }
}

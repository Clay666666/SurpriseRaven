using Godot;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Screens.TreasureRoomRelic;
using MegaCrit.Sts2.Core.Runs;

namespace SurpriseRaven.Hooks.Raven;

// Stable view identity keeps the other pickup group alive when one group is collected.
internal sealed class RavenRewardEntryHooks
{
    internal ModelId RelicId { get; }
    internal RavenPickupRequest Request { get; set; }
    internal RavenRewardSlotHooks Slot { get; }
    private Vector2 _home;
    private bool _placed;
    private Tween? _drop;

    internal RavenRewardEntryHooks(RelicModel relic, RavenPickupRequest request, IRunState? runState,
        Action<RavenRewardEntryHooks> pickup, Action<RavenRewardEntryHooks, bool> hover,
        Func<NTreasureRoomRelicHolder?>? nativeFactory)
    {
        RelicId = relic.Id;
        Request = request;
        Slot = new RavenRewardSlotHooks(relic, runState, () => pickup(this), on => hover(this, on), nativeFactory);
    }

    internal void Place(Vector2 home, Vector2? from, int order, bool reduced, double duration, RavenHeldIcon? held)
    {
        // Host revisions can arrive during a fall. Only a changed destination may interrupt it.
        if (_placed && _home.IsEqualApprox(home)) return;
        bool firstPlacement = !_placed;
        _placed = true;
        _home = home;
        _drop?.Kill();
        var root = Slot.Root;
        var origin = from ?? home;
        root.PivotOffset = root.Size / 2;
        float initialScale = held is { } item ? item.Width / Slot.ArtworkWidth : 0.52f;
        if (firstPlacement && root.IsInsideTree()) Slot.ShowInitialIcon(held?.Texture);
        void Apply(float progress)
        {
            var pose = RavenRewardDeliveryHooks.Sample(origin, home, progress, order, reduced, initialScale);
            root.Position = pose.Center - root.PivotOffset;
            root.Scale = pose.Scale;
            root.Modulate = new Color(Colors.White, pose.Opacity);
        }
        if (from is null || !root.IsInsideTree() || duration <= 0) { Apply(1); return; }
        Apply(0);
        _drop = root.CreateTween();
        _drop.TweenMethod(Callable.From<float>(Apply), 0f, 1f, reduced ? Math.Min(0.30, duration) : duration);
    }

    internal void Remove()
    {
        _drop?.Kill();
        Slot.Root.Hide();
        Slot.Dispose();
    }

    internal static Vector2 Home(int count, int index, bool bonus, bool original)
    {
        if (bonus) return RavenLayout.Slots[original ? 0 : index + 1];
        return count switch
        {
            1 => new Vector2(960, 932),
            2 => new Vector2(index == 0 ? 850 : 1070, 932),
            _ => new Vector2(740 + index * 220, 932)
        };
    }
}

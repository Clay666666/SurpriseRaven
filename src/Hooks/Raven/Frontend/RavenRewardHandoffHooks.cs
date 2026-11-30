using Godot;

namespace SurpriseRaven.Hooks.Raven;

internal sealed partial class RavenRewardSlotHooks
{
    internal float ArtworkWidth { get; private set; } = 136;

    private static float FittedWidth(Vector2 rect, Texture2D? texture) =>
        texture is null || texture.GetWidth() <= 0 || texture.GetHeight() <= 0 ? rect.X :
        Math.Min(rect.X, rect.Y * texture.GetWidth() / texture.GetHeight());

    private void CenterNativeIcon()
    {
        // The two game versions create the large NRelic with different scene offsets.
        // Align the actual icon in its parent's coordinates and leave the button hitbox in place.
        var relic = _native!.Relic;
        var icon = relic.Icon;
        var iconInSlot = InSlot(icon);
        Vector2 center = iconInSlot * (icon.Size / 2);
        var parentInSlot = InSlot(relic.GetParent<CanvasItem>());
        relic.Position += parentInSlot.AffineInverse().BasisXform(Root.Size / 2 - center);
        float width = iconInSlot.BasisXform(Vector2.Right * FittedWidth(icon.Size, icon.Texture)).Length();
        if (width > 0) ArtworkWidth = width;
    }

    private Transform2D InSlot(CanvasItem child)
    {
        var transform = Transform2D.Identity;
        for (var item = child; !ReferenceEquals(item, Root); item = item.GetParent<CanvasItem>())
            transform = item.GetTransform() * transform;
        return transform;
    }

    internal void ShowInitialIcon(Texture2D? held)
    {
        // A single-player pending round can be restored while the stage is still being built.
        if (Root.IsNodeReady()) AddInitialIcon(held);
        else Root.Ready += OnReady;
        void OnReady()
        {
            Root.Ready -= OnReady;
            if (!_disposed) AddInitialIcon(held);
        }
    }

    private void AddInitialIcon(Texture2D? held)
    {
        // A native chest holder fades its own NRelic from transparent black for 0.25 s.
        // Keep the exact held sprite visible while that fade runs underneath. A restored
        // reward uses the final texture immediately. Only the original button takes input.
        var texture = held ?? _native?.Relic.Icon.Texture;
        if (texture is null || texture.GetWidth() <= 0) return;
        var button = Button;
        var tint = button.Modulate;
        var sprite = new Sprite2D { Texture = texture, Position = Root.Size / 2,
            Scale = Vector2.One * (ArtworkWidth / texture.GetWidth()) };
        Root.AddChild(sprite);
        button.Modulate = new Color(tint, 0);
        var handoff = Root.CreateTween();
        if (_native is not null) handoff.TweenInterval(0.25);
        // First reveal the large icon under the held one, then dissolve the top layer.
        // Keeping one fully opaque avoids a dim flash at the midpoint of the handoff.
        handoff.TweenProperty(button, "modulate:a", tint.A, 0.05);
        handoff.TweenProperty(sprite, "modulate:a", 0f, 0.07);
        handoff.TweenCallback(Callable.From(sprite.QueueFree));
    }
}

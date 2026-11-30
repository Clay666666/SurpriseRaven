using Godot;

namespace SurpriseRaven.Hooks.Raven;

// Painted raven node. The engine-free RavenBirdMotion drives position and pose; RavenBirdArtHooks
// paints the same geometry the offline preview renders.
internal sealed partial class RavenBirdHooks : Node2D
{
    private static readonly Color Haze = new(0.6f, 0.65f, 0.8f);
    private readonly RavenBirdMotion _motion = new(RavenLayout.Perch);
    private readonly Sprite2D _carry = new() { Visible = false };
    private float _carryScale = 1;

    internal RavenBirdHooks()
    {
        Name = "Raven";
        AddChild(_carry);
        Draw += () => RavenBirdArtHooks.Paint(new RavenPen(new RavenCanvasPainter(this)), _motion.Pose, _motion.PupilOffset);
        Apply();
    }

    internal bool Flying => _motion.Flying;
    internal bool Settled => _motion.Settled;
    internal RavenBirdMotion Motion => _motion;
    internal bool ReducedMotion { get => _motion.ReducedMotion; set => _motion.ReducedMotion = value; }
    internal Vector2 BeakPosition => _motion.BeakPosition;
    internal Vector2 CarryPosition => _motion.CarryPosition;
    internal Texture2D? HeldTexture => _carry.Texture;
    internal float HeldWidth => _carry.Texture is { } icon ? icon.GetWidth() * _carryScale * _motion.Depth : 0;
    internal void ResetToPerch()
    {
        _motion.ResetToPerch();
        Carry(null);
        QueueRedraw();
    }

    internal void ForgetPointer() => _motion.ForgetPointer();

    internal void Perch() { _motion.Perch(); Apply(); }
    internal void Away() { _motion.Away(); Apply(); }
    internal void Caw() => _motion.Caw();
    internal void Anticipate(double duration) => _motion.Anticipate(duration);

    internal void Fly(IReadOnlyList<RavenRoutePoint> route, double duration, int anchorIndex = -1, float anchorAt = 0)
    {
        _motion.Fly(route, duration, anchorIndex, anchorAt);
        Apply();
    }

    internal void Carry(Texture2D? icon)
    {
        _carry.Texture = icon;
        _carry.Visible = icon is not null && !ReducedMotion;
        if (icon is not null) _carryScale = 56f / Math.Max(1, icon.GetWidth());
        Apply();
    }

    internal void Update(double time, double delta, bool canWatchPointer = true)
    {
        Vector2? pointer = null;
        if (canWatchPointer && IsInsideTree() && IsVisibleInTree() && _motion.Visible && DisplayServer.HasFeature(DisplayServer.Feature.Mouse) && GetWindow().HasFocus())
        {
            var mouse = GetViewport().GetMousePosition();
            var canvas = GetParent<CanvasItem>().GetGlobalTransformWithCanvas();
            if (GetViewportRect().HasPoint(mouse) && canvas.IsFinite() && !Mathf.IsZeroApprox(canvas.Determinant()))
                pointer = canvas.AffineInverse() * mouse;
        }
        _motion.Update(delta, pointer);
        Apply();
        if (!IsVisibleInTree()) return;
        QueueRedraw();
    }

    private void Apply()
    {
        Visible = _motion.Visible;
        Transform = _motion.Transform;
        float haze = Mathf.Clamp((1 - _motion.Depth) / 0.6f, 0, 1) * 0.55f;
        Modulate = new Color(Colors.White.Lerp(Haze, haze), _motion.Alpha);
        // The carried relic hangs from the beak but never reads mirrored.
        if (_carry.Visible)
        {
            var hanging = new Transform2D(0, Vector2.One * (_carryScale * _motion.Depth), 0, _motion.CarryPosition);
            _carry.Transform = _motion.Transform.AffineInverse() * hanging;
        }
    }
}

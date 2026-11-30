using Godot;

namespace SurpriseRaven.Hooks.Raven;

// Local ellipse geometry is shared by drawing and hit testing, including nonuniform page scaling.
internal sealed partial class RavenSacrificeTargetHooks : Control
{
    internal static readonly Vector2 Radius = RavenSacrificeArtHooks.Radius;
    private bool _available, _hot;
    private float _accepted;
    private Tween? _contact;

    internal RavenSacrificeTargetHooks()
    {
        Name = "SacrificeTarget";
        Position = RavenLayout.Altar - Radius;
        Size = Radius * 2;
        MouseFilter = MouseFilterEnum.Ignore;
        Draw += Paint;
    }

    internal bool Hot => _hot;
    internal bool Available => _available;
    internal static string Caption(bool hot) => hot ? "松手献祭" : "将发光的遗物拖到这里";
    internal Vector2[] FillPolygon() => RavenSacrificeArtHooks.Boundary(Size / 2, Size / 2);

    internal void Accept(bool reducedMotion)
    {
        if (!IsInsideTree()) return;
        _contact?.Kill();
        SetContact(1);
        _contact = CreateTween();
        _contact.TweenMethod(Callable.From<float>(SetContact), 1f, 0f, reducedMotion ? 0.24 : 0.45);
    }

    private void SetContact(float strength)
    {
        _accepted = strength;
        QueueRedraw();
    }

    internal void SetState(bool available, bool hot = false)
    {
        hot &= available;
        if (_available == available && _hot == hot) return;
        _available = available;
        _hot = hot;
        QueueRedraw();
    }

    internal bool HitGlobal(Vector2 point)
    {
        if (!IsInsideTree() || !IsVisibleInTree() || Size.X <= 0 || Size.Y <= 0) return false;
        Vector2 local = GetGlobalTransformWithCanvas().AffineInverse() * point;
        return RavenSacrificeArtHooks.Contains(local - Size / 2, Size / 2);
    }

    private void Paint()
    {
        var pen = new RavenPen(new RavenCanvasPainter(this));
        RavenSacrificeArtHooks.Paint(pen.At(Size / 2), Size / 2, _available, _hot, _accepted);
        if (!_available) return;
        // The primary action of the Ready state, written where the drop happens.
        var font = RavenStyleHooks.Font(true) ?? ThemeDB.FallbackFont;
        string caption = Caption(_hot);
        var textSize = font.GetStringSize(caption, HorizontalAlignment.Left, -1, 22);
        var at = new Vector2((Size.X - textSize.X) / 2, -14);
        DrawStringOutline(font, at, caption, HorizontalAlignment.Left, -1, 22, 7, RavenStyleHooks.TextOutline);
        DrawString(font, at, caption, HorizontalAlignment.Left, -1, 22, _hot ? RavenStyleHooks.Gold : RavenStyleHooks.Cream);
    }
}

using Godot;

namespace SurpriseRaven.Hooks.Raven;

internal sealed partial class RavenStarfieldHooks : Control
{
    private readonly Texture2D _stars;

    internal RavenStarfieldHooks(Texture2D stars)
    {
        _stars = stars;
        Name = "Starfield";
        AnchorRight = 1;
        AnchorBottom = RavenLayout.GroundStart;
        MouseFilter = MouseFilterEnum.Ignore;
        TextureFilter = TextureFilterEnum.LinearWithMipmaps;
        SetNotifyTransform(true);
        Resized += QueueRedraw;
    }

    public override void _Notification(int what)
    {
        if (what == NotificationTransformChanged) QueueRedraw();
    }

    public override void _Draw()
    {
        // The game compresses the page below its top bar. Crop in displayed pixels to keep stars round.
        var crop = RavenLayout.StarfieldCrop(_stars.GetSize(), Size * GetGlobalTransformWithCanvas().Scale.Abs());
        if (crop.HasArea()) DrawTextureRectRegion(_stars, new Rect2(Vector2.Zero, Size), crop);
    }
}

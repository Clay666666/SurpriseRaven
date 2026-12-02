using Godot;
using static SurpriseRaven.Hooks.Raven.RavenStyleHooks;

namespace SurpriseRaven.Hooks.Raven;

// The lamp rests on the stone artwork. Glass and tread light are drawn with the individual candles.
internal sealed partial class RavenLampArtHooks : Control
{
    private Vector2 _groundLight;

    internal RavenLampArtHooks()
    {
        Name = "LampArt";
        Size = Design;
        MouseFilter = MouseFilterEnum.Ignore;
        TextureFilter = TextureFilterEnum.LinearWithMipmaps;
        var steps = RavenAssetsHooks.Texture("tex.stairs");
        Draw += () =>
        {
            var pen = new RavenPen(new RavenCanvasPainter(this));
            RavenCandleLightHooks.GroundReflection(pen, 6, _groundLight.X);
            RavenCandleLightHooks.GroundReflection(pen, 7, _groundLight.Y);
            if (steps is null) RavenLampPaintHooks.PlainSteps(pen);
            else DrawTextureRect(steps, RavenLayout.Stairs, false);
            RavenLampPaintHooks.Paint(pen);
        };
    }

    internal void SetGroundLight(Vector2 strength)
    {
        if (_groundLight.IsEqualApprox(strength)) return;
        _groundLight = strength;
        QueueRedraw();
    }
}

using Godot;
using MegaCrit.Sts2.Core.Entities.Players;
using static SurpriseRaven.Hooks.Raven.RavenStyleHooks;

namespace SurpriseRaven.Hooks.Raven;

// The lamp scene: backdrop, lamp, ten candles, raven, native rewards and sacrifice target.
// Everything is laid out in 1920x1080 design space and scaled to fit the viewport.
internal sealed partial class RavenStageHooks : Control
{
    private readonly Player _player;
    private readonly Func<bool> _canInteract;
    private readonly Action<string> _playAudio;
    private readonly string? _terminal;
    private readonly bool _shared;
    private readonly Control _canvas = new() { Name = "Canvas", Size = Design, MouseFilter = MouseFilterEnum.Ignore };
    private readonly List<RavenCandleHooks> _candles = [];
    private readonly RavenLampArtHooks _lamp = new();
    private readonly RavenRewardsHooks _rewards;
    private readonly RavenBirdHooks _bird = new();
    private readonly Control _fx = new() { Name = "Fx", Size = Design, MouseFilter = MouseFilterEnum.Ignore };
    private double _time;
    private bool _subscribed;
    private readonly long _generation = RavenServiceHooks.Generation;

    internal RavenStageHooks(Player player, string? terminal, Func<bool>? canInteract = null,
        Action<string>? playAudio = null, bool shared = false)
    {
        _player = player;
        _shared = shared;
        _canInteract = canInteract ?? (() => true);
        _playAudio = playAudio ?? RavenAudioHooks.Play;
        _rewards = new RavenRewardsHooks(player.RunState) { CanInteract = _canInteract };
        _terminal = terminal;
        Name = "RavenStage";
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddBackdrop();
        Control ground = RavenAssetsHooks.Texture("tex.ground") is { } stone
            ? new TextureRect
            {
                Texture = stone, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.Scale, TextureFilter = TextureFilterEnum.LinearWithMipmaps
            }
            : new ColorRect { Color = new Color(0.14f, 0.15f, 0.18f) };
        ground.Name = "StoneGround";
        ground.MouseFilter = MouseFilterEnum.Ignore;
        ground.AnchorTop = RavenLayout.GroundStart;
        ground.AnchorRight = ground.AnchorBottom = 1;
        AddChild(ground);
        _canvas.AddChild(_lamp);
        if (shared) _canvas.AddChild(new RavenCampPartyHooks(player.RunState));
        _canvas.AddChild(SacrificeTarget);
        for (int i = 0; i < RavenLayout.Candles.Length; i++)
        {
            var candle = new RavenCandleHooks(RavenLayout.Candles[i], i);
            _candles.Add(candle);
            _canvas.AddChild(candle);
        }
        _canvas.AddChild(_rewards);
        _canvas.AddChild(_bird);
        _canvas.AddChild(_fx);
        AddChild(_canvas);
        AddChild(Hud);
        Hud.ExitRequested += () => ExitRequested?.Invoke();
        if (!shared) _rewards.PickupRequested += Pickup;
        _bird.ReducedMotion = RavenMotionPrefsHooks.Reduced;
        if (Engine.GetMainLoop() is SceneTree tree)
        {
            tree.ProcessFrame += Tick;
            _subscribed = true;
        }
        if (!shared) Sync();
    }

    internal event Action? ExitRequested;
    internal RavenHudHooks Hud { get; } = new();
    internal IReadOnlyList<RavenCandleHooks> Candles => _candles;
    internal RavenRewardsHooks Rewards => _rewards;
    internal RavenSacrificeTargetHooks SacrificeTarget { get; } = new();
    internal Control DefaultFocus => _rewards.FirstSlot ?? Hud.ExitControl;
    internal Vector2 CanvasPoint(Vector2 viewportPoint) => _canvas.GetGlobalTransformWithCanvas().AffineInverse() * viewportPoint;

    internal RavenBirdHooks Bird => _bird;
    internal Control Canvas => _canvas;
    internal bool ReducedMotion => _bird.ReducedMotion;

    internal void OnShown()
    {
        _bird.ReducedMotion = RavenMotionPrefsHooks.Reduced;
        Hud.OnShown(!_shared);
    }

    internal void OnHidden()
    {
        _bird.ForgetPointer();
        _rewards.ClearHoverTips();
        Hud.OnHidden();
    }

    internal void Shutdown()
    {
        Hud.OnHidden();
        if (_subscribed && Engine.GetMainLoop() is SceneTree tree) tree.ProcessFrame -= Tick;
        _subscribed = false;
        if (!_shared && _generation == RavenServiceHooks.Generation) RavenStageSession.TimelineActive = false;
        _timeline = null;
        _rewards.Clear();
    }

    private void Tick()
    {
        if ((!_shared && _generation != RavenServiceHooks.Generation) || !GodotObject.IsInstanceValid(this) || !IsInsideTree()) return;
        double delta = Math.Min(GetProcessDeltaTime(), 0.1);
        _time += delta;
        // The page is compressed vertically below the native top bar; counter it so the art stays round.
        var global = GetGlobalTransform().Scale;
        float squash = Mathf.Abs(global.X) > 1e-4f ? Mathf.Clamp(Mathf.Abs(global.Y / global.X), 0.05f, 20f) : 1f;
        float scale = Mathf.Min(Size.X / Design.X, Size.Y * squash / Design.Y);
        float flightOffset = Design.Y / 2 - RavenLayout.FlightArea.Position.Y;
        float bannerScaleLimit = (Size.Y / 2 - Hud.BannerHeight - 4f) * squash / flightOffset;
        if (bannerScaleLimit > 0) scale = Math.Min(scale, bannerScaleLimit);
        _canvas.Scale = new Vector2(scale, scale / squash);
        _canvas.Position = (Size - Design * _canvas.Scale) / 2;
        foreach (var candle in _candles)
        {
            candle.ReducedMotion = ReducedMotion;
            candle.Update(_time, delta);
        }
        _lamp.SetGroundLight(new(_candles[6].FlameStrength, _candles[7].FlameStrength));
        _bird.Update(_time, delta, !_bird.Motion.GazeLocked && IsVisibleInTree() && _canInteract());
        _rewards.Update(_time);
        if (_timeline is not null && _plan is { } plan)
            foreach (var cue in _timeline.Advance(delta))
                if (_shared) OnSharedCue(cue, plan); else OnCue(cue, plan);
    }

    // Gameplay candles 0-5 follow the light count; 6-9 stay lit until the raven extinguishes all.
    internal void SetCandles(int lights)
    {
        for (int i = 0; i < _candles.Count; i++)
        {
            _candles[i].ReducedMotion = ReducedMotion;
            _candles[i].SetLit(RavenCandleLightHooks.IsLit(i, lights), false);
        }
    }

    private void IgniteEarnedCandles(RavenRoundPlan plan)
    {
        for (int i = Math.Max(0, plan.LightsBefore); i < Math.Min(6, plan.LightsAfter); i++)
        {
            var candle = _candles[i];
            if (candle.Lit) continue;
            candle.SetLit(true, true);
            _playAudio("candle.light");
        }
    }

    internal void ExtinguishAll(bool playSound = false)
    {
        bool extinguished = false;
        foreach (var candle in _candles.Where(candle => candle.Lit))
        {
            candle.SetLit(false, true);
            extinguished = true;
        }
        if (playSound && extinguished) _playAudio("candle.out");
    }

    private void AddBackdrop()
    {
        AddChild(new ColorRect { Color = RavenLayout.SkyBase, MouseFilter = MouseFilterEnum.Ignore, AnchorRight = 1, AnchorBottom = 1 });
        if (RavenAssetsHooks.Texture("tex.sky") is { } sky)
            AddSkyLayer("Starfield", new AtlasTexture { Atlas = sky, Region = RavenLayout.SkySource }, RavenLayout.SkyOpacity);
        if (RavenAssetsHooks.Texture("tex.sky_vignette") is { } vignette)
            AddSkyLayer("SkyVignette", vignette, 1);
    }

    private void AddSkyLayer(string name, Texture2D texture, float opacity)
    {
        AddChild(new TextureRect
        {
            Name = name, Texture = texture, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale, TextureFilter = TextureFilterEnum.LinearWithMipmaps,
            Modulate = new Color(1, 1, 1, opacity), AnchorRight = 1, AnchorBottom = RavenLayout.GroundStart, MouseFilter = MouseFilterEnum.Ignore
        });
    }
}

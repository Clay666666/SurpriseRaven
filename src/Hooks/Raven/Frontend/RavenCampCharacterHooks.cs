using Godot;
using MegaCrit.Sts2.Core.Bindings.MegaSpine;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Helpers;

namespace SurpriseRaven.Hooks.Raven;

// Each seat owns its visual tree. The native NRestSiteCharacter never enters the tree:
// its Ready routine would install targeting controls and randomize the animation phase.
internal sealed partial class RavenCampCharacterHooks : Node2D
{
    private readonly Node2D _art = new() { Name = "CampArtwork", Modulate = Colors.Transparent };
    private readonly List<Node2D> _sprites = [];
    private readonly HashSet<Node2D> _posed = [];
    private Vector2 _bounds;
    private string _animation = "";
    private bool _waitForWorldTransforms = true;
    private int _measureFrames;
    private Vector2 _bakedOstyPosition;
    private SceneTree? _measurementTree;

    private RavenCampCharacterHooks()
    {
        Ready += PoseSprites;
        TreeExiting += StopMeasuring;
    }

    internal static Node2D? Create(Player player, int slot, Vector2 bounds)
    {
        var path = player.Character.RestSiteAnimPath;
        var animation = RavenCampCharacterFrameHooks.Animation(player.RunState.CurrentActIndex);
        if (animation is null || bounds.X <= 0 || bounds.Y <= 0) return null;
        RavenCampCharacterHooks? seat = null;
        Node2D? source = null;
        try
        {
            source = RavenStyleHooks.Native<Node2D>(path);
            if (source is null) return null;
            seat = new RavenCampCharacterHooks { Name = $"CampCharacter{slot}", _bounds = bounds, _animation = animation };
            seat.AddChild(seat._art);
            seat.TakeArtwork(source, slot);
            if (seat._sprites.Count == 0) throw new InvalidOperationException("No camp SpineSprite in the scene.");
            return seat;
        }
        catch (Exception error)
        {
            seat?.Free();
            Logger.Log($"[Raven MP] Unable to show camp character {path}: {error.Message}");
            return null;
        }
        finally { source?.Free(); }
    }

    private void TakeArtwork(Node2D source, int slot)
    {
        bool rear = slot >= 2;
        var ostyAnchor = source.GetNodeOrNull<Node2D>("OstyRightAnchor");
        var basis = RavenCampCharacterFrameHooks.SeatBasis(source.Transform, slot);
        // All shipped rest-site scenes have a zero-anchored hitbox beneath ControlRoot.
        // Its authored offsets are available before the room or skeleton enters the tree.
        var controlRoot = source.GetNode<Control>("ControlRoot");
        var hit = controlRoot.GetNode<Control>("Hitbox");
        var fallback = basis * controlRoot.GetTransform() * new Rect2(hit.OffsetLeft, hit.OffsetTop,
            hit.OffsetRight - hit.OffsetLeft, hit.OffsetBottom - hit.OffsetTop);
        if (!RavenCampCharacterFrameHooks.HasBounds(fallback)) throw new InvalidOperationException("Empty native camp hitbox.");
        Node2D? companion = null;
        foreach (var sprite in source.GetChildren().OfType<Node2D>()
                     .Where(node => node.GetClass() == MegaSprite.spineClassName).ToArray())
        {
            bool osty = sprite.Name == "Osty";
            if (osty && rear && ostyAnchor is not null) sprite.Position = ostyAnchor.Position;
            // Left-multiply the original basis so baked scale, reflection and rotation survive.
            var transform = basis * sprite.Transform;
            source.RemoveChild(sprite);
            _art.AddChild(sprite);
            sprite.Transform = transform;
            if (osty) { companion = sprite; _bakedOstyPosition = sprite.Position; }
            if (osty && rear) _art.MoveChild(sprite, 0);
            IgnoreInput(sprite);
            _sprites.Add(sprite);
        }
        // The two shipped Osty .skel headers share a 681 x 372.063 setup box around (0,0).
        // Include its conservative extent when framing before the animated bounds are available.
        Rect2? pet = companion?.Transform * new Rect2(-341, -193, 682, 386);
        _art.Transform = RavenCampCharacterFrameHooks.Fit(fallback, pet, _bounds, out var lift);
        if (companion is not null) companion.Position = _bakedOstyPosition - new Vector2(0, lift);
    }

    private static void IgnoreInput(Node node)
    {
        node.SetProcessInput(false);
        node.SetProcessUnhandledInput(false);
        if (node is Control control)
        {
            control.MouseFilter = Control.MouseFilterEnum.Ignore;
            control.FocusMode = Control.FocusModeEnum.None;
        }
        if (node is CollisionObject2D collision) collision.InputPickable = false;
        foreach (var child in node.GetChildren()) IgnoreInput(child);
    }

    private void PoseSprites()
    {
        StartMeasuring();
        foreach (var node in _sprites)
        {
            var sprite = new MegaSprite(node);
            this.RunWhenSpineReady(sprite, state =>
            {
                if (!GodotObject.IsInstanceValid(this) || !IsInsideTree() || IsQueuedForDeletion()) return;
                if (!sprite.HasAnimation(_animation))
                {
                    Logger.Log($"[Raven MP] Camp skeleton {node.Name} lacks {_animation}.");
                    ShowArtwork();
                    return;
                }
                state.SetAnimation(_animation, true);
                using var entry = state.GetCurrent(0);
                entry?.SetMixDuration(0f);
                entry?.SetTrackTime(0f);
                state.SetTimeScale(node.Name == "Osty" ? 1f : 0f);
                using var skeleton = sprite.GetSkeleton();
                if (skeleton is null) return;
                state.Update(0f);
                state.Apply(skeleton);
                _posed.Add(node);
                if (_posed.Count == _sprites.Count)
                {
                    _measureFrames = 0;
                    StartMeasuring();
                }
            });
        }
    }

    private void StartMeasuring()
    {
        if (_measurementTree is not null) return;
        _measurementTree = GetTree();
        _measurementTree.ProcessFrame += Measure;
    }

    private void StopMeasuring()
    {
        if (_measurementTree is not null && GodotObject.IsInstanceValid(_measurementTree))
            _measurementTree.ProcessFrame -= Measure;
        _measurementTree = null;
    }

    private void Measure()
    {
        // Late loading still receives its readiness callback. If the extension cannot measure
        // a pose, retain the native hitbox framing instead of polling every subsequent frame.
        if (++_measureFrames >= 8) { ShowArtwork(); return; }
        if (_posed.Count != _sprites.Count) return;
        if (_waitForWorldTransforms) { _waitForWorldTransforms = false; return; }
        if (FitArtwork()) ShowArtwork();
    }

    private void ShowArtwork()
    {
        _art.Modulate = Colors.White;
        StopMeasuring();
    }

    private bool FitArtwork()
    {
        Rect2? body = null, pet = null;
        Node2D? osty = null;
        foreach (var node in _sprites)
        {
            using var skeleton = new MegaSprite(node).GetSkeleton();
            if (skeleton is null) return false;
            var local = skeleton.GetBounds().Abs();
            if (!RavenCampCharacterFrameHooks.HasBounds(local)) return false;
            var transform = node.Transform;
            if (node.Name == "Osty")
            {
                transform.Origin = _bakedOstyPosition;
                pet = transform * local;
                osty = node;
            }
            else
            {
                var box = transform * local;
                body = body?.Merge(box) ?? box;
            }
        }
        if (body is not { } hero) return false;
        _art.Transform = RavenCampCharacterFrameHooks.Fit(hero, pet, _bounds, out var lift);
        if (osty is not null) osty.Position = _bakedOstyPosition - new Vector2(0f, lift);
        return true;
    }
}

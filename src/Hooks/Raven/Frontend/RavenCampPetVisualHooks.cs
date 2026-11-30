using Godot;
using MegaCrit.Sts2.Core.Bindings.MegaSpine;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes.Combat;

namespace SurpriseRaven.Hooks.Raven;

internal static partial class RavenCampPetHooks
{
    // Native ally visuals face right. Only their renderer is mounted, never the
    // combat creature or pet model. The returned origin is the bottom-centre of its bounds.
    internal static Node2D? Create(RavenCampPet pet, Vector2 bounds, bool facesLeft)
    {
        if (bounds.X <= 0 || bounds.Y <= 0) return null;
        var visual = RavenStyleHooks.Native<NCreatureVisuals>($"res://scenes/creature_visuals/{pet.VisualId}.tscn");
        if (visual is null) return null;
        try
        {
            var hitbox = visual.GetNode<Control>("%Bounds");
            var nativeBounds = new Rect2(hitbox.OffsetLeft, hitbox.OffsetTop,
                hitbox.OffsetRight - hitbox.OffsetLeft, hitbox.OffsetBottom - hitbox.OffsetTop);
            visual.Transform = Fit(nativeBounds, bounds, facesLeft);
            foreach (var node in visual.FindChildren("*", "Control", true, false).OfType<Control>())
            {
                node.FocusMode = Control.FocusModeEnum.None;
                node.MouseFilter = Control.MouseFilterEnum.Ignore;
            }
            visual.Ready += () => StartIdle(visual, pet);
            var anchor = new Node2D { Name = $"CampPet_{pet.VisualId}_{pet.Copy}" };
            anchor.AddChild(visual);
            return anchor;
        }
        catch (Exception error)
        {
            visual.Free();
            Logger.Log($"[Raven MP] Could not mount {pet.VisualId}: {error.Message}");
            return null;
        }
    }

    internal static Transform2D Fit(Rect2 native, Vector2 box, bool facesLeft)
    {
        if (native.Size.X <= 0 || native.Size.Y <= 0)
            throw new ArgumentException("Pet visual has empty Bounds.", nameof(native));
        float factor = Math.Min(box.X / native.Size.X, box.Y / native.Size.Y);
        var scale = new Vector2(facesLeft ? -factor : factor, factor);
        var foot = new Vector2(native.GetCenter().X, native.End.Y);
        return new(new Vector2(scale.X, 0), new Vector2(0, scale.Y), -foot * scale);
    }

    private static void StartIdle(NCreatureVisuals visual, RavenCampPet pet)
    {
        var sprite = visual.SpineBody ?? new MegaSprite(visual.GetNode<Node2D>("%Visuals"));
        visual.RunWhenSpineReady(sprite, state =>
        {
            if (!GodotObject.IsInstanceValid(visual) || visual.IsQueuedForDeletion() || !visual.IsInsideTree()) return;
            if (pet.Skin.Length > 0 && sprite.GetSkeleton() is { } skeleton)
                ApplyAppearance(sprite, skeleton, pet);
            state.SetAnimation("idle_loop", loop: true);
        });
    }

    private static void ApplyAppearance(MegaSprite sprite, MegaSkeleton skeleton, RavenCampPet pet)
    {
        var data = skeleton.GetData();
        var skin = data?.FindSkin(pet.Skin);
        if (skin is null || data is null) return;
        if (pet.EyeSkin.Length > 0)
        {
            var eyes = data.FindSkin(pet.EyeSkin) ?? data.FindSkin("eye/ironclad");
            if (eyes is not null)
            {
                var combined = sprite.NewSkin("custom-skin");
                combined.AddSkin(skin);
                combined.AddSkin(eyes);
                skin = combined;
            }
        }
        skeleton.SetSkin(skin);
        skeleton.SetSlotsToSetupPose();
    }
}

using Godot;
using SurpriseRaven.Hooks.Raven;
using static Program;

internal static class BirdMirroredIdleCases
{
    internal static void Run(int fps)
    {
        CheckOverheadPreen(fps);
        foreach (int side in new[] { 1, -1 })
        {
            var bird = new RavenBirdMotion(RavenLayout.Perch, 7919);
            var cap = bird.FootPivot;
            var pointer = cap + new Vector2(420, -57);
            TurnToPointer();
            if (side < 0)
            {
                pointer.X = cap.X - 420;
                TurnToPointer();
            }
            var missing = Enum.GetValues<RavenIdleAction>().Where(a => a != RavenIdleAction.None).ToHashSet();
            int tick = 0;
            while (missing.Count > 0 && tick < 480 * fps)
            {
                bird.Update(1d / fps, pointer);
                tick++;
                var action = bird.IdleAction;
                if (!missing.Remove(action)) continue;
                Check(!bird.Turning && bird.Facing == -side, $"{action} starts in the settled stance facing the stationary pointer");
                var motion = new Gesture();
                while (bird.IdleAction == action && tick < 480 * fps)
                {
                    motion.Observe(bird, action, side, cap);
                    bird.Update(1d / fps, pointer);
                    tick++;
                }
                Check(motion.Visible(action) && bird.IdleAction == RavenIdleAction.None,
                    $"{action} completes with a visible gesture after turning to side {side} at {fps} fps");
                Check(bird.FootPivot.DistanceTo(cap) < .02f, $"{action} ends with the grip back on the finial");
            }
            Check(missing.Count == 0, "Every quiet gesture occurs with the mouse still after a genuine step-around");
            foreach (var headGesture in new[] { RavenIdleAction.Listen, RavenIdleAction.Preen })
            {
                for (tick = 0; tick < 300 * fps && bird.IdleAction != headGesture; tick++) bird.Update(1d / fps, pointer);
                Check(bird.IdleAction == headGesture && bird.Facing == -side, "A head gesture begins in the correct stance");
                bird.ReducedMotion = true;
                float peakTurn = 0;
                while (bird.IdleAction == headGesture)
                {
                    float angle = bird.BeakDirection.AngleTo((pointer - bird.NeckWorld).Normalized());
                    peakTurn = Math.Max(peakTurn, Math.Abs(angle));
                    bird.Update(1d / fps, pointer);
                }
                Check(peakTurn is > .025f and < .40f, "Reduced motion keeps the head gesture visible and small");
                bird.ReducedMotion = false;
            }
            for (tick = 0; tick < 300 * fps && (bird.IdleAction != RavenIdleAction.Preen || bird.Pose.IdleHeadFocus < .9f); tick++)
                bird.Update(1d / fps, pointer);
            Check(bird.IdleAction == RavenIdleAction.Preen && bird.Pose.IdleHeadFocus >= .9f, "An active preen can be interrupted");
            if (side > 0)
            {
                bird.SetOfferingGaze(true);
                Check(bird.IdleAction == RavenIdleAction.None && bird.Pose.IdleHeadFocus == 0 && bird.GazeLocked
                    && bird.BeakDirection.X * side > .95f, "A settled offering immediately takes the neck out of the feathers");
            }
            else
            {
                pointer.Y += 140;
                bird.Update(1d / fps, pointer);
                Check(bird.IdleAction == RavenIdleAction.None, "Fresh pointer movement interrupts a preen");
                for (int i = 0; i < fps; i++) bird.Update(1d / fps, pointer);
                Check(bird.Pose.IdleHeadFocus == 0 && bird.BeakDirection.Dot((pointer - bird.NeckWorld).Normalized()) > .998f,
                    "The head returns to the current stationary pointer after the interruption");
            }

            void TurnToPointer()
            {
                bool stepped = false;
                for (int i = 0; i < fps * 3; i++)
                {
                    bird.Update(1d / fps, pointer);
                    stepped |= bird.Turning;
                    if (stepped && !bird.Turning) break;
                }
                Check(stepped && !bird.Turning && bird.Facing == -Math.Sign(pointer.X - cap.X),
                    "The motion completed its actual pointer-triggered turn before sampling");
            }
        }
    }

    private static void CheckOverheadPreen(int fps)
    {
        foreach (int x in new[] { 945, 990 })
        {
            var bird = new RavenBirdMotion(RavenLayout.Perch, 7919);
            var pointer = new Vector2(x, 5);
            int sampled = 0;
            float worstAngle = 0, worstEyeStep = 0;
            for (int i = 0; i < 240 * fps; i++)
            {
                var before = bird.BeakDirection;
                var eye = bird.HeadWorld * RavenBirdEyeHooks.Center;
                bird.Update(1d / fps, pointer);
                if (bird.IdleAction != RavenIdleAction.Preen)
                {
                    if (sampled > 0) break;
                    continue;
                }
                worstAngle = Math.Max(worstAngle, Math.Abs(before.AngleTo(bird.BeakDirection)));
                worstEyeStep = Math.Max(worstEyeStep, eye.DistanceTo(bird.HeadWorld * RavenBirdEyeHooks.Center));
                sampled++;
            }
            Check(sampled > fps && worstAngle * fps < 13.2f && worstEyeStep * fps < 490,
                "An overhead pointer allows the preening bill and painted eye to travel continuously through the vertical");
        }
    }

    private sealed class Gesture
    {
        private bool _listened, _preened, _raisedFoot, _openBill;
        private int _hops;
        private bool _airborne;
        private float _wingLow = float.PositiveInfinity, _wingHigh = float.NegativeInfinity, _travel;

        internal void Observe(RavenBirdMotion bird, RavenIdleAction action, int side, Vector2 cap)
        {
            var pose = bird.Pose;
            switch (action)
            {
                case RavenIdleAction.Listen:
                    _listened |= pose.IdleHeadFocus > .9f && bird.BeakDirection.X * side > .7f && bird.BeakDirection.Y < -.32f;
                    break;
                case RavenIdleAction.Preen:
                    var tip = bird.Transform.AffineInverse() * bird.BeakPosition;
                    _preened |= pose.Ruffle > .38f && tip is { X: > -15 and < 40, Y: > 0 and < 24 };
                    break;
                case RavenIdleAction.ShiftFoot:
                    var grip = bird.Transform * pose.GripToBody;
                    var support = grip * RavenBirdGripArtHooks.Pad(0, false, pose.FarFootLift);
                    if (Math.Abs(support.Y - (cap.Y - 2)) > .02f) throw new InvalidOperationException("Supporting foot left the cap");
                    _raisedFoot |= (grip * RavenBirdGripArtHooks.Pad(0, true, pose.FootLift)).Y < cap.Y - 8;
                    break;
                case RavenIdleAction.WingFlap when pose.WingSpread > .7f:
                    var painted = new WingTop();
                    RavenBirdArtHooks.PaintNearWing(new RavenPen(painted).With(bird.Transform), pose);
                    _wingLow = Math.Min(_wingLow, painted.Top);
                    _wingHigh = Math.Max(_wingHigh, painted.Top);
                    break;
                case RavenIdleAction.DoubleHopStretch:
                    bool air = bird.FootPivot.Y < cap.Y - .1f;
                    if (air && !_airborne) _hops++;
                    _airborne = air;
                    _openBill |= _hops == 2 && !air && RavenBirdArtHooks.JawAngle(pose) > .7f;
                    break;
                case RavenIdleAction.March:
                    _travel = Math.Max(_travel, (bird.FootPivot.X - cap.X) * side);
                    break;
            }
        }

        internal bool Visible(RavenIdleAction action) => action switch
        {
            RavenIdleAction.Listen => _listened,
            RavenIdleAction.Preen => _preened,
            RavenIdleAction.ShiftFoot => _raisedFoot,
            RavenIdleAction.WingFlap => _wingHigh - _wingLow > 40,
            RavenIdleAction.DoubleHopStretch => _hops == 2 && _openBill,
            RavenIdleAction.March => _travel > 4,
            _ => false
        };
    }

    private sealed class WingTop : IRavenPainter
    {
        internal float Top { get; private set; } = float.PositiveInfinity;
        private void Include(Vector2[] p) => Top = Math.Min(Top, p.Min(v => v.Y));
        public void Fill(Vector2[] points, Color color) => Include(points);
        public void Shade(Vector2[] points, Color[] colors) => Include(points);
        public void Stroke(Vector2[] points, Color color, float width, bool closed) => Include(points);
    }
}

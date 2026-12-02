using System.Globalization;
using System.IO.Compression;
using System.Text.Json;
using Godot;
using SurpriseRaven.Hooks.Raven;
using RavenPreview;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
if (args.Length != 2) throw new ArgumentException("Expected frontend config and output pose-data path.");
var jsonOptions = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
using var config = JsonDocument.Parse(File.ReadAllText(args[0]));
var timings = config.RootElement.GetProperty("timings").Deserialize<RavenTimings>(jsonOptions)!;
var draw = new Drawing();
var lamp = draw.Layer(RavenLampPaintHooks.Paint);
var candles = RavenLayout.Candles.Select((spot, index) =>
{
    var frame = RavenCandleArtHooks.Frame(spot);
#if BEFORE
    var levels = new[] { 0f, 1f }.Select(s => draw.Layer(pen =>
        RavenCandleArtHooks.Paint(pen.At(frame.Position), spot, frame.Size, index, s))).ToArray();
#else
    // The wick and the surrounding material cool at different rates.
    var levels = Enumerable.Range(0, 16).Select(i => draw.Layer(pen =>
        RavenCandleArtHooks.Paint(pen.At(frame.Position), spot, frame.Size, index, (i / 4) / 3f, (i % 4) / 3f))).ToArray();
#endif
    return new { levels, wick = Drawing.Point(frame.Position + frame.Wick), size = frame.Flame.Size.X };
}).ToArray();
var bird = new RavenBirdMotion(RavenLayout.Perch, 7919);
#if BEFORE
bird.Update(1/60d);
var still = draw.Layer(p => RavenBirdArtHooks.Paint(p.With(bird.Transform), bird.Pose));
object data = new { lamp, candles, still, shapes = draw.Shapes };
const string variable = "before";
#else
var altars = Enumerable.Range(0, 4).Select(i => draw.Layer(pen => RavenSacrificeArtHooks.Paint(
    pen.At(RavenLayout.Altar), RavenSacrificeArtHooks.Radius, i is 1 or 2, i == 2, i == 3 ? 1 : 0))).ToArray();
var groundLights = new[] { 6, 7 }.Select(index => draw.Layer(pen => RavenCandleLightHooks.GroundReflection(pen, index, 1))).ToArray();
var scene = new Clips(draw, timings);
var idle = scene.Idle();
var rig = new {
    neck = Drawing.Point(RavenBirdArtHooks.Neck), beak = Drawing.Point(RavenBirdArtHooks.BeakTip),
    foot = Drawing.Point(bird.FootPivot), localFoot = Drawing.Point(RavenBirdArtHooks.Feet), eye = Drawing.Point(RavenBirdEyeHooks.Center),
    limits = RavenBirdEyeHooks.Limits.Select(p => new[] {p.Inward.X,p.Inward.Y,p.Clearance}).ToArray(),
    eyeGain = RavenBirdEyeHooks.PointerGain, follow = RavenBirdGazeHooks.FollowSeconds,
    returnTime = RavenBirdGazeHooks.ReturnSeconds, centerRadius = RavenBirdGazeHooks.CenterRadius,
    sideThreshold = RavenBirdGazeHooks.SideThreshold, stretchLift = RavenBirdMotion.StretchLiftRadians
};
var turn = scene.Turn();
var turnReplay = scene.TurnReplay();
var listen = Clips.Gesture(idle, RavenIdleAction.Listen);
var shift = Clips.Gesture(idle, RavenIdleAction.ShiftFoot);
var preen = Clips.Gesture(idle, RavenIdleAction.Preen);
var flap = Clips.Gesture(idle, RavenIdleAction.WingFlap);
var hop = Clips.Gesture(idle, RavenIdleAction.DoubleHopStretch);
var march = Clips.Gesture(idle, RavenIdleAction.March);
var marchRecovery = scene.MarchRecovery(idle);
var round = scene.Round(false, false);
var roundRight = scene.Round(false, false, faceRight: true);
var bonus = scene.Round(true, false);
var swallow = scene.Round(false, true);
var reduced = scene.Round(true, false, reduced: true);
static float[] Bounds(Rect2 r) => [r.Position.X, r.Position.Y, r.Size.X, r.Size.Y];
object data = new { lamp, candles, altars, groundLights, sky = Bounds(RavenLayout.Sky(RavenStyleHooks.Design)),
    skySource = Bounds(RavenLayout.SkySource), skyOpacity = RavenLayout.SkyOpacity, skyBase = "#" + RavenLayout.SkyBase.ToHtml(false),
    ground = Bounds(RavenLayout.Ground(RavenStyleHooks.Design)), stairs = Bounds(RavenLayout.Stairs), altar = Drawing.Point(RavenLayout.Altar),
    radius = Drawing.Point(RavenSacrificeArtHooks.Radius), perch = Drawing.Point(RavenLayout.Perch),
    idle, rig, turn, turnReplay, listen, shift, preen, flap, hop, march, marchRecovery,
    round, roundRight, bonus, swallow, reduced, offerFly = timings.OfferFly,
    fps = Clips.Fps, shapes = draw.Shapes };
const string variable = "beta";
#endif
using var buffer = new MemoryStream();
using (var gz = new GZipStream(buffer, CompressionLevel.SmallestSize, true))
    JsonSerializer.Serialize(gz, data);
string output = Path.GetFullPath(args[1]);
Directory.CreateDirectory(Path.GetDirectoryName(output)!);
File.WriteAllText(output, Convert.ToBase64String(buffer.ToArray()));
#if !BEFORE
var initialCandles = candles.Select((candle, i) =>
{
    bool lit = RavenCandleLightHooks.IsLit(i, 3);
    return new FirstFrame.Candle(candle.levels[lit ? 15 : 0], candle.wick, candle.size, lit);
}).ToArray();
FirstFrame.Write(Path.Combine(Path.GetDirectoryName(output)!, "first-frame.svg"), draw, lamp, groundLights, altars[1], initialCandles, idle[0]);
#endif
Console.WriteLine($"{variable}: {draw.Shapes.Count} unique drawing operations, {buffer.Length:N0} compressed bytes -> {output}");

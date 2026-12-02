#if !BEFORE
using System.Globalization;
using System.Xml.Linq;
using SurpriseRaven.Hooks.Raven;

namespace RavenPreview;

// The poster uses the same layers as the initial 1920x1080 interactive scene.
// Only the flame atlas shader has a static analogue: the upright core and halo.
internal sealed class FirstFrame(Drawing drawing)
{
    internal sealed record Candle(int[] Layer, float[] Wick, float Size, bool Lit);
    private static readonly XNamespace Svg = "http://www.w3.org/2000/svg";
    private const string Prefix = "raven-poster-";
    private readonly XElement _defs = new(Svg + "defs");
    private readonly HashSet<int> _gradients = [];

    internal static void Write(string path, Drawing drawing, int[] lamp, int[][] groundLights, int[] altar, Candle[] candles, BirdFrame bird)
    {
        var poster = new FirstFrame(drawing);
        var root = new XElement(Svg + "svg", new XAttribute("viewBox", "0 0 1920 1080"),
            new XAttribute("width", 1920), new XAttribute("height", 1080), new XAttribute("role", "img"),
            new XAttribute("aria-label", "渡鸦栖在灯顶，三支进度烛点亮，灯下石地刻着献祭环。"),
            new XAttribute("data-raven-layer", "stage"), poster._defs);
        root.Add(poster.Backdrop(), ImageLayer("ground", RavenLayout.Ground(RavenStyleHooks.Design), "__RAVEN_GROUND__"),
            poster.Layer("ground-light", groundLights.SelectMany(layer => layer).ToArray()), ImageLayer("stairs", RavenLayout.Stairs, "__RAVEN_STAIRS__"),
            poster.Layer("lamp", lamp), poster.Layer("altar", altar));
        var candleLayer = Group("candles");
        var flameLayer = Group("flames");
        for (int i = 0; i < candles.Length; i++)
        {
            Candle candle = candles[i];
            var body = poster.Layer("candle", candle.Layer);
            body.SetAttributeValue("data-raven-candle", i);
            body.SetAttributeValue("data-lit", candle.Lit ? "true" : "false");
            candleLayer.Add(body);
            if (candle.Lit) flameLayer.Add(Flame(candle, i));
        }
        var raven = Group("bird");
        var torso = poster.Layer("body", bird.body);
        var head = poster.Layer("head", bird.head);
        var pupil = poster.Layer("pupil", bird.pupil);
        var wing = poster.Layer("wing", bird.wing);
        string Matrix(float[] values) => "matrix(" + string.Join(" ", values.Select(Number)) + ")";
        torso.SetAttributeValue("transform", Matrix(bird.matrix));
        head.SetAttributeValue("transform", Matrix(bird.headMatrix));
        pupil.SetAttributeValue("transform", $"translate({Number(bird.eyeOffset[0])} {Number(bird.eyeOffset[1]*bird.lid)})");
        wing.SetAttributeValue("transform", Matrix(bird.matrix));
        head.Add(pupil);
        raven.Add(torso, head, wing);
        raven.SetAttributeValue("opacity", Number(bird.alpha));
        root.Add(candleLayer, flameLayer, Relic(), raven);
        File.WriteAllText(path, root.ToString(SaveOptions.DisableFormatting));
    }

    private static XElement Group(string layer) => new(Svg + "g", new XAttribute("data-raven-layer", layer));
    private static XElement ImageLayer(string layer, Godot.Rect2 bounds, string image) => new(Svg + "image",
        new XAttribute("data-raven-layer", layer), new XAttribute("href", image), new XAttribute("preserveAspectRatio", "none"),
        new XAttribute("x", Number(bounds.Position.X)), new XAttribute("y", Number(bounds.Position.Y)),
        new XAttribute("width", Number(bounds.Size.X)), new XAttribute("height", Number(bounds.Size.Y)));
    private static string Number(float value) => value.ToString("0.###", CultureInfo.InvariantCulture);
    private static string Ref(string id) => $"url(#{Prefix}{id})";

    private XElement Layer(string name, int[] indices)
    {
        var group = Group(name);
        foreach (int index in indices)
        {
            object[] shape = drawing.Shapes[index];
            var path = new XElement(Svg + "path", new XAttribute("d", (string)shape[0]));
            if (Convert.ToSingle(shape[2]) > 0)
            {
                path.SetAttributeValue("fill", "none");
                path.SetAttributeValue("stroke-width", shape[2]);
                SetColor(path, "stroke", (string)shape[1]);
            }
            else if (shape.Length == 3) SetColor(path, "fill", (string)shape[1]);
            else
            {
                string id = "g" + index;
                if (_gradients.Add(index))
                    _defs.Add(new XElement(Svg + "linearGradient", new XAttribute("id", Prefix + id),
                        new XAttribute("gradientUnits", "userSpaceOnUse"), new XAttribute("x1", shape[4]),
                        new XAttribute("y1", shape[5]), new XAttribute("x2", shape[6]), new XAttribute("y2", shape[7]),
                        Stop("0", (string)shape[1]), Stop("1", (string)shape[3])));
                path.SetAttributeValue("fill", Ref(id));
            }
            group.Add(path);
        }
        return group;
    }

    private static void SetColor(XElement element, string attribute, string color)
    {
        element.SetAttributeValue(attribute, color[..7]);
        if (color.Length == 9 && !color.EndsWith("ff", StringComparison.OrdinalIgnoreCase))
        {
            float alpha = Convert.ToByte(color[7..], 16) / 255f;
            element.SetAttributeValue(attribute == "stop-color" ? "stop-opacity" : attribute + "-opacity", Number(alpha));
        }
    }

    private static XElement Stop(string offset, string color)
    {
        var stop = new XElement(Svg + "stop", new XAttribute("offset", offset));
        SetColor(stop, "stop-color", color);
        return stop;
    }

    private XElement Backdrop()
    {
        var halo = new XElement(Svg + "radialGradient", new XAttribute("id", Prefix + "halo"),
            Stop("0", "#ffa04de6"), Stop("0.35", "#ffa04d4d"), Stop("1", "#ffa04d00"));
        var fire = new XElement(Svg + "linearGradient", new XAttribute("id", Prefix + "fire"),
            new XAttribute("x2", "0%"), new XAttribute("y2", "100%"),
            Stop("0", "#fb9651"), Stop(".53", "#fff2bf"), Stop(".8", "#ffdd7e"), Stop("1", "#7978d8"));
        _defs.Add(halo, fire);
        var group = Group("backdrop");
        var sky = RavenLayout.Sky(RavenStyleHooks.Design);
        var source = RavenLayout.SkySource;
        var crop = new XElement(Svg + "svg", new XAttribute("data-raven-layer", "sky-frame"),
            new XAttribute("x", 0), new XAttribute("y", 0), new XAttribute("width", Number(sky.Size.X)), new XAttribute("height", Number(sky.Size.Y)),
            new XAttribute("viewBox", string.Join(" ", new[] {source.Position.X, source.Position.Y, source.Size.X, source.Size.Y}.Select(Number))),
            new XAttribute("preserveAspectRatio", "none"), new XAttribute("overflow", "hidden"),
            new XAttribute("opacity", Number(RavenLayout.SkyOpacity)),
            ImageLayer("sky", new Godot.Rect2(0,0,4096,2048), "__RAVEN_SKY__"));
        group.Add(Rect("#" + RavenLayout.SkyBase.ToHtml(false)), crop, ImageLayer("sky_vignette", sky, "__RAVEN_SKY_VIGNETTE__"));
        return group;
    }

    private static XElement Rect(string fill) => new(Svg + "rect", new XAttribute("width", 1920),
        new XAttribute("height", 1080), new XAttribute("fill", fill));

    private static XElement Flame(Candle candle, int index)
    {
        var group = Group("flame");
        group.SetAttributeValue("data-raven-flame", index);
        group.SetAttributeValue("transform", $"translate({Number(candle.Wick[0])} {Number(candle.Wick[1])})");
        float flicker = RavenCandleArtHooks.Flicker(0, index);
        group.Add(new XElement(Svg + "circle", new XAttribute("cy", -15), new XAttribute("r", 95),
            new XAttribute("fill", Ref("halo")), new XAttribute("opacity", Number(.55f * flicker))));
        float height = candle.Size * .4f * (1 + .8f * (flicker - .94f));
        var tip = new XElement(Svg + "g", new XAttribute("transform",
            $"translate(0 {Number(-.005f * candle.Size)}) scale({Number(candle.Size * .082f)} {Number(height)})"));
        tip.Add(Path("M0 0C-1 -.08 -1.3 -.37 -.7 -.58C-.35 -.74 -.12 -.9 0 -1C.08 -.82 .6 -.67 .9 -.48C1.15 -.2 .65 -.04 0 0Z", Ref("fire")),
            Path("M0 -.1C-.5 -.2 -.49 -.37 -.09 -.58C.13 -.47 .44 -.34 .38 -.23C.32 -.15 .18 -.1 0 -.1Z", "#fff9d9"));
        group.Add(tip);
        return group;
    }

    private static XElement Path(string d, string fill) => new(Svg + "path",
        new XAttribute("d", d), new XAttribute("fill", fill));

    // Same draggable pendant as the preview's default inspection mode.
    private static XElement Relic()
    {
        var group = Group("relic");
        group.SetAttributeValue("transform", "translate(590 142) scale(1.5)");
        group.Add(new XElement(Svg + "ellipse", new XAttribute("cy", -21), new XAttribute("rx", 6),
            new XAttribute("ry", 8), new XAttribute("fill", "#4e3927"), new XAttribute("stroke", "#17151b"),
            new XAttribute("stroke-width", 3)));
        var pendant = Path("M-15 -16Q1 -23 17 -13Q17 9 -11 29Q-4 6 -15 -16Z", "#d7c69d");
        pendant.SetAttributeValue("stroke", "#17151b");
        pendant.SetAttributeValue("stroke-width", 3);
        var band = Path("M-14 -11L15 -7", "none");
        band.SetAttributeValue("stroke", "#d8ac66");
        band.SetAttributeValue("stroke-width", 4);
        group.Add(pendant, band);
        return group;
    }
}
#endif

// CPU version of RavenCandleHooks' two canvas shaders. All image data comes from the local preview.
(() => {
    "use strict";
    const cell = 96;
    const cellsPerRow = 8;
    const frames = 64;
    const flameExposure = [9, 1.15, 0.8];
    const clamp = x => Math.max(0, Math.min(1, x));
    const mix = (a, b, amount) => a + (b - a) * amount;
    function smoothstep(a, b, x) {
        const t = clamp((x - a) / (b - a));
        return t * t * (3 - 2 * t);
    }
    function teardrop(y, tip) {
        y = clamp(y);
        return Math.pow(y, 0.45) * Math.pow(1 - y, tip) * 2.55;
    }
    function canvas(width, height) {
        const surface = document.createElement("canvas");
        surface.width = width;
        surface.height = height;
        return surface;
    }
    async function readAtlas(url) {
        if (typeof url !== "string" || !url.startsWith("data:image/png;base64,")) {
            throw new Error("预览缺少内嵌的蜡烛 PNG 图集。");
        }
        const img = new Image();
        await new Promise((resolve, reject) => {
            img.onload = resolve;
            img.onerror = () => reject(new Error("无法读取预览内嵌的蜡烛纹理。"));
            img.src = url;
        });
        const width = cell * cellsPerRow;
        const ctx = canvas(width, width).getContext("2d", { willReadFrequently: true });
        ctx.imageSmoothingQuality = "high";
        ctx.drawImage(img, 0, 0, width, width);
        return ctx.getImageData(0, 0, width, width);
    }

    function pixel(frame, x, y) {
        return 4 * ((Math.floor(frame / cellsPerRow) * cell + y) * cell * cellsPerRow
            + (frame % cellsPerRow) * cell + x);
    }
    function drawCell(ctx, sheet, frame, x, y, w, h) {
        ctx.drawImage(sheet, frame % cellsPerRow * cell, Math.floor(frame / cellsPerRow) * cell,
            cell, cell, x, y, w, h);
    }
    function bakeFire(source) {
        // Pre-bake the original 24 fps strip and its intermediate samples. Crossfade the raw
        // texels before applying the shader so that an interpolated frame keeps its opacity.
        const out = canvas(cell * cellsPerRow, cell * frames * 2 / cellsPerRow);
        const ctx = out.getContext("2d");
        const result = ctx.createImageData(out.width, out.height);
        const sample = source.data;
        for (let frame = 0; frame < frames * 2; frame++) {
            const phase = frame / 2;
            const a = Math.floor(phase), b = (a + 1) % frames, frac = phase - a;
            const lean = 0.006 * Math.sin(phase * 0.21);
            for (let y = 0; y < cell; y++) {
                const v = (y + 0.5) / cell;
                const height = (0.875 - v) / 0.4;
                const outerHeight = (0.875 - v) / 0.47;
                if (outerHeight <= 0 || outerHeight >= 1) continue;
                const inside = smoothstep(0, 0.04, height) * (height <= 1 ? 1 : 0);
                const radius = Math.max(0.0001, 0.082 * teardrop(height, 1.1));
                const envelopeRadius = Math.max(0.0001, 0.115 * teardrop(outerHeight, 0.9));
                const blue = 1 - smoothstep(0, 0.2, height);
                for (let x = 0; x < cell; x++) {
                    const dx = Math.abs((x + 0.5) / cell - 0.5 - lean * height * height);
                    const q = dx / radius;
                    const envelope = (1 - smoothstep(0.55, 1, dx / envelopeRadius)) * smoothstep(0, 0.04, outerHeight);
                    const core = (1 - smoothstep(0.6, 1, q)) * (1 - 0.6 * blue) * inside;
                    if (core <= 0 && envelope <= 0) continue;
                    const ia = pixel(a, x, y), ib = pixel(b, x, y);
                    const outer = mix(sample[ia + 3], sample[ib + 3], frac) / 255 * 0.7 * envelope;
                    const alpha = core + outer * (1 - core);
                    if (alpha <= 0) continue;
                    const edge = 1 - smoothstep(0.35, 0.95, q);
                    const white = (1 - smoothstep(0, 0.55, q)) * smoothstep(0.08, 0.3, height)
                        * (1 - smoothstep(0.45, 0.85, height));
                    const colors = [mix(1, 0.22, 0.8 * blue),
                        mix(mix(mix(0.5, 0.8, edge), 0.97, white), 0.38, 0.8 * blue),
                        mix(mix(mix(0.14, 0.38, edge), 0.82, white), 1, 0.8 * blue)];
                    const dest = pixel(frame, x, y);
                    for (let k = 0; k < 3; k++) {
                        const texel = mix(sample[ia + k], sample[ib + k], frac) / 255;
                        const tone = 1 - Math.exp(-Math.pow(texel, 2.2) * flameExposure[k]);
                        result.data[dest + k] = 255 * (colors[k] * core + tone * outer * (1 - core)) / alpha;
                    }
                    result.data[dest + 3] = 255 * alpha;
                }
            }
        }
        ctx.putImageData(result, 0, 0);
        return out;
    }
    function bakeSmoke(source) {
        const out = canvas(source.width, source.height);
        for (let i = 0; i < source.data.length; i += 4) {
            source.data[i + 3] = source.data[i] * 0.825;
            source.data[i] = 107;
            source.data[i + 1] = 112;
            source.data[i + 2] = 110;
        }
        out.getContext("2d").putImageData(source, 0, 0);
        return out;
    }
    function bakeHalo() {
        const out = canvas(190, 190);
        const ctx = out.getContext("2d");
        const glow = ctx.createRadialGradient(95, 95, 0, 95, 95, 95);
        glow.addColorStop(0, "rgba(255,160,77,0.9)");
        glow.addColorStop(0.35, "rgba(255,160,77,0.3)");
        glow.addColorStop(1, "rgba(255,160,77,0)");
        ctx.fillStyle = glow;
        ctx.fillRect(0, 0, 190, 190);
        return out;
    }

    window.prepareRavenFlames = async function prepareRavenFlames() {
        const [fireSource, smokeSource] = await Promise.all([
            readAtlas(window.ravenAtlases.flame), readAtlas(window.ravenAtlases.smoke)
        ]);
        const fire = bakeFire(fireSource), smoke = bakeSmoke(smokeSource), halo = bakeHalo();
        return function drawCandle(ctx, candle, light, time, index, reduced) {
            const [strength, , opacity, smokeFrame, sx, sy] = light;
            if (strength <= 0 && !(opacity > 0)) return;
            const [x, y] = candle.wick;
            const size = candle.size, baseAlpha = ctx.globalAlpha;
            ctx.save();
            if (strength > 0) {
                const flicker = reduced ? 0.94 :
                    0.94 + 0.029 * Math.sin(time * 6.3 + index) + 0.017 * Math.sin(time * 11.9 + 2.1 * index);
                ctx.globalCompositeOperation = "lighter";
                ctx.globalAlpha = baseAlpha * 0.55 * strength * flicker;
                ctx.drawImage(halo, x - 95, y - 110);
                if (strength > 0.01) {
                    const frame = Math.round(2 * ((reduced ? 0 : time * 24) + index * 7)) % (frames * 2);
                    const side = size * (0.4 + 0.6 * strength);
                    const height = side * (1 + 0.8 * (flicker - 0.94));
                    // Scale about the shader's wick and the TextureRect's 90% pivot.
                    const base = y + 0.02 * size - 0.025 * side;
                    ctx.globalCompositeOperation = "source-over";
                    ctx.globalAlpha = baseAlpha * strength;
                    drawCell(ctx, fire, frame, x - side / 2, base - 0.875 * height, side, height);
                }
            }
            if (opacity > 0 && sx > 0 && sy > 0) {
                const width = size * 1.8 * sx, height = size * 3.6 * sy;
                ctx.globalCompositeOperation = "source-over";
                ctx.globalAlpha = baseAlpha * opacity;
                drawCell(ctx, smoke, Math.floor(smokeFrame) % frames, x - width / 2,
                    y - 0.05 * size * 3.6 - 0.9 * height, width, height);
            }
            ctx.restore();
        };
    };
})();

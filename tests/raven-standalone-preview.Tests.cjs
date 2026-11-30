// Usage: node tests/raven-standalone-preview.Tests.cjs <generated-html>
const assert = require("node:assert/strict");
const fs = require("node:fs");
const { gunzipSync } = require("node:zlib");

assert.equal(process.argv.length, 3, "Pass the path of the exported preview HTML");
const page = fs.readFileSync(process.argv[2], "utf8");
const poster = page.match(/<div id="firstFrame">([\s\S]*?)<\/div>/)?.[1];
assert.ok(poster && page.indexOf(poster) < page.indexOf('<script'), "The stage must be visible before any script runs");
for (const layer of ["lamp", "altar", "candles", "flames", "bird"])
    assert.ok(poster.includes('data-raven-layer="' + layer + '"'), "Missing static stage layer: " + layer);
assert.equal((poster.match(/data-lit="true"/g) ?? []).length, 7);
assert.ok(poster.includes('href="data:image/webp;base64,'), "The static background must also be embedded");
assert.match(page, /<canvas id="view"[^>]*\bhidden\b/, "An unpainted canvas must not cover the static stage");
assert.doesNotMatch(page, /<(?:script|img|link|source)\b[^>]*\s(?:src|href)\s*=/i,
    "The offline preview must work with only its HTML file");
const dataTag = page.match(/<script id="raven-data" type="application\/json">([\s\S]*?)<\/script>/);
assert.ok(dataTag, "Missing embedded scene and textures");
const pack = JSON.parse(dataTag[1]);

function poses(encoded) {
    return JSON.parse(gunzipSync(Buffer.from(encoded, "base64")));
}
const beta = poses(pack.beta);
assert.ok(beta.shapes.length && beta.grid.poses.length && beta.round.length);
if (pack.before !== null) assert.ok(poses(pack.before).still.length);

function embeddedImage(name, type) {
    const prefix = "data:image/" + type + ";base64,";
    assert.ok(pack[name]?.startsWith(prefix), "Missing embedded " + name);
    return Buffer.from(pack[name].slice(prefix.length), "base64");
}
for (const name of ["flame", "smoke"]) {
    const png = embeddedImage(name, "png");
    assert.equal(png.subarray(0, 8).toString("hex"), "89504e470d0a1a0a");
    assert.equal(png.toString("ascii", png.length - 8, png.length - 4), "IEND");
}
const sky = embeddedImage("sky", "webp");
assert.equal(sky.toString("ascii", 8, 12), "WEBP");
assert.equal(sky.readUInt32LE(4) + 8, sky.length);
console.log("Standalone raven preview assets verified.");

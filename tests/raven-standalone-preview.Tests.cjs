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
const rig = beta.rig;
assert.ok(beta.shapes.length && beta.round.length && rig, "Missing layered raven or footage");
const point = (m,p) => [m[0]*p[0]+m[2]*p[1]+m[4], m[1]*p[0]+m[3]*p[1]+m[5]];
const ids = list => Array.isArray(list) && list.every(id=>Number.isInteger(id) && id>=0 && id<beta.shapes.length);
const validMatrix = m => m.length===6 && m.every(Number.isFinite);
assert.ok(rig.limits.length && rig.follow>0 && rig.returnTime>0 && rig.centerRadius>0);
for (const clip of ["idle","turn","round","bonus","swallow","reduced"]) {
    assert.ok(beta[clip].length>1, "Missing sampled sequence: "+clip);
    for (const sample of beta[clip]) {
        const frame = sample.bird ?? sample;
        assert.ok(validMatrix(frame.matrix) && validMatrix(frame.headMatrix) &&
            [frame.body,frame.head,frame.pupil,frame.wing].every(ids), "Invalid transform or drawing layer: "+clip);
        const [a,b,c,d] = frame.headMatrix;
        assert.ok(Math.abs(a*c+b*d)<1e-5 && Math.abs(Math.hypot(a,b)-Math.hypot(c,d))<1e-5,
            "The head must remain rigid through body turns and flight");
        if (clip==="idle" || clip==="turn") {
            const foot = point(frame.matrix,rig.localFoot);
            assert.ok(Math.hypot(foot[0]-rig.foot[0],foot[1]-rig.foot[1])<.001,"Perched feet drifted from the finial");
            assert.ok(frame.head.length && frame.pupil.length && frame.body.length,"Incomplete perched silhouette");
        }
    }
}
assert.ok(beta.turn.some(f=>Math.hypot(f.matrix[0],f.matrix[1])<.25), "Missing edge-on turn sample");
assert.ok(beta.round.some(f=>f.items.some(i=>i.held)) && beta.bonus.some(f=>f.items.filter(i=>i.fallWeight).length===4),
    "Playback must retain the carry point and release paths");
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

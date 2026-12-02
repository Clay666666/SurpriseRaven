// Usage: node tests/raven-standalone-preview.Tests.cjs <generated-html>
const assert = require("node:assert/strict");
const fs = require("node:fs");
const { gunzipSync } = require("node:zlib");

assert.equal(process.argv.length, 3, "Pass the path of the exported preview HTML");
const page = fs.readFileSync(process.argv[2], "utf8");
const poster = page.match(/<div id="firstFrame">([\s\S]*?)<\/div>/)?.[1];
assert.ok(poster && page.indexOf(poster) < page.indexOf('<script'), "The stage must be visible before any script runs");
for (const layer of ["starfield", "ground", "ground-light", "stairs", "lamp", "altar", "candles", "flames", "bird"])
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
assert.deepEqual(beta.ground, [0,720,1920,360], "The ground covers the full bottom third");
assert.deepEqual(beta.starfield, [0,0,1920,720], "The starfield meets the floor at the horizon");
for (const key of ["starfield","ground","stairs"]) {
    const tag = poster.match(new RegExp('<image [^>]*data-raven-layer="' + key + '"[^>]*>'))?.[0] ?? "";
    assert.ok(tag.includes('href="' + pack[key] + '"'), "Poster and canvas use the same " + key + " image");
    if (key === "starfield") assert.ok(tag.includes('preserveAspectRatio="xMidYMax slice"'), "The sky covers its band from the bottom centre");
    const bounds = ["x","y","width","height"].map(attr => Number(tag.match(new RegExp(' ' + attr + '="([^"]+)"'))?.[1]));
    assert.deepEqual(bounds, beta[key], "Poster and canvas share " + key + " placement");
}
const rig = beta.rig;
assert.ok(beta.shapes.length && beta.round.length && rig, "Missing layered raven or footage");
const point = (m,p) => [m[0]*p[0]+m[2]*p[1]+m[4], m[1]*p[0]+m[3]*p[1]+m[5]];
const ids = list => Array.isArray(list) && list.every(id=>Number.isInteger(id) && id>=0 && id<beta.shapes.length);
const validMatrix = m => m.length===6 && m.every(Number.isFinite);
assert.ok(rig.limits.length && rig.follow>0 && rig.returnTime>0 && rig.centerRadius>0);
for (const clip of ["idle","turn","turnReplay","flap","hop","round","bonus","swallow","reduced"]) {
    assert.ok(beta[clip].length>1, "Missing sampled sequence: "+clip);
    for (const sample of beta[clip]) {
        const frame = sample.bird ?? sample;
        assert.ok(validMatrix(frame.matrix) && validMatrix(frame.headMatrix) &&
            [frame.body,frame.head,frame.pupil,frame.wing].every(ids), "Invalid transform or drawing layer: "+clip);
        const [a,b,c,d] = frame.headMatrix;
        assert.ok(Math.abs(a*c+b*d)<1e-5 && Math.abs(Math.hypot(a,b)-Math.hypot(c,d))<1e-5,
            "The head must remain rigid through body turns and flight");
        if (["idle","turn","turnReplay","flap","hop"].includes(clip)) {
            const foot = point(frame.matrix,rig.localFoot);
            assert.ok(frame.hopHeight === 0 || frame.action === "DoubleHopShake");
            assert.ok(Math.hypot(foot[0]-rig.foot[0],foot[1]+frame.hopHeight-rig.foot[1])<.001,"Feet drifted off the recorded jump arc");
            assert.ok(frame.head.length && frame.pupil.length && frame.body.length,"Incomplete perched silhouette");
        }
        if ((clip === "round" || clip === "bonus") && frame.grip > 0) {
            const chest = point(frame.matrix, rig.neck), neck = point(frame.headMatrix, rig.neck);
            assert.ok(Math.hypot(chest[0]-neck[0], chest[1]-neck[1]) < 12,
                "Head separated from chest at "+sample.t+" s in "+clip);
        }
    }
}
assert.deepEqual([...new Set(beta.idle.map(f=>f.action))].sort(), ["DoubleHopShake","Listen","None","Preen","ShiftFoot","WingFlap"]);
assert.ok(beta.flap[0].action === "None" && beta.flap.at(-1).action === "None" &&
    beta.flap.some(frame=>frame.action === "WingFlap" && frame.wing.length), "Missing grounded wing opening and recovery");
let hops = 0, contacts = 0, airborne = false;
for (const f of beta.hop) {
    if (f.hopHeight > 0 && !airborne) hops++;
    if (f.hopHeight === 0 && airborne) contacts++;
    airborne = f.hopHeight > 0;
    if (f.shakeAngle !== 0) assert.ok(contacts === 2 && !airborne);
}
assert.equal(hops,2); assert.equal(contacts,2);
assert.ok(beta.hop.some(f=>f.shakeAngle<-.04) && beta.hop.some(f=>f.shakeAngle>.04));
for (const name of ["turnReplay","flap","hop","round","bonus"])
    assert.ok(page.includes('<option value="'+name+'">'), "Missing selectable playback: "+name);
for (const [mode,count] of [["round",1],["bonus",4],["reduced",4]]) {
    const clip = beta[mode], firstLock = clip.findIndex(f=>f.bird.gazeLocked);
    const release = clip.findIndex(f=>f.cue==="Drop" && f.items.length === count);
    const settledFrame = mode === "reduced" ? 0 : Math.ceil(beta.offerFly * beta.fps - 1e-7);
    assert.equal(firstLock,settledFrame,"Lock on the first sampled frame showing a settled offering: "+mode);
    assert.ok(firstLock < release);
    assert.ok(clip.slice(firstLock,release+1).every(f=>f.bird.gazeLocked), "Gaze until the reward is produced: "+mode);
    assert.ok(clip.slice(release+1).every(f=>!f.bird.gazeLocked), "Pointer available after release: "+mode);
}
assert.ok(beta.round.some(f=>f.items.some(i=>i.held)), "The raven carries the actual sampled relic");
assert.ok(beta.swallow.some(f=>f.bird.gazeLocked && f.cue==="Extinguish") &&
    !beta.swallow.at(-1).bird.gazeLocked, "Swallow ends the lock at the end of its round");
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
const skies = pack.before === null ? ["starfield"] : ["starfield", "sky"];
if (pack.before !== null) assert.notEqual(pack.sky, pack.starfield, "The 0.4.9 comparison retains its original sky");
for (const name of [...skies, "ground", "stairs"]) {
    const webp = embeddedImage(name, "webp");
    assert.equal(webp.toString("ascii", 8, 12), "WEBP");
    assert.equal(webp.readUInt32LE(4) + 8, webp.length);
}
console.log("Standalone raven preview assets verified.");

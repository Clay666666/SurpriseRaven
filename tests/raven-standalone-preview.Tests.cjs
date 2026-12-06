// Usage: node tests/raven-standalone-preview.Tests.cjs <generated-html>
const assert = require("node:assert/strict");
const fs = require("node:fs");
const { createHash } = require("node:crypto");
const { gunzipSync } = require("node:zlib");

assert.equal(process.argv.length, 3, "Pass the path of the exported preview HTML");
const page = fs.readFileSync(process.argv[2], "utf8");
const poster = page.match(/<div id="firstFrame">([\s\S]*?)<\/div>/)?.[1];
assert.ok(poster && page.indexOf(poster) < page.indexOf('<script'), "The stage must be visible before any script runs");
for (const layer of ["sky", "ground", "ground-light", "stairs", "lamp", "altar", "candles", "flames", "bird"])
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
assert.deepEqual(beta.sky, [0,0,1920,720], "The sky meets the floor at the horizon");
assert.deepEqual(beta.skySource, [1024,380,2048,1152], "Use the sky framing in the historical comparison");
assert.equal(beta.skyOpacity,.68);
assert.equal(beta.skyBase,"#090a12");
const framedSky = poster.match(/<svg [^>]*data-raven-layer="sky-frame"[^>]*>/)?.[0] ?? "";
assert.ok(framedSky.includes('viewBox="1024 380 2048 1152"') && framedSky.includes('width="1920"') &&
    framedSky.includes('height="720"') && framedSky.includes('preserveAspectRatio="none"') && framedSky.includes('opacity="0.68"'));
for (const key of ["sky","sky_vignette","ground","stairs"]) {
    const tag = poster.match(new RegExp('<image [^>]*data-raven-layer="' + key + '"[^>]*>'))?.[0] ?? "";
    assert.ok(tag.includes('href="' + pack[key] + '"'), "Poster and canvas use the same " + key + " image");
    const bounds = ["x","y","width","height"].map(attr => Number(tag.match(new RegExp(' ' + attr + '="([^"]+)"'))?.[1]));
    const expected = key === "sky" ? [0,0,4096,2048] : key === "sky_vignette" ? beta.sky : beta[key];
    assert.deepEqual(bounds, expected, "Poster and canvas share " + key + " placement");
}
const rig = beta.rig;
assert.ok(beta.shapes.length && beta.round.length && rig, "Missing layered raven or footage");
const point = (m,p) => [m[0]*p[0]+m[2]*p[1]+m[4], m[1]*p[0]+m[3]*p[1]+m[5]];
const ids = list => Array.isArray(list) && list.every(id=>Number.isInteger(id) && id>=0 && id<beta.shapes.length);
const validMatrix = m => m.length===6 && m.every(Number.isFinite);
assert.ok(rig.limits.length && rig.follow>0 && rig.returnTime>0 && rig.centerRadius>0);
const perchedClips = ["idle","turn","turnReplay","listen","preen","shift","flap","hop","march"];
for (const clip of [...perchedClips,"round","roundRight","bonus","swallow","reduced"]) {
    assert.ok(beta[clip].length>1, "Missing sampled sequence: "+clip);
    for (const sample of beta[clip]) {
        const frame = sample.bird ?? sample;
        assert.ok(validMatrix(frame.matrix) && validMatrix(frame.headMatrix) &&
            [frame.body,frame.head,frame.pupil,frame.wing].every(ids), "Invalid transform or drawing layer: "+clip);
        const [a,b,c,d] = frame.headMatrix;
        assert.ok(Math.abs(a*c+b*d)<1e-5 && Math.abs(Math.hypot(a,b)-Math.hypot(c,d))<1e-5,
            "The head must remain rigid through body turns and flight");
        if (perchedClips.includes(clip)) {
            const foot = point(frame.matrix,rig.localFoot);
            assert.ok(frame.hopHeight === 0 || frame.action === "DoubleHopStretch");
            assert.ok(Math.abs(foot[1]+frame.hopHeight-rig.foot[1])<.001,"Feet drifted off the recorded jump arc");
            if (!frame.march) assert.ok(Math.abs(foot[0]-rig.foot[0])<.001,"Perched feet left the cap centre");
            assert.ok(frame.head.length && frame.pupil.length && frame.body.length,"Incomplete perched silhouette");
        }
        if ((clip === "round" || clip === "bonus") && frame.grip > 0) {
            const chest = point(frame.matrix, rig.neck), neck = point(frame.headMatrix, rig.neck);
            assert.ok(Math.hypot(chest[0]-neck[0], chest[1]-neck[1]) < 12,
                "Head separated from chest at "+sample.t+" s in "+clip);
        }
    }
}
assert.deepEqual([...new Set(beta.idle.map(f=>f.action))].sort(), ["DoubleHopStretch","Listen","March","None","Preen","ShiftFoot","WingFlap"]);
for (const [name, action] of [["listen","Listen"],["preen","Preen"],["shift","ShiftFoot"],["march","March"]]) {
    const clip=beta[name];
    assert.equal(clip[0].action,"None"); assert.equal(clip.at(-1).action,"None");
    assert.deepEqual([...new Set(clip.filter(f=>f.action!=="None").map(f=>f.action))],[action]);
    if (name==="listen" || name==="preen") assert.ok(clip.some(f=>f.idleHeadFocus>.9));
}
const marching=beta.march.filter(f=>f.action==="March");
assert.equal(beta.march[0].facing,-beta.march.at(-1).facing);
const steps=marching.reduce((peaks,f,i)=>{
    const kick=Math.max(f.march.nearKick,f.march.farKick);
    const prior=i ? Math.max(marching[i-1].march.nearKick,marching[i-1].march.farKick) : 0;
    if (kick>.8 && prior<=.8) peaks.push(f.march.nearKick>f.march.farKick ? "near" : "far");
    return peaks;
},[]);
assert.deepEqual(steps,["near","far","far","near"],"The two original legs alternate on both sides of the pivot");
const front=marching.reduce((a,b)=>Math.abs(a.march.turn-.5)<Math.abs(b.march.turn-.5)?a:b).march;
assert.ok(Math.abs(front.tip[0]-rig.neck[0])<10 && front.tip[1]>front.eye[1]+8,
    "The frontal bill projects toward the camera below eye level");
assert.equal(beta.marchRecovery.length,marching.length);
for (const [i,frames] of beta.marchRecovery.entries()) {
    assert.deepEqual(frames[0].matrix,marching[i].matrix);
    assert.deepEqual(frames[0].march,marching[i].march);
    const end=frames.at(-1),foot=point(end.matrix,rig.localFoot);
    assert.equal(end.march,null);
    assert.ok(Math.hypot(foot[0]-rig.foot[0],foot[1]-rig.foot[1])<.001);
}
assert.equal(beta.roundRight[0].bird.facing,-1);
assert.ok(beta.flap[0].action === "None" && beta.flap.at(-1).action === "None" &&
    beta.flap.some(frame=>frame.action === "WingFlap" && frame.wing.length), "Missing grounded wing opening and recovery");
const downstrokes = [];
for (let i = 1; i < beta.flap.length-1; i++) {
    const f = beta.flap[i];
    if (f.wingSpread > .5 && f.wingLift < -.4 &&
        f.wingLift < beta.flap[i-1].wingLift && f.wingLift <= beta.flap[i+1].wingLift)
        downstrokes.push(f.wingLift);
}
assert.equal(downstrokes.length,2);
assert.ok(downstrokes[1] > downstrokes[0]+.1, "The second downstroke is smaller");
assert.equal(beta.flap.at(-1).wingSpread,0);
let hops = 0, contacts = 0, airborne = false;
const hopPeaks = [];
let stretches = 0, stretching = false;
for (const f of beta.hop) {
    if (f.hopHeight > 0 && !airborne) { hops++; hopPeaks.push(0); }
    if (f.hopHeight > 0) hopPeaks[hops-1] = Math.max(hopPeaks[hops-1], f.hopHeight);
    if (f.hopHeight === 0 && airborne) contacts++;
    airborne = f.hopHeight > 0;
    if (f.headStretch > 0 || f.beakOpen > 0) assert.ok(contacts === 2 && !airborne, "Finish both landings before stretching");
    if (f.headStretch > .1 && !stretching) stretches++;
    stretching = f.headStretch > .1;
}
assert.equal(hops,2); assert.equal(contacts,2);
assert.ok(Math.abs(hopPeaks[0]-34)<1 && Math.abs(hopPeaks[1]-27)<1, "Both visible hops reach their target height");
assert.equal(stretches,1);
assert.ok(beta.hop.some(f=>f.headStretch > .5 && f.beakOpen > .5));
const jawPeak = Math.max(...beta.hop.map(f => f.jawAngle));
assert.ok(Math.abs(jawPeak*180/Math.PI-50)<1 && Math.abs(beta.rig.stretchLift*180/Math.PI-42.4)<1);
const fullGape=beta.hop.filter(f=>jawPeak-f.jawAngle<.00001);
assert.ok(Math.abs(fullGape.length/beta.fps-.32)<=1/beta.fps
    && fullGape.every((f,i)=>!i || beta.hop.indexOf(f)===beta.hop.indexOf(fullGape[i-1])+1),
    "Hold the 50-degree jaw opening for 0.32s over consecutive frames before closing");
assert.equal(beta.hop.at(-1).beakOpen,0);
for (const [clip,action,seconds] of [[beta.hop,"DoubleHopStretch",1.15],[beta.flap,"WingFlap",.72],[beta.march,"March",2.66]]) {
    const active = clip.filter(f=>f.action === action).length;
    assert.ok(Math.abs(active/beta.fps-seconds) <= 1/beta.fps, "Gesture duration: "+action);
}
for (const name of ["turnReplay","listen","preen","march","flap","hop","round","bonus"])
    assert.ok(page.includes('<option value="'+name+'">'), "Missing selectable playback: "+name);
for (const [mode,count] of [["round",1],["bonus",4],["reduced",4]]) {
    const clip = beta[mode], firstLock = clip.findIndex(f=>f.bird.gazeLocked);
    const release = clip.findIndex(f=>f.cue==="Drop" && f.items.length === count);
    const settledFrame = mode === "reduced" ? 0 : Math.ceil(beta.offerFly * beta.fps - 1e-7);
    assert.equal(firstLock,settledFrame,"Lock on the first sampled frame showing a settled offering: "+mode);
    assert.ok(firstLock < release);
    const landed = clip.findIndex(f=>f.cue==="Landed");
    const unlocked = clip.findIndex((f,i)=>i>firstLock && !f.bird.gazeLocked);
    assert.ok(release < landed && unlocked >= landed, "Stay on the return path after releasing the reward: "+mode);
    if (mode !== "reduced") assert.ok(unlocked > landed, "Fold the wings on the lamp before watching the pointer");
    assert.ok(clip.slice(firstLock,unlocked).every(f=>f.bird.gazeLocked));
    assert.ok(clip.slice(unlocked).every(f=>!f.bird.gazeLocked));
}
for (const mode of ["round","roundRight","bonus","swallow"]) {
    const clip = beta[mode], gone = clip.findIndex(f=>f.cue==="Gone");
    const grab = clip.findIndex(f=>f.cue==="Grab");
    assert.ok(grab>0 && grab<clip.findIndex(f=>f.cue===(mode==="swallow"?"Extinguish":"Ignite")));
    assert.ok(clip.slice(0,grab).some(f=>f.bird.matrix[4]<210), "Pickup sweeps the wide left bank");
    const departure = clip.slice(0,gone).filter(f=>f.items.some(i=>i.held));
    assert.ok(departure.length > beta.fps && departure[0].bird.alpha > .98 && departure.at(-1).bird.alpha < .05);
    const depth = f => Math.hypot(f.bird.headMatrix[0],f.bird.headMatrix[1]);
    for (const [i, f] of departure.entries()) {
        const held = f.items.find(item=>item.held);
        assert.deepEqual(held.scale, departure[0].items.find(item=>item.held).scale, "Constant carried relic scale");
        assert.ok(Math.abs(depth(f)-depth(departure[0])) < .0001, "Constant raven size after the grip");
        assert.equal(held.alpha, f.bird.alpha);
        if (i) assert.ok(f.bird.alpha <= departure[i-1].bird.alpha, "Fade continuously on departure");
    }
}
assert.ok(beta.swallow.some(f=>f.bird.gazeLocked && f.cue==="Extinguish") &&
    !beta.swallow.at(-1).bird.gazeLocked, "Swallow ends the lock at the end of its round");
for (const mode of ["round","roundRight","bonus","reduced"]) {
    const clip = beta[mode];
    const start = clip.findIndex(f=>f.cue==="ReturnStart");
    const drop = clip.findIndex(f=>f.cue==="Drop");
    assert.ok(start >= 0 && drop > start);
    const arrival = clip.slice(start, drop);
    const depth = f => Math.hypot(f.bird.headMatrix[0], f.bird.headMatrix[1]);
    const deliveryDepth = depth(clip[drop]);
    if (mode === "reduced") {
        const grip = clip.findIndex(f=>f.cue==="Grab");
        assert.ok(grip>0 && clip.slice(0,grip).every(f=>f.bird.alpha===1), "Keep the bird visible until the offering leaves");
    } else {
        assert.ok(arrival[0].bird.matrix[4]<310 && clip.slice(drop).some(f=>f.bird.matrix[4]>1390),
            "The return rises from the left across the ring and banks back from the right");
    }
    assert.equal(arrival[0].bird.alpha,0);
    assert.equal(arrival.at(-1).bird.alpha,1);
    assert.ok(arrival.filter(f=>f.bird.alpha>.05 && f.bird.alpha<.95).length > beta.fps/5);
    for (const [i,f] of arrival.entries()) {
        assert.ok(Math.abs(depth(f)-deliveryDepth)<.0001, "Constant size from return through release: "+mode);
        if (i) assert.ok(f.bird.alpha>=arrival[i-1].bird.alpha);
        if (mode==="reduced") continue;
        const item = f.items.find(item=>item.held);
        assert.ok(item, "The reward returns with the bird");
        assert.deepEqual(item.scale,arrival[0].items.find(item=>item.held).scale);
        assert.equal(item.alpha,f.bird.alpha);
    }
}
if (pack.before !== null) assert.ok(poses(pack.before).still.length);

function embeddedImage(name, type) {
    const prefix = "data:image/" + type + ";base64,";
    assert.ok(pack[name]?.startsWith(prefix), "Missing embedded " + name);
    return Buffer.from(pack[name].slice(prefix.length), "base64");
}
for (const name of ["flame", "smoke", "sky_vignette"]) {
    const png = embeddedImage(name, "png");
    assert.equal(png.subarray(0, 8).toString("hex"), "89504e470d0a1a0a");
    assert.equal(png.toString("ascii", png.length - 8, png.length - 4), "IEND");
}
for (const name of ["sky", "ground", "stairs"]) {
    const webp = embeddedImage(name, "webp");
    assert.equal(webp.toString("ascii", 8, 12), "WEBP");
    assert.equal(webp.readUInt32LE(4) + 8, webp.length);
    if (name === "sky") assert.equal(createHash("sha256").update(webp).digest("hex"),
        "a1fdcb67e6b1e7d6a243e2bcdc36d9cff48e5183fc39ab3377c5111539c876c1", "Sky bytes from the 0.4.9 player PCK");
}
console.log("Standalone raven preview assets verified.");

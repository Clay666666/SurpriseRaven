'use strict';
(async function openPreview() {
  const id = name => document.getElementById(name);
  const picture = id('view'), selector = id('scene'), crop = id('crop');
  const compare = id('compare'), lights = id('lights'), seek = id('seek');
  const assets = JSON.parse(id('raven-data').textContent);
  if (!assets.beta) throw new Error('页面缺少渡鸦的姿态数据，请重新生成预览。');
  async function unpack(data) {
    if (!data) return null;
    const bytes = Uint8Array.from(atob(data), c => c.charCodeAt(0));
    return new Response(new Blob([bytes]).stream().pipeThrough(new DecompressionStream('gzip'))).json();
  }
  async function loadImage(url) {
    const image = new Image();
    image.src = url;
    await image.decode();
    return image;
  }
  const [beta, before, flame, starfield, oldSky, ground, stairs] = await Promise.all([unpack(assets.beta), unpack(assets.before),
    prepareRavenFlames(assets), loadImage(assets.starfield), assets.before ? loadImage(assets.sky) : null,
    loadImage(assets.ground), loadImage(assets.stairs)]);
  if (!before) compare.disabled = true;
  let elapsed = 0, running = true, lastTick = null, previousDraw = -1;
  let pointer = null, dragging = false, dropped = null, facing = 1, behind = 0;
  let turnTime = -1, idleTime = 0, clock = 0, lastWatch = null;
  let heading = 0, aimWeight = 0, hadPointer = false, headSide = 1, eyeShift = null;
  let idleResetAt = -1, offeredLanding = null, previousLock = false;
  const rig = beta.rig;
  const size = [1920, 1080], itemOrigin = [590, 142];
  const crops = { stage:[0,0,...size], bird:[565,48,800,450], altar:[480,540,960,540] };
  const names = { Listen:'侧头聆听', ShiftFoot:'换爪', Preen:'理肩羽', WingFlap:'原地扑翅', DoubleHopStretch:'双跳伸颈张喙', None:'栖止' };
  const cues = { Offer:'投入', Takeoff:'起飞', Grab:'叼取', Gone:'离场', Ignite:'点烛',
    ReturnStart:'归还', Drop:'松喙', Reveal:'揭晓', Landed:'落定', Finish:'回合结束',
    SwallowVoice:'吞噬', Extinguish:'熄灯', SwapSound:'平换' };

  function drawLayer(ctx, model, ids) {
    for (const i of ids) {
      const shape = model.shapes[i];
      const [data, color, width, end, x1, y1, x2, y2] = shape;
      const path = shape.path || (shape.path = new Path2D(data));
      if (width) {
        ctx.strokeStyle = color; ctx.lineWidth = width; ctx.stroke(path);
      } else {
        if (end) {
          const gradient = ctx.createLinearGradient(x1,y1,x2,y2);
          gradient.addColorStop(0,color); gradient.addColorStop(1,end);
          ctx.fillStyle = gradient;
        } else ctx.fillStyle = color;
        ctx.fill(path);
      }
    }
  }
  function surface() {
    const canvas = document.createElement('canvas');
    [canvas.width, canvas.height] = size;
    return { canvas, ctx: canvas.getContext('2d'), key: '' };
  }
  const floor = surface(), oldFloor = surface();
  function steady(n) {
    return beta.candles.map((_,i) => {
      const s = +(n >= 0 && (i >= 6 || i < n));
      return [s,s,0,0,0,0];
    });
  }
  function buildFloor(buffer, model, values, altar) {
    const old = model === before;
    const levels = values.map(([s,h]) => old ? +(s > .5) : Math.round(s*3)*4+Math.round(h*3));
    const key = levels.join('.') + '/' + altar;
    if (buffer.key === key) return;
    buffer.key = key;
    const c = buffer.ctx;
    c.fillStyle = '#090a12'; c.fillRect(0,0,...size);
    if (old) {
      c.globalAlpha = .68; c.drawImage(oldSky,1024,380,2048,1152,0,0,...size); c.globalAlpha = 1;
      const vignette = c.createRadialGradient(960,480,210,960,480,1120);
      vignette.addColorStop(0,'#12102336'); vignette.addColorStop(1,'#080919eb');
      c.fillStyle = vignette; c.fillRect(0,0,...size);
    } else {
      const [, , width, height] = model.starfield;
      const scale = Math.max(width/starfield.width, height/starfield.height);
      const sw = width/scale, sh = height/scale;
      c.drawImage(starfield,(starfield.width-sw)/2,starfield.height-sh,sw,sh,...model.starfield);
      c.drawImage(ground, ...model.ground);
      model.groundLights.forEach((layer,i) => {
        c.globalAlpha = Math.round(values[6+i][0]*3)/3;
        if (c.globalAlpha) drawLayer(c,model,layer);
      });
      c.globalAlpha = 1;
      c.drawImage(stairs, ...model.stairs);
    }
    drawLayer(c,model,model.lamp);
    if (!old) drawLayer(c,model,model.altars[altar]);
    for (let i=0; i<levels.length; i++) drawLayer(c,model,model.candles[i].levels[levels[i]]);
  }
  const transformPoint = (m,[x,y]) => [m.a*x+m.c*y+m.e,m.b*x+m.d*y+m.f];
  const angleDelta = (from,to) => Math.atan2(Math.sin(to-from),Math.cos(to-from));
  const easeAngle = (from,to,k) => from+angleDelta(from,to)*k;

  function livePose(frame, mirror, dt) {
    const flip = mirror ? new DOMMatrix([-1,0,0,1,2*rig.foot[0],0]) : new DOMMatrix();
    const body = flip.multiply(new DOMMatrix(frame.matrix));
    const natural = flip.multiply(new DOMMatrix(frame.headMatrix));
    const neck = transformPoint(natural,rig.neck), baseTip = transformPoint(natural,rig.beak);
    const baseAngle = Math.atan2(baseTip[1]-neck[1],baseTip[0]-neck[0]);
    const depth = Math.hypot(natural.c,natural.d);
    let head = natural, gaze = frame.eyeOffset;
    if (previousLock && !frame.gazeLocked && frame.head.length) aimWeight = 1;
    previousLock = frame.gazeLocked;
    const follow = frame.head.length && !frame.gazeLocked && (pointer || aimWeight || eyeShift);
    if (!frame.head.length || frame.gazeLocked) {
      heading = baseAngle;
      headSide = Math.sign(natural.a*natural.d-natural.b*natural.c);
      aimWeight = 0; hadPointer = false; eyeShift = null;
    } else if (follow) {
      const baseSide = Math.sign(natural.a*natural.d-natural.b*natural.c);
      if (pointer) {
        if (!hadPointer) heading = easeAngle(baseAngle,heading,aimWeight);
        const dx = pointer[0]-neck[0], dy = pointer[1]-neck[1];
        if (Math.hypot(dx,dy) > rig.centerRadius)
          heading = easeAngle(heading,Math.atan2(dy,dx),1-Math.exp(-dt/rig.follow));
        const x = Math.cos(heading);
        if (Math.abs(x) > rig.sideThreshold) headSide = x>0 ? -1 : 1;
        hadPointer = true;
        aimWeight = 1;
      } else {
        hadPointer = false;
        aimWeight *= Math.exp(-dt/rig.returnTime);
        if (aimWeight < .001) aimWeight = 0;
      }
      const angle = easeAngle(baseAngle,heading,aimWeight);
      const side = aimWeight>.5 ? headSide : baseSide;
      const axis = Math.atan2(rig.beak[1]-rig.neck[1],(rig.beak[0]-rig.neck[0])*side);
      const cos = Math.cos(angle-axis)*depth, sin = Math.sin(angle-axis)*depth;
      const a = cos*side, b = sin*side, c = -sin, d = cos;
      head = new DOMMatrix([a,b,c,d,neck[0]-a*rig.neck[0]-c*rig.neck[1],neck[1]-b*rig.neck[0]-d*rig.neck[1]]);
    }
    if (frame.headStretch) {
      const tip = transformPoint(head,rig.beak);
      const dx = tip[0]-neck[0], dy = tip[1]-neck[1];
      const elevation = Math.atan2(-dy, Math.abs(dx));
      const target = Math.min(Math.PI/2,Math.max(0,elevation)+rig.stretchLift);
      const degrees = (dx < 0 ? 1 : -1) * (target-elevation) * frame.headStretch * 180 / Math.PI;
      head = new DOMMatrix().translate(...neck).rotate(degrees).translate(-neck[0],-neck[1]).multiply(head);
    }
    if (follow) {
      if (pointer) {
        const local = transformPoint(head.inverse(),pointer);
        const x=(local[0]-rig.eye[0])*rig.eyeGain, y=(local[1]-rig.eye[1])*rig.eyeGain;
        let fraction=1;
        for (const [nx,ny,clearance] of rig.limits) {
          const toward=-nx*x-ny*y;
          if (toward>clearance) fraction=Math.min(fraction,clearance/toward);
        }
        gaze=[x*fraction,y*fraction];
      }
      const k=1-Math.exp(-dt/.038);
      eyeShift=(eyeShift ?? frame.eyeOffset).map((v,i)=>v+(gaze[i]-v)*k);
      gaze=eyeShift;
      if (!aimWeight && Math.hypot(gaze[0]-frame.eyeOffset[0],gaze[1]-frame.eyeOffset[1]) < .005) eyeShift=null;
    }
    const tip = transformPoint(head,rig.beak);
    return {body,head,gaze,carry:[tip[0],tip[1]+19*depth]};
  }

  function bird(ctx, frame, pose) {
    function layer(matrix, shapes) {
      ctx.save(); ctx.transform(matrix.a,matrix.b,matrix.c,matrix.d,matrix.e,matrix.f);
      drawLayer(ctx,beta,shapes); ctx.restore();
    }
    ctx.save();
    ctx.globalAlpha = Math.max(0,Math.min(1,frame.alpha));
    layer(pose.body,frame.body);
    layer(pose.head,frame.head);
    layer(pose.head.translate(pose.gaze[0],pose.gaze[1]*frame.lid),frame.pupil);
    layer(pose.body,frame.wing);
    ctx.restore();
  }
  // A pointed ivory pendant gives the page a visible upper edge for the raven to grip.
  function relic(c, kind, at, scale=[1,1], opacity=1) {
    c.save(); c.translate(...at); c.scale(1.5*scale[0],1.5*scale[1]); c.globalAlpha = opacity;
    const hues = ['','#d7c69d','#7baf9c','#ad85a4','#c2905f','#7c95b7'];
    c.fillStyle = '#4e3927'; c.strokeStyle = '#17151b'; c.lineWidth = 3;
    c.beginPath(); c.ellipse(0,-21,6,8,0,0,2*Math.PI); c.fill(); c.stroke();
    c.fillStyle = hues[kind] || hues[2]; c.beginPath(); c.moveTo(-15,-16);
    c.quadraticCurveTo(1,-23,17,-13); c.quadraticCurveTo(17,9,-11,29);
    c.quadraticCurveTo(-4,6,-15,-16); c.closePath(); c.fill(); c.stroke();
    c.strokeStyle='#d8ac66'; c.lineWidth=4; c.beginPath(); c.moveTo(-14,-11); c.lineTo(15,-7); c.stroke();
    c.restore();
  }
  function coords(e) {
    const r = picture.getBoundingClientRect(), [x,y,w,h] = crops[crop.value];
    return [x+(e.clientX-r.left)/r.width*w,y+(e.clientY-r.top)/r.height*h];
  }
  function hot(at) {
    return at && ((at[0]-beta.altar[0])/beta.radius[0])**2 + ((at[1]-beta.altar[1])/beta.radius[1])**2 <= 1;
  }
  function perchPose(dt, idle) {
    if (turnTime >= 0) {
      turnTime += dt;
      const step = Math.floor(turnTime*beta.fps);
      if (step < beta.turn.length) return [beta.turn[step],facing<0,'转身'];
      facing *= -1; turnTime = -1; behind = 0;
    }
    const dx = pointer ? (pointer[0]-rig.foot[0])*facing : 0;
    behind = pointer && dx > (behind ? 38 : 82) ? behind+dt : 0;
    if (behind >= 1.2) { turnTime = 0; behind = idleTime = 0; return [beta.turn[0],facing<0,'转身']; }
    return [idle,facing<0,idle.action === 'None' && pointer ? '追视' : names[idle.action]];
  }
  // Finish the current arc before resetting the idle timer or starting an offering.
  function remainingHop() {
    const start = Math.floor(idleTime * beta.fps) % beta.idle.length;
    if (turnTime >= 0 || beta.idle[start].hopHeight <= 0) return null;
    let contact = start + 1;
    while (contact < beta.idle.length && beta.idle[contact].hopHeight > 0) contact++;
    return beta.idle.slice(start, contact + 1);
  }
  function paintStage(canvas, buffer, model, values, altar, time, reduced, paintObjects) {
    buildFloor(buffer,model,values,altar);
    const [x,y,w,h] = crops[crop.value], c = canvas.getContext('2d');
    c.save(); c.setTransform(size[0]/w,0,0,size[1]/h,-x*size[0]/w,-y*size[1]/h);
    c.drawImage(buffer.canvas,0,0);
    model.candles.forEach((candle,i) => flame(c,candle,values[i],time,i,reduced));
    paintObjects(c);
    c.restore();
  }
  function drawFrame(dt) {
    clock += dt;
    const mode = selector.value, free = mode === 'free', clip = beta[mode];
    let values = steady(Number(lights.value)), altar = 1, pose, mirror = false, label, items = [], time = clock;
    if (free) {
      idleTime += dt;
      if (idleResetAt >= 0 && idleTime >= idleResetAt) { idleTime=0; idleResetAt=-1; }
      [pose,mirror,label] = perchPose(dt,beta.idle[Math.floor(idleTime*beta.fps)%beta.idle.length]);
      altar = dragging && hot(pointer) ? 2 : 1;
    } else {
      const end = (clip.length-1)/beta.fps;
      if (running) { elapsed = Math.min(end,elapsed+dt); if (elapsed >= end) pause(); }
      const i = Math.min(clip.length-1,Math.floor(elapsed*beta.fps+1e-5)), f = clip[i];
      time = i/beta.fps;
      seek.value = i; id('time').value = time.toFixed(2)+' 秒';
      if (mode === 'idle' || mode === 'flap' || mode === 'hop' || mode === 'turnReplay') {
        pose = f;
        label = mode === 'turnReplay' ? '换爪转身' : names[f.action];
      }
      else {
        pose = f.bird; label = cues[f.cue] || f.cue; values = f.light; items = f.items;
        if (offeredLanding && !pose.gazeLocked && i < offeredLanding.frames.length) {
          pose = offeredLanding.frames[i]; mirror = offeredLanding.mirror;
        }
        altar = time <= .42 ? 3 : 0;
      }
    }
    const live = livePose(pose,mirror,dt);
    paintStage(picture,floor,beta,values,altar,time,mode==='reduced',c => {
      if (free) relic(c,1,dragging && pointer ? pointer : itemOrigin);
      for (const item of items) {
        let at = item.held ? live.carry : item.at;
        if (dropped && mode === 'round' && item.kind === 1 && time < beta.offerFly) {
          const remaining = (1-time/beta.offerFly)**2;
          at = [at[0]+(dropped[0]-itemOrigin[0])*remaining,at[1]+(dropped[1]-itemOrigin[1])*remaining];
        }
        relic(c,item.kind,at,item.scale,item.alpha);
      }
      bird(c,pose,live);
    });
    if (compare.checked && before) paintStage(id('original'),oldFloor,before,values,0,time,mode==='reduced',c => drawLayer(c,before,before.still));
    id('activity').textContent = label;
  }
  function pause() { running = false; id('play').textContent = '播放'; }
  function reset() {
    elapsed = 0; turnTime = -1; behind = 0; facing = 1; idleTime = 0;
    aimWeight = 0; hadPointer = false; eyeShift = null; idleResetAt = -1; offeredLanding = null; previousLock = false;
    pointer = lastWatch = null; dragging = false; dropped = null;
    const free = selector.value === 'free';
    id('freeControls').hidden = !free; id('transport').hidden = free;
    if (!free) seek.max = beta[selector.value].length-1;
    id('hint').textContent = free ? '移动指针看渡鸦转头。停在身后约 1.2 秒，它会换爪转身。将左上方吊坠拖进地面的金环可试投。' : '可移动指针观察渡鸦，暂停或拖动进度条可逐帧查看。';
    running = true; id('play').textContent = '暂停';
  }
  function offer(at) {
    const frames = remainingHop(), mirror = facing < 0;
    selector.value='round'; reset(); dropped=at; pointer=at;
    if (frames) offeredLanding={frames,mirror};
  }
  selector.onchange = reset;
  id('offer').onclick = () => offer(null);
  compare.onchange = () => { id('beforePanel').hidden=!compare.checked; id('panels').classList.toggle('compare',compare.checked); };
  id('play').onclick = () => {
    if (running) return pause();
    if (+seek.value >= +seek.max) elapsed=0;
    running=true; id('play').textContent='暂停';
  };
  seek.oninput = () => { pause(); elapsed=seek.value/beta.fps; offeredLanding=null; };
  picture.onpointermove = e => {
    pointer=coords(e);
    if (!lastWatch || Math.hypot(pointer[0]-lastWatch[0],pointer[1]-lastWatch[1])>4) {
      lastWatch=pointer;
      if (idleResetAt < 0) {
        const landing = remainingHop();
        if (landing) idleResetAt=idleTime+landing.length/beta.fps;
        else idleTime=0;
      }
    }
    if (dragging) id('hint').textContent=hot(pointer)?'松手献祭':'将吊坠拖进地面的金环。';
  };
  picture.onpointerdown = e => {
    if (selector.value!=='free' || e.button!==0) return;
    const at=coords(e);
    if (Math.hypot(at[0]-itemOrigin[0],at[1]-itemOrigin[1])<50) { pointer=at; dragging=true; picture.setPointerCapture(e.pointerId); }
  };
  picture.onpointerup = e => {
    if (!dragging) return;
    const at=coords(e); dragging=false;
    if (hot(at)) offer(at); else id('hint').textContent='已取消。可以再次拖入献祭环。';
  };
  function clearPointer() { pointer=lastWatch=null; dragging=false; behind=0; hadPointer=false; }
  picture.onpointerleave = () => { if (!dragging) clearPointer(); };
  picture.onpointercancel = clearPointer;
  window.addEventListener('blur',clearPointer);
  document.addEventListener('visibilitychange',() => { clearPointer(); lastTick=null; });
  // Paint while hidden so a slow decode or a suspended animation clock never exposes a blank canvas.
  drawFrame(0);
  function frame(now) {
    if (!document.hidden && now-previousDraw >= 1000/40) {
      try {
        const dt = lastTick === null ? 0 : Math.min(.1,(now-lastTick)/1000);
        previousDraw = lastTick = now;
        drawFrame(dt);
        if (picture.hidden) {
          reset();
          picture.hidden = false;
          id('firstFrame').hidden = true;
          id('sceneControls').hidden = id('actions').hidden = id('note').hidden = false;
        }
      } catch (error) { showStaticFrame(error); return; }
    }
    requestAnimationFrame(frame);
  }
  requestAnimationFrame(frame);
})().catch(showStaticFrame);

function showStaticFrame(error) {
  const id = name => document.getElementById(name);
  id('firstFrame').hidden = false;
  id('view').hidden = id('sceneControls').hidden = id('actions').hidden = id('note').hidden = true;
  id('panels').classList.remove('compare');
  id('beforePanel').hidden = true;
  id('activity').textContent = '';
  id('hint').textContent = '静态舞台 · 交互预览未启动（' + error.message + '）。';
  console.error(error);
}

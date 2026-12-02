'use strict';

// Play the native quiet periods and actions in their sampled order. The current
// perch side is independent of which way a particular recording started.
function createPerchPlayback(model) {
  const clips = { Listen:'listen', ShiftFoot:'shift', Preen:'preen', WingFlap:'flap', DoubleHopStretch:'hop', March:'march' };
  const order = [];
  let quietStart = 0;
  model.idle.forEach((f,i) => {
    if (!i || f.action === model.idle[i-1].action) return;
    if (f.action === 'None') quietStart = i;
    else order.push({name:clips[f.action], quiet:(i-quietStart)/model.fps});
  });
  const rest = model.idle.slice(0,model.idle.findIndex(f=>f.action!=='None'));
  const startMarch = model.march.findIndex(f=>f.action==='March');
  let facing, next, quiet, behind, clock, motion;

  function reset(side = 1) {
    facing=side; next=0; quiet=order[0].quiet; behind=clock=0; motion=null;
  }
  reset();
  function start(name, frames, mirror = Math.sign(frames[0].facing)!==facing) {
    motion={name,frames,mirror,elapsed:0,index:0};
  }
  function recovery() {
    if (!motion) return null;
    const {name,frames,mirror,index}=motion, frame=frames[index];
    let remaining;
    if (name==='recover' || name==='turn') remaining=frames.slice(index);
    if (name==='march' && frame.action==='March') remaining=model.marchRecovery[index-startMarch];
    if (name==='hop' && frame.hopHeight>0) {
      let land=index+1;
      while (land<frames.length && frames[land].hopHeight>0) land++;
      remaining=frames.slice(index,land+1);
    }
    return remaining?.length ? {frames:remaining,mirror} : null;
  }
  function moved() {
    quiet=order[next].quiet;
    if (!motion || motion.name==='turn' || motion.name==='recover') return;
    const tail=recovery();
    if (tail) start('recover',tail.frames,tail.mirror);
    else motion=null;
  }
  function sample(dt,pointer) {
    clock+=dt;
    if (motion) {
      motion.elapsed+=dt;
      motion.index=Math.min(motion.frames.length-1,Math.floor(motion.elapsed*model.fps));
      // Commit the final side even when a large display tick crosses the last frame.
      const side=Math.sign(motion.frames[motion.index].facing);
      if (side) facing=motion.mirror ? -side : side;
      if (motion.elapsed*model.fps>=motion.frames.length) motion=null;
    }
    if (!motion) {
      const dx=pointer ? (pointer[0]-model.rig.foot[0])*facing : 0;
      behind=pointer && dx>(behind ? 38 : 82) ? behind+dt : 0;
      if (behind>=1.2) {
        start('turn',model.turn); behind=0; quiet=order[next].quiet;
      } else if (!behind && (quiet-=dt)<=0) {
        const {name}=order[next];
        start(name,model[name]); next=(next+1)%order.length; quiet=order[next].quiet;
      }
    }
    if (motion) return {frame:motion.frames[motion.index],mirror:motion.mirror,name:motion.name};
    return {frame:rest[Math.floor(clock*model.fps)%rest.length],mirror:facing<0,name:'rest'};
  }
  function forgetPointer() { behind=0; }
  return {reset,sample,moved,forgetPointer,recovery,side:()=>facing};
}

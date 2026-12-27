'use strict';
const os = require('node:os');
const {performance} = require('node:perf_hooks');
require('../web/layout.js');
const {create,validate}=globalThis.DeskLayout;
const inputs=[create(),create(),create(),create()];
inputs[1].size=27;
inputs[2].size=32;
inputs[3].size=32;
inputs[3].items.monitor.x=-.04;
function measure(n) {
  let errors=0;
  let gap=0;
  const start=performance.now();
  for(let i=0;i<n;++i) {
    const result=validate(inputs[i%4]);
    if(!result.ok)++errors;
    gap+=result.gap;
  }
  const elapsed=performance.now()-start;
  if(errors!==n/4||gap!==n/4*12.5) throw Error('Invalid result');
  return elapsed;
}
measure(10000);
const N=100000;
const dt=Array.from({length:11},()=>measure(N));
const sorted=dt.slice().sort((a,b)=>a-b);
console.log(JSON.stringify({os:os.platform()+' '+os.release(),cpu:os.cpus()[0].model,node:process.version,n:N,dt,median:sorted[5],avgUs:sorted[5]*1000/N},null,2));


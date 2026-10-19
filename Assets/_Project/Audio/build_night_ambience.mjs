// Deterministic, self-authored night beds. Run with Node: node build_night_ambience.mjs
import fs from 'node:fs';
import path from 'node:path';
import {fileURLToPath} from 'node:url';
const output=path.resolve(path.dirname(fileURLToPath(import.meta.url)),'../Resources/Audio/Ambience');
fs.mkdirSync(output,{recursive:true});
const rate=24000;
function rng(seed){return()=>{seed=(Math.imul(seed,1664525)+1013904223)|0;return(seed>>>0)/4294967296;};}
function wav(name,data,channels){
  // Blend the end into the beginning, then discard the overlap for a continuous loop.
  const fade=rate,frames=data.length/channels;
  for(let i=0;i<fade;i++){const a=i/fade;for(let c=0;c<channels;c++)data[(frames-fade+i)*channels+c]=data[(frames-fade+i)*channels+c]*(1-a)+data[i*channels+c]*a;}
  data=data.subarray(fade*channels);const bytes=data.length*2,b=Buffer.alloc(44+bytes);
  b.write('RIFF');b.writeUInt32LE(36+bytes,4);b.write('WAVEfmt ',8);b.writeUInt32LE(16,16);b.writeUInt16LE(1,20);b.writeUInt16LE(channels,22);b.writeUInt32LE(rate,24);b.writeUInt32LE(rate*channels*2,28);b.writeUInt16LE(channels*2,32);b.writeUInt16LE(16,34);b.write('data',36);b.writeUInt32LE(bytes,40);
  let energy=0,peak=0;for(let i=0;i<data.length;i++){const v=Math.max(-.95,Math.min(.95,data[i]));energy+=v*v;peak=Math.max(peak,Math.abs(v));b.writeInt16LE(Math.round(v*32767),44+i*2);}
  fs.writeFileSync(path.join(output,name+'.wav'),b);console.log(name,JSON.stringify({seconds:data.length/channels/rate,channels,peak,rms:Math.sqrt(energy/data.length),bytes:b.length}));
}
const wind=new Float32Array(rate*29*2);
for(let channel=0;channel<2;channel++){
  const noise=rng(807137+channel*109);let low=0,mid=0,drift=0;
  for(let i=0;i<wind.length/2;i++){
    const t=i/rate,n=noise()*2-1;low+=(n-low)*.009;mid+=(n-mid)*.095;drift+=(low-drift)*.0008;
    const gust=.64+.20*Math.sin(t*.39+channel*.8)+.12*Math.sin(t*.91+1.1);
    const leaves=Math.pow(.5+.5*Math.sin(t*.62+channel*.5),4);
    wind[i*2+channel]=((low-drift)*.73*gust+(mid-low)*.09*leaves)*1.6;
  }
}
wav('NeighborhoodWind',wind,2);
const insects=new Float32Array(rate*19),noise=rng(991731);let hiss=0;
for(let i=0;i<insects.length;i++){
  const t=i/rate;hiss+=(noise()*2-1-hiss)*.35;let v=0;
  for(let voice=0;voice<3;voice++){
    const period=voice===0?3.9:voice===1?5.1:6.7,phrase=(t+voice*1.37)%period;
    const length=voice===0?.72:voice===1?1.12:.48;
    if(phrase<length){const env=Math.sin(Math.PI*phrase/length)**2;const pulse=Math.pow(Math.max(0,Math.sin(2*Math.PI*(27+voice*4)*phrase)),3);const f=2860+voice*627;v+=(Math.sin(2*Math.PI*f*t+Math.sin(t*7)*.18)*.86+hiss*.14)*env*pulse*(voice===0?.16:.085);}
  }
  insects[i]=v;
}
wav('WoodlandInsects',insects,1);

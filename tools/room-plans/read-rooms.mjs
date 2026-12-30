// Reads files out of the installed game (read-only).  node read-rooms.mjs <bundles.js> <out.json> <request.json: {pastas: [folders], arquivos: [files], pula: regex}>
import * as fs from 'node:fs'; import * as path from 'node:path'; import {pathToFileURL} from 'node:url';
const {decompressSliceInBundle,decompressedBundleSize,readIndexBundle,getDirContent,FileLoader}=await import(pathToFileURL(process.argv[2])); const [out,ped]=process.argv.slice(3);
const G='C:/Program Files (x86)/Steam/steamapps/common/Path of Exile 2/Bundles2/', cache=new Map();
const ld=await FileLoader.create({fetchFile:async n=>{ if(!cache.has(n)){ if(cache.size>120) cache.delete(cache.keys().next().value); cache.set(n,fs.readFileSync(path.join(G,n))); } return cache.get(n); }});
const bin=fs.readFileSync(G+'_.index.bin'); const ib=new Uint8Array(decompressedBundleSize(bin)); decompressSliceInBundle(bin,0,ib);
const ix=readIndexBundle(ib); const pr=new Uint8Array(decompressedBundleSize(ix.pathRepsBundle)); decompressSliceInBundle(ix.pathRepsBundle,0,pr);
const p=JSON.parse(fs.readFileSync(ped,'utf8')); const nomes=new Set(p.arquivos.map(f=>f.toLowerCase()));
const anda=d=>{ const c=getDirContent(d,pr,ix.dirsInfo); for(const f of c.files) if(/\.(arm|dgr|rs)$/i.test(f)&&!(p.pula&&new RegExp(p.pula,'i').test(f))) nomes.add(f); for(const x of c.dirs) anda(x); };
for(const d of p.pastas) try{ anda(d); }catch{ try{ anda(d.toLowerCase()); }catch{ console.error('sem pasta',d); } }
const txt=b=>{ b=Buffer.from(b); return (b[0]===0xff&&b[1]===0xfe?b.subarray(2).toString('utf16le'):b.toString(/\u0000/.test(b.subarray(0,200).toString('latin1'))?'utf16le':'utf8')).replace(/\r/g,''); };
const r={}; let falha=0; for(const f of nomes) try{ const b=Buffer.from(await ld.getFileContents(f)); r[f]=/\.(tdt|datc64)$/.test(f)?b.toString('latin1'):txt(b); }catch{ falha++; }
fs.writeFileSync(out,JSON.stringify(r)); console.log(Object.keys(r).length,'arquivos,',falha,'nao lidos');

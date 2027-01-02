import assert from 'node:assert/strict';
import fs from 'node:fs';
import {fileURLToPath} from 'node:url';
import {createRequire} from 'node:module';
const base=new URL('../',import.meta.url);
const release='https://github.com/Elauk-H/Luckstrap/releases/download/v1.2.0/';
const expected={'Luckstrap-lite.exe':7687168,'Luckstrap-full.exe':188037508,'Luckstrap-Desktop-win-x64.zip':79810572};
for(const page of ['index.html','en/index.html','screenshots/index.html','en/screenshots/index.html']){
 const path=new URL(page,base), text=fs.readFileSync(path,'utf8');
 assert(!text.includes('v1.1.0-beta.1/'),`${page} still offers the retired installer`);
 assert(text.includes('v1.2.0') && text.includes('assets/v12/') && text.includes('site.css') && text.includes('site.js'),page);
 for(const [,url] of text.matchAll(/(?:href|src)="([^"]+)"/g)){
   const file=new URL(url,path);
   if(file.protocol==='file:'){
     if(file.pathname.endsWith('/')) file.pathname+='index.html';
     assert(fs.existsSync(file),`Missing: ${page} ${url}`);
     if(file.hash) assert(fs.readFileSync(file,'utf8').includes(`id="${file.hash.slice(1)}"`),url);
   }
   if(/Luckstrap[^/]*\.(exe|zip)$/i.test(url))assert(url.startsWith(release),`Unsafe default link: ${url}`);
 }
 if(!page.includes('screenshots')){
   for(const [file,size] of Object.entries(expected)){
     assert(text.includes(release+file),file);
     assert(text.includes(`data-bytes="${size}"`) && text.includes(`https://luckstrap.elauk.top/dl/v1.2.0/${file}`),file);
   }
   assert(!text.includes('href="https://luckstrap.elauk.top/dl/'), 'Never force a mirror without a valid response');
   assert(text.includes('7.69 MB') && text.includes('188.04 MB') && text.includes('79.81 MB'));
   assert(text.includes('SHA256SUMS.txt') && text.includes('BV1L92pztEQ5'));
 }
 console.log('Links and resources OK:',page);
}
const {validProbe,chooseSource}=createRequire(import.meta.url)(fileURLToPath(new URL('assets/download.js',base)));
const size=7687168,mirror='https://luckstrap.elauk.top/dl/v1.2.0/Luckstrap-lite.exe',origin='https://luckstrap.elauk.top',fallback=release+'Luckstrap-lite.exe';
const good={status:206,type:'application/octet-stream',range:'bytes 0-3/7687168',length:4,head:[77,90,144,0]};
assert(validProbe(good,size));
for(const change of [{status:404},{range:'bytes 0-3/28460'},{range:'bytes 0-3/76871680'},{type:'text/html; charset=utf-8'},{head:[60,33,68,79]},{status:200,length:28460},{head:[]}])assert(!validProbe({...good,...change},size));
const req={mirror,origin,fallback,size};
assert.equal(await chooseSource(req,async()=>good),mirror);
assert.equal(await chooseSource(req,async()=>({...good,type:'text/html'})),fallback);
assert.equal(await chooseSource(req,async()=>{throw Error('offline')}),fallback);
assert.equal(await chooseSource({...req,origin:'https://elauk-h.github.io'},async()=>good),fallback);
assert.equal(await chooseSource({...req,mirror:mirror.replace('lite','full')},async()=>good),fallback);
const zip='Luckstrap-Desktop-win-x64.zip', z={mirror:origin+'/dl/v1.2.0/'+zip,origin,fallback:release+zip,size:79810572};
const zipProbe={...good,type:'application/zip',range:'bytes 0-3/79810572',head:[80,75,3,4]};
assert.equal(await chooseSource(z,async()=>zipProbe),z.mirror);
assert.equal(await chooseSource(z,async()=>({...zipProbe,head:[77,90,144,0]})),z.fallback);
assert.equal(await chooseSource(z,async()=>({...zipProbe,head:[60,33,68,79],type:'text/html'})),z.fallback);
console.log('EXE and ZIP mirror validation and fallback cases passed.');

// Build the optional offline tutorial. No connection, setup, or expansion of a ZIP required.
import fs from 'node:fs/promises';
import path from 'node:path';
import {fileURLToPath} from 'node:url';
process.chdir(path.resolve(path.dirname(fileURLToPath(import.meta.url)),'..'));
const root=process.argv[2]||'build/app/ui';
const out=process.argv[3]||'build/拾义新手教程.html';
const read=file=>fs.readFile(path.join(root,file),'utf8');
const timeline=JSON.parse(await read('guide/timing.json')),images={};
for(const name of Object.keys(timeline))images[name]=(await fs.readFile(path.join(root,'guide',name+'.gif'))).toString('base64');
const css=(await read('common.css'))+'\n'+(await read('guide.css'));
const script=await read('guide.js');
const notice=(await fs.readFile('NOTICE','utf8')).split('Third-party components')[0];
const license=notice+(await fs.readFile('LICENSE','utf8'));
const attribution='<template id="license">'+license.replaceAll('&','&amp;').replaceAll('<','&lt;')+'</template>';
let html=(await read('guide.html')).replace(/<meta http-equiv="Content-Security-Policy"[^>]+>/,
  '<meta http-equiv="Content-Security-Policy" content="default-src \'none\'; script-src \'unsafe-inline\'; style-src \'unsafe-inline\'; img-src data:; base-uri \'none\'; form-action \'none\';">')
  .replace(/<link rel="stylesheet".*<\/script>/,()=>'<style>'+css+'</style>')
  .replace('</body>',()=>attribution+'<script>window.shiyiOfflineGuide='+JSON.stringify({timeline,images})+';\n'+script.replaceAll('</script','<\\/script')+'</script></body>');
await fs.writeFile(out,html);
console.log('Offline guided GIF tutorial at '+out);

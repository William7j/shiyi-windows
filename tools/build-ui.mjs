import {build} from 'esbuild';
import fs from 'node:fs/promises';
import path from 'node:path';
import {fileURLToPath} from 'node:url';
const root=path.resolve(path.dirname(fileURLToPath(import.meta.url)),'..');
process.chdir(root);
const dst=path.resolve(process.argv[2]||'build/app/ui');
const pages=['guide','practice','library','panel','options'];
const tiny=(await fs.readFile('ui/icons/16.png')).toString('base64');
const csp="default-src 'none'; script-src 'self'; style-src 'self' 'unsafe-inline'; frame-src 'self'; connect-src 'self'; object-src 'none'; font-src 'self'; img-src 'self' data:; form-action 'none'; base-uri 'none';";
await fs.mkdir(dst+'/lib/fonts',{recursive:true});
const bundle=await build({
  write:false,
  entryPoints:pages.map(k=>'ui/'+k+'.js'),outdir:dst,bundle:true,format:'iife',target:'chrome123',
  charset:'utf8',legalComments:'none',minify:true,treeShaking:true
});
for(const output of bundle.outputFiles)await fs.writeFile(output.path,output.contents);
for(const page of pages){
  const file=await fs.readFile('ui/'+page+'.html','utf8');
  const html=file.replace('<meta charset="utf-8">','<meta charset="utf-8"><meta http-equiv="Content-Security-Policy" content="'+csp+'"><link rel="icon" href="data:image/png;base64,'+tiny+'">');
  await fs.writeFile(dst+'/'+page+'.html',html);
}
for(const page of [...pages,'common'])await fs.copyFile('ui/'+page+'.css',dst+'/'+page+'.css');
const css=(await fs.readFile('node_modules/katex/dist/katex.min.css','utf8')).replace(/(format\("woff2"\)),[^}]+/g,'$1');
await fs.writeFile(dst+'/lib/katex.css',css);
for(const name of await fs.readdir('node_modules/katex/dist/fonts')){
  if(name.endsWith('.woff2'))await fs.copyFile('node_modules/katex/dist/fonts/'+name,dst+'/lib/fonts/'+name);
}
for(const lib of ['dompurify','katex','marked'])await fs.copyFile('node_modules/'+lib+'/LICENSE',dst+'/lib/'+lib+'-LICENSE.txt');
await fs.writeFile(dst+'/lib/NOTICE.txt','KaTeX 0.19.2 (MIT), Marked 18.4.4 (MIT), DOMPurify 3.5.2 (Apache-2.0 option). Bundled locally. KaTeX styles reference only the included WOFF2 fonts.\nhttps://katex.org/\nhttps://github.com/markedjs/marked\nhttps://github.com/cure53/DOMPurify\n');
const sizes=[16,32,48,128],head=Buffer.alloc(6+16*sizes.length),icons=[];
head.writeUInt16LE(1,2);head.writeUInt16LE(sizes.length,4);
let offset=head.length;
for(const [i,size] of sizes.entries()){
  const png=await fs.readFile('ui/icons/'+size+'.png');
  const pos=6+16*i;
  head[pos]=head[pos+1]=size;head.writeUInt16LE(1,pos+4);head.writeUInt16LE(32,pos+6);
  head.writeUInt32LE(png.length,pos+8);head.writeUInt32LE(offset,pos+12);
  icons.push(png);offset+=png.length;
}
await fs.mkdir('build',{recursive:true});
await fs.writeFile('build/shiyi.ico',Buffer.concat([head,...icons]));
try{await fs.cp('ui/guide',dst+'/guide',{recursive:true})}catch(e){if(e.code!=='ENOENT'||!process.argv.includes('--draft'))throw e;}
console.log('Built '+pages.length+' offline views in '+dst);

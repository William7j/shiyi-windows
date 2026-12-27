import katex from 'katex';
import {marked} from 'marked';
import DOMPurify from 'dompurify';
import {el} from './icons.js';
import {squash} from './shared.js';

const mathOrCode=/(\x60{3}[\s\S]*?\x60{3}|\x60[^\n\x60]*\x60)|(\$\$(?:\\[\s\S]|(?!\$\$)[^\\])+?\$\$|\\\[[\s\S]+?\\\]|\\\([\s\S]+?\\\)|(?<![\\$])\$(?![\s$])(?:\\.|[^$\n\\])+?(?<!\s)\$(?![\d$]))/g;
const tags=['p','em','strong','del','b','i','code','pre','ul','ol','li','blockquote','br','h1','h2','h3','h4','h5','h6','table','thead','tbody','tr','th','td','hr','sup','sub','kbd'];

export function format(container,text) {
  const formulas=[];
  const clean=String(text).replace(/[\uE000\uE001]/g,'');
  try{
    const markedText=clean.replace(mathOrCode,(s,code)=>{
      if(code||s.length>3500||formulas.length>=100)return s;
      formulas.push(s);
      return '\uE000'+(formulas.length-1)+'\uE001';
    });
    const renderer=new marked.Renderer();
    // Never create a remote image, active link, or raw HTML from model output.
    renderer.html=token=>token.text.replaceAll('&','&amp;').replaceAll('<','&lt;').replaceAll('>','&gt;');
    renderer.image=token=>token.text.replaceAll('&','&amp;').replaceAll('<','&lt;').replaceAll('>','&gt;');
    renderer.link=function(token){return this.parser.parseInline(token.tokens)};
    const html=marked.parse(markedText,{gfm:true,breaks:true,async:false,renderer});
    const doc=DOMPurify.sanitize(html,{ALLOWED_TAGS:tags,ALLOWED_ATTR:[],ALLOW_DATA_ATTR:false,ALLOW_ARIA_ATTR:false,RETURN_DOM_FRAGMENT:true});
    const walker=document.createTreeWalker(doc,NodeFilter.SHOW_TEXT);
    const chunks=[];let chunk;
    while(chunk=walker.nextNode())if(chunk.data.includes('\uE000'))chunks.push(chunk);
    for(const node of chunks){
      const bits=node.data.split(/\uE000(\d+)\uE001/g);
      const frag=document.createDocumentFragment();
      bits.forEach((str,i)=>{
        if(i%2===0){frag.append(str);return}
        const f=formulas[+str];
        if(!f)return;
        if(node.parentElement?.closest('code,pre')){frag.append(f);return}
        const display=f.startsWith('$$')||f.startsWith('\\[');
        const len=f.startsWith('$')&&!display?1:2;
        const wrapper=el('span',display?'math display':'math');
        const tex=f.slice(len,-len).trim();
        try{
          katex.render(tex,wrapper,{displayMode:display,strict:'ignore',trust:false,throwOnError:true,maxSize:12,maxExpand:700,output:'htmlAndMathml'});
          wrapper.dataset.tex=tex;
          frag.append(wrapper);
        }catch{frag.append(el('code','invalid-math',f))}
      });
      node.replaceWith(frag);
    }
    for(const table of doc.querySelectorAll('table')){
      const outer=el('div','table-hold');table.replaceWith(outer);outer.append(table);
    }
    container.replaceChildren(doc);
  }catch{container.textContent=text}
}
export function nestedText(selection,where){
  const range=selection.getRangeAt(0),cell=range.commonAncestorContainer;
  const element=cell.nodeType===1?cell:cell.parentElement;
  const eq=element?.closest('.math');
  if(eq?.dataset.tex)return '$'+eq.dataset.tex+'$';
  return selection.toString().trim();
}
export function simpleText(where){
  const clone=where.cloneNode(true);
  for(const item of clone.querySelectorAll('.math[data-tex]'))item.replaceWith('$'+item.dataset.tex+'$');
  return squash(clone.textContent);
}

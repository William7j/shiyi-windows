import {send} from './bridge.js';
const paths={
 book:'M12 6c-4-3-7-2-10-2v15c4-1 6-1 10 1 4-2 6-2 10-1V4c-3 0-6-1-10 2Zm0 0v14',
 history:'M3 5v5h5M3.5 10a9 9 0 1 1 1.2 7M12 7v5l3 2',
 close:'M5 5l14 14M19 5 5 19', back:'m14 5-7 7 7 7',next:'m10 5 7 7-7 7',
 down:'m5 9 7 7 7-7',up:'m5 15 7-7 7 7',send:'M12 20V4M5 11l7-7 7 7',
 copy:'M5 14H4a2 2 0 0 1-2-2V4a2 2 0 0 1 2-2h8a2 2 0 0 1 2 2v1M9 8h11a2 2 0 0 1 2 2v10a2 2 0 0 1-2 2H9a2 2 0 0 1-2-2V10a2 2 0 0 1 2-2Z',
 settings:'M3 6h5m4 0h9M3 18h10m4 0h4M3 12h12m4 0h2 M12 6a2 2 0 1 1-4 0 2 2 0 1 1 4 0 M19 12a2 2 0 1 1-4 0 2 2 0 1 1 4 0 M17 18a2 2 0 1 1-4 0 2 2 0 1 1 4 0',
 bulb:'M9 18h6M9 21h6M9 15c0-2-4-2-4-7a7 7 0 1 1 14 0c0 5-4 5-4 7ZM12 15v-5l-2-2m2 2 2-2',
 layers:'m12 2 10 5-10 5L2 7l10-5ZM2 12l10 5 10-5M2 17l10 5 10-5',
 route:'M6 7a2.5 2.5 0 1 1 0-5 2.5 2.5 0 0 1 0 5Zm12 15a2.5 2.5 0 1 1 0-5 2.5 2.5 0 0 1 0 5ZM8.5 4.5H16c5 0 5 7.5 0 7.5H8c-5 0-5 7.5 0 7.5h7.5',
 translate:'M2 5h12M8 2v3M5 8c1 3 3 5 6 7M12 5c-1 6-5 10-9 12M12 21l5-12 5 12M14 17h6',
 link:'M10 13c1.5 1.5 4 2 6 0l4-4a4 4 0 0 0-6-6l-2 2M14 11c-1.5-1.5-4-2-6 0l-4 4a4 4 0 0 0 6 6l2-2',
 spark:'m10 4 2.5 6.5L19 13l-6.5 2.5L10 22l-2.5-6.5L1 13l6.5-2.5L10 4ZM19 1v6M16 4h6',
 reply:'M20 5.5v10a2 2 0 0 1-2 2H9l-5 4v-16a2 2 0 0 1 2-2h12a2 2 0 0 1 2 2ZM8 8h8m-8 4h5',
 star:'m12 2 3.05 6.45L22 9.5l-5 5.03L18.2 22 12 18.3 5.8 22 7 14.53 2 9.5l6.95-1.05L12 2Z',
 search:'M18 10a8 8 0 1 1-16 0 8 8 0 1 1 16 0Zm-2.2 5.8L22 22',
 stop:'M6 5h12q1 0 1 1v12q0 1-1 1H6q-1 0-1-1V6q0-1 1-1Z',
 plus:'M12 5v14M5 12h14',minus:'M5 12h14',check:'m4 12 5 5L20 6',
 download:'M12 2v13m-5-5 5 5 5-5M3 16v3q0 2 2 2h14q2 0 2-2v-3',
 trash:'M3 6h18M9 6V3h6v3M5 6l1 15h12l1-15M10 10v7m4-7v7',
 retry:'M4 10a8 8 0 1 1 2 8M4 4v6h6', more:'M5 12h.1M12 12h.1M19 12h.1',
 dock:'M4 4h16q2 0 2 2v12q0 2-2 2H4q-2 0-2-2V6q0-2 2-2Zm10 0v16',
 pin:'m8 4 12 0m-9 0-1 6-4 4 0 1h16v-1l-4-4-1-6m-3 11v7',
 eye:'M2 12c5-10 15-10 20 0-5 10-15 10-20 0Zm13 0a3 3 0 1 1-6 0 3 3 0 1 1 6 0',
 external:'M15 3h6v6M21 3 10 14m0-10H5a2 2 0 0 0-2 2v13a2 2 0 0 0 2 2h13a2 2 0 0 0 2-2v-5',
 shield:'m12 2 8 3v6q0 7-8 11-8-4-8-11V5l8-3Zm-4 9 3 3 5-5',
 globe:'M22 12a10 10 0 1 1-20 0 10 10 0 1 1 20 0ZM2 12h20m-10-10a16 16 0 0 1 0 20 16 16 0 0 1 0-20Z',
 keyboard:'M3 5h18v14H3ZM7 9h.1m3.3 0h.1m3.3 0h.1m3.3 0h.1M7 12h.1m3.3 0h.1m3.3 0h.1m3.3 0h.1M9 15h6',
 alert:'M12 8v5m0 3h.01M12 2a10 10 0 1 1 0 20 10 10 0 0 1 0-20Z'
};
export function icon(name,size=17,fill=false){
  return '<svg width="'+size+'" height="'+size+'" aria-hidden="true" viewBox="0 0 24 24" fill="'+(fill?'currentColor':'none')+'" stroke="currentColor" stroke-width="'+(name==='more'?4:1.8)+'" stroke-linecap="round" stroke-linejoin="round"><path d="'+(paths[name]||paths.spark)+'"/></svg>';
}
export const logo='<svg class="brand-icon" viewBox="0 0 48 48" aria-hidden="true" width="26" height="26"><rect x="1" y="1" width="46" height="46" rx="13" fill="#087763"/><path d="M9 12c6-1 11 0 15 4v21c-5-4-10-5-15-4Z" fill="#fff"/><path d="M27 18c3-4 8-5 12-5v20c-5 0-9 2-12 4Z" fill="#a1ead2"/><path d="m35 5 1.8 4.2L41 11l-4.2 1.8L35 17l-1.8-4.2L29 11l4.2-1.8Z" fill="#ffe18e"/></svg>';
export function el(tag,cls='',txt=''){
  const item=document.createElement(tag);if(cls)item.className=cls;if(txt)item.textContent=txt;return item;
}
export function btn(label,ico,fn,cls='btn',symbol=false){
  const b=el('button',cls);b.type='button';
  if(ico)b.innerHTML=icon(ico);
  if(symbol){b.title=label;b.setAttribute('aria-label',label)}else b.append(document.createTextNode(label));
  if(fn)b.addEventListener('click',fn);
  return b;
}
export function iconButton(label,ico,fn,cls=''){
  return btn(label,ico,fn,'icon-btn '+cls,true);
}
export function theme(prefs){
  document.documentElement.dataset.theme=prefs.theme;
  document.documentElement.style.setProperty('--font',Math.max(13,Math.min(21,prefs.size||15))+'px');
}
export function putIcons(){
  for(const n of document.querySelectorAll('[data-ico]'))n.innerHTML=n.dataset.ico==='logo'?logo:icon(n.dataset.ico);
}
export const copy=text=>send('copy',{text}).catch(()=>false);

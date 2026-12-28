import {send,listen,start} from './bridge.js';
import {el,btn,icon,logo} from './icons.js';

const $=id=>document.getElementById(id);
const routes=[
  ['library','阅读记录','book','history'],['guide','教程','route','guide'],
  ['practice','练习','bulb','practice'],['options','设置','settings','options']
];
const captions={idle:'检查是否有新版本',checking:'正在检查…',latest:'已是最新版',available:'发现新版本',
  downloading:'正在下载',verifying:'正在校验',ready:'更新已就绪',error:'暂时无法完成更新'};
const bytes=n=>n>=1048576?(n/1048576).toFixed(1)+' MB':Math.ceil(n/1024)+' KB';
const formatTime=n=>new Date(n).toLocaleString('zh-CN',{hour12:false});
export function updateLabel(state){
  return !state?.version?'':state.state==='ready'?'重启更新':state.state==='downloading'?'下载中':state.state==='verifying'?'校验中':'有新版';
}
export function mountWorkspace(page,guard,leave){
  if(window.shiyiOfflineGuide)return;
  const bar=el('div','workspace-bar');
  bar.setAttribute('role','navigation');bar.setAttribute('aria-label','主导航');
  const mark=el('div','workspace-brand');mark.innerHTML=logo;mark.append(el('strong','','拾义'));bar.append(mark);
  for(const [target,title,symbol,op] of routes){
    const oldId=({library:{options:'prefs',guide:'guide',practice:'sample'},options:{library:'library',guide:'guide',practice:'exercise'},
      practice:{guide:'guide',options:'prefs'}})[page]?.[target];
    const button=oldId?$(oldId):btn('',null,()=>target!==page&&(leave?leave(op):send(op)));
    button.className='workspace-tab';
    button.removeAttribute('data-ico');button.removeAttribute('aria-label');button.removeAttribute('title');
    button.dataset.route=target;button.innerHTML=icon(symbol,16);button.append(el('span','',title));
    if(page===target)button.setAttribute('aria-current','page');
    if(target==='options')button.append(el('i','update-dot'));
    if(target==='options')button.querySelector('.update-dot').hidden=true;
    bar.append(button);
  }
  document.body.classList.add('workspace','view-'+page);
  document.body.dataset.active='true';
  document.body.prepend(bar);
  window.shiyiPending=guard||(()=>'');
  let received=false;
  const reflect=s=>{
    bar.querySelector('.update-dot').hidden=!updateLabel(s);
    if(page==='options')renderUpdate(s);
  };
  listen('update',s=>{received=true;reflect(s)});
  listen('active',active=>{
    document.body.dataset.active=String(active);
    if(active)document.dispatchEvent(new Event('view-active'));
  });
  start().then(({settings})=>{if(!received)reflect(settings.update)});
  if(page==='options'){
    $('auto-update').onchange=e=>runUpdate('auto',e.target.checked);
    $('check-update').onclick=()=>runUpdate('check');
    $('download-update').onclick=()=>runUpdate('download');
    $('cancel-update').onclick=()=>runUpdate('cancel');
    $('restart-update').onclick=()=>runUpdate('restart');
    $('later-update').onclick=()=>send('history');
  }
}
async function runUpdate(action,value){
  try{renderUpdate(await send('updates',{action,value}))}
  catch(e){$('update-feedback').textContent=e.message||'操作失败，请重试。'}
}
function renderUpdate(s){
  if(!s)return;
  const busy=['checking','downloading','verifying'].includes(s.state);
  const has=!!s.version,ready=s.state==='ready';
  $('app-version').textContent='版本 '+s.current+'　·　Windows x64 '+(s.installed?'安装版':'便携版');
  $('update-title').textContent=(captions[s.state]||'检查更新')+(has?'  '+s.version:'');
  $('check-update').textContent=s.state==='error'?'重新检查':'检查更新';
  $('last-check').textContent=s.last?'上次成功检查　'+formatTime(s.last):'尚未成功检查';
  $('auto-update').checked=s.automatic;
  $('update-notes').textContent=has?s.notes:'';
  $('update-feedback').textContent=[s.message,s.retryAt>Date.now()?'可在 '+formatTime(s.retryAt)+' 后重试。':''].filter(Boolean).join(' ');
  $('download-progress').hidden=s.state!=='downloading';
  $('download-progress').max=s.size||1;$('download-progress').value=s.received;
  $('update-size').textContent=has?(ready?'已校验，重启拾义即可完成更新。':s.state==='downloading'?bytes(s.received)+' / '+bytes(s.size):'更新包 '+bytes(s.size)):'';
  $('check-update').disabled=busy;
  $('check-update').classList.toggle('primary',!has);
  $('download-update').hidden=!has||ready||busy;
  $('cancel-update').hidden=!['checking','downloading'].includes(s.state);
  $('restart-update').hidden=!ready;
  $('later-update').hidden=!has||busy;
  $('updates-tab').classList.toggle('has-update',has);
}

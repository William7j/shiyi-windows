import {mountWorkspace} from './workspace.js';
import {start,send,listen} from './bridge.js';
import {settings,patchPrefs} from './data.js';
import {settingsFrom} from './shared.js';
import {theme,putIcons,icon,el,btn} from './icons.js';
const $=id=>document.getElementById(id);
const standalone=location.protocol==='file:'&&window.shiyiOfflineGuide;
const steps=[
  ['划词，先看解释','选中「协方差」，点「解释」。默认尽量带上前后段落。想跳过下次确认，可打开「以后直接发送」。单纯划词不会调用模型。','01-explain'],
  ['把两个概念放在一起','点「关联」，选「相关系数」，也可以自己输入。候选在本机筛选，选好后再向模型提问。','02-relate'],
  ['在回答里继续划词','选中回答中的「标准差」，点「继续解释」。顶部路径可以带你返回任意一层，保留滚动位置和草稿。','03-nested'],
  ['从记录接着问','点星标收藏。下次从「阅读记录」中搜索或按应用筛选，打开记录，按 Enter 发送追问。Shift + Enter 换行。','04-history'],
  ['遇到取不到的文字','划词后也可以按 {key}。没有选文时会打开粘贴窗口。也可从托盘点「粘贴文字解释」，手动补充语境。','05-paste'],
  ['连接自己的模型','在「设置 → 模型连接」选择 DeepSeek、兼容接口或本机模型。填好后保存即可。只有点击测试并确认后才会发送测试请求。','06-connect']
];
const screen=$('player'),ctx=screen.getContext('2d',{alpha:false});
let prefs,index=0,session=0,decoder,frames=0,durations=[],position=0,playing=false,timer=0,paintId=0,changing=false;
const symbols={
  play:'<svg width="17" height="17" viewBox="0 0 20 20" fill="currentColor"><path d="M5 3L17 10 5 17Z"/></svg>',
  pause:'<svg width="17" height="17" viewBox="0 0 20 20" fill="currentColor"><rect x="5" y="3" width="3.5" height="14" rx="1"/><rect x="12" y="3" width="3.5" height="14" rx="1"/></svg>'
};
function controls(){
  $('play').innerHTML=playing?symbols.pause:symbols.play;
  $('play').title=playing?'暂停演示':'继续播放';
  $('play').setAttribute('aria-label',$('play').title);
  $('progress').value=position;
  const secs=ms=>'0:'+String(Math.floor(ms/1000)).padStart(2,'0');
  $('time').textContent=secs(durations.slice(0,position).reduce((a,b)=>a+b,0))+' / '+secs(durations.reduce((a,b)=>a+b,0));
}
function pause(){clearTimeout(timer);playing=false;controls()}
async function paint(at,go){
  clearTimeout(timer);
  if(!decoder||!frames)return;
  const id=++paintId,seq=session;
  position=Math.max(0,Math.min(frames-1,at));playing=go;
  try{
    const image=(await decoder.decode({frameIndex:position})).image;
    if(seq!==session||id!==paintId){image.close();return}
    ctx.drawImage(image,0,0,screen.width,screen.height);image.close();
    $('loading').hidden=true;controls();
    if(playing)timer=setTimeout(()=>paint((position+1)%frames,true),durations[position]||100);
  }catch{if(seq===session&&id===paintId)fallback()}
}
function source(){return 'guide/'+steps[index][2]+'.gif'}
function fallback(){
  pause();screen.hidden=true;$('fallback').hidden=false;
  for(const id of ['play','progress','time'])$(id).hidden=true;
  $('fallback').alt=steps[index][0];
  $('fallback').onload=()=>$('loading').hidden=true;
  $('fallback').onerror=()=>{$('loading').textContent='演示文件未找到，请检查 ui/guide 目录。';$('loading').hidden=false};
  $('fallback').src=standalone?'data:image/gif;base64,'+standalone.images[steps[index][2]]+'#'+Date.now():source()+'?replay='+Date.now();
}
async function load(){
  const seq=++session;
  pause();decoder?.close();decoder=null;frames=position=0;durations=[];
  $('loading').textContent='正在打开本地演示…';$('loading').hidden=false;
  $('fallback').hidden=true;screen.hidden=false;
  ctx.fillStyle='#f8efe6';ctx.fillRect(0,0,screen.width,screen.height);
  screen.setAttribute('aria-label',steps[index][0]+'，'+description());
  if(!window.ImageDecoder){fallback();return}
  try{
    const buffer=standalone?Uint8Array.from(atob(standalone.images[steps[index][2]]),c=>c.charCodeAt(0)).buffer:await (await fetch(source())).arrayBuffer();
    if(seq!==session)return;
    const reader=new ImageDecoder({type:'image/gif',data:buffer,preferAnimation:true});
    decoder=reader;await reader.tracks.ready;
    if(seq!==session)return;
    frames=reader.tracks.selectedTrack.frameCount;
    if(!frames)throw Error();
    const timeline=standalone?standalone.timeline:await fetch('guide/timing.json').then(r=>r.json());
    if(seq!==session)return;
    durations=timeline[steps[index][2]];
    if(durations?.length!==frames)durations=Array(frames).fill(100);
    for(const id of ['play','progress','time'])$(id).hidden=false;
    $('progress').max=frames-1;
    paint(0,!matchMedia('(prefers-reduced-motion: reduce)').matches);
  }catch{if(seq===session)fallback()}
}
function description(i=index){
  if(i===4&&prefs.hotkeyError)return prefs.hotkeyError+' 可先从托盘选择「粘贴文字解释」。';
  if(i===4&&!prefs.hotkey)return '当前已关闭快捷键。可从托盘点「粘贴文字解释」，手动补充语境。在「桌面与应用」里可以重新开启快捷键。';
  return steps[i][1].replace('{key}',prefs.hotkey);
}
function choose(i){
  index=i;
  for(const [j,b] of [...$('steps').children].entries()){
    if(i===j)b.setAttribute('aria-current','step');else b.removeAttribute('aria-current');
  }
  $('back').disabled=i===0;
  $('next').innerHTML=i===steps.length-1?(standalone?'从头再看'+icon('retry'):'去连接模型'+icon('settings')):'下一步'+icon('next');
  load();
}
const checks=[...document.querySelectorAll('.checks input')];
async function saveChoices(finished=false){
  const update=finished?{welcomed:true}:{};
  if(!$('choices').hidden){
    update.extensionApps=prefs.extensionApps.filter(app=>!checks.some(c=>c.value===app)).concat(checks.filter(c=>c.checked).map(c=>c.value));
  }
  if(Object.keys(update).length)prefs=await patchPrefs(update);
}
function error(e){$('toast').hidden=false;$('toast').textContent=e.message;setTimeout(()=>$('toast').hidden=true,3400)}
async function leave(page){
  if(changing)return;
  try{
    changing=true;await saveChoices(true);pause();
    await send(page,page==='options'?{section:'model'}:{});
    $('choices').hidden=true;$('skip').innerHTML='返回阅读记录'+icon('next');
  }catch(e){error(e)}finally{changing=false}
}
async function boot(){
  putIcons();
  prefs=settingsFrom(standalone?{welcomed:true}:(await start()).settings);theme(prefs);
  $('choices').hidden=prefs.welcomed;
  $('skip').innerHTML=(prefs.welcomed?'返回阅读记录':'跳过教程')+icon('next');
  for(const c of checks){
    c.checked=prefs.extensionApps.includes(c.value);
    c.onchange=()=>saveChoices().catch(error);
  }
  for(const [i,[name]] of steps.entries()){
    const b=btn('',null,()=>choose(i),'step');
    const desc=el('span','desc',description(i));desc.dataset.title=name;
    b.setAttribute('aria-label',name);b.append(el('span','no',String(i+1)),el('b','',name),desc);
    $('steps').append(b);
  }
  $('play').onclick=()=>playing?pause():paint(position,true);
  $('restart').onclick=()=>!$('fallback').hidden?fallback():paint(0,true);
  $('progress').oninput=e=>paint(+e.target.value,false);
  $('skip').onclick=()=>leave('history');
  $('practice').onclick=()=>leave('practice');
  $('setup').onclick=()=>leave('options');
  $('back').onclick=()=>choose(index-1);
  $('next').onclick=()=>index===steps.length-1?(standalone?choose(0):leave('options')):choose(index+1);
  if(standalone){
    $('skip').hidden=$('setup').hidden=$('practice').hidden=true;
    document.querySelector('footer>div').append(el('span','small','双击「拾义.exe」使用。默认唤起键 Ctrl + Alt + J，Esc 返回原文。'));
  }
  document.addEventListener('keydown',e=>{
    if(e.target.tagName==='INPUT'||e.isComposing)return;
    if(e.key==='ArrowLeft'&&index>0)choose(index-1);
    if(e.key==='ArrowRight'&&index<steps.length-1)choose(index+1);
    if(e.code==='Space'&&e.target.tagName!=='BUTTON'){e.preventDefault();$('play').click()}
  });
  listen('active',visible=>{if(!visible)pause()});
  listen('prefs',async()=>{const current=await settings();theme(current)});
  if(!standalone)mountWorkspace('guide',()=>'',leave);
  choose(0);
}
let resume=false;
document.addEventListener('visibilitychange',()=>{
  if(document.hidden){resume=playing;pause()}
  else if(resume){resume=false;paint(position,true)}
});
window.addEventListener('pagehide',()=>{pause();decoder?.close()});
boot().catch(error);

import {mountWorkspace} from './workspace.js';
import {removeAll,removeNote,saveNote,settings} from './data.js';
import {send,sourceName,excerpt,labelFor,titleCut,baseInfo,actionMap,uid,trim,settingsFrom} from './shared.js';
import {listen,start} from './bridge.js';
import {theme,el,btn,iconButton,icon,putIcons} from './icons.js';

const $=id=>document.getElementById(id);
let total=0,matched=0,subset=[],starOnly=false,active=null,pageSize=60,offset=0,change=null,timer,gen=0;
const disconnect=()=>{$('layout').classList.remove('has-detail');$('detail').hidden=true;$('detail').src='about:blank';active=null};
function notice(txt){clearTimeout(timer);$('toast').hidden=false;$('toast').textContent=txt;timer=setTimeout(()=>$('toast').hidden=true,2500)}
function query(){return {search:$('find').value,app:$('source').value,stars:starOnly,limit:pageSize,offset}}
let configured=false;
const pretty=app=>sourceName(app)||'本机';
async function refresh(){
  const i=++gen;
  try{
    const data=await send('catalog',query());
    if(i!==gen)return;
    const prior=$('source').value;
    $('source').replaceChildren(new Option('所有来源应用',''),...data.apps.map(a=>new Option(pretty(a),a)));
    if(prior&&data.apps.includes(prior))$('source').value=prior;
    else if(prior)return refresh();
    subset=data.items;total=data.total;matched=data.matched;offset=data.offset;
    render();return true;
  }catch(e){notice(e.message||'无法读取本机历史，请重试。');return false}
}
function empty(){
  const area=el('div','empty'),circle=el('span','round');
  circle.innerHTML=icon(!total?'book':starOnly?'star':'search');
  area.append(circle,el('h3','',!total?'从第一次划词开始':starOnly?'没有匹配的收藏':'没有找到记录'));
  if(!total){
    area.append(el('p','','在阅读区选中一个词或一句话，点击「解释」。开启自动保存后，回答按时间排列。'),
      $('paste'));
    if(!configured)area.append(btn('配置模型','settings',()=>send('options'),'btn primary'));
  }else area.append(btn('查看全部',null,()=>{$('find').value='';$('source').value='';filter(false)},'btn sm'));
  return area;
}
function dateLabel(date){
  const t=new Date(date),now=new Date();
  if(t.toDateString()===now.toDateString())return '今天';
  now.setDate(now.getDate()-1);
  if(t.toDateString()===now.toDateString())return '昨天';
  return t.toLocaleDateString('zh-CN',{year:'numeric',month:'long',day:'numeric'});
}
function render(){
  $('library').classList.toggle('empty-library',!total&&!active);
  $('empty-right').hidden=!total;
  $('last-title').textContent=subset.length?'继续阅读':'没有匹配的记录';
  $('last-description').textContent=subset.length?'从「'+titleCut(labelFor(subset[0]),45)+'」接着读，或从左侧选择其他记录。':'试试不同的关键词或筛选条件。';
  $('resume-last').hidden=!subset.length;
  $('resume-last').onclick=()=>show(subset[0].id);
  $('counter').textContent=matched+' 条记录';
  $('all').setAttribute('aria-pressed',String(!starOnly));$('stars').setAttribute('aria-pressed',String(starOnly));
  $('export').disabled=!subset.length;$('clear').disabled=!total;

  if((total||active)&&!$('filters').contains($('paste')))$('filters').prepend($('paste'));
  const holder=$('records'),frag=document.createDocumentFragment();
  if(!subset.length&&(total||!active))frag.append(empty());
  let day='';
  for(const n of subset.slice(0,pageSize)){
    const next=dateLabel(n.updated);if(next!==day){day=next;frag.append(el('h3','group-label',day))}
    const item=el('div','record'+(active===n.id?' selected':''));item.dataset.id=n.id;
    const open=btn('',null,()=>show(n.id),'open');
    const word=el('span','term cut',labelFor(n));
    const txt=n.intro||'';
    const desc=el('span','desc',excerpt(txt)||'打开查看完整回答');
    const src=el('span','meta flex');
    const site=pretty(n.source?.app);
    src.append(el('span','badge',n.label),el('span','cut',site),el('span','time',new Date(n.updated).toLocaleTimeString('zh-CN',{hour:'2-digit',minute:'2-digit',hour12:false})));
    open.append(word,desc,src);
    const tools=el('div','edit flex');
    const star=iconButton(n.starred?'取消收藏':'收藏','star',async()=>{
      try{await saveNote({id:n.id},'star');await refresh()}
      catch(e){notice(e.message)}
    },n.starred?'saved':'');
    if(n.starred)star.innerHTML=icon('star',16,true);
    tools.append(star,iconButton('删除记录','trash',()=>ask(n),'danger'));
    item.append(open,tools);frag.append(item);
  }
  const pager=$('pager');
  pager.hidden=matched<=pageSize;
  if(!pager.hidden){
    $('previous-page').disabled=!offset;$('next-page').disabled=offset+subset.length>=matched;
    $('page-label').textContent=(offset+1)+' – '+(offset+subset.length)+' / '+matched;
  }
  holder.replaceChildren(frag);
}
function pendingReader(){
  if(!active)return '';
  try{return $('detail').contentWindow.shiyiPending?.()??'busy'}catch{return 'busy'}
}
let resumeChange=null;
function replaceSafely(fn){
  const s=pendingReader();
  if(s==='busy'){notice('请先等待当前操作完成，或停止生成。');return}
  if(!s){fn();return}
  resumeChange=fn;
  $('discard-confirm').showModal();
}
$('keep-draft').onclick=()=>{$('discard-confirm').close();resumeChange=null};
$('discard-draft').onclick=()=>{const next=resumeChange;resumeChange=null;$('discard-confirm').close();next?.()};
function show(id){
  if(active===id)return;
  replaceSafely(()=>{active=id;$('layout').classList.add('has-detail');$('detail').hidden=false;
  $('detail').src='panel.html?note='+encodeURIComponent(id);render()});
}
async function manual(message=''){
  const prefs=await settings();
  const dialog=$('manual-dialog');
  $('paste-hint').textContent=(typeof message==='string'&&message?message:'适合 PDF、电子书或不方便划词的窗口。')+' 请主动粘贴，拾义不会读取剪贴板。';
  $('input-scope').textContent='发送至 '+baseInfo(prefs.base).root+(prefs.review?' · 将先确认内容':'');
  const list=$('input-action');const prior=list.value;
  list.replaceChildren();
  for(const item of Object.values(actionMap(prefs))){
    if(item.id==='follow')continue;
    const option=el('option','',item.name);option.value=item.id;list.append(option);
  }
  if(prior&&actionMap(prefs)[prior])list.value=prior;
  $('submit-manual').textContent=prefs.review?'下一步':'开始'+(list.selectedOptions[0]?.textContent||'解释');
  list.onchange=()=>$('submit-manual').textContent=prefs.review?'下一步':'开始'+list.selectedOptions[0].textContent;
  if(!dialog.open)dialog.showModal();$('input-term').focus();
}
$('paste').onclick=manual;
$('close-manual').onclick=$('cancel-manual').onclick=()=>$('manual-dialog').close();
let manualSeed=null;
window.shiyiTakeManual=key=>{
  if(manualSeed?.key!==key)return;
  const result=manualSeed.seed;manualSeed=null;return result;
};
$('manual-form').onsubmit=async e=>{
  e.preventDefault();
  const term=trim($('input-term').value);
  if(!term){$('input-term').focus();return}
  const prefs=await settings();
  const action=$('input-action').value;
  const ctx={manual:trim($('input-context').value,1200)};
  const key=uid();
  replaceSafely(()=>{manualSeed={key,seed:{term,action,context:ctx,source:prefs.saveSource?{app:'手动粘贴'}:{}}};
  active='new';$('layout').classList.add('has-detail');$('detail').hidden=false;
  $('detail').src='panel.html?manual='+key;
  $('manual-dialog').close();$('input-term').value='';$('input-context').value='';
  render()});
};
function ask(note){
  change=note||null;
  $('keep-label').hidden=!!note;$('keep').checked=true;
  $('confirm-title').textContent=note?'删除这条记录？':'清理本机记录？';
  $('confirm-body').textContent=note?'「'+titleCut(labelFor(note),42)+'」及本条追问将被移除。该操作无法撤回。':'此操作会清理全部本机历史，包括搜索范围以外的记录。删除后无法撤回。';
  $('confirm').showModal();
}
$('cancel').onclick=()=>$('confirm').close();
$('yes').onclick=async()=>{
  try{if(change){await removeNote(change.id);if(change.id===active)disconnect()}else{await removeAll($('keep').checked);disconnect()}
    $('confirm').close();await refresh();notice('已处理本机记录。');
  }catch{notice('操作未完成，请重试。')}
};
function turnPage(direction){
  offset=Math.max(0,offset+pageSize*direction);
  $('records').scrollTop=0;refresh();
}
$('previous-page').onclick=()=>turnPage(-1);
$('next-page').onclick=()=>turnPage(1);
function filter(flag=starOnly){starOnly=flag;offset=0;$('records').scrollTop=0;refresh()}
$('export').onclick=async()=>{
  if(!matched)return;
  try{
    const count=await send('export',query());
    if(count)notice('已导出 '+count+' 条阅读记录');
  }catch(e){notice(e.message)}
};
$('clear').onclick=()=>ask(null);
$('sample').onclick=()=>send('practice');
$('prefs').onclick=()=>send('options');
$('guide').onclick=()=>send('guide');

$('all').onclick=()=>filter(false);$('stars').onclick=()=>filter(true);
$('find').oninput=()=>{clearTimeout(timer);timer=setTimeout(()=>filter(),100)};
$('source').onchange=()=>filter();
window.addEventListener('message',e=>{
  if(e.source!==$('detail').contentWindow||e.origin!==location.origin)return;
  if(e.data?.type==='jy:updated'){
    if(active==='new')active=e.data.id;
    refresh();
  }
  if(e.data?.type==='jy:close'){replaceSafely(()=>{disconnect();refresh()})}
});
function showPrefs(p){
  configured=p.hasKey||baseInfo(p.base).local;theme(p);$('ver').textContent='v'+p.version;
  $('status-hint').textContent=p.paused?'划词已暂停，可从托盘恢复。':p.hotkeyError||
      (p.hotkey?'选文后按 '+p.hotkey+' 唤起工具条，未选中文字时可手动粘贴。':'快捷键已关闭，可在「桌面与应用」中开启。');
}
listen('prefs',()=>settings().then(s=>{showPrefs(s);if(!total)render()}));
listen('records',change=>{
  if(change?.deleted&&active===change.id)disconnect();
  refresh();
});
listen('paste',msg=>manual(msg));
listen('section',section=>{if(section==='paste')manual()});
async function boot(){
  putIcons();
  const init=await start();
  showPrefs(settingsFrom(init.settings));
  mountWorkspace('library',()=>pendingReader()||($('manual-dialog').open&&($('input-term').value.trim()||$('input-context').value.trim())?'draft':''));
  if(await refresh())await send('loaded');
  if(location.hash==='#paste'){
    history.replaceState(null,'',location.pathname);
    manual(init.seed?.message);
  }
}
boot().catch(e=>notice(e.message));

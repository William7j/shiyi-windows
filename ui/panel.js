import {send,settingsFrom,sourceName,PRO,LIMIT,actionMap,baseInfo,requestMessages,needsConfirmation,limitedContext,trim,titleCut,labelFor,validConfig,cutNear,squash} from './shared.js';
import {settings,readNote,saveNote,children,recentNotes,freshNote} from './data.js';
import {icon,el,btn,iconButton,theme,copy,putIcons} from './icons.js';
import {generate,listen,post,start} from './bridge.js';
import {format,nestedText,simpleText} from './format.js';
import {simulate,offlineSeed} from './sample.js';
import {concepts} from './relation.js';

const $=id=>document.getElementById(id);
const scroll=$('scroll'),thread=$('thread'),prompt=$('prompt'),actionbar=$('shortcuts');
import {updateLabel} from './workspace.js';
function updateBadge(state){
  const b=$('panel-update');
  const text=updateLabel(state);b.hidden=!text||embedded||demo;
  b.textContent=text;b.setAttribute('aria-label',text||'更新');
}
$('panel-update').onclick=()=>send('openUpdate');
listen('update',updateBadge);
let demo=false,scenario=0,updatingSendMode=false;
// Keep the source of inferred text in memory, out of notes and model messages.
const inferred=new WeakMap();
const firstOcr=note=>inferred.get(note)==='ocr'&&!note.turns.length;
let sendSwitch;
function placeSendSwitch(){
  if(demo||!node||!s)return;
  const target=pending?$('confirm-actions'):$('controls');
  if(!target)return;
  if(firstOcr(node)){sendSwitch?.remove();return}
  if(!sendSwitch){
    sendSwitch=btn('',null,changeSendMode,'send-mode');
    sendSwitch.id='direct-send';sendSwitch.setAttribute('role','switch');
    sendSwitch.append(el('span','mode-caption'),el('span','mode-track'));
  }
  const caption=pending?'以后直接发送':'直接发送';
  sendSwitch.firstChild.textContent=caption;
  sendSwitch.setAttribute('aria-label',caption);
  sendSwitch.setAttribute('aria-checked',String(!s.review));
  sendSwitch.title='同步修改所有窗口的发送方式。仅在点学习动作或提交问题时发送。';
  sendSwitch.disabled=busy||recording||updatingSendMode;
  if(sendSwitch.parentElement!==target)target.append(sendSwitch);
}
async function changeSendMode(){
  if(updatingSendMode||busy||recording||demo)return;
  const enabled=s.review;
  updatingSendMode=true;placeSendSwitch();
  try{
    const value=settingsFrom(await send('setDirect',{enabled}));
    if(value.revision>=s.revision)s=value;
    notify(enabled?(pending?'已开启。本次仍请确认，之后直接发送。':'已开启直接发送，所有窗口生效。'):'已恢复发送前确认。');
  }catch(e){notify(e.message)}
  finally{updatingSendMode=false;placeSendSwitch()}
}
let embedded=false,s,node,path=[],index=-1,busy=false,pending=null,errorTask=null,toastTimer,abort=null,epoch=0;
let isPinned=false,docked=false,mini=false,chooser=false,recording=false,reloadAfter=false,dirtyState='',ready=false;
const sendParent=(verb,data={})=>{if(!embedded)post('window',{verb,...data})};
const openPrefs=()=>send('options').catch(()=>notify('请从系统托盘打开设置。'));
const label=n=>labelFor(n||node);
function notify(message){
  clearTimeout(toastTimer);$('toast').textContent=message;$('toast').hidden=false;
  toastTimer=setTimeout(()=>$('toast').hidden=true,2800);
}
function status(message='',type=''){
  const box=$('status');box.hidden=!message;box.className=type;box.textContent=message;
}
function recovery(...buttons){$('recovery').replaceChildren(...buttons);$('recovery').hidden=!buttons.length}
function resetAlerts(){status();recovery();errorTask=null}
function showFailure(e,task){
  status(e?.message||'暂时无法完成操作。','error');errorTask=task;
  const items=[];
  if(task)items.push(btn('重试','retry',()=>plan(task.question,task.replace,true),'btn sm'));
  items.push(btn('打开设置','settings',openPrefs,'btn sm'));
  recovery(...items);setTimeout(()=>{if(!busy)scroll.scrollTop=scroll.scrollHeight},0);
}
function rememberPos(){
  if(path[index]){path[index].top=scroll.scrollTop;path[index].draft=prompt.value}
}
function switchMini(){
  if(!mini)rememberPos();
  mini=!mini;document.body.classList.toggle('mini',mini);sendParent('mini',{value:mini});
  renderBar();if(!mini)requestAnimationFrame(()=>{scroll.scrollTop=path[index]?.top||0});
}
function close(){
  if(abort)abort.abort();sendParent('close');
  if(embedded)parent.postMessage({type:'jy:close'},location.origin);
}
function renderBar(){
  const buttons=[];
  $('header-label').textContent=mini?titleCut(label(),15):demo?'离线示例':busy?'正在生成':sourceName(node?.source?.app)||(embedded?'历史详情':'划词阅读');
  if(!embedded){
    const pin=iconButton(isPinned?'取消固定':'固定在其他窗口上方','pin',()=>{isPinned=!isPinned;sendParent('pin',{value:isPinned});renderBar()});
    pin.setAttribute('aria-pressed',String(isPinned));
    const dock=iconButton(docked?'回到浮窗':'靠右停放','dock',()=>{docked=!docked;document.body.classList.toggle('docked',docked);sendParent('dock',{value:docked});renderBar()},'extra');
    dock.setAttribute('aria-pressed',String(docked));
    buttons.push(pin,dock,iconButton('历史记录','history',()=>send('history').catch(e=>showFailure(e))));
  }
  buttons.push(iconButton('设置','settings',openPrefs));
  if(!embedded)buttons.push(iconButton(mini?'展开面板':'收起面板',mini?'plus':'minus',switchMini,'min-btn'));
  buttons.push(iconButton('关闭','close',close,'x-btn'));
  $('tools').replaceChildren(...buttons);
  document.body.classList.toggle('docked',docked);
}
function drag(el,what){
  let start;
  el.addEventListener('pointerdown',e=>{
    if(embedded||docked||e.button!==0)return;
    start=[e.screenX,e.screenY];el.setPointerCapture(e.pointerId);e.preventDefault();sendParent(what+'-start');
  });
  el.addEventListener('pointermove',e=>{if(start)sendParent(what,{x:e.screenX-start[0],y:e.screenY-start[1]})});
  const end=()=>{if(start)sendParent('end');start=null};
  for(const event of ['lostpointercapture','pointerup','pointercancel'])el.addEventListener(event,end);
}
function renderTrail(){
  const trail=$('trail');
  trail.hidden=!PRO||path.length<2;if(trail.hidden)return;
  const items=[];
  if(index>0)items.push(btn('返回','back',()=>go(index-1),'back'));
  for(const [i,x] of path.entries()){
    if(i>0)items.push(el('span','sep','›'));
    const repeated=i>0&&x.note.term===path[i-1].note.term;
    const trailTitle=x.note.other||(repeated?x.note.label:label(x.note));
    const button=btn(titleCut(trailTitle,10),null,()=>go(i),i===index?'current':'');
    button.title=titleCut(label(x.note),100);if(i===index)button.setAttribute('aria-current','page');
    items.push(button);
  }
  trail.replaceChildren(...items);
  for(const b of trail.querySelectorAll('button'))b.disabled=busy;
  const active=trail.querySelector('.current');
  if(active)trail.scrollLeft=Math.max(0,active.offsetLeft+active.offsetWidth-trail.clientWidth+25);
}
function moveTo(i){
  $('toast').hidden=true;
  index=i;node=path[i].note;
  ++epoch;chooser=false;dirtyState=path[i].warning||'';
  resetAlerts();hideSelector();endPreview();
  $('context-box').hidden=$('branch-box').hidden=true;
  $('related').replaceChildren();$('related').hidden=true;
  renderCurrent();
  prompt.value=path[i].draft||'';resizeInput();
  scroll.scrollTop=path[i].top||0;
}
function go(i){
  if(busy||recording||i<0||i>=path.length||i===index)return;
  rememberPos();moveTo(i);
  if(!node.turns.length)offerStart();
}
function appendNode(n){
  if(index>=0)rememberPos();
  path.splice(index+1,path.length,{note:n,top:0,draft:''});
  moveTo(index+1);
}
function offerStart(){
  if(!node.turns.length&&!busy){
    if(node.action==='relate'&&!node.other)showChooser();
    else if(node.action==='direct')directQuestion();
    else recovery(btn('开始'+node.label,'spark',()=>plan(),'btn sm primary'));
  }
}
function renderCurrent(){
  const word=$('term');
  word.textContent=label();word.classList.toggle('long',word.textContent.length>44);
  renderContext();renderBar();renderTrail();renderTurns();renderActions();syncControls();
}
function renderContext(){
  const c=limitedContext(node.context,s.context);
  const controls=$('controls'),box=$('context-box');
  const pass=String((Number(controls.dataset.generation)||0)+1);
  controls.dataset.generation=pass;
  controls.replaceChildren(el('span','badge',node.label));
  if(c.parent&&index===0)controls.append(el('span','small','来自「'+titleCut(c.parent,14)+'」'));
  box.replaceChildren();
  const paragraphs=[['',c.heading],['',c.before],['now',c.paragraph],['',c.after],['',c.manual?'手动补充　'+c.manual:'']];
  if(node.other)paragraphs.push(['now','关联对象　'+node.other]);
  for(const [style,value] of paragraphs)if(value)box.append(el('p',style,value));
  if(!Object.values(c).some(Boolean))box.append(el('p','','仅使用所选内容。'));
  const scope=c.manual?'已补充语境':c.before||c.after?'含相邻段落':c.paragraph?'所在段落':c.parent?'上层概念':'仅选文';
  const toggle=btn(scope,'down',()=>{
    box.hidden=!box.hidden;toggle.setAttribute('aria-expanded',String(!box.hidden))
  },'flat');
  toggle.title='查看或补充语境、预览请求';toggle.setAttribute('aria-expanded',String(!box.hidden));controls.append(toggle);
  if(!demo){
    const add=btn(c.manual?'编辑补充':'补充语境','plus',()=>{
      if(busy||recording)return;
      $('supplement').value=node.context?.manual||'';
      $('context-dialog').showModal();$('supplement').focus();
    },'flat');
    add.id='add-context';(pending||!node.turns.length?controls:box).append(add);
  }
  const pre=btn('请求预览','eye',()=>showMessages(),'flat');pre.title='查看再次请求时发送的内容';if(!demo)(pending||!node.turns.length?controls:box).append(pre);
  if(inferred.has(node)&&!node.turns.length){
    const edit=btn('修正选文',null,()=>{
      if(busy||recording)return;
      $('corrected').value=node.term;$('term-dialog').showModal();$('corrected').focus();
    },'flat');
    edit.id='edit-term';controls.append(edit);
  }
  placeSendSwitch();
  if(PRO&&node.rev){
    const current=node.id;
    children(node.id).then(items=>{
      if(node.id!==current||!items.length||controls.dataset.generation!==pass)return;
      const branch=$('branch-box');branch.replaceChildren();
      for(const child of items){
        const b=btn(titleCut(labelFor(child),30),'next',async()=>{if(busy||recording)return;const item=await readNote(child.id);if(item&&node.id===current&&!busy)appendNode(item)},'flat child');
        b.title=titleCut(labelFor(child),100);
        branch.append(b);
      }
      controls.append(btn('下层 '+items.length,'layers',()=>branch.hidden=!branch.hidden,'flat'));
    }).catch(()=>{});
  }
}
function markStar(){
  const b=$('star');b.hidden=demo;b.setAttribute('aria-pressed',String(node.starred));
  b.classList.toggle('saved',node.starred);b.innerHTML=icon('star',19,node.starred);
  b.title=node.starred?'取消收藏':s.saveHistory?'收藏':'仅保留本次收藏';
  b.setAttribute('aria-label',b.title);b.disabled=!node.turns.length||busy||recording;
}
async function toggleStar(){
  if(busy||!node.turns.length||recording||demo)return;
  recording=true;syncControls();
  const thisNode=node;
  try{
    if(node.rev){
      if(!node.starred&&dirtyState==='新回复未保存'){
        const saved=await saveNote(node,'starAndSave');
        Object.assign(node,saved);dirtyState='';path[index].warning='';
      }else{
        const result=await saveNote(node,'star');thisNode.starred=result.starred;
      }
    }else{
      const result=await saveNote({...thisNode,starred:true},'starAndSave');Object.assign(thisNode,result);
    }
    if(node===thisNode){notify(node.starred?'已加入本机收藏':'已取消收藏');signalUpdate()}
  }catch(e){showFailure(e)}
  finally{recording=false;markStar();syncControls()}
}
function signalUpdate(){if(embedded)parent.postMessage({type:'jy:updated',id:node.id},location.origin)}
function renderTurns(){
  thread.replaceChildren();
  for(const [i,t] of node.turns.entries()){
    const item=el('div','turn');
    if(t.question)item.append(el('p','question',t.question));
    const ans=el('div','markdown answer');format(ans,t.answer);
    item.append(ans);
    if(t.truncated||t.partial)item.append(el('div','flag',t.partial?'生成已中止，保留了部分回答。':'已达到长度限制，可以追问“请继续”。'));
    const foot=el('div','turn-footer');
    const copyBtn=iconButton('复制 Markdown','copy',async()=>notify(await copy(t.answer)?'已复制回答':'复制失败，请选中文字手动复制。'));
    foot.append(copyBtn);
    if(i===node.turns.length-1){
      const retry=iconButton('重新回答这一轮','retry',()=>plan(t.question||'',true));retry.classList.add('regen');foot.append(retry);
    }
    const meta=[t.model,t.usage?.output?'输出 '+t.usage.output+' tokens':''].filter(Boolean).join(' · ');
    if(meta)foot.append(el('span','detail cut',meta));
    item.append(foot);thread.append(item);
  }
}
function renderActions(){
  const menu=$('action-menu'),more=$('more-actions');
  actionbar.replaceChildren();menu.replaceChildren();hideMenu();
  const map=actionMap(s),quick=['example','deeper','relate'];
  const add=(parent,item)=>{
    const b=btn(item.name,item.icon,()=>{
      hideMenu();
      if(item.id===node.action){scroll.scrollTop=0;return}
      newAction(item.id)
    },parent===menu?'flat menu-item':'btn sm');
    b.dataset.action=item.id;b.title=item.hint;
    if(item.id===node.action)b.setAttribute('aria-current','true');
    parent.append(b);
  };
  if(PRO){
    quick.forEach(id=>add(actionbar,map[id]));
    for(const item of Object.values(map))if(!quick.includes(item.id)&&item.id!=='follow'&&item.id!==node.action)add(menu,item);
  }
  actionbar.hidden=!PRO;more.hidden=!menu.childElementCount;
}
function arrangeTools(){hideMenu()}
function hideMenu(){
  $('action-menu').hidden=true;$('more-actions').setAttribute('aria-expanded','false');
}
$('more-actions').onclick=()=>{
  const menu=$('action-menu');menu.hidden=!menu.hidden;
  $('more-actions').setAttribute('aria-expanded',String(!menu.hidden));
};
window.addEventListener('resize',arrangeTools);
$('action-menu').addEventListener('keydown',e=>{if(e.key==='Escape'){e.stopPropagation();hideMenu();$('more-actions').focus()}});
document.addEventListener('pointerdown',e=>{if(!e.target.closest('#action-menu,#more-actions'))hideMenu()});
function syncControls(){
  const submit=$('send');
  const occupied=busy||!!pending||chooser;
  $('reading').classList.toggle('checking',!!pending||chooser);
  $('reading').classList.toggle('streaming-now',busy);
  $('bottom').hidden=!!pending||chooser;

  const asking=node?.action==='direct'&&!node.turns.length;
  if($('add-context'))$('add-context').disabled=busy||recording;
  if($('edit-term'))$('edit-term').disabled=busy||recording;
  placeSendSwitch();
  prompt.disabled=occupied||(!node.turns.length&&!asking);
  prompt.placeholder=busy?'正在生成…':pending?'请先确认上方请求':chooser?'请选择一个关联概念':asking?'针对选文直接提问…':node.turns.length?'继续追问…':'回答后可继续追问';
  submit.innerHTML=icon(busy?'stop':'send',17,busy);
  submit.disabled=busy?!abort:(prompt.disabled||!prompt.value.trim());submit.classList.toggle('stopping',busy);
  submit.setAttribute('aria-label',busy?'停止生成':asking?'发送问题':'发送追问');submit.title=busy?'停止生成':asking?'发送问题 · Enter':'发送追问 · Enter';
  $('save-label').textContent=demo?'练习不入库':busy?'生成中':dirtyState||(!node.rev?(s.saveHistory?'本机历史':'不自动保存'):'已存本机');
  $('model').textContent=demo?'预写回答 · 不联网':s.model+(s.thinking&&baseInfo(s.base).official?' · 思考':'');
  $('model').title=baseInfo(s.base).origin;
  for(const b of document.querySelectorAll('#shortcuts button,#action-menu button,#more-actions,.regen,#trail button'))b.disabled=busy||recording;
  markStar();
}
function resizeInput(){
  prompt.style.height='auto';
  prompt.style.height=Math.min(prompt.scrollHeight,88)+'px';
  if(node)syncControls();
}
function newAction(action,selected){
  if(busy||recording)return;
  const term=selected?.term||node.term;
  const ctx=selected?{...selected.context,parent:titleCut(node.term,180)}:node.context;
  const actionDef=actionMap(s)[action];if(!actionDef)return;
  const next=freshNote({term,context:limitedContext(ctx,s.context),source:s.saveSource?node.source:{},action,parent:node,definition:actionDef});
  if(!selected&&inferred.has(node)&&!node.turns.length)inferred.set(next,inferred.get(node));
  appendNode(next);
  beginAction(action);
}
function directQuestion(){
  status('写下想问的问题，按 Enter 发送。Shift + Enter 可换行。');
  syncControls();prompt.focus({preventScroll:true});
}
function beginAction(action){
  if(action==='relate')showChooser();
  else if(action==='direct')directQuestion();
  else plan();
}
async function showChooser(){
  chooser=true;syncControls();
  const box=$('related');
  box.replaceChildren();box.hidden=false;
  const holder=el('div','pick'),row=el('form','flex'),field=el('input'),run=btn('看关联','link',null,'btn primary'),list=el('div');
  field.type='text';field.maxLength=120;field.placeholder='输入另一个概念';field.setAttribute('aria-label','另一个概念');run.type='submit';
  const choose=word=>{
    if(node.id!==at||busy)return;
    word=trim(word,120);
    if(!word||squash(word).toLowerCase()===squash(node.term).toLowerCase()){notify('请填写另一个不同的概念。');return}
    node.other=word;chooser=false;box.hidden=true;renderCurrent();plan();
  };
  row.onsubmit=e=>{e.preventDefault();choose(field.value)};
  const at=node.id;
  row.append(field,run);
  holder.append(el('p','','选择第二个概念，或自己输入。候选在本机筛选，仅发送选定的内容及当前语境。'),row,list);box.append(holder);
  field.focus({preventScroll:true});
  let history=[];
  try{history=demo?[{term:scenario?'测试用例':'斜率'}]:await recentNotes(250)}catch{}
  if(at!==node.id||!chooser)return;
  const prior=path[index-1]?.note;
  const recent=prior?.turns?.map(t=>t.answer).join(' ').slice(0,2400)||'';
  const results=concepts(node.term,limitedContext(node.context,s.context),history,recent);
  if(!results.length)list.append(el('p','small','暂时没有合适的候选，可以直接输入。'));
  for(const item of results){
    const b=btn('',null,()=>choose(item.label),'pick-row');b.append(el('span','cut',item.label),el('span','',item.from));list.append(b)
  }
}
function endPreview(){
  pending=null;$('preview').hidden=true;$('preview').replaceChildren();placeSendSwitch();
}
function showMessages(){
  if(!node)return;
  if(pending){$('preview').scrollIntoView({block:'nearest'});return}
  const preview=$('preview');
  if(!preview.hidden){preview.hidden=true;return}
  const msgs=requestMessages(node,s,[],node.action==='direct'?node.turns[0]?.question||prompt.value:'');
  preview.replaceChildren(el('div','kicker','首轮消息 · '+baseInfo(s.base).root),el('pre','',msgs.map(m=>m.content).join('\n\n')),btn('收起','up',()=>preview.hidden=true,'btn sm'));
  preview.hidden=false;
}
function cancelPreview(){
  const task=pending;endPreview();
  if(task?.question&&!task.replace){prompt.value=task.question;resizeInput()}
  renderContext();syncControls();offerStart();
}
function askConfirm(task,msgs){
  pending=task;syncControls();
  renderContext();
  const box=$('preview');box.hidden=false;box.replaceChildren();
  const heading=el('div','kicker','即将发给 '+baseInfo(s.base).root+' · '+s.model);
  const desc=el('p','',node.action==='direct'&&!node.turns.length?'将发送下方的选文、手动补充或允许的语境以及你的问题。':task.question?'包含当前选区、允许的语境、最近几轮对话和这次追问。':(node.other?'将使用两个选定的概念和允许的语境。':'仅发送下方的选区、语境和任务提示。'));
  const details=el('details'),summary=el('summary','','逐条查看实际消息，含提示词');
  details.append(summary,el('pre','',msgs.map(m=>'['+m.role+']\n'+m.content).join('\n\n')));
  const line=el('div','flex wrap');line.id='confirm-actions';line.style.marginTop='12px';
  line.append(btn('确认发送','send',()=>{endPreview();plan(task.question,task.replace,false,msgs)},'btn sm primary'),
    btn('取消',null,cancelPreview,'btn sm'));
  const ctx=limitedContext(node.context,s.context);
  const text=[node.term,node.other,ctx.parent,ctx.heading,ctx.before,ctx.paragraph,ctx.after,ctx.manual,task.question].filter(Boolean).join('\n');
  const contents=el('p','',text);contents.style.cssText='max-height:165px;overflow:auto;font-size:13px';
  if(firstOcr(node))desc.textContent='Windows 在本机识别了微信高亮文字，未自动附加聊天语境。请核对选文，有误可点「修正选文」。';
  else if(inferred.has(node)&&!node.turns.length)desc.textContent='已按微信高亮位置定位，请核对选文。语境仅来自同一条消息。';
  box.append(heading,desc,contents,details,line);
  placeSendSwitch();
  scroll.scrollTop=0;
}
async function plan(question='',replace=false,retry=false,confirmed=null){
  if(busy||recording||!node||chooser)return;
  if(retry)renderTurns();
  const task={question,replace};
  const stamp=epoch;
  resetAlerts();endPreview();
  const turns=replace?node.turns.slice(0,-1):node.turns;
  const messages=requestMessages(node,s,turns,question);
  if(!demo&&!s.hasKey&&!baseInfo(s.base).local){
    showFailure(Error('请先设置模型连接。保存后可回到这里继续。'),task);return;
  }
  if(!demo&&needsConfirmation(s.review,firstOcr(node),confirmed,messages)){
    askConfirm(task,messages);return;
  }
  if(question&&!replace){prompt.value='';resizeInput()}
  clearTimeout(toastTimer);$('toast').hidden=true;
  busy=true;abort=new AbortController();
  renderBar();syncControls();hideSelector();
  const selected=node,config=s;
  let appended=null,answerBox,text='',last='',ticker=0;
  const followBottom=()=>scroll.scrollHeight-scroll.scrollTop-scroll.clientHeight<80;
  function paint(){
    ticker=0;
    if(stamp!==epoch||!answerBox?.isConnected||!text||last===text)return;
    const down=followBottom();answerBox.textContent=text;last=text;
    if(down&&question)scroll.scrollTop=scroll.scrollHeight;
  }
  try{
    if(!demo){
      const latest=await settings();
      if(latest.revision!==config.revision||latest.base!==config.base||latest.context!==config.context||latest.review!==config.review||latest.model!==config.model){
        reloadAfter=true;throw Error('模型或语境设置刚刚有变化，请确认后重试。');
      }
    }
    if(abort.signal.aborted)throw new DOMException('已停止','AbortError');
    status('等待模型响应…','loading');
    if(replace)thread.lastElementChild?.setAttribute('hidden','');
    appended=el('div','turn');answerBox=el('div','markdown streaming');
    if(question)appended.append(el('div','question',question));
    appended.append(answerBox);thread.append(appended);
    if(question)scroll.scrollTop=scroll.scrollHeight;else scroll.scrollTop=0;
    const renderChunk=(full,stage)=>{
      if(stamp!==epoch)return;
      if(stage==='thinking'){if(!text)status('正在思考…','loading');return}
      if(!text)status('');
      text=full;if(!ticker)ticker=requestAnimationFrame(paint);
    };
    const result=demo?await simulate(scenario,selected,question,abort.signal,renderChunk):await generate(config,messages,{signal:abort.signal,onChange:renderChunk});
    cancelAnimationFrame(ticker);abort=null;
    const prior=replace?selected.turns.slice(0,-1):selected.turns;
    selected.turns=[...prior,{...result,question,model:demo?'预写示例':config.model,stamp:Date.now()}];
    selected.updated=Date.now();if(!replace)path[index].draft='';
    const live=demo?config:await settings().catch(()=>({...config,saveHistory:false,saveSource:false,context:'none'}));
    if(!config.saveSource||!live.saveSource)selected.source={};
    selected.context=limitedContext(limitedContext(selected.context,config.context),live.context);
    status();renderTurns();
    const top=scroll.scrollTop;
    if(!demo&&((config.saveHistory&&live.saveHistory)||selected.starred)){
      try{
        Object.assign(selected,await saveNote(selected));dirtyState='';path[index].warning='';signalUpdate();
      }catch(e){
        dirtyState='未保存';path[index].warning=dirtyState;
        status('回答还在面板里，但保存失败。'+(e.message||'请检查本机空间。'),'error');
      }
    }else if(selected.rev){dirtyState='新回复未保存';path[index].warning=dirtyState}
    renderContext();
    if(question&&thread.lastElementChild)scroll.scrollTop=Math.min(thread.lastElementChild.offsetTop-scroll.offsetTop,scroll.scrollHeight-scroll.clientHeight);
    else scroll.scrollTop=replace?0:top;
  }catch(e){
    cancelAnimationFrame(ticker);
    if(stamp!==epoch)return;
    appended?.remove();renderTurns();
    if(text){
      const partial=el('div','turn');
      if(question)partial.append(el('div','question',question));
      const out=el('div','markdown answer');format(out,text);
      partial.append(out,el('div','flag','部分回答 · 未写入历史'),iconButton('复制已收到的部分','copy',async()=>notify(await copy(text)?'已复制':'请手动复制')));
      thread.append(partial);
    }
    if(e.name==='AbortError'){
      status('已停止生成。');
      recovery(btn('重试','retry',()=>plan(question,replace,true),'btn sm'));
    }else showFailure(e,task);
    if(question&&!replace&&!prompt.value){prompt.value=question;resizeInput()}
  }finally{
    if(stamp===epoch){
      abort=null;busy=false;
      if(reloadAfter){s=await settings();reloadAfter=false;theme(s);renderActions()}
      syncControls();renderBar();renderTrail();
    }
  }
}
function hideSelector(){$('select-tools').hidden=true}
let selTimer;
function offerNested(){
  hideSelector();
  if(!PRO||busy||!node||chooser||pending)return;
  const sel=window.getSelection();if(!sel?.rangeCount||sel.isCollapsed)return;
  const range=sel.getRangeAt(0);
  const from=range.startContainer.nodeType===1?range.startContainer:range.startContainer.parentElement;
  const ans=from?.closest('.answer');
  if(!ans||!ans.contains(range.endContainer))return;
  const term=nestedText(sel,ans);
  if(!term||term.length>LIMIT)return;
  const where=from.closest('p,li,blockquote,tr,pre,h1,h2,h3,h4,h5')||ans;
  const text=simpleText(where);
  const parentText=titleCut(node.term,180);
  const selection={term,context:{parent:parentText,paragraph:cutNear(text,term,1180),before:s.context==='near'?trim(simpleTextOrEmpty(where.previousElementSibling),350):'',after:s.context==='near'?trim(simpleTextOrEmpty(where.nextElementSibling),350):''}};
  const r=range.getBoundingClientRect();
  const box=$('select-tools');
  box.replaceChildren(btn('继续解释','layers',()=>newAction('explain',selection),'flat'),btn('关联','link',()=>newAction('relate',selection),'flat'));
  box.hidden=false;
  box.style.left=Math.max(6,Math.min(r.left,innerWidth-box.offsetWidth-6))+'px';
  box.style.top=Math.max(6,Math.min((r.top>55?r.top-box.offsetHeight-5:r.bottom+5),innerHeight-box.offsetHeight-6))+'px';
}
const simpleTextOrEmpty=t=>t?simpleText(t):'';
$('select-tools').addEventListener('mousedown',e=>e.preventDefault());
if(PRO){
  document.addEventListener('selectionchange',()=>{clearTimeout(selTimer);selTimer=setTimeout(offerNested,90)});
  scroll.addEventListener('scroll',hideSelector);
}
$('star').onclick=toggleStar;
$('ask').onsubmit=e=>{
  e.preventDefault();if(busy){abort?.abort();return}
  const q=trim(prompt.value,1500);
  if(!q||!node||(!node.turns.length&&node.action!=='direct')||pending||chooser)return;
  plan(q);
};
prompt.addEventListener('input',resizeInput);
prompt.addEventListener('keydown',e=>{
  if(e.key==='Enter'&&!e.shiftKey&&!e.isComposing&&e.keyCode!==229){e.preventDefault();$('ask').requestSubmit()}
});
document.addEventListener('keydown',e=>{
  if($('context-dialog').open||$('term-dialog').open)return;
  if(e.key==='Escape'&&!e.isComposing){
    if(!$('action-menu').hidden)hideMenu();else if(!$('select-tools').hidden)hideSelector();
    else if(busy)abort?.abort();else if(pending){cancelPreview()}else close();
  }
  if(e.altKey&&e.key==='ArrowLeft'&&index>0){e.preventDefault();go(index-1)}
  if(e.altKey&&e.key==='ArrowRight'&&index<path.length-1){e.preventDefault();go(index+1)}
});
actionbar.addEventListener('wheel',e=>{if(actionbar.scrollWidth>actionbar.clientWidth&&e.deltaY){actionbar.scrollLeft+=e.deltaY;e.preventDefault()}},{passive:false});
drag($('grip'),'move');drag($('resize'),'resize');
listen('prefs',async change=>{
  if(!node||demo)return;
  if(busy){reloadAfter=true;return}
  const updated=await settings();
  if(updated.revision<s.revision)return;
  if(change?.reviewOnly){
    s=updated;theme(s);placeSendSwitch();
    return;
  }
  const reset=!!pending;
  s=updated;theme(s);renderActions();
  if(reset){cancelPreview();notify('设置已变化，请重新确认发送。')}
  else if(!node.turns.length&&!chooser&&errorTask){resetAlerts();offerStart()}
  syncControls();renderContext();
});
async function begin(seed,historyId){
  putIcons();s=await settings();if(demo)s={...s,review:false,context:'near',saveHistory:false,custom:[],promptOverrides:{}};theme(s);
  updateBadge(s.update);
  $('init').hidden=true;$('reading').hidden=false;ready=true;
  if(historyId){
    let n=await readNote(historyId);
    if(!n)throw Error('记录已移除。');
    const ancestors=[],seen=new Set();
    while(n&&!seen.has(n.id)){
      seen.add(n.id);ancestors.unshift({note:n});
      if(!PRO||!n.parentId)break;
      n=await readNote(n.parentId);
    }
    path=ancestors;moveTo(path.length-1);
    return;
  }
  const definition=actionMap(s)[seed.action];
  if(!definition)throw Error('这个动作已经更改，请重新划词。');
  const n=freshNote({...seed,context:limitedContext(seed.context,s.context),source:s.saveSource?seed.source:{},definition});
  if(seed.inferred)inferred.set(n,seed.ocr?'ocr':'uia');
  appendNode(n);
  beginAction(n.action);
}
function initError(e){
  $('reading').hidden=true;$('init').hidden=false;
  $('init').replaceChildren(el('p','',e.message||'无法打开，请重新划词。'),btn('关闭','close',close,'btn sm'));
}
$('context-form').onsubmit=e=>{
  e.preventDefault();
  const manual=trim($('supplement').value,1200);
  node.context={...node.context,manual};
  $('context-dialog').close();
  const task=pending;endPreview();
  renderContext();
  if(task)refreshPreview(task);else notify(manual?'已补充，将用于下一次请求':'已移除补充语境');
};
$('context-cancel').onclick=()=>$('context-dialog').close();
function refreshPreview(task){
  const prior=task.replace?node.turns.slice(0,-1):node.turns;
  askConfirm(task,requestMessages(node,s,prior,task.question));
}
$('term-cancel').onclick=()=>$('term-dialog').close();
$('term-form').onsubmit=e=>{
  e.preventDefault();
  const updated=trim($('corrected').value,4000);
  if(!updated)return;
  const task=pending;
  node.term=updated;
  $('term-dialog').close();
  renderCurrent();
  if(task)refreshPreview(task);
  else if(chooser)showChooser();
};
listen('records',async change=>{
  if(!node?.rev||demo||recording||busy)return;
  if(change&&change.id!==node.id)return;
  const current=node;
  const saved=await readNote(current.id);
  if(current!==node)return;
  if(!saved){dirtyState='记录已删除';syncControls();return}
  current.starred=saved.starred;markStar();
});
listen('replace',()=>{
  if(!busy&&!recording&&!pending&&!prompt.value.trim()&&!path.some(p=>p.draft||p.warning||!p.note.rev)&&!isPinned)close();
});
async function initialise(){
  const params=new URLSearchParams(location.search);
  if(window.parent!==window){
    if(parent.location.origin!==location.origin)throw Error('请从拾义打开。');
    embedded=true;document.body.classList.add('embedded');
    if(params.has('practice')){
      demo=true;scenario=+(params.get('practice')==='1');
      return begin(offlineSeed(scenario));
    }
    if(params.get('note'))return begin(null,params.get('note'));
    if(params.has('manual')){
      const data=parent.shiyiTakeManual?.(params.get('manual'));
      if(data)return begin(data);
    }
    throw Error('这次选文已过期，请重试。');
  }
  const {seed}=await start();
  if(!seed?.term)throw Error('请重新划词。');
  return begin(seed);
}
window.shiyiPending=()=>{
  if(busy||recording||updatingSendMode)return 'busy';
  if(demo)return '';
  return pending||prompt.value.trim()||dirtyState||thread.querySelector('[title=复制已收到的部分]')||$('related').querySelector('input')?.value.trim()||document.querySelector('dialog[open]')||
    path.some((p,i)=>i!==index&&(p.draft||p.warning||(!p.note.rev&&p.note.turns.length)))||
    (!node?.rev&&node?.turns?.length)?'draft':'';
};
initialise().catch(initError);
window.addEventListener('pagehide',()=>abort?.abort());

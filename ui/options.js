import {mountWorkspace} from './workspace.js';
import {PRO,actions,actionMap,BASE,MODEL,baseInfo,validConfig,trim,uid,send} from './shared.js';
import {settings,saveConnection,patchPrefs} from './data.js';
import {icon,putIcons,theme,btn} from './icons.js';
import {generate,listen,start} from './bridge.js';
const $=id=>document.getElementById(id);
let readingDirty=false,privacyDirty=false,saving=false;
let state,provider='deepseek',keySaved=false,alertTimer,promptId='explain',edited=false,formDirty=false,appsDirty=false,desktopDirty=false;
const toPage=key=>{
  if(!['model','reading','windows','privacy','updates',...(PRO?['instructions']:[])].includes(key))key='model';
  for(const n of document.querySelectorAll('[data-page]')){
    if(n.dataset.page===key)n.setAttribute('aria-current','page');else n.removeAttribute('aria-current');
  }
  for(const v of document.querySelectorAll('[data-view]'))v.hidden=v.dataset.view!==key;
  history.replaceState(null,'','#'+key);window.scrollTo(0,0);
};
function notify(message){clearTimeout(alertTimer);$('toast').hidden=false;$('toast').textContent=message;alertTimer=setTimeout(()=>$('toast').hidden=true,3000)}
function info(message='',tone=''){
  const b=$('connection-notice');b.className='note '+tone;b.textContent=message;b.hidden=!message;
}
function confirmDialog(title,desc,yes){
  $('dlg-title').textContent=title;$('dlg-desc').textContent=desc;$('continue').textContent=yes;
  const dlg=$('ask-change');dlg.returnValue='';dlg.showModal();
  $('stay').onclick=()=>dlg.close('no');$('continue').onclick=()=>dlg.close('yes');
  return new Promise(resolve=>dlg.addEventListener('close',()=>resolve(dlg.returnValue==='yes'),{once:true}));
}
function dest(){
  let current;
  const box=$('destination');
  try{
    current=baseInfo(provider==='deepseek'?BASE:$('base').value);
    box.textContent='请求地址　'+current.url;box.classList.remove('bad');
  }catch(e){box.textContent=e.message;box.classList.add('bad')}
  const same=current?.root===state.base&&!!keySaved;
  $('optional').textContent=current?.local?'（可留空）':'';
  $('key').placeholder=same?'已保存 · 留空表示沿用此接口的密钥':current?.local?'本机服务没有密钥可留空':'粘贴专用的 API Key';
  $('key-info').textContent=same?'当前接口已配置。已存的密钥不会自动用于其他地址。':'只会将本次填写的密钥发往下方地址。';
  $('think-row').hidden=!current?.official;
  $('get-key').hidden=!current?.official;
}
function selectProvider(id,init=false){
  if(!init&&provider===id)return;
  provider=id;
  for(const b of document.querySelectorAll('[data-provider]'))b.setAttribute('aria-pressed',String(b.dataset.provider===id));
  $('custom-field').hidden=$('custom-model').hidden=id==='deepseek';
  $('model').hidden=id!=='deepseek';
  $('base').value=init?state.base:id==='deepseek'?BASE:id==='local'?'http://127.0.0.1:11434/v1':'';
  $('model').value=init&&id==='deepseek'?state.model:MODEL;
  $('custom-model').value=init?state.model:'';
  $('key').value='';$('key').type='password';$('reveal').setAttribute('aria-pressed','false');
  info();dest();
}
function readForm(){
  const api=baseInfo(provider==='deepseek'?BASE:$('base').value);
  const typed=trim($('key').value,2048);
  const key=typed||(api.root===state.base&&keySaved?'set':'');
  const config={base:api.root,model:trim($(provider==='deepseek'?'model':'custom-model').value,120),remember:$('remember').checked,thinking:api.official&&$('thinking').checked};
  if(provider==='local'&&!api.local)throw Error('本机模型限 localhost 和 127.0.0.1，云端请切换到兼容接口。');
  validConfig(config,key);
  return {config,key:typed,api};
}
let connecting=null;
async function applyConnection(test=false){
  if(connecting){
    if(test)connecting.abort();return;
  }
  try{
    const {config,key:typed,api}=readForm();
    if(test&&!await confirmDialog('测试连接？','将向 '+api.url+' 发送「请仅回复 OK。」服务商可能对这次请求计费。','确认测试'))return;
    for(const ctrl of $('connection').querySelectorAll('input,select,button:not(#test)'))ctrl.disabled=true;
    connecting=new AbortController();
    if(test){
      $('test').textContent='取消测试';$('save').disabled=true;info('已发送简短测试请求，正在等待模型…');
      await generate(config,[],{testing:true,signal:connecting.signal,key:typed});
      info('已收到 '+config.model+' 的有效回答，接口可用。'+(formDirty?'如果要沿用，请点保存设置。':''),'success');
    }else{
      state=await saveConnection(config,typed);
      keySaved=state.hasKey;formDirty=false;
      $('key').value='';$('key').type='password';$('reveal').setAttribute('aria-pressed','false');$('forget').hidden=!keySaved;
      dest();
      info('已保存 '+config.model+'。保存设置不会发起模型请求。','success');
    }
  }catch(e){info(e.message||'保存失败，请检查接口权限。',e.name==='AbortError'?'':'error')}
  finally{connecting=null;$('test').textContent='测试连接';for(const ctrl of $('connection').querySelectorAll('input,select,button'))ctrl.disabled=false}
}
function fillPreferences(){
  for(const id of ['mode','context','size','theme'])$(id).value=state[id];
  for(const id of ['saveSource','review','saveHistory','remember','thinking'])$(id).checked=state[id];
  sizePreview();fillDesktop();fillApps();
}
function sizePreview(){
  const size=parseInt($('size').value);$('size-label').textContent='· '+size+' px';
  theme({size,theme:$('theme').value});
}
async function snapshot(fields,msg){
  try{saving=true;state=await patchPrefs(fields);notify(msg);return true}
  catch(e){notify(e.message||'保存失败');return false}finally{saving=false}
}
async function selectAction(id,force=false){
  if(!PRO)return;
  if(!force&&edited&&!await confirmDialog('放弃未保存的动作？','切换后，这个动作尚未保存的编辑会丢失。','放弃更改'))return;
  promptId=id;edited=false;
  const map=actionMap(state);
  const list=$('action-list');list.replaceChildren();
  for(const action of Object.values(map)){
    const button=btn(action.name,action.icon,()=>selectAction(action.id),'btn sm'+(action.id===id?' on':''));
    button.setAttribute('aria-pressed',String(action.id===id));button.dataset.id=action.id;list.append(button);
  }
  if(state.custom.length<12)list.append(btn('新建','plus',()=>selectAction('new'),'btn sm'+(id==='new'?' on':'')));
  $('action-name').value=map[id]?.name||'';
  $('action-name').disabled=!!actions[id];
  $('instruction').value=map[id]?.prompt||'';
  $('delete-action').hidden=!id.startsWith('own-');$('reset-action').hidden=!actions[id];
  $('chars').textContent=$('instruction').value.length+' / 3000';
  const tokens=$('tokens');tokens.replaceChildren();
  for(const token of ['text','context',...(id==='relate'?['other']:[]),...(['follow','direct'].includes(id)?['question']:[])]){
    const val='{{'+token+'}}';
    tokens.append(btn(val,null,()=>{
      const t=$('instruction');if(t.value.length+val.length>3000)return;
      t.setRangeText(val,t.selectionStart,t.selectionEnd,'end');t.focus();t.dispatchEvent(new Event('input'));
    },'btn sm'));
  }
  if(id==='new')$('action-name').focus();
}
async function saveAction(){
  const name=trim($('action-name').value,12),instr=trim($('instruction').value,3000);
  if(!name||!instr){notify('请填写名称和提示词。');return}
  const existing=actionMap(state);
  if(Object.values(existing).some(x=>x.id!==promptId&&x.name===name)){notify('已有同名动作，请换一个名字。');return}
  let id=promptId;
  if(actions[id]){
    const overrides={...state.promptOverrides};
    if(instr===actions[id].prompt)delete overrides[id];else overrides[id]=instr;
    if(!await snapshot({promptOverrides:overrides},'已保存提示词'))return;
  }else{
    if(id==='new')id='own-'+uid();
    const custom=[...state.custom],i=custom.findIndex(x=>x.id===id);
    const item={id,name,prompt:instr};
    if(i===-1){
      if(custom.length>=12){notify('最多创建 12 个自定义动作。');return}
      custom.push(item);
    }else custom[i]=item;
    if(!await snapshot({custom},'动作已加入划词菜单'))return;
  }
  selectAction(id,true);
}
const browserChecks=()=>[...document.querySelectorAll('.browser-list input')];
const names=text=>[...new Set(text.split(/[\n,，；;、]+/).map(v=>v.trim().toLowerCase()).filter(Boolean))];
function fillDesktop(){
  const parts=(state.hotkey||'Ctrl+Alt+J').split('+');
  $('key-char').replaceChildren(...[...'ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789'].map(c=>new Option(c,c)));
  $('key-char').value=parts.pop();$('modifiers').value=parts.join('+');
  $('key-enabled').checked=!!state.hotkey;
  $('key-picker').hidden=!state.hotkey;
  $('paused').checked=state.paused;$('startup').checked=state.startup;
  $('shortcut').textContent=state.hotkeyError?'快捷键冲突':state.hotkey?state.hotkey.replaceAll('+',' + '):'已关闭';
  $('hotkey-error').hidden=!state.hotkeyError;$('hotkey-error').textContent=state.hotkeyError||'';
}
function fillApps(){
  $('autoEditors').checked=state.autoEditors;$('chatBubbles').checked=state.chatBubbles;
  $('editor-exceptions').hidden=state.autoEditors;
  const known=browserChecks().map(b=>b.value);
  for(const b of browserChecks())b.checked=state.extensionApps.includes(b.value);
  $('extensionApps').value=state.extensionApps.filter(a=>!known.includes(a)).join(', ');
  $('editorApps').value=state.editorApps.join('\n');$('pausedApps').value=state.pausedApps.join('\n');
  const recent=$('recent-editor');recent.hidden=!state.recentApp||['obsidian.exe','notepad.exe'].includes(state.recentApp);
  if(!recent.hidden){recent.textContent='＋ '+state.recentApp;recent.dataset.app=state.recentApp}
}
async function boot(){
  await start();putIcons();
  state=await settings();keySaved=state.hasKey;theme(state);
  $('version').textContent='v'+state.version;
  $('data-path').textContent=state.profile;
  $('get-key').onclick=e=>{e.preventDefault();send('getKey')};
  $('folder').onclick=()=>send('folder');
  $('guide').onclick=()=>send('guide');
  for(const b of document.querySelectorAll('[data-page]'))b.onclick=()=>toPage(b.dataset.page);
  if(!PRO)for(const b of document.querySelectorAll('.pro'))b.hidden=true;
  fillPreferences();
  selectProvider(state.base===BASE&&[MODEL,'deepseek-v4-pro'].includes(state.model)?'deepseek':baseInfo(state.base).local?'local':'custom',true);
  $('forget').hidden=!keySaved;
  if(state.keyUnreadable)info('当前账户无法解密原密钥，请重新填写。','error');
  if(keySaved)info('已配置 '+state.model+'，保存设置不会调用模型。','success');
  $('connection').addEventListener('input',e=>{
    formDirty=true;info();
    if(e.target.id==='base'){if($('key').value){$('key').value='';info('地址发生变化，请重新粘贴这个地址对应的密钥。')}dest()}
  });
  $('connection').onsubmit=e=>{e.preventDefault();applyConnection()};
  for(const b of document.querySelectorAll('[data-provider]'))b.onclick=()=>{selectProvider(b.dataset.provider);formDirty=true};
  $('test').onclick=()=>applyConnection(true);
  $('reveal').onclick=()=>{
    const hide=$('key').type==='text';
    $('key').type=hide?'password':'text';$('reveal').setAttribute('aria-pressed',String(!hide));
    $('reveal').title=hide?'查看密钥':'隐藏密钥';
    if(!$('key').value&&keySaved)notify('已存密钥不会回填，输入新密钥可以替换。');
  };
  $('forget').onclick=async()=>{
    if(!await confirmDialog('移除模型密钥？','会清除拾义独立版保存的密钥。历史记录和其他配置不受影响。','移除密钥'))return;
    try{await send('forget');state=await settings();keySaved=false;formDirty=false;$('remember').checked=false;$('key').value='';$('forget').hidden=true;dest();info('已移除密钥。')}
    catch(e){info(e.message,'error')}
  };
  $('size').oninput=$('theme').onchange=sizePreview;
  document.querySelector('[data-view=reading]').oninput=()=>readingDirty=true;
  document.querySelector('[data-view=privacy]').oninput=()=>privacyDirty=true;
  $('save-reading').onclick=async()=>{if(await snapshot({size:+$('size').value,theme:$('theme').value,mode:$('mode').value,context:$('context').value},'已保存阅读偏好'))readingDirty=false};
  $('save-privacy').onclick=async()=>{if(await snapshot({review:$('review').checked,saveHistory:$('saveHistory').checked,saveSource:$('saveSource').checked},'已保存隐私设置'))privacyDirty=false};
  $('key-enabled').onchange=()=>$('key-picker').hidden=!$('key-enabled').checked;
  $('default-key').onclick=()=>{$('key-char').value='J';$('modifiers').value='Ctrl+Alt';desktopDirty=true};
  $('desktop-card').oninput=()=>desktopDirty=true;
  $('apps-card').oninput=()=>appsDirty=true;
  $('autoEditors').onchange=()=>$('editor-exceptions').hidden=$('autoEditors').checked;
  for(const b of document.querySelectorAll('[data-app]'))b.onclick=()=>{
    $('editorApps').value=names($('editorApps').value+'\n'+b.dataset.app).join('\n');appsDirty=true;
  };
  $('shortcut-desktop').onclick=async()=>{
    try{notify(await send('shortcut')?'桌面已添加「拾义」快捷方式':'桌面已有当前版本的快捷方式')}
    catch(e){notify(e.message)}
  };
  $('save-desktop').onclick=async()=>{
    const hotkey=$('key-enabled').checked?$('modifiers').value+'+'+$('key-char').value:'';
    try{
      state=await patchPrefs({hotkey,paused:$('paused').checked,startup:$('startup').checked});
      desktopDirty=false;fillDesktop();notify('已保存桌面设置');
    }catch(e){$('hotkey-error').textContent=e.message;$('hotkey-error').hidden=false}
  };
  $('save-apps').onclick=async()=>{
    const extensionApps=browserChecks().filter(b=>b.checked).map(b=>b.value).concat(names($('extensionApps').value));
    if(await snapshot({extensionApps,pausedApps:names($('pausedApps').value),editorApps:names($('editorApps').value),autoEditors:$('autoEditors').checked,chatBubbles:$('chatBubbles').checked},'已更新应用规则')){
      appsDirty=false;fillApps();
    }
  };
  $('manage').onclick=$('library').onclick=()=>send('history');
  $('try').onclick=$('exercise').onclick=()=>send('practice');
  $('action-name').oninput=$('instruction').oninput=()=>{edited=true;$('chars').textContent=$('instruction').value.length+' / 3000'};
  $('save-action').onclick=saveAction;
  $('reset-action').onclick=async()=>{
    if(!await confirmDialog('恢复内置提示词？','这个动作当前的提示词会被替换。','恢复默认'))return;
    $('instruction').value=actions[promptId].prompt;saveAction();
  };
  $('delete-action').onclick=async()=>{
    if(!await confirmDialog('删除自定义动作？','从划词菜单移除，已生成的解释仍可查阅。','删除动作'))return;
    if(await snapshot({custom:state.custom.filter(x=>x.id!==promptId)},'已删除动作'))selectAction('explain',true);
  };
  selectAction('explain',true);toPage(location.hash.slice(1));
  listen('section',toPage);
  mountWorkspace('options',()=>connecting||saving?'busy':edited||formDirty||appsDirty||desktopDirty||readingDirty||privacyDirty?'draft':'');
  listen('prefs',async()=>{
    const next=await settings();
    if(!privacyDirty&&state.review!==next.review){state.review=next.review;$('review').checked=state.review}
    if(!appsDirty){state.chatBubbles=next.chatBubbles;state.autoEditors=next.autoEditors;state.pausedApps=next.pausedApps;state.extensionApps=next.extensionApps;state.editorApps=next.editorApps;fillApps()}
    if(!desktopDirty){state.paused=next.paused;state.hotkey=next.hotkey;state.hotkeyError=next.hotkeyError;state.startup=next.startup;fillDesktop()}
  });
  window.addEventListener('pagehide',()=>connecting?.abort());
}
boot().catch(e=>info(e.message||'无法读取配置，请重试。','error'));

import test from 'node:test';
import assert from 'node:assert/strict';
import {settingsFrom,actionMap,baseInfo,validConfig,requestMessages,needsConfirmation,limitedContext,cutNear,initial,excerpt} from '../ui/shared.js';
import {freshNote} from '../ui/data.js';
import {concepts} from '../ui/relation.js';
import {offlineSeed,simulate} from '../ui/sample.js';

const note={term:'协方差',action:'explain',source:{app:'private.exe',title:'secretTitle',url:'https://private.example'},context:{paragraph:'协方差为零并不意味着独立。',before:'之前',after:'之后',parent:'父概念',other:'不应发送'},turns:[]};
test('local OCR requires confirmation even with direct sending enabled',()=>{
  const messages=[{role:'user',content:'示例'}];
  assert.equal(needsConfirmation(false,true,null,messages),true);
  assert.equal(needsConfirmation(false,true,structuredClone(messages),messages),false);
  assert.equal(needsConfirmation(false,true,messages,[{role:'user',content:'改正选文'}]),true);
  assert.equal(needsConfirmation(false,false,null,messages),false);
  assert.equal(needsConfirmation(true,false,null,messages),true);
});
test('desktop defaults and opt-in direct sending',()=>{
  const p=settingsFrom();
  assert.deepEqual([p.context,p.review,p.mode,p.startup,p.remember,p.hotkey],['near',true,'button',false,false,'Ctrl+Alt+J']);
  assert(p.autoEditors && p.chatBubbles);
  assert.deepEqual([p.pausedApps,p.extensionApps,p.editorApps],[[],[],[]]);
  assert.deepEqual(Object.keys(actionMap(p)),['explain','example','deeper','before','translate','relate','direct','follow']);
});
test('only an explicit local host can use HTTP, key belongs to full root',()=>{
  for(const path of ['','/','/chat/completions','/chat/completions/'])assert.equal(baseInfo('https://api.deepseek.com'+path).root,'https://api.deepseek.com');
  assert.notEqual(baseInfo('https://a.test/x').root,baseInfo('https://a.test/y').root);
  assert.equal(baseInfo('http://127.0.0.1:11434/v1').url,'http://127.0.0.1:11434/v1/chat/completions');
  for(const url of ['http://localhost.test','http://api.test','file:///D:/foo','data:,aa','https://u:key@ex.org','https://ex.org?p=1','https://ex.org/#frag'])assert.throws(()=>baseInfo(url));
  assert.throws(()=>validConfig(initial,''));
  assert.throws(()=>validConfig(initial,'key bad'));
  assert.doesNotThrow(()=>validConfig({...initial,base:'http://localhost:8080'},''));
});
test('no app, title, path, link or unrelated history on the wire',()=>{
  for(const mode of ['none','paragraph','near']){
    const messages=requestMessages(note,{...initial,context:mode});
    const data=JSON.parse(messages[1].content.split('\n')[1]);
    assert.equal(data['选中内容'],note.term);
    for(const field of ['private.exe','secretTitle','https://private.example','不应发送'])assert(!JSON.stringify(messages).includes(field));
    assert.equal(Boolean(data.语境),mode!=='none');
    if(mode!=='none'){
      assert.equal(data.语境.paragraph,note.context.paragraph);
      assert.equal(Boolean(data.语境.before),mode==='near');
    }
  }
});
test('explicit manual context works when the OS offers only the selection',()=>{
  assert.deepEqual(limitedContext({...note.context,manual:'  这里是自填语境 '},'none'),{manual:'这里是自填语境'});
  assert.equal(limitedContext({manual:'呀'.repeat(1400)},'none').manual.length,1200);
  assert.equal(Object.keys(limitedContext({},'near')).length,0);
});
test('direct question, retries and follow-ups carry only their own turn history',()=>{
  const prefs=settingsFrom({promptOverrides:{direct:'题目 {{question}}',follow:'请继续 {{question}}'}});
  const direct={...note,action:'direct'};
  const msg=requestMessages(direct,prefs,[],'为什么？');
  assert.equal(msg.length,2);assert.match(msg[1].content,/题目 "为什么？"/);
  const turns=Array.from({length:15},(_,i)=>({question:'提问'+i,answer:'回答'+i+'数'.repeat(2020)}));
  const follow=requestMessages(direct,prefs,turns,'再举例');
  assert.match(follow.at(-1).content,/请继续 "再举例"/);assert.equal(follow.at(-2).role,'assistant');
  assert(follow.at(-2).content.startsWith('回答14'));assert(!JSON.stringify(follow).includes('提问6'));
  assert(follow.length<=15);assert(follow.reduce((n,m)=>n+m.content.length,0)<9400);
  for(let i=2;i<follow.length;i++)assert.notEqual(follow[i-1].role,follow[i].role);
});
test('custom actions respect context preferences and survive being removed from the menu',()=>{
  const custom={id:'own-derive',name:'从零推导',prompt:'起点 {{text}}，本段 {{context}}'};
  const s=settingsFrom({custom:[custom]});
  const n=freshNote({...note,action:custom.id,definition:custom});
  for(const p of [s,settingsFrom()])assert.match(requestMessages(n,{...p,context:'none'})[1].content,/起点 "协方差"，本段 ""/);
  const full=requestMessages(n,{...s,context:'paragraph'})[1].content;
  assert(full.includes('协方差为零'));assert(!full.includes('之前'));
  assert.equal(actionMap(settingsFrom({custom:[{...custom,id:'follow'}]})).follow.name,'追问');
});
test('related choices stop at 250, selected pair is the only one used',()=>{
  const recent=[{term:'协方差',other:'相关系数'},...Array.from({length:249},(_,i)=>({term:'旧记录'+i})),{term:'协方差',other:'超出范围'}];
  const items=concepts(note.term,note.context,recent);
  assert.equal(items[0].label,'相关系数');assert(!items.some(item=>item.label==='超出范围'));
  assert(items.length<=8);
  const msg=JSON.stringify(requestMessages({...note,other:'相关系数',action:'relate'},initial));
  assert(msg.includes('概念 B'));assert(!msg.includes('旧记录'));
  for(const expected of ['相关系数','方差'])assert(concepts('协方差',{},[]).some(i=>i.label===expected));
});
test('branch identity and readable snippets',()=>{
  const first=freshNote(note);const sub=freshNote({...note,parent:first});const leaf=freshNote({...note,parent:sub});
  assert.notEqual(first.id,sub.id);assert.equal(leaf.rootId,first.id);assert.equal(leaf.parentId,sub.id);
  assert.equal(excerpt('**例子** $$x=y$$ 完成'),'例子 完成');
  const text='甲'.repeat(500)+'锚点'+'乙'.repeat(500);assert(cutNear(text,'锚点',40).includes('锚点'));
});
test('practice always works without a connection and supports cancellation',async()=>{
  const a=await simulate(0,offlineSeed(0),'',new AbortController().signal,()=>{});
  const b=await simulate(1,offlineSeed(1),'',new AbortController().signal,()=>{});
  assert.match(a.answer,/斜率/);assert.match(b.answer,/测试用例/);
  const ctl=new AbortController();ctl.abort();
  await assert.rejects(simulate(0,offlineSeed(0),'',ctl.signal,()=>{}),e=>e.name==='AbortError');
});

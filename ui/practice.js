import {mountWorkspace} from './workspace.js';
import {listen,start} from './bridge.js';
import {send,PRO} from './shared.js';
import {theme,putIcons} from './icons.js';
import {settings} from './data.js';
const $=id=>document.getElementById(id),frame=document.querySelector('iframe');
let current=0;
putIcons();start();settings().then(theme);
listen('prefs',()=>settings().then(theme));
$('guide').onclick=()=>send('guide');
$('advanced').hidden=!PRO;
$('prefs').onclick=()=>send('options');
function show(){
  frame.src='panel.html?practice='+current;frame.hidden=false;
  if(innerWidth<=790)$('stage').scrollIntoView({behavior:'smooth',block:'center'});
}
function set(i){
  current=i;
  $('stat').setAttribute('aria-pressed',String(!i));$('dev').setAttribute('aria-pressed',String(!!i));
  $('chapter').textContent=i?'版本发布 · 功能验收':'统计学 · 线性模型';
  $('title').textContent=i?'修改日程排序后，还要测什么？':'复习时间和分数有什么关系？';
  $('before').textContent=i?'新版日程支持在两项任务之间插入新任务。发布前需要进行':'我们用每周复习时间预测测验成绩。线性';
  $('after').textContent=i?'测试，确认已有的重复任务安排和跨天提醒没有受到影响。':'结果显示，每多复习一小时，模型预测的平均成绩高 4 分。';
  if(!frame.hidden)show();
}
$('dev').onclick=()=>set(1);$('stat').onclick=()=>set(0);
$('term').onclick=$('do').onclick=show;
$('excerpt').addEventListener('mouseup',e=>{
  if(e.target!==$('term')&&getSelection().toString().trim()==='回归')show();
});
window.addEventListener('message',e=>{
  if(e.source===frame.contentWindow&&e.origin===location.origin&&e.data?.type==='jy:close'){frame.hidden=true;frame.src='about:blank'}
});
set(0);show();
mountWorkspace('practice');

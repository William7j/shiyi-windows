// Only same-origin, packaged pages share this channel. The host does not expose
// generic file, registry, network or script access.
function connect(){
  const webview=window.chrome?.webview;
  if(!webview)return null;
  const calls=new Map();
  const send=value=>webview.postMessage(value);
  webview.addEventListener('message',event=>{
    const m=event.data;
    if(m.kind==='event'){
      for(const target of [window,...document.querySelectorAll('iframe')].map(v=>v.contentWindow||v)){
        try{
          if(target.location.origin===location.origin)target.dispatchEvent(new target.CustomEvent('shiyi:'+m.type,{detail:m.value}));
        }catch{}
      }
      return;
    }
    const call=calls.get(m.id);
    if(!call)return;
    if(m.kind==='progress'){call.progress?.(m.text,m.stage);return}
    calls.delete(m.id);call.dispose();
    if(m.ok)call.resolve(m.value);
    else call.reject(m.stopped?new DOMException('已停止生成。','AbortError'):Error(m.error||'操作未完成。'));
  });
  function invoke(type,data={},progress,signal){
    const id=crypto.randomUUID();
    return new Promise((resolve,reject)=>{
      if(signal?.aborted){reject(new DOMException('已停止生成。','AbortError'));return}
      const stop=()=>send({type:'cancel',id});
      signal?.addEventListener('abort',stop,{once:true});
      const dispose=()=>signal?.removeEventListener('abort',stop);
      calls.set(id,{resolve,reject,dispose,progress});
      try{send({id,type,data})}catch(e){calls.delete(id);dispose();reject(e)}
    });
  }
  window.addEventListener('pagehide',()=>{
    for(const [id,call] of calls){send({type:'cancel',id});call.dispose()}
    calls.clear();
  });
  return {invoke,post:send};
}
const host=typeof window==='undefined'?null:window.top===window?(window.shiyiHost??=connect()):window.parent.shiyiHost;
export function send(type,data={},progress,signal){
  if(!host)return Promise.reject(Error('请从拾义桌面版打开。'));
  return host.invoke(type,data,progress,signal);
}
export function post(type,data={}){host?.post({type,data})}
export const listen=(type,fn)=>window.addEventListener('shiyi:'+type,e=>fn(e.detail));
let ready;
export const start=()=>ready??=send('ready');
export const closeWindow=()=>post('close');
export function generate(config,messages,{onChange,signal,testing=false,key=''}={}){
  const {base,model,thinking,review,context,revision}=config;
  return send(testing?'testConnection':'generate',{config:{base,model,thinking,review,context,revision},messages,...(testing?{key}:{})},onChange,signal);
}

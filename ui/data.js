import {settingsFrom,uid} from './shared.js';
import {send} from './bridge.js';
export const settings=async()=>settingsFrom(await send('settings'));
export const saveConnection=async(config,key)=>settingsFrom(await send('connection',{config,key}));
export const patchPrefs=async changes=>settingsFrom(await send('patch',{changes}));
export const saveNote=(note,operation='write')=>send('save',{note,operation});
export const readNote=id=>send('note',{id});
export const children=id=>send('children',{id});
export const recentNotes=(limit=250)=>send('recent',{limit});
export const removeNote=id=>send('delete',{id});
export const removeAll=keepStars=>send('clear',{keepStars});
export function freshNote({term,context={},source={},action,other='',parent,definition}){
  const id=uid();
  return {id,parentId:parent?.id||'',rootId:parent?.rootId||id,term,other,action,label:definition?.name||'解释',instruction:definition?.prompt||'',
    context,source,created:Date.now(),updated:Date.now(),rev:0,turns:[],starred:false};
}

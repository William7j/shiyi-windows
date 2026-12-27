"""An empty, temporary Obsidian profile. No existing vault or settings are opened."""
from win import *
import uuid
@contextlib.contextmanager
def vault(reading=True):
    root=Path(tempfile.mkdtemp(prefix='ShiyiQA-Vault-'))
    path=root/MARK
    config=path/'.obsidian'
    profile=root/'Roaming'/'obsidian'
    for f in (config,profile,root/'Local'):f.mkdir(exist_ok=True,parents=True)
    note=MARK+'.md'
    (path/note).write_text('\n\n'.join([P1,P2,P3]),encoding='utf8')
    def save(f,o): f.write_text(json.dumps(o,ensure_ascii=False),encoding='utf8')
    save(profile/'obsidian.json',{'vaults':{uuid.uuid4().hex[:16]:{'path':str(path),'ts':int(time.time()*1000),'open':True}},'updateDisabled':True,'insider':False})
    save(config/'app.json',{'showInlineTitle':False,'readableLineLength':False,'baseFontSize':24,'defaultViewMode':'preview' if reading else 'source'})
    save(config/'core-plugins.json',[])
    leaf={'id':'6970c422a130a281','type':'leaf','state':{'type':'markdown','state':{'file':note,'mode':'preview' if reading else 'source','source':False},'title':MARK}}
    save(config/'workspace.json',{'main':{'id':'20d167608b830bbd','type':'split','children':[{'id':'1c78b7262e463dba','type':'tabs','children':[leaf]}],'direction':'vertical'},'active':leaf['id'],'lastOpenFiles':[note]})
    env={**os.environ,'APPDATA':str(root/'Roaming'),'LOCALAPPDATA':str(root/'Local')}
    candidates=[Path(os.environ['LOCALAPPDATA'])/'Programs/Obsidian/Obsidian.exe',Path(os.environ['ProgramFiles'])/'Obsidian/Obsidian.exe']
    exe=os.environ.get('SHIYI_OBSIDIAN') or next((p for p in candidates if p.is_file()),'Obsidian.exe')
    p=subprocess.Popen([str(exe),'--user-data-dir='+str(profile),'--disable-background-networking','--disable-sync','--disable-extensions','--disable-component-update','--proxy-server=127.0.0.1:1'],env=env,stdout=subprocess.DEVNULL,stderr=subprocess.DEVNULL)
    try:
        h=find(MARK,process=p.pid,timeout=14)
        focus(h);time.sleep(.6)
        yield h
    finally:
        for h in windows(process=p.pid): close(h)
        try:p.wait(timeout=6)
        except subprocess.TimeoutExpired:
            if p.poll() is None:p.terminate()
        import shutil
        if root.parent.resolve()==Path(tempfile.gettempdir()).resolve() and root.name.startswith('ShiyiQA-Vault-'):
            shutil.rmtree(root,ignore_errors=True)
if __name__=='__main__':
    for reading in [True,False]:
        with vault(reading) as h:
            print(h,rect(h),title(h))
            snap(h,'obs-'+str(reading))

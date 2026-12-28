"""QA driver for a private instance of the actual Windows EXE and its WebView2s."""
from win import *
from playwright.sync_api import sync_playwright
import socket,urllib.request,shutil

def freeport():
    with socket.socket() as s:
        s.bind(('127.0.0.1',0));return s.getsockname()[1]

class App:
    def __init__(self,profile=None,exe=None):
        self.profile=Path(profile) if profile else Path(tempfile.mkdtemp(prefix="ShiyiQA-data-"))
        self.exe=Path(exe or os.environ.get('SHIYI_QA_EXE') or Path(tempfile.gettempdir())/'Shiyi-UIA-QA/app/拾义.exe')
        self.owned=profile is None
        self.p=None;self.pw=None;self.b=None;self.errors=[];self.pages=set()
    def launch(self,*args):
        self.port=freeport()
        env={**os.environ,'SHIYI_PROFILE':str(self.profile),'WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS':f'--remote-debugging-port={self.port} --remote-debugging-address=127.0.0.1'}
        self.p=subprocess.Popen([str(self.exe),*args],cwd=self.exe.parent,env=env)
        self.pw=sync_playwright().start()
        def ready():
            self.check()
            try:
                with urllib.request.urlopen(f'http://127.0.0.1:{self.port}/json/list',timeout=.4) as r:
                    return any('shiyi.local' in t['url'] for t in json.load(r))
            except OSError:return False
        wait(ready,14,'WebView2')
        self.b=self.pw.chromium.connect_over_cdp(f'http://127.0.0.1:{self.port}',timeout=8500)
        return self
    def check(self):
        if self.p.poll()!=None:raise RuntimeError('Exited: '+str(self.p.returncode))
        dialogs=windows(process=self.p.pid,cls='#32770')
        if dialogs:
            h=dialogs[0]
            if u.GetForegroundWindow()==h:snap(h,"alert")
            raise RuntimeError('Unexpected dialog '+title(h))
    def page(self,name,seconds=10,new=None):
        def findpage():
            self.check()
            for ctx in self.b.contexts:
                for p in ctx.pages:
                    if p not in self.pages:
                        p.set_default_timeout(4500)
                        p.on('pageerror',lambda e:self.errors.append('page '+str(e)))
                        p.on('console',lambda m:self.errors.append(str(m.location)+": "+m.text) if m.type=='error' and 'favicon' not in m.text else None)
                        self.pages.add(p)
                    if p.is_closed() or not p.url.startswith('https://shiyi.local/'+name+'.html') or p==new:continue
                    if name=='panel':return p
                    label={'options':'设置','library':'阅读记录','guide':'新手教程','practice':'离线练习'}[name]
                    hosts=[h for h in windows(process=self.p.pid) if title(h) in ['拾义 · '+t for t in ('设置','阅读记录','新手教程','离线练习')]]
                    if len(hosts)==1 and title(hosts[0])=='拾义 · '+label and p.locator('.workspace-tab[aria-current=page][data-route='+name+']').count():return p
            self.pages={p for p in self.pages if not p.is_closed()}
            if self.b.is_connected() and self.b.contexts:
                try:self.b.contexts[0].cookies('https://shiyi.local/')
                except Exception:pass
            if not self.b.is_connected():
                try:self.b=self.pw.chromium.connect_over_cdp(f'http://127.0.0.1:{self.port}',timeout=900)
                except Exception:pass
            return None
        try:page=wait(findpage,seconds,name)
        except TimeoutError:
            print('windows',[title(h) for h in windows(process=self.p.pid)],'pages',[p.url for p in self.pages],self.errors)
            raise
        page.wait_for_load_state('domcontentloaded')
        page.wait_for_timeout(160)
        return page
    def handle(self,label):
        return find('拾义 · '+label,process=self.p.pid)
    def shot(self,page,name):
        page.wait_for_timeout(100)
        page.screenshot(path=QA/(name+'.png'),timeout=6000)
    def stop(self):
        if self.pw:
            try:self.pw.stop()
            except Exception:pass
            self.pw=None
        if self.p and self.p.poll() is None:
            for h in windows(process=self.p.pid):close(h)
            time.sleep(.25)
            self.p.terminate()
            self.p.wait(timeout=5)
        self.pages.clear()
        if self.owned:
            if self.profile.parent.resolve()==Path(tempfile.gettempdir()).resolve() and self.profile.name.startswith('ShiyiQA-data-'):
                for i in range(6):
                    time.sleep(.16)
                    shutil.rmtree(self.profile,ignore_errors=True)
                    if not self.profile.exists():break
    def __enter__(self):return self
    def __exit__(self,*args):
        if self.errors:print('Console',self.errors[-7:])
        self.stop()

if __name__=='__main__':
    with App() as app:
        app.launch('--practice')
        p=app.page('practice')
        print('ready',p.title(),p.url,app.p.pid)
        p.wait_for_timeout(900);app.shot(p,'practice')
        print('frames',[(f.url,f.locator('body').inner_text()[:180]) for f in p.frames])
        p.locator('#prefs').click()
        o=app.page('options');app.shot(o,'options')
        print('version',o.locator('#version').inner_text())
        o.locator('[data-page=windows]').click();app.shot(o,'windows')
        o.locator('#library').click()
        l=app.page('library');app.shot(l,'library')
        print(l.locator('body').inner_text()[:240])
        l.locator('#paste').click();l.locator('#input-term').fill('统计量');l.locator('#submit-manual').click()
        l.wait_for_timeout(400);app.shot(l,'manual')
        print('detail',l.frames[-1].locator('body').inner_text()[:220])

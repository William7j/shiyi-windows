"""End-to-end update rehearsals. Only test builds signed with the isolated QA key."""
from tray import *
import winreg,hashlib,shutil
from types import SimpleNamespace
from http.server import BaseHTTPRequestHandler,ThreadingHTTPServer
from threading import Thread
from ctypes import wintypes as wt

regpath=r'Software\Microsoft\Windows\CurrentVersion\Uninstall\Shiyi.Desktop.QA'
def reg(name):
    try:
        with winreg.OpenKey(winreg.HKEY_CURRENT_USER,regpath,0,winreg.KEY_READ|winreg.KEY_WOW64_64KEY) as k:
            return winreg.QueryValueEx(k,name)[0]
    except FileNotFoundError:return None
def program(n):
    lib=c.WinDLL('kernel32')
    lib.OpenProcess.restype=wt.HANDLE
    h=lib.OpenProcess(0x1000,False,n)
    path=c.create_unicode_buffer(4096)
    try:
        assert lib.QueryFullProcessImageNameW(wt.HANDLE(h),0,path,c.byref(wt.DWORD(len(path))))
        return Path(path.value)
    finally:lib.CloseHandle(wt.HANDLE(h))
def root_process(exe):
    for h in windows('拾义 · '):
        if program(pid(h))==exe:return pid(h)
def check_version(exe,version):
    assert exe.read_bytes()==next((release[version]).glob('拾义独立版-*-win-x64/拾义.exe')).read_bytes()
    if exe.parent==installation:assert reg('DisplayVersion')==version
def call(page,name):
    return page.evaluate("(name)=>shiyiHost.invoke('updates',{action:name})",name)
def until(o,state):
    wait(lambda:prefs(o)['update']['state']==state,12,state)
def request(o):
    o.locator('#check-update').click()
def click_update(exe,profile,force_fail=False):
    tag='installed' if exe.parent==installation else 'portable'
    first=hashlib.sha256(exe.read_bytes()).digest()
    with App(profile,exe) as a:
        a.launch('--settings')
        o=frontend(a)
        goto(o,'updates')
        expect(o.locator('#app-version')).to_contain_text('安装版' if tag=='installed' else '便携版')
        o.locator('#auto-update').uncheck()
        assert not prefs(o)['update']['automatic']
        for mode,expected in [('same','latest'),('older','latest'),('bad','error'),('offline','error'),('preview','error')]:
            feed.mode=mode;request(o);until(o,expected)
        feed.mode='good';request(o);until(o,'available')
        assert not any(p.endswith(('.exe','.zip')) for p in feed.calls)
        a.shot(o,'new-version-'+tag)
        assert all('127.0.0.1' not in url and 'key' not in url for url in feed.calls)
        assert not a.errors
        feed.mode='corrupt';o.locator('#download-update').click();until(o,'error')
        assert hashlib.sha256(exe.read_bytes()).digest()==first
        feed.mode='slow';o.locator('#download-update').click();until(o,'downloading')
        o.locator('#cancel-update').click();until(o,'available')
        feed.mode='good';o.locator('#download-update').click();until(o,'ready')
        assert not any(p.endswith('.zip' if tag=='installed' else '.exe') for p in feed.calls)
        o.locator('#later-update').click();lib=a.page('library')
        command(a,'退出拾义');assert a.p.wait(timeout=8)==0
        check_version(exe,'1.2.0')
    print('PASS',tag,'no early download, signature + digest checks, cancel, later, ordinary exit',flush=True)
    with App(profile,exe) as a:
        a.launch('--settings')
        o=frontend(a);goto(o,'updates');until(o,'ready')
        assert not prefs(o)['update']['automatic']
        a.shot(o,'ready-'+tag)
        o.locator('#library').click();lib=a.page('library')
        lib.locator('#paste').click();lib.locator('#input-term').fill('这份草稿不要丢')
        lib.evaluate("shiyiHost.invoke('openUpdate')")
        assert a.page('options')==o
        o.locator('#restart-update').click()
        dialog=find('拾义',process=a.p.pid,cls='#32770')
        focus(dialog);key(dialog,13)
        assert a.page('library')==lib
        assert lib.locator('#input-term').input_value()=='这份草稿不要丢'
        lib.locator('#cancel-manual').click()
        lib.evaluate("shiyiHost.invoke('openUpdate')")
        assert a.page('options')==o
        print('PASS hidden pending draft blocks default restart',flush=True)
        o.locator('#restart-update').click()
        assert a.p.wait(timeout=10)==0
        newpid=wait(lambda:root_process(exe),50,'relaunched dedicated child')
        wait(lambda:not list(profile.rglob('pending.txt')),30,'health handshake')
        time.sleep(.8)
        assert root_process(exe)==newpid
        command(SimpleNamespace(p=SimpleNamespace(pid=newpid)),'退出拾义')
        wait(lambda:not root_process(exe),5,'exit')
        time.sleep(.8)
        check_version(exe,'1.2.0' if force_fail else '1.2.1')
    print('PASS',tag,'after restart',('restored 1.2.0' if force_fail else '1.2.1'),flush=True)

class Handler(BaseHTTPRequestHandler):
    def log_message(self,*args):pass
    def do_GET(self):
        feed.calls.append(self.path)
        assert not self.headers.get('Authorization') and not self.headers.get('Cookie')
        name=self.path.rsplit('/',1)[-1]
        if feed.mode=='offline':self.send_error(503);return
        if feed.mode=='limited':self.send_error(429);return
        if name=='latest':
            v={'same':'1.2.0','older':'1.1.0'}.get(feed.mode,'1.2.1')
            data=json.dumps({'tag_name':'v'+v,'draft':False,'prerelease':feed.mode=='preview'}).encode()
        else:
            assert name in ('shiyi-update.json','shiyi-windows-1.2.1-x64.zip','shiyi-windows-1.2.1-x64.exe')
            data=(release['1.2.1']/name).read_bytes()
            if feed.mode=='bad':
                m=json.loads(data);m['signature']=('A' if m['signature'][0]!='A' else 'B')+m['signature'][1:];data=json.dumps(m).encode()
            if feed.mode=='corrupt':data=data[:-5]
        self.send_response(200);self.send_header('Content-Length',str(len(data)));self.end_headers()
        try:
            if feed.mode=='slow':
                for i in range(0,len(data),8192):self.wfile.write(data[i:i+8192]);time.sleep(.045)
            else:self.wfile.write(data)
        except OSError:pass

if __name__=='__main__':
    root=ROOT/'build'/os.environ.get('SHIYI_QA_RELEASES','.')
    release={'1.2.0':root/'qa-v1','1.2.1':root/'qa-v2'}
    assert all((p/'test-build.flag').is_file() for p in release.values())
    installation=Path(os.environ['LOCALAPPDATA'])/'Programs/ShiyiQA'
    assert not installation.exists() and reg('InstallLocation') is None,'QA location already exists'
    assert not windows('拾义 · ')
    if '--rollback' in sys.argv:os.environ['SHIYI_TEST_FAILURE']='launch'
    feed=ThreadingHTTPServer(('127.0.0.1',0),Handler)
    Thread(target=feed.serve_forever,daemon=True).start()
    os.environ['SHIYI_TEST_PORT']=str(feed.server_port)
    base=Path(tempfile.mkdtemp(prefix='Shiyi-Upgrade-'))
    print('fixtures',base,flush=True)
    for setup in [False,True]:
        feed.calls=[]
        if setup:
            source=release['1.2.0']/'shiyi-windows-1.2.0-x64.exe'
            local=base/source.name
            shutil.copyfile(source,local)
            assert hashlib.sha256(source.read_bytes()).digest()==hashlib.sha256(local.read_bytes()).digest()
            subprocess.run([str(local),'/S'],cwd=base,check=True,timeout=85)
            assert Path(reg('InstallLocation'))==installation
            target=installation
        else:
            target=base/'带有 空格的便携程序'
            shutil.copytree(next(release['1.2.0'].glob('拾义独立版-*-win-x64')),target)
        extra=target/'额外用户文档.txt'
        extra.write_bytes(b'demo')
        profile=base/('settings-'+str(setup));profile.mkdir()
        click_update(target/'拾义.exe',profile,'--rollback' in sys.argv)
        assert extra.read_bytes()==b'demo'
        extra.unlink()
        if setup:
            subprocess.run([str(installation/'Uninstall.exe'),'/S'],check=True,timeout=30)
            wait(lambda:not installation.exists() and not reg('DisplayVersion'),16,'uninstall')
            assert (profile/'reading.sqlite3').exists()
            print('PASS uninstall retains data',flush=True)
    feed.shutdown()

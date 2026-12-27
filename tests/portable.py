"""Smoke test without remote debugging, a running dev server, an extension or a real profile."""
from tray import *
import hashlib
def files(directory):
    return {p.relative_to(directory).as_posix():hashlib.sha256(p.read_bytes()).hexdigest() for p in directory.rglob('*') if p.is_file()}
with App() as app:
    before=files(app.exe.parent)
    assert '拾义.exe' in before and 'ui/guide.html' in before
    assert not any(x.endswith(('.py','.cs','.csproj','.sqlite3','.map','manifest.json','preferences.json')) for x in before)
    env={**os.environ,'SHIYI_PROFILE':str(app.profile)}
    for var in ['WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS','WEBVIEW2_USER_DATA_FOLDER','WEBVIEW2_BROWSER_EXECUTABLE_FOLDER']:env.pop(var,None)
    seq=clipno()
    app.p=subprocess.Popen([str(app.exe)],env=env,cwd=app.profile)
    guide=app.handle('新手教程')
    time.sleep(1.6);focus(guide);snap(guide,'portable-welcome')
    assert not (app.profile/'preferences.json').exists()
    x,y,r,b=rect(guide)
    assert u.GetDpiForWindow(guide)==96,'physical QA layout expects the 100% test monitor'
    drag(guide,x+104,b-53)
    practice=app.handle('离线练习')
    time.sleep(1.0);focus(practice);snap(practice,'portable-practice')
    assert json.loads((app.profile/'preferences.json').read_text(encoding='utf8'))['prefs']['welcomed']
    assert not notes(app)
    duplicate=subprocess.run([str(app.exe)],env=env,cwd=app.profile,timeout=6)
    assert duplicate.returncode==0
    lib=app.handle('阅读记录')
    assert len(windows('拾义 · 阅读记录',process=app.p.pid))==1
    assert app.p.poll() is None
    print('PASS normal startup, welcome, offline practice, single desktop process',flush=True)
    assert seq==clipno()
    quit_app(app)
    after=files(app.exe.parent)
    assert before==after,'program folder was modified'
    print('PASS portable,',len(after),'files unchanged, no debugging arguments',flush=True)

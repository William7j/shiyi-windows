"""Click the real notification icon and menu items by accessibility name."""
from session_suite import *
DRIVER=Path(tempfile.gettempdir())/'Shiyi-UIA-QA/tray.exe'
def targets(which,*handles):
    r=subprocess.run([str(DRIVER),which,*map(str,handles)],encoding='utf8',capture_output=True,timeout=10)
    if r.returncode:raise RuntimeError(r.stderr[:300])
    return [json.loads(line) for line in r.stdout.splitlines() if line.startswith('{')]
def mouse(t,right=False):
    x,y=t['x'],t['y']
    assert point_window(x,y)==t['window'],(t,point_window(x,y))
    u.SetCursorPos(x,y);time.sleep(.08)
    u.mouse_event(8 if right else 2,0,0,0,0);time.sleep(.07)
    u.mouse_event(16 if right else 4,0,0,0,0)
    time.sleep(.32)
def menu(app):
    tray=targets('tray')
    icons=[i for i in tray if i['label'].startswith('拾义') and i['automationId'] in ['NotifyItemIcon','SystemTrayIcon']]
    if not icons:
        chevron=next(i for i in tray if '隐藏' in i['label'] or 'hidden' in i['label'] or 'Chevron' in i['automationId'])
        mouse(chevron)
        tray=targets('tray')
        icons=[i for i in tray if i['label'].startswith('拾义') and i['automationId'] in ['NotifyItemIcon','SystemTrayIcon']]
    assert len(icons)==1,icons
    mouse(icons[0],True)
    parents=[h for h in windows(process=app.p.pid) if not title(h).startswith('拾义 · ')]
    assert parents,[(title(h),rect(h),klass(h)) for h in windows(process=app.p.pid)]
    result=targets('menu',*parents)
    assert any(t['label']=='退出拾义' for t in result),result
    return result
def command(app,text):
    options=menu(app)
    item=next(i for i in options if i['label']==text)
    mouse(item)
    time.sleep(.22)
def quit_app(app):
    command(app,'退出拾义')
    assert app.p.wait(timeout=8)==0
    time.sleep(.25)
    assert not windows(process=app.p.pid)
    print('PASS clean tray exit',flush=True)
def run():
    base=Path(tempfile.mkdtemp(prefix='ShiyiQA-restart-'))
    with Model() as service,App(base) as app:
        app.launch('--settings')
        o=frontend(app)
        configure(o,service,SECRET,True)
        goto(o,'reading')
        o.locator('#mode').select_option('icon');o.locator('#context').select_option('paragraph')
        o.locator('#size').fill('19');o.locator('#theme').select_option('dark')
        o.locator('#save-reading').click();saved(o,'size',19)
        o.locator('#library').click();lib=app.page('library')
        p=paste(lib,'重启前的示例');wire(p,service);answered(p)
        p.locator('#star').click();expect(p.locator('#star')).to_have_attribute('aria-pressed','true')
        p.locator('#direct-send').click()
        expect(p.locator('#direct-send')).to_have_attribute('aria-checked','true')
        saved(lib,'review',False)
        assert len(service.calls)==1
        for h in windows(process=app.p.pid):close(h)
        time.sleep(.7)
        assert app.p.poll() is None and not windows(process=app.p.pid)
        print('PASS resident without an open window')
        command(app,'阅读记录')
        lib=app.page('library')
        expect(lib.locator('.record .term')).to_have_text('重启前的示例')
        command(app,'暂停全部划词')
        wait(lambda:prefs(lib)['paused'])
        command(app,'恢复全部划词')
        wait(lambda:not prefs(lib)['paused'])
        command(app,'粘贴文字解释')
        expect(lib.locator('#manual-dialog')).to_be_visible()
        lib.locator('#cancel-manual').click()
        command(app,'检查更新')
        opt=app.page('options')
        expect(opt.locator('#check-update')).to_be_visible()
        expect(opt.locator('#update-feedback')).to_contain_text('隔离测试')
        print('PASS tray opens update view and isolated profile refuses outside network',flush=True)
        command(app,'新手教程')
        g=app.page('guide')
        expect(g.locator('#player')).to_be_visible()
        print('PASS tray history, global pause and resume, manual paste, guide')
        quit_app(app)
        app.stop()
        app.launch('--history')
        lib=app.page('library')
        state=prefs(lib)
        assert state['theme']=='dark' and state['context']=='paragraph' and state['size']==19 and state['mode']=='icon'
        assert state['hasKey'] and SECRET not in str(state)
        assert len(service.calls)==1
        expect(lib.locator('.record .saved')).to_have_count(1)
        lib.locator('.record .open').first.click()
        p=lib.frame_locator('#detail')
        expect(p.locator('#term')).to_have_text('重启前的示例')
        assert state['review'] is False
        expect(p.locator('#direct-send')).to_have_attribute('aria-checked','true')
        p.locator('#direct-send').click()
        saved(lib,'review',True)
        expect(p.locator('#direct-send')).to_have_attribute('aria-checked','false')
        print('PASS direct send persists after a full exit and can be turned off from history')
        p.locator('#prompt').fill('重启后续问');p.locator('#prompt').press('Enter')
        wire(p,service);answered(p,2)
        assert service.calls[-1][1]=='Bearer '+SECRET
        app.shot(lib,'after-restart')
        print('PASS restart, dark theme, settings, favorite, DPAPI key and historical follow-up')
        quit_app(app)
        assert not app.errors,app.errors
    if base.parent.resolve()==Path(tempfile.gettempdir()).resolve() and base.name.startswith('ShiyiQA-restart-'):
        shutil.rmtree(base,ignore_errors=True)
if __name__=='__main__':run()

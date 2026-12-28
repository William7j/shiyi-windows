"""Native interaction regression checks. Drive only the EXE and isolated local test pages."""
from tray import *
from live_selections import bar,toolbar_click,shortcut,no_bar,webselect
from ctypes import wintypes as w
u.RegisterHotKey.argtypes=[w.HWND,c.c_int,c.c_uint,c.c_uint]
u.UnregisterHotKey.argtypes=[w.HWND,c.c_int]
u.GetWindowLongW.argtypes=[w.HWND,c.c_int]
def activate_settings(app):
    h=app.handle('设置');focus(h)
    x,y,*_=rect(h)
    # Bring input focus back to WebView after using a native, nonactivating toolbar.
    drag(h,x+round(22*u.GetDpiForWindow(h)/96),y+round(183*u.GetDpiForWindow(h)/96))
def setmode(o,value):
    goto(o,'reading');o.locator('#mode').select_option(value)
    o.locator('#save-reading').click();saved(o,'mode',value)
def desktop(o,enabled=True,letter='J',refuse=False):
    goto(o,'windows');o.locator('#key-enabled').set_checked(enabled)
    if enabled:o.locator('#key-char').select_option(letter)
    o.locator('#save-desktop').click()
    if not refuse:
        saved(o,'hotkey','Ctrl+Alt+'+letter if enabled else '')
    else:
        expect(o.locator('#hotkey-error')).to_contain_text('占用')
        assert prefs(o).get('hotkey','Ctrl+Alt+J')=='Ctrl+Alt+J'
    o.wait_for_timeout(170)
def toggle_ext(o,value=True,edits=''):
    goto(o,'windows')
    o.locator('input[value="msedge.exe"]').set_checked(value)
    o.locator('#autoEditors').uncheck()
    o.locator('#editorApps').fill(edits)
    o.locator('#save-apps').click()
    saved(o,'extensionApps',['msedge.exe'] if value else [])
    wait(lambda:('msedge.exe' in prefs(o)['editorApps'])==bool(edits))
    o.wait_for_timeout(170)
def hide(app,h):
    key(h,27)
    wait(lambda:not windows('拾义 · 划词工具条',process=app.p.pid),1.4)
def exercise(app,model):
    o=frontend(app);configure(o,model)
    seq=clipno()
    with browser(pw=app.pw) as (p,h):
        webselect(p,h)
        t=bar(app);time.sleep(.65)
        toolbar_click(t,2)
        wait(lambda:rect(t)[3]-rect(t)[1]>240)
        assert u.GetForegroundWindow()==h
        snap(h,'menu')
        x,y,r,b=rect(t)
        # The last row pauses the current app. Edge menu opens downward.
        drag(t,x+73,b-22)
        saved(o,'pausedApps',['msedge.exe'])
        webselect(p,h,which='熵');no_bar(app)
        shortcut(h);no_bar(app)
        activate_settings(app)
        goto(o,'windows')
        expect(o.locator('#pausedApps')).to_have_value('msedge.exe')
        o.locator('#pausedApps').fill('');o.locator('#save-apps').click();saved(o,'pausedApps',[])
        ok('more menu stays inactive and paused apps reject shortcut')
        toggle_ext(o)
        webselect(p,h);no_bar(app)
        shortcut(h);t=bar(app)
        assert u.GetForegroundWindow()==h
        hide(app,h)
        activate_settings(app);toggle_ext(o,False,'msedge.exe')
        webselect(p,h,'#edit','熵');bar(app);hide(app,h)
        p.locator('#password').focus();p.locator('#password').select_text()
        shortcut(h);no_bar(app)
        ok('extension handles automatic gestures, shortcut still works, editor opt-in, password excluded')
        activate_settings(app);toggle_ext(o,False)
        setmode(o,'manual')
        webselect(p,h);no_bar(app)
        shortcut(h);bar(app);hide(app,h)
        activate_settings(app);desktop(o,False)
        focus(h);shortcut(h);no_bar(app)
        activate_settings(app);desktop(o,True)
        held=u.RegisterHotKey(None,1875,0x4003,ord('8'))
        try:desktop(o,True,'8',True)
        finally:
            if held:u.UnregisterHotKey(None,1875)
        focus(h);shortcut(h);bar(app);hide(app,h)
        activate_settings(app);desktop(o,True,'9')
        focus(h);key(h,17,18,ord('9'));bar(app);hide(app,h)
        activate_settings(app);desktop(o,True)
        ok('custom hotkey, manual mode, disable, system conflict and rollback')
        setmode(o,'icon')
        webselect(p,h);t=bar(app);time.sleep(.33)
        assert rect(t)[2]-rect(t)[0]==38
        toolbar_click(t,0)
        assert rect(t)[2]-rect(t)[0]==214 and u.GetForegroundWindow()==h
        p.evaluate("getSelection().removeAllRanges()")
        wait(lambda:not windows('拾义 · 划词工具条',process=app.p.pid),2)
        webselect(p,h);bar(app)
        activate_settings(app)
        wait(lambda:not windows('拾义 · 划词工具条',process=app.p.pid),1.5)
        assert not model.calls
        ok('icon mode expands on click, stale selection and application switch hide toolbar')
        setmode(o,'button')
        webselect(p,h);t=bar(app);time.sleep(.36)
        toolbar_click(t,0)
        reader=app.page('panel')
        assert preview(reader) and not model.calls
        reader.locator('#add-context').click();reader.locator('#supplement').fill('手工补充的原句')
        reader.locator('#context-form button[type=submit]').click()
        assert '手工补充的原句' in preview(reader)
        req=wire(reader,model);answered(reader)
        assert 'msedge' not in str(req) and '手工补充的原句' in str(req) and '信息熵描述' in str(req)
        pane=app.handle('阅读')
        assert u.GetForegroundWindow()==pane
        x,y,r,b=rect(pane)
        drag(pane,x+82,y+25,(x+166,y+62))
        a1=rect(pane);assert abs(a1[0]-x-84)<9 and abs(a1[1]-y-37)<9,(a1,x,y)
        x,y,r,b=a1
        drag(pane,r-8,b-7,(r+61,b+47))
        a2=rect(pane);assert a2[2]-r>42 and a2[3]-b>35,(a1,a2)
        reader.locator('[title="固定在其他窗口上方"]').click()
        wait(lambda:u.GetWindowLongW(pane,-20)&8)
        reader.locator('[title=靠右停放]').click();time.sleep(.26)
        dock=rect(pane)
        assert dock[2]==u.GetSystemMetrics(0) and dock[1]==0,dock
        reader.locator('[title=收起面板]').click();time.sleep(.24)
        m=rect(pane);assert m[3]-m[1]<65,m
        reader.locator('[title=展开面板]').click();time.sleep(.24)
        assert rect(pane)==dock
        reader.locator('[title=回到浮窗]').click();time.sleep(.24)
        assert rect(pane)==a2,(rect(pane),a2)
        reader.locator('[title=取消固定]').click()
        wait(lambda:not u.GetWindowLongW(pane,-20)&8)
        reader.keyboard.press('Escape')
        wait(lambda:u.GetForegroundWindow()==h)
        assert len(model.calls)==1
        ok('supplement, move, resize, pin, dock, minimize and restore, Escape returns focus')
        assert seq==clipno()
        assert not app.errors,app.errors
if __name__=='__main__':
    with Model() as model,App() as app:
        app.launch('--settings')
        exercise(app,model)

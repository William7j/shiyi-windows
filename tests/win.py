"""QA only. Operate on isolated fixtures, never read/seed the system clipboard."""
from pathlib import Path
import ctypes as c
from ctypes import wintypes as w
import os, time, subprocess, json, sys, tempfile, contextlib
ROOT=Path(__file__).resolve().parents[1]
QA=ROOT/'build'/'qa'
QA.mkdir(parents=True,exist_ok=True)
u=c.WinDLL('user32',use_last_error=True)
u.SetProcessDpiAwarenessContext(-4)
u.GetForegroundWindow.restype=w.HWND
u.FindWindowW.restype=w.HWND
u.WindowFromPoint.restype=w.HWND
u.GetAncestor.restype=w.HWND
u.GetAncestor.argtypes=[w.HWND,w.UINT]
u.SendMessageW.argtypes=[w.HWND,w.UINT,w.WPARAM,w.LPARAM]
u.SendMessageW.restype=w.LPARAM
u.GetWindowTextW.argtypes=[w.HWND,w.LPWSTR,c.c_int]
u.GetWindowThreadProcessId.argtypes=[w.HWND,c.POINTER(w.DWORD)]
u.EnumWindows.argtypes=[c.WINFUNCTYPE(w.BOOL,w.HWND,w.LPARAM),w.LPARAM]
u.GetWindowRect.argtypes=[w.HWND,c.POINTER(w.RECT)]
u.GetWindowTextLengthW.argtypes=[w.HWND]
u.GetClassNameW.argtypes=[w.HWND,w.LPWSTR,c.c_int]
u.SetForegroundWindow.argtypes=[w.HWND]
u.ShowWindow.argtypes=[w.HWND,c.c_int]
u.PostMessageW.argtypes=u.SendMessageW.argtypes
u.IsWindowVisible.argtypes=[w.HWND]
u.IsWindow.argtypes=[w.HWND]
u.GetDpiForWindow.argtypes=[w.HWND]
u.GetClipboardSequenceNumber.restype=w.DWORD
def clipno():return u.GetClipboardSequenceNumber()
def title(h):
    buf=c.create_unicode_buffer(u.GetWindowTextLengthW(h)+2)
    u.GetWindowTextW(h,buf,len(buf));return buf.value
def klass(h):
    buf=c.create_unicode_buffer(512)
    u.GetClassNameW(h,buf,len(buf));return buf.value
def pid(h):
    p=w.DWORD();u.GetWindowThreadProcessId(h,c.byref(p));return p.value
def windows(contains=None,process=None,cls=None):
    result=[]
    @u.EnumWindows.argtypes[0]
    def collect(h,_):
        if u.IsWindowVisible(h) and (not process or pid(h)==process) and (not cls or klass(h)==cls) and (not contains or contains in title(h)): result.append(h)
        return True
    u.EnumWindows(collect,0)
    return result
def wait(fn,seconds=6,why='condition'):
    until=time.time()+seconds
    while time.time()<until:
        val=fn()
        if val:return val
        time.sleep(.045)
    raise TimeoutError(why)
def find(*args,timeout=6,**kwargs):
    return wait(lambda:windows(*args,**kwargs),timeout,str(args)+str(kwargs))[0]
def rect(h):
    r=w.RECT();u.GetWindowRect(h,c.byref(r))
    return r.left,r.top,r.right,r.bottom
def focus(h):
    if u.GetForegroundWindow()!=h:
        if u.IsIconic(h):u.ShowWindow(h,9)
        u.SetForegroundWindow(h)
        if u.GetForegroundWindow()!=h:
            # Provide a foreground transition without sending text.
            u.keybd_event(0x12,0,0,0);u.keybd_event(0x12,0,2,0)
            u.SetForegroundWindow(h)
        wait(lambda:u.GetForegroundWindow()==h,2,'focus fixture')
    time.sleep(.09)
def close(h):
    if u.IsWindow(h):u.PostMessageW(h,0x10,0,0)
def key(h,*keys):
    assert u.GetForegroundWindow()==h
    for k in keys:u.keybd_event(k,0,0,0)
    time.sleep(.045)
    for k in reversed(keys):u.keybd_event(k,0,2,0)
    time.sleep(.09)
def point_window(x,y):return u.GetAncestor(u.WindowFromPoint(w.POINT(x,y)),2)
def drag(h,x,y,end=None):
    assert u.GetForegroundWindow()==h or klass(h).startswith('WindowsForms'), 'fixture lost focus'
    assert point_window(x,y)==h, 'another window covers fixture'
    u.SetCursorPos(x,y);time.sleep(.04)
    u.mouse_event(2,0,0,0,0)
    try:
        if end:
            for i in range(1,12):
                u.SetCursorPos(round(x+(end[0]-x)*i/11),round(y+(end[1]-y)*i/11));time.sleep(.013)
        else:time.sleep(.055)
    finally:u.mouse_event(4,0,0,0,0)
    time.sleep(.12)
def probe(h,*pt):
    result=subprocess.run([str(Path(tempfile.gettempdir())/'Shiyi-UIA-QA/probe.exe'),str(h),*map(str,pt)],capture_output=True,timeout=12,encoding='utf-8')
    print(result.stdout.strip(),result.stderr.strip()[:350])
    return result.stdout
def snap(h,name):
    from PIL import ImageGrab
    assert h==u.GetForegroundWindow() or point_window(*(rect(h)[:2][0]+20,rect(h)[:2][1]+20))==h
    ImageGrab.grab(bbox=rect(h),all_screens=True).save(QA/(name+'.png'))

EDGE=Path(os.environ.get('SHIYI_EDGE') or Path(os.environ['ProgramFiles(x86)'])/'Microsoft/Edge/Application/msedge.exe')
chrome_paths=[Path(os.environ[base])/'Google/Chrome/Application/chrome.exe' for base in ('ProgramFiles','ProgramFiles(x86)','LOCALAPPDATA')]
chrome_paths.append(Path(os.environ['LOCALAPPDATA'])/'Google/Chrome/Bin/chrome.exe')
CHROME=Path(os.environ.get('SHIYI_CHROME') or next((p for p in chrome_paths if p.is_file()),'chrome.exe'))
MARK='ShiyiQA2026'
P1='在实验中记录每次观察。'
P2='信息熵描述不确定性。协方差为零并不意味着独立。'
P3='相关系数与标准差也经常一起出现。'
@contextlib.contextmanager
def browser(app='edge',scale=None,extra=(),pw=None):
    from playwright.sync_api import sync_playwright
    file=QA/'article.html'
    file.write_text(f"""<!doctype html><meta charset="utf-8"><title>{MARK} - Article</title>
    <style>body{{font:24px/1.7 'Microsoft YaHei';margin:65px}}p{{margin:14px 0}}input{{font:inherit;width:450px}}[contenteditable]{{border:1px solid #999}}body{{min-height:220vh}}</style>
    <p>{P1}</p><p id="selection">{P2}</p><p id="following">{P3}</p>
    <p contenteditable="true" id="edit">可编辑句子，熵是一个概念。</p>
    <div id="input"><input value="这里也有协方差"></div>
    <div><input id="password" type="password" value="Fake-test-only"></div>
    <div style="margin-top:160px"><p id="wrap" style="width:320px">{P2}{P3}</p></div>""",encoding='utf8')
    args=['--no-first-run','--no-default-browser-check','--disable-background-networking','--disable-sync','--disable-extensions','--window-position=80,70','--window-size=1100,860',*extra]
    if scale:args.append(f'--force-device-scale-factor={scale}')
    with (contextlib.nullcontext(pw) if pw else sync_playwright()) as playwright:
        b=playwright.chromium.launch(executable_path=str(EDGE if app=='edge' else CHROME),headless=False,args=args)
        try:
            page=b.new_page(no_viewport=True)
            page.goto(file.as_uri())
            page.bring_to_front()
            h=find(MARK+' - Article',cls='Chrome_WidgetWin_1',timeout=12)
            focus(h)
            yield page,h
        finally:b.close()
def webpt(page,selector='#selection',which='协方差'):
    return tuple(page.evaluate("""([s,t])=>{
      const n=document.querySelector(s).firstChild, i=n.textContent.indexOf(t);
      if(i<0)throw Error('text not found')
      const r=document.createRange();r.setStart(n,i);r.setEnd(n,i+t.length);
      const all=r.getClientRects(),a=all[0],b=all[all.length-1];
      const x=window.screenX+(outerWidth-innerWidth)/2;
      const y=window.screenY+outerHeight-innerHeight-(outerWidth-innerWidth)/2;
      return [x+a.x+1,y+a.y+a.height/2,x+b.right-1,y+b.y+b.height/2].map(v=>Math.round(v*devicePixelRatio))
    }""",[selector,which]))
def webselect(page,h,selector='#selection',which='协方差'):
    focus(h)
    x,y,a,b=webpt(page,selector,which)
    drag(h,x,y,(a,b))
    assert page.evaluate("getSelection().toString().trim()")==which, (page.evaluate("getSelection().toString()"),which,x,y,a,b)
    return a,b
@contextlib.contextmanager
def notepad():
    f=Path(tempfile.gettempdir())/'Shiyi-UIA-QA'/(MARK+'-Read.txt')
    f.parent.mkdir(exist_ok=True)
    if not f.exists():f.write_text('\n'.join((P1,P2,P3)),encoding='utf-8-sig')
    prior=windows(cls='Notepad')
    p=subprocess.Popen(['notepad.exe',str(f)],cwd=f.parent)
    h=find(f.stem,timeout=10)
    try:
        time.sleep(.72);focus(h)
        assert title(h).startswith(f.stem)
        x,y,*_=rect(h)
        assert klass(u.WindowFromPoint(w.POINT(x+53,y+122))).startswith('RichEdit')
        drag(h,x+53,y+122,(x+65,y+122))
        yield h
    finally:
        if u.IsWindow(h) and f.stem in title(h) and not title(h).startswith('*'):
            if h==u.GetForegroundWindow():key(h,17,87)
            elif h not in prior:close(h)
if __name__=='__main__':
    for app in sys.argv[1:] or ['edge','chrome','notepad']:
        print('\n===',app,'===',flush=True)
        if app=='notepad':
            with notepad() as h:probe(h)
        else:
            with browser(app) as (page,h):
                for s,t in (('#selection','协方差'),('#edit','熵')):
                    a,b=webselect(page,h,s,t)
                    print(s,rect(h),a,b)
                    probe(h,a,b)
                    probe(h)
                page.locator('#password').select_text()
                page.locator('#password').focus()
                probe(h)

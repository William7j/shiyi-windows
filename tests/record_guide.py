"""Capture product walkthroughs from the built EXE, with a disposable profile and a local model.
Run after tools/build.ps1 -Draft. The recordings contain only fixture data."""
import ctypes
# The -4 DPI context is a pointer-sized constant on x64.
ctypes.windll.user32.SetProcessDpiAwarenessContext.argtypes=[ctypes.c_void_p]
ctypes.windll.user32.SetProcessDpiAwarenessContext(-4)
from live_selections import *
from PIL import ImageGrab
from pathlib import Path
import math

OUT=ROOT/'build'/'recording'
OUT.mkdir(exist_ok=True,parents=True)
scenes={}
def place(h,w,hgt):
    focus(h)
    u.SetWindowPos(h,0,190,136,w,hgt,0x04)
    time.sleep(.45)
def shot(name,page,where=None,frame=None,clip=None):
    page.wait_for_timeout(220)
    outfile=OUT/(name+'.png')
    conf={'scale':'css'}
    if clip:conf['clip']=clip
    page.screenshot(path=outfile,**conf)
    meta={'kind':'wide' if name.startswith('history') else 'panel'}
    if where is not None:
        if isinstance(where,tuple):x,y=where
        else:
            a=where.bounding_box()
            assert a,(name,where)
            x,y=a['x']+a['width']/2,a['y']+a['height']/2
        if clip:x-=clip['x'];y-=clip['y']
        meta['point']=[round(x),round(y)]
    if frame:meta['kind']=frame
    scenes[name]=meta
    print(name,meta,flush=True)
def article(app,page,h):
    focus(h)
    page.evaluate("""() => {
        document.body.style='font:24px/1.7 "Microsoft YaHei";margin:65px 132px;min-height:130vh';
        document.body.innerHTML='<div style="width:680px;height:240px;padding:32px;background:white" id="hero"><span style="color:#a24105;font-size:15px;font-weight:bold">统计学笔记　/　变量的关系</span><p style="margin:72px 0 13px" id="selection">协方差为零并不意味着独立。</p><p style="margin:0;color:#705b4e;font-size:18px">两个量也可能遵循一条曲线，比如 Y = X²。</p></div>';
    }""")
    page.wait_for_timeout(1450)
    x,y,a,b=webpt(page)
    left,top=x-114,y-145
    def grab(n,point):
        assert u.GetForegroundWindow()==h
        assert all(point_window(left+i,top+j)==h for i in (0,679) for j in (0,239))
        ImageGrab.grab(bbox=(left,top,left+680,top+240)).save(OUT/(n+'.png'))
        scenes[n]={'kind':'article','point':[point[0]-left,point[1]-top]}
    grab('article',(x,y))
    assert point_window(x,y)==h and point_window(a,b)==h
    u.SetCursorPos(x,y);time.sleep(.1)
    u.mouse_event(2,0,0,0,0)
    try:
        for i in range(1,4):
            px=round(x+(a-x)*i/3)
            u.SetCursorPos(px,y);time.sleep(.12)
            grab('selection'+str(i),(px,y))
    finally:u.mouse_event(4,0,0,0,0)
    assert page.evaluate("getSelection().toString()")=="协方差", "Selection moved"
    t=bar(app);time.sleep(.46)
    tx,ty,tr,tb=rect(t)
    assert left<=tx and top<=ty and tr<=left+680 and tb<=top+240,(tx,ty,left,top)
    assert point_window(tx+round((tr-tx)*.17),ty+round((tb-ty)*.5))==t, "Another toolbar covers the fixture"
    grab('bar',(tx+round((tr-tx)*.17),ty+round((tb-ty)*.5)))
    drag(t,tx+round((tr-tx)*.17),ty+round((tb-ty)*.5))
    reader=app.page('panel')
    place(app.handle('阅读'),520,452)
    reader.wait_for_timeout(300)
    expect(reader.locator('#term')).to_have_text('协方差')
    return reader
def do_send(p,name):
    yes=p.locator('#preview').get_by_text('确认发送',exact=True)
    yes.scroll_into_view_if_needed()
    shot(name+'-preview',p,yes)
    if name=='explain':
        switch=p.locator('#direct-send')
        shot('direct-off',p,switch.locator('.mode-track'))
        switch.click()
        expect(switch).to_have_attribute('aria-checked','true')
        expect(switch).to_be_enabled()
        shot('direct-enabled',p,yes)
    yes.click()
    response(p)
    if name=='explain':
        expect(p.locator('#toast')).to_be_hidden()
        shot('explain-answer',p,switch.locator('.mode-track'))
        switch.click()
        expect(switch).to_have_attribute('aria-checked','false')
        expect(switch).to_be_enabled()
        expect(p.locator('#toast')).to_be_hidden()
        shot('direct-reset',p)
    else:
        shot(name+'-answer',p)
def nested_select(p,term):
    word=p.locator('.answer strong').get_by_text(term,exact=True)
    word=p.locator('.answer strong').filter(has_text=term).first
    word.scroll_into_view_if_needed()
    a=word.bounding_box();assert a
    x,y=a['x'],a['y']+a['height']/2
    p.mouse.move(x+1,y);p.mouse.down();p.mouse.move(x+a['width']-1,y,steps=8)
    p.mouse.up();p.locator('#select-tools').wait_for()
    return round(x+1),round(y)
def main():
    seq=clipno()
    with Model() as service,App() as app:
        app.launch('--settings')
        o=app.page('options')
        configure(o,service,name='演示模型')
        with browser('chrome',scale=1,pw=app.pw) as (p,h):
            r=article(app,p,h)
            do_send(r,'explain')
            relate=r.locator('[data-action=relate]')
            shot('relate-start',r,relate);relate.click()
            candidate=r.locator('.pick-row').first.locator('span').first;candidate.scroll_into_view_if_needed()
            shot('relate-choose',r,candidate);candidate.click()
            do_send(r,'relate')
            pt=nested_select(r,'标准差')
            scenes['relate-answer']['point']=list(pt)
            more=r.locator('#select-tools').get_by_text('继续解释',exact=True)
            shot('nested-select',r,more);more.click()
            do_send(r,'nested')
            path=r.locator('#trail button').filter(has_text='协方差').first
            shot('nested-return',r,path);path.click()
            expect(r.locator('#term')).to_have_text('协方差')
            shot('nested-back',r)
            star=r.locator('#star')
            shot('favorite',r,star);star.click()
            expect(star).to_have_attribute('aria-pressed','true')
            r.wait_for_timeout(2830)
            history=r.locator('[title=历史记录]')
            shot('favorite-added',r,history);history.click()
            lib=app.page('library')
            place(app.handle('阅读记录'),776,475)
            lib.wait_for_timeout(420)
            shot('history-all',lib,lib.locator('#stars'))
            lib.locator('#stars').click()
            expect(lib.locator('.record')).to_have_count(1)
            shot('history-stars',lib,lib.locator('.open').first)
            lib.locator('.open').first.click()
            pane=lib.frame_locator('#detail')
            pane.locator('#prompt').wait_for()
            shot('history-open',lib,pane.locator('#prompt'))
            pane.locator('#prompt').fill('能举一个例子吗？')
            submit=pane.locator('#send')
            shot('history-ask',lib,submit);submit.click()
            confirm=pane.locator('#preview').get_by_text('确认发送',exact=True)
            confirm.scroll_into_view_if_needed()
            shot('history-confirm',lib,confirm);confirm.click()
            expect(pane.locator('.answer')).to_have_count(2)
            lib.wait_for_timeout(400)
            shot('history-result',lib)
            place(app.handle('阅读记录'),860,690)
            # The installed app can own Ctrl+Alt+J. Stay in the QA instance.
            lib.locator('#paste').click()
            lib.locator('#manual-dialog').wait_for()
            box=lib.locator('#manual-dialog').bounding_box()
            shot('paste-blank',lib,lib.locator('#input-term'),'dialog',box)
            lib.locator('#input-term').fill('协方差')
            shot('paste-term',lib,lib.locator('#input-context'),'dialog',box)
            lib.locator('#input-context').fill('协方差为零并不意味着独立。')
            shot('paste-text',lib,lib.locator('#submit-manual'),'dialog',box)
            lib.locator('#submit-manual').click()
            confirm=pane.locator('#preview').get_by_text('确认发送',exact=True)
            confirm.wait_for()
            place(app.handle('阅读记录'),776,475)
            confirm.scroll_into_view_if_needed()
            shot('history-paste',lib,confirm)
            confirm.click();pane.locator('.answer').wait_for()
            assert seq==clipno()
            print('recorded',len(scenes),'model calls',len(service.calls))
            assert len(service.calls)==5
    (OUT/'shots.json').write_text(json.dumps(scenes,ensure_ascii=False,indent=2),encoding='utf-8')
def settings_walkthrough():
    scenes.update(json.loads((OUT/'shots.json').read_text(encoding='utf-8')))
    with App() as app:
        app.launch('--settings')
        o=app.page('options')
        # A separate fictitious, masked value. Save only, no model connection test.
        focus(app.handle('设置'))
        o.locator('[data-provider=deepseek]').click()
        o.locator('#key').fill('')
        o.wait_for_timeout(200)
        def block(n,loc,selector,pad=9):
            rect=o.locator(selector).bounding_box()
            frame=dict(x=rect['x']-pad,y=rect['y']-pad,width=rect['width']+pad*2,height=rect['height']+pad*2)
            shot(n,o,loc,'block',frame)
        block('setup-provider',o.locator('[data-provider=deepseek]'),'#providers',12)
        block('setup-enter',o.locator('#key'),'#connection .field:has(#key)',13)
        o.locator('#key').fill('demo-credential-placeholder')
        block('setup-masked',o.locator('#key'),'#connection .field:has(#key)',13)
        block('setup-pref',o.locator('#remember'),'#connection .switch-item:has(#remember)',11)
        o.locator('#save').scroll_into_view_if_needed()
        block('setup-save',o.locator('#save'),'#connection .bottom',14)
        o.locator('#save').click();o.locator('#connection-notice.success').wait_for()
        block('setup-done',None,'#connection-notice',10)
    (OUT/'shots.json').write_text(json.dumps(scenes,ensure_ascii=False,indent=2),encoding='utf-8')
if __name__=='__main__':
    if '--setup-only' not in sys.argv:main()
    settings_walkthrough()

"""Exercise the shipping mouse and keyboard paths against separate Windows applications."""
from flow import *
from obsidian_fixture import vault
from playwright.sync_api import expect

def no_bar(app):
    time.sleep(.78)
    assert not windows('拾义 · 划词工具条',process=app.p.pid),'unexpected toolbar'
def click_read(app,h,term,source,check_again=False):
    t=bar(app)
    assert u.GetForegroundWindow()==h,'toolbar took foreground focus'
    time.sleep(.82 if check_again else .2)
    assert t==bar(app,1),'stale toolbar'
    if check_again and source!="notepad":snap(h,'live-'+source)
    print('bar',rect(t),'src',rect(h),flush=True)
    toolbar_click(t,0)
    r=app.page('panel')
    expect(r.locator('#term')).to_have_text(term)
    r.locator('#preview').get_by_text('确认发送',exact=True).wait_for()
    captured=r.locator('#preview details pre').text_content()
    scope=r.locator('#controls').inner_text().replace('\n',' ')
    data=json.loads(captured.split('阅读材料（JSON）\n')[-1].split('\n')[0]).get('语境',{})
    out=dict(app=source,term=term,scope=scope,paragraph=bool(data.get('paragraph')),before=data.get('before')==P1,after=data.get('after')==P3)
    assert out['paragraph'],out
    if source in ('edge_edit','chrome_edit'):
        assert not data.get('before') and not data.get('after'),data
    print('OK',out,flush=True)
    r.locator('#preview').get_by_text('取消',exact=True).click()
    r.keyboard.press('Escape')
    r.wait_for_event('close',timeout=3000) if not r.is_closed() else None
    wait(lambda:u.GetForegroundWindow()==h,2,'Esc return')
    return out
def set_context(o,value):
    o.locator('[data-page=reading]').click();o.locator('#context').select_option(value)
    o.locator('#save-reading').click()
    expect(o.locator('#toast')).to_have_text('已保存阅读偏好')
    o.wait_for_timeout(180)
def shortcut(h):key(h,17,18,ord('J'))
def actual(app,o,service,names):
    result=[]
    for name in names:
        seq=clipno()
        print('Testing',name,flush=True)
        if name=='notepad':
            with notepad() as h:
                result.append(click_read(app,h,'熵',name))
                shortcut(h);click_read(app,h,'熵',name+'_hot')
        elif name in ['obsidian_read','obsidian_edit']:
            mode=name=='obsidian_read'
            with vault(mode) as h:
                x,y,*_=rect(h);a,b=x+694,y+(188 if mode else 200)
                drag(h,x+625,b,(a,b))
                result.append(click_read(app,h,'协方差',name,True))
        elif name=='edge_pdf':
            with browser(pw=app.pw) as (page,h):
                page.pdf(path=QA/'ShiyiQA2026.pdf',format='A4',scale=1,print_background=True)
                page.goto((QA/'ShiyiQA2026.pdf').as_uri(),wait_until='commit');page.wait_for_timeout(1400)
                focus(h);x,y,*_=rect(h);a,b=x+519,y+269
                drag(h,x+451,b,(a,b))
                result.append(click_read(app,h,'协方差',name,True))
        else:
            kind='chrome' if name=='chrome' else 'edge'
            scale={'edge125':1.25,'edge150':1.5}.get(name)
            with browser(kind,pw=app.pw,scale=scale) as (page,h):
                term='熵' if name=='chrome' else '协方差'
                webselect(page,h,which=term)
                result.append(click_read(app,h,term,name,True))
                if not scale:
                    webselect(page,h,'#edit','熵')
                    result.append(click_read(app,h,'熵',name+'_edit'))
                    page.locator('#password').focus();page.locator('#password').select_text()
                    shortcut(h);no_bar(app)
                    assert not windows('拾义 · 阅读记录',process=app.p.pid)
                    print('OK password',name,flush=True)
                    webselect(page,h,'#wrap','协方差为零并不意味着独立。')
                    result.append(click_read(app,h,'协方差为零并不意味着独立。',name+'_wrap'))
                    webselect(page,h);bar(app)
                    page.evaluate('window.scrollBy(0,450)')
                    wait(lambda:not windows('拾义 · 划词工具条',process=app.p.pid),2,'stale after scroll')
                    print('OK scroll',name,flush=True)
        assert not service.calls
        assert seq==clipno(),(name,seq,clipno())
    return result

if __name__=='__main__':
    names=sys.argv[1:] or ['edge','chrome','notepad','obsidian_read','obsidian_edit','edge_pdf','edge125','edge150']
    with Model() as service,App() as app:
        app.launch('--settings')
        o=app.page('options')
        configure(o,service)
        rows=actual(app,o,service,names)
        (QA/'live-results.json').write_text(json.dumps(rows,ensure_ascii=False,indent=2),encoding='utf8')
        print('Zero requests, clipboard unchanged, cases',len(rows))

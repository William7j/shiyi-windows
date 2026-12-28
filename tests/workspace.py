"""Exercise the retained real WebViews with a loopback model and a disposable profile."""
from session_suite import *
from tray import command
from live_selections import bar,toolbar_click,webselect

def size(app,label,wid,ht):
    h=app.handle(label)
    u.SetWindowPos(h,0,120,90,wid,ht,4)
    time.sleep(.28)

def nav(app,page,key):
    h=windows('拾义 · ',process=app.p.pid)[0]
    focus(h)
    page.locator('.workspace-tab[data-route='+key+']').click()
    view=app.page(key)
    tops=[h for h in windows(process=app.p.pid) if title(h) in ['拾义 · '+n for n in ['阅读记录','离线练习','新手教程','设置']]]
    assert len(tops)==1
    wait(lambda:tops[0]==u.GetForegroundWindow(),2,"OS foreground")
    state=view.evaluate("shiyiHost.invoke('activeView')")
    assert state['current'] and state['visible'] and state['focus'],state
    return view

def overflow(p,selector='body'):
    loss=p.locator(selector).evaluate('e=>e.scrollWidth-e.clientWidth')
    assert loss<=1,(selector,loss)

def test(app,service):
    app.launch('--settings')
    o=frontend(app);configure(o,service,SECRET,True)
    o.evaluate("""async()=>shiyiHost.invoke('patch',{changes:{custom:Array.from({length:12},(_,i)=>({id:'own-'+i,name:'自定义动作'+i,prompt:'用例子说明'+i}))}})""")
    l=nav(app,o,'library')
    p=paste(l,'协方差')
    msg=preview(p)
    assert not service.calls
    s=nav(app,l,'options');goto(s,'reading')
    s.locator('#size').fill('17');s.locator('#save-reading').click();saved(s,'size',17)
    assert nav(app,s,'library')==l
    assert preview(p)==msg and not service.calls
    service.mode='slow'
    wire(p,service);expect(p.locator('.streaming')).to_contain_text('部分回答')
    s=nav(app,l,'options');goto(s,'updates')
    assert not l.evaluate("shiyiHost.invoke('activeView')")['visible']
    service.wait.set()
    assert nav(app,s,'library')==l
    answered(p)
    assert len(service.calls)==1 and len(notes(app))==1
    print('PASS single native window, focus, preserved send preview, continued streaming while switching',flush=True)
    p.locator('#star').click();expect(p.locator('#star')).to_have_attribute('aria-pressed','true')
    l.locator('#stars').click();l.locator('#find').fill('协方差')
    l.locator('#source').select_option('手动粘贴')
    p.locator('#prompt').fill('如果协方差为零，能说明它们独立吗？')
    p.locator('#more-actions').click()
    expect(p.locator('#action-menu [data-action^="own-"]')).to_have_count(12)
    expect(p.locator('#shortcuts button')).to_have_count(3)
    p.locator('#more-actions').click()
    s=nav(app,l,'options');goto(s,'reading')
    s.locator('#size').fill('21');s.locator('#theme').select_option('dark')
    s.locator('#save-reading').click();saved(s,'size',21)
    nav(app,s,'library')
    assert '独立' in p.locator('#prompt').input_value()
    assert l.locator('#find').input_value()=='协方差' and l.locator('#source').input_value()=='手动粘贴'
    expect(l.locator('#stars')).to_have_attribute('aria-pressed','true')
    assert l.evaluate('window.shiyiPending()')=='draft'
    app.shot(l,'workspace-library-dark')
    l.locator('#paste').click();l.locator('#input-term').fill('新词');l.locator('#submit-manual').click()
    l.locator('#keep-draft').click();l.locator('#cancel-manual').click()
    expect(p.locator('#prompt')).to_have_value('如果协方差为零，能说明它们独立吗？')
    assert len(service.calls)==1
    print('PASS search, favorite, source, max actions, per-page draft and discard guard',flush=True)
    s=nav(app,l,'options')
    size(app,'设置',460,440)
    for section in ['model','reading','privacy','windows','instructions','updates']:
        goto(s,section);overflow(s,'body')
        if section=='updates':app.shot(s,'workspace-narrow-options')
    nav(app,s,'library')
    overflow(l);overflow(p,'#shortcuts')
    app.shot(l,'workspace-narrow-reader')
    size(app,'阅读记录',1030,810)
    s=nav(app,l,'options');goto(s,'reading')
    s.locator('#size').fill('15');s.locator('#theme').select_option('light')
    s.locator('#save-reading').click();saved(s,'size',15)
    nav(app,s,'library');app.shot(l,'workspace-library')
    print('PASS narrow controls, 21px, light and dark, retained context',flush=True)
    with browser('edge',pw=app.pw) as (page,h):
        webselect(page,h,which='协方差')
        t=bar(app);time.sleep(.35);toolbar_click(t,0)
        r=app.page('panel');preview(r);wire(r,service);answered(r)
        app.shot(r,'workspace-reader')
        size(app,'阅读',350,360)
        overflow(r,'#bar');overflow(r,'#shortcuts');overflow(r,'#action-row')
        r.locator('#more-actions').click();r.locator('[data-action="own-11"]').scroll_into_view_if_needed()
        app.shot(r,'workspace-actions')
        r.locator('#more-actions').click()
        r.locator('[title=收起面板]').click()
        time.sleep(.25);overflow(r,'#bar')
        r.locator('[title=展开面板]').click()
        app.shot(r,'workspace-compact')
        assert len(service.calls)==2 and not app.errors
        print('PASS desktop selection, compact floating panel and last item reachable',flush=True)
if __name__=='__main__':
    with Model() as service,App() as app:test(app,service)

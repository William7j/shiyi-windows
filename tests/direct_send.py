"""Check that the two send controls stay synchronized without sending on preference writes."""
from session_suite import *
from flow import bar,toolbar_click

def switch(frame,on):
    control=frame.locator('#direct-send')
    expect(control).to_have_attribute('role','switch')
    expect(control).to_have_attribute('aria-checked','false' if on else 'true')
    control.click()
    expect(control).to_have_attribute('aria-checked','true' if on else 'false')
    expect(control).to_be_enabled()
def main():
    with Model() as server,App() as app:
        app.launch('--settings')
        o=frontend(app)
        goto(o,'reading')
        expect(o.locator('#mode')).to_have_value('button')
        expect(o.locator('#context')).to_have_value('near')
        goto(o,'windows')
        expect(o.locator('#autoEditors')).to_be_checked()
        expect(o.locator('#chatBubbles')).to_be_checked()
        expect(o.locator('#key-enabled')).to_be_checked()
        goto(o,'model')
        configure(o,server)
        goto(o,'privacy')
        expect(o.locator('#review')).to_be_checked()
        o.locator('#library').click()
        lib=app.page('library')
        p=paste(lib,'阅读示例')
        text=preview(p)
        expect(p.locator('#preview #direct-send')).to_contain_text('以后直接发送')
        app.shot(lib,'direct-before')
        switch(p,True)
        saved(o,'review',False)
        expect(o.locator('#review')).not_to_be_checked()
        assert not server.calls and preview(p)==text
        p.locator('#add-context').click()
        p.locator('#supplement').fill('仅作为测试。')
        p.locator('#context-form button[type=submit]').click()
        assert '仅作为测试' in preview(p) and not server.calls
        wire(p,server);answered(p)
        assert len(server.calls)==1
        expect(p.locator('#controls #direct-send')).to_have_attribute('aria-checked','true')
        p.locator('#prompt').fill('继续')
        p.locator('#prompt').press('Enter')
        answered(p,2)
        assert len(server.calls)==2
        assert not p.locator('#preview').is_visible()
        ok('current preview preserved, no call on toggle, following questions go direct')
        p=paste(lib,'另一条选文')
        answered(p)
        assert len(server.calls)==3
        switch(p,False)
        saved(o,'review',True)
        expect(o.locator('#review')).to_be_checked()
        assert len(server.calls)==3
        p.locator('#prompt').fill('第三次')
        p.locator('#prompt').press('Enter')
        preview(p)
        assert len(server.calls)==3
        p.locator('#preview').get_by_text('取消',exact=True).click()
        assert p.locator('#prompt').input_value()=='第三次'
        ok('other selections honor direct setting, reverting from answer restores review')
        with browser('edge',pw=app.pw) as (article,h):
            webselect(article,h,which='协方差')
            t=bar(app);time.sleep(.36)
            assert len(server.calls)==3
            toolbar_click(t,0)
            r=app.page('panel')
            original=preview(r)
            assert P1 in original and P2 in original and P3 in original
            app.shot(r,'direct-popup')
            switch(r,True)
            expect(p.locator('#direct-send')).to_have_attribute('aria-checked','true')
            assert preview(r)==original and len(server.calls)==3
            r.locator('#preview').get_by_text('取消',exact=True).click()
            assert len(server.calls)==3
            r.keyboard.press('Escape')
            time.sleep(.28)
            webselect(article,h,'#edit','熵')
            t=bar(app);time.sleep(.3)
            assert len(server.calls)==3
            toolbar_click(t,0)
            r2=app.page('panel',new=r)
            answered(r2)
            assert len(server.calls)==4 and not r2.locator('#preview').is_visible()
            app.shot(r2,'direct-result')
            switch(r2,False)
            expect(p.locator('#direct-send')).to_have_attribute('aria-checked','false')
        ok('floating and embedded panels synchronized, editor automatic, only actions send')
        assert not app.errors,app.errors
if __name__=='__main__':main()

from app import *
from mock_model import *
def bar(app,timeout=5):
    return find('拾义 · 划词工具条',process=app.p.pid,timeout=timeout)
def toolbar_click(handle,which):
    x,y,r,b=rect(handle)
    px=[36,108,177][which] if r-x>90 else 18
    drag(handle,x+px,y+20)
if __name__=='__main__':
    with Model() as service,App() as app:
        app.launch('--settings')
        o=app.page('options')
        configure(o,service,'fake-test-key',True)
        print('configured',len(service.calls))
        with browser(pw=app.pw) as (p,h):
            seq=clipno();a,b=webselect(p,h)
            t=bar(app)
            print('bar',rect(t),'target',h,'fg',u.GetForegroundWindow())
            time.sleep(.48);snap(h,'native-bar')
            time.sleep(1.2)
            print('still present',windows('拾义 · 划词工具条',process=app.p.pid))
            toolbar_click(t,0)
            reader=app.page('panel')
            print('reader',reader.locator('body').inner_text()[:180])
            assert not service.calls
            app.shot(reader,'preview');approve(reader)
            response(reader)
            print('answer',reader.locator('#save-label').inner_text(), 'calls',len(service.calls))
            app.shot(reader,'answer')
            print('fg',u.GetForegroundWindow(),app.handle('阅读'))
            reader.locator('[data-action=relate]').click()
            reader.get_by_text('相关系数',exact=True).click()
            approve(reader);response(reader)
            print('related',reader.locator('#save-label').inner_text(),reader.locator('#trail').inner_text())
            app.shot(reader,'related')
            reader.locator('[title=历史记录]').click()
            lib=app.page('library')
            lib.locator('.record .desc').first.wait_for()
            assert '$$' not in lib.locator('.record .desc').first.inner_text()
            assert '\\frac' not in lib.locator('.record .desc').first.inner_text()
            print('library',lib.locator('body').inner_text()[:190])
            lib.locator('.open').first.click();lib.wait_for_timeout(450);app.shot(lib,'detail')
            print('clipboard',seq,clipno())
            assert seq==clipno()

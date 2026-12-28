"""Check the automatic timer and reminder with a QA-only, loopback release feed."""
import update_suite as trial
from update_suite import *
from threading import Event
from live_selections import webselect,bar,toolbar_click

def run():
    root=ROOT/'build'/os.environ['SHIYI_QA_RELEASES']
    trial.release={'1.2.0':root/'qa-v1','1.2.1':root/'qa-v2'}
    assert all((p/'test-build.flag').is_file() for p in trial.release.values())
    exe=next(trial.release['1.2.0'].glob('拾义独立版-*-win-x64/拾义.exe'))
    local=Path(tempfile.mkdtemp(prefix='ShiyiNotice-'))/'app'
    shutil.copytree(exe.parent,local);exe=local/exe.name
    ready=Event()
    class DelayedHandler(Handler):
        def do_GET(self):
            if self.path=='/latest':assert ready.wait(22)
            super().do_GET()
    trial.feed=feed=ThreadingHTTPServer(('127.0.0.1',0),DelayedHandler)
    feed.mode='good';feed.calls=[]
    Thread(target=feed.serve_forever,daemon=True).start()
    os.environ['SHIYI_TEST_PORT']=str(feed.server_port)
    with Model() as service,App(exe=exe) as a:
        a.launch('--settings')
        o=frontend(a);configure(o,service,SECRET,True)
        close(a.handle('设置'))
        with browser('edge',pw=a.pw) as (page,h):
            webselect(page,h,which='协方差')
            t=bar(a);time.sleep(.35);toolbar_click(t,0)
            p=a.page('panel')
            msg=preview(p)
            pane=a.handle('阅读')
            assert u.GetForegroundWindow()==pane
            assert not feed.calls
            time.sleep(12)
            focus(pane)
            previous=u.GetForegroundWindow()
            ready.set()
            expect(p.locator('#panel-update')).to_be_visible(timeout=5000)
            print('before and after check',pane,previous,u.GetForegroundWindow(),[title(k) for k in windows(process=a.p.pid)],flush=True)
            assert u.GetForegroundWindow()==pane and not windows('拾义 · 设置',process=a.p.pid)
            assert preview(p)==msg and not service.calls
            assert feed.calls==['/latest','/1.2.1/shiyi-update.json'],feed.calls
            a.shot(p,'update-reminder')
            p.locator('[title=收起面板]').click()
            expect(p.locator('#panel-update')).to_have_css('width','7px')
            expect(p.locator('#header-label')).to_be_visible()
            assert p.locator('#bar').evaluate('e=>e.scrollWidth===e.clientWidth')
            expect(p.locator('.x-btn')).to_be_visible()
            a.shot(p,'update-mini')
            p.locator('[title=展开面板]').click()
            p.locator('#panel-update').click()
            assert a.page('options')==o
            expect(o.locator('#download-update')).to_be_visible()
            assert not any(url.endswith(('.exe','.zip')) for url in feed.calls)
            assert not service.calls
            print('PASS automatic check, no early download, preserved selection preview and focus, visible expanded badge, compact dot in collapsed panel, opens update page')
            feed.mode='limited';request(o);until(o,'error')
            assert prefs(o)['update']['retryAt']>0
            n=len(feed.calls);request(o)
            time.sleep(.4)
            assert len(feed.calls)==n
            print('PASS rate limit and request suppression')
    feed.shutdown()
if __name__=='__main__':run()

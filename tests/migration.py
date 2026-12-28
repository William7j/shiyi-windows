"""Cross-version, single-instance and real input tests with entirely synthetic data."""
from tray import *
from flow import bar,toolbar_click

def prior_view(a,name):
    for ctx in a.b.contexts:
        for p in ctx.pages:
            if p.url.startswith('https://shiyi.local/'+name+'.html'):
                p.set_default_timeout(5500)
                return p
    a.b.contexts[0].cookies('https://shiyi.local/')
    return None

def old_data(old,profile,service):
    with App(profile,old) as a:
        a.launch('--settings')
        o=wait(lambda:prior_view(a,'options'))
        configure(o,service,SECRET,True)
        goto(o,'reading')
        o.locator('#size').fill('17');o.locator('#theme').select_option('dark')
        o.locator('#save-reading').click();saved(o,'size',17)
        o.locator('#library').click()
        lib=wait(lambda:prior_view(a,'library'))
        p=paste(lib,'迁移演练')
        wire(p,service);answered(p)
        p.locator('#star').click();expect(p.locator('#star')).to_have_attribute('aria-pressed','true')
        p.locator('#direct-send').click();saved(lib,'review',False)
        assert len(service.calls)==1 and len(notes(a))==1
        quit_app(a)
        return notes(a)

def run(old,installed,portable):
    root=Path(tempfile.mkdtemp(prefix='Shiyi-Transition-'))
    shutil.copytree(old.parent,root/'legacy')
    profile=root/'profile';profile.mkdir()
    with Model() as service:
        before=old_data(root/'legacy'/old.name,profile,service)
        for exe,other,setup in [(installed,portable,True),(portable,installed,False)]:
            with App(profile,exe) as a:
                a.launch('--history')
                lib=a.page('library')
                s=prefs(lib)
                assert s['hasKey'] and not s['review'] and s['size']==17 and s['theme']=='dark'
                assert s['update']['installed']==setup and s['update']['current']=='1.2.0'
                assert notes(a)==before
                expect(lib.locator('.record .saved')).to_have_count(1)
                duplicate=subprocess.run([str(other)],env={**os.environ,'SHIYI_PROFILE':str(profile)},cwd=other.parent,timeout=8)
                assert duplicate.returncode==0 and a.p.poll() is None
                assert len(windows('拾义 · ',process=a.p.pid))==1
                assert prefs(lib)['update']['installed']==setup
                assert len(service.calls)==1
                quit_app(a)
                print('PASS legacy configuration, record, saved key, favorite, direct send, duplicate launch. Installed active:',setup,flush=True)
        with App(profile,installed) as a:
            a.launch('--history')
            lib=a.page('library')
            lib.locator('.record .open').first.click();p=lib.frame_locator('#detail')
            expect(p.locator('#term')).to_have_text('迁移演练')
            p.locator('#prompt').fill('迁移后追问');p.locator('#prompt').press('Enter')
            answered(p,2)
            assert len(service.calls)==2 and service.calls[-1][1]=='Bearer '+SECRET
            print('PASS old encrypted fixture key and follow-up with loopback model',flush=True)
            quit_app(a)
    with App(exe=installed) as a:
        env={**os.environ,'SHIYI_PROFILE':str(a.profile)}
        env.pop('WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS',None)
        a.p=subprocess.Popen([str(installed),'--background'],env=env,cwd=installed.parent)
        time.sleep(1.3)
        assert not windows(process=a.p.pid)
        with browser('edge') as (page,h):
            seq=clipno()
            webselect(page,h,which='协方差')
            t=bar(a);assert u.GetForegroundWindow()==h
            toolbar_click(t,0);r=a.handle('阅读')
            time.sleep(1.5)
            focus(r);snap(r,'installed-no-debug')
            assert seq==clipno() and not notes(a)
            print('PASS real Edge selection and toolbar with no debug parameters, clipboard unchanged and no notes',flush=True)
if __name__=='__main__':run(*(Path(p).resolve() for p in sys.argv[1:]))

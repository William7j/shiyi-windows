from win import *
from obsidian_fixture import vault
def read(h,pt,options='A,H,E',level='near'):
    assert u.GetForegroundWindow()==h
    r=subprocess.run([str(Path(tempfile.gettempdir())/'Shiyi-UIA-QA/read.exe'),str(h),*map(str,pt),options,level],capture_output=True,timeout=12,encoding='utf-8')
    print(r.stdout[:1000],r.stderr[:160],flush=True)
    return [json.loads(v) if v.startswith('{') else v for v in r.stdout.splitlines() if v]
if __name__=='__main__':
    before=clipno()
    for app in (sys.argv[1:] or ['edge','chrome','notepad','obs','pdf']):
        print('---',app,flush=True)
        if app=='notepad':
            with notepad() as h:
                x,y,*_=rect(h);read(h,(x+60,y+120))
        elif app=='obs':
            for mode in [True,False]:
                with vault(mode) as h:
                    x,y,*_=rect(h)
                    a,b=x+694,y+(188 if mode else 200)
                    drag(h,x+625,b,(a,b));read(h,(a,b))
        elif app=='pdf':
            with browser() as (p,h):
                p.pdf(path=QA/'ShiyiQA2026.pdf',format='A4',scale=1,print_background=True)
                p.goto((QA/'ShiyiQA2026.pdf').as_uri(),wait_until='commit');p.wait_for_timeout(1200)
                focus(h);x,y,*_=rect(h);a,b=x+519,y+269
                drag(h,x+451,b,(a,b));read(h,(a,b))
        else:
            with browser(app) as (p,h):
                for s,t in [('#selection','协方差'),('#edit','熵')]:
                    pt=webselect(p,h,s,t);read(h,pt)
                p.locator('#password').focus();p.locator('#password').select_text()
                read(h,pt)
    assert clipno()==before,'Clipboard changed'

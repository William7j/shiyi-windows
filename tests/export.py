from session_suite import *
u.GetDlgItem.restype=w.HWND
u.GetDlgItem.argtypes=[w.HWND,c.c_int]
u.SetWindowTextW.argtypes=[w.HWND,w.LPCWSTR]
u.EnumChildWindows.argtypes=[w.HWND,c.WINFUNCTYPE(w.BOOL,w.HWND,w.LPARAM),w.LPARAM]
u.GetDlgCtrlID.argtypes=[w.HWND]

def value(h):
    buf=c.create_unicode_buffer(1024)
    u.SendMessageW(h,13,len(buf),c.addressof(buf));return buf.value
def save(app,lib,where):
    assert not where.exists()
    lib.locator('#export').click()
    dlg=find('导出阅读记录',process=app.p.pid,cls='#32770',timeout=5)
    focus(dlg)
    children=[]
    @u.EnumChildWindows.argtypes[1]
    def collect(h,_):
        if u.IsWindowVisible(h) and klass(h)=='Edit':children.append(h)
        return True
    u.EnumChildWindows(dlg,collect,0)
    filefield=next((h for h in children if value(h).startswith('拾义-')),None)
    if not filefield:
        print('file dialog edit count',len(children))
        key(dlg,27)
        raise AssertionError('filename field not found')
    buf=c.create_unicode_buffer(str(where))
    assert u.SendMessageW(filefield,12,0,c.addressof(buf))
    assert value(filefield)==str(where)
    key(dlg,13)
    wait(lambda:where.exists() and where.stat().st_size>1,4,'MD export')
    return where.read_text(encoding='utf-8')
if __name__=='__main__':
    with App() as app,Model() as service:
        app.launch('--settings');o=frontend(app);configure(o,service);privacy(o,False)
        o.locator('#library').click();lib=app.page('library')
        for word in ['熵','协方差']:
            p=paste(lib,word,'explain','手动添加的句子')
            answered(p)
        p.locator('#prompt').fill('请举例');p.locator('#prompt').press('Enter');answered(p,2)
        lib.locator('#find').fill('请举例')
        expect(lib.locator('#counter')).to_have_text('1 条记录')
        target=app.profile/'ShiyiQA-导出.md'
        md=save(app,lib,target)
        assert '## 协方差' in md and '## 熵' not in md
        assert '手动粘贴' in md and '手动添加的句子' in md and '请举例' in md and 'X' in md
        print('PASS native save dialog and filtered Markdown',target.stat().st_size,flush=True)
        assert not app.errors,app.errors

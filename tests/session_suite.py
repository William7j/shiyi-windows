"""Model and persistence acceptance tests, against actual WebView2 windows in the desktop executable."""
from app import *
from mock_model import *
from playwright.sync_api import expect
import sqlite3

SECRET='fictional-loopback-key-4815'
def goto(o,section):
    if o.evaluate("document.body.dataset.active==='false'"):
        o.evaluate("shiyiHost.invoke('options')")
        wait(lambda:o.evaluate("document.body.dataset.active==='true'"))
    o.locator('[data-page='+section+']').click()
def frontend(app):
    o=app.page('options')
    goto(o,'model')
    return o
def prefs(o):return o.evaluate("()=>shiyiHost.invoke('settings')")
def saved(o,field,value):
    wait(lambda:prefs(o).get(field,'')==value,4,field+' changed')
def privacy(o,review=True,auto=True,source=True):
    goto(o,'privacy')
    for k,v in [('review',review),('saveHistory',auto),('saveSource',source)]:
        o.locator('#'+k).set_checked(v)
    o.locator('#save-privacy').click()
    saved(o,'saveHistory',auto);o.wait_for_timeout(135)
def context(o,level):
    goto(o,'reading')
    o.locator('#context').select_option(level)
    o.locator('#save-reading').click();saved(o,'context',level)
    o.wait_for_timeout(180)
def notes(app):
    with sqlite3.connect(str(app.profile/'reading.sqlite3')) as db:
        return [json.loads(row[0]) for row in db.execute('select body from notes order by updated desc')]
def paste(lib,text,action='explain',extra='',*,discard_partial=False):
    lib.locator('#paste').click()
    lib.locator('#input-term').fill(text)
    lib.locator('#input-context').fill(extra)
    lib.locator('#input-action').select_option(action)
    lib.locator('#submit-manual').click()
    if discard_partial:
        expect(lib.locator('#discard-confirm')).to_be_visible()
        expect(lib.frame_locator('#detail').locator('[title=复制已收到的部分]')).to_be_visible()
        lib.locator('#discard-draft').click()
    p=lib.frame_locator('#detail')
    expect(p.locator('#term')).to_have_text(text)
    return p
def preview(p):
    expect(p.locator('#preview')).to_be_visible()
    return p.locator('#preview pre').text_content()
def answered(p,num=1):
    expect(p.locator('.answer')).to_have_count(num,timeout=6500)
    expect(p.locator('#save-label')).to_have_text('已存本机',timeout=5000)
def ok(name):print('PASS',name,flush=True)
def wire(p,service):
    raw=preview(p)
    before=len(service.calls);approve(p)
    wait(lambda:len(service.calls)>before,3,'waiting for model call')
    endpoint,auth,req=service.calls[-1]
    expected='\n\n'.join('['+m['role']+']\n'+m['content'] for m in req['messages'])
    assert raw==expected,(raw,expected)
    assert endpoint=='/v1/chat/completions' and req['stream'] and 'thinking' not in req
    return req
def terms(p,word):
    match=p.locator('.answer strong').filter(has_text=word).first
    match.evaluate("""n=>{const sel=getSelection(), r=document.createRange();r.selectNodeContents(n);sel.removeAllRanges();sel.addRange(r)}""")
    p.locator('#select-tools').get_by_text('继续解释').click()
    expect(p.locator('#term')).to_have_text(word)
def custom(o):
    goto(o,'instructions')
    o.locator('#action-list').get_by_text('新建').click()
    o.locator('#action-name').fill('从零推导')
    o.locator('#instruction').fill('先算一个数，读者关注 ')
    o.locator('#tokens').get_by_text('{{text}}',exact=True).click()
    o.locator('#instruction').press('End')
    o.locator('#tokens').get_by_text('{{context}}',exact=True).click()
    o.locator('#save-action').click()
    item=o.locator('[data-id^=own-]').first;item.wait_for()
    key=item.get_attribute('data-id')
    o.locator('[data-id=explain]').click()
    original=o.locator('#instruction').input_value()
    o.locator('#instruction').fill('TEST-EXPLAIN-123')
    o.locator('#save-action').click()
    wait(lambda:prefs(o).get('promptOverrides',{}).get('explain')=='TEST-EXPLAIN-123')
    o.locator('#reset-action').click()
    o.locator('#continue').click()
    expect(o.locator('#instruction')).to_have_value(original)
    wait(lambda:'explain' not in prefs(o)['promptOverrides'])
    return key
def test_settings(app,service):
    o=frontend(app)
    configure(o,service,SECRET,True)
    state=prefs(o)
    assert state['hasKey'] and SECRET not in json.dumps(state)
    f=app.profile/'preferences.json'
    assert SECRET not in f.read_text('utf8') and json.loads(f.read_text('utf8'))['protectedKey']
    assert not service.calls
    o.locator('#test').click()
    expect(o.locator('#dlg-desc')).to_contain_text('计费')
    o.locator('#stay').click()
    assert not service.calls
    o.locator('#test').click();o.locator('#continue').click()
    expect(o.locator('#connection-notice')).to_contain_text('接口可用')
    assert service.calls[-1][1]=='Bearer '+SECRET and len(service.calls[-1][2]['messages'])==1
    ok('save no network, DPAPI, test prompt, cancel and short request')
    with Model() as second:
        configure(o,second,name='m2')
        assert not prefs(o)['hasKey']
        o.locator('#test').click();o.locator('#continue').click()
        expect(o.locator('#connection-notice')).to_contain_text('接口可用')
        assert not second.calls[-1][1]
    configure(o,service,SECRET,True)
    assert len(service.calls)==1
    ok('switch service does not forward previous API key')
    own=custom(o)
    assert not any(SECRET in str(x[2]) for x in service.calls)
    ok('custom prompt creation, variables, reset builtin')
    o.locator('#library').click()
    lib=app.page('library')
    p=paste(lib,'协方差',own,'独立则协方差为零。')
    raw=preview(p)
    assert '先算一个数' in raw and '独立则' in raw and '{{' not in raw
    p.locator('#preview').get_by_text('取消',exact=True).click()
    assert len(service.calls)==1 and notes(app)==[]
    p.locator('#recovery').get_by_text('开始从零推导').click()
    request=wire(p,service)
    assert '手动粘贴' not in str(request) and 'obsidian.exe' not in str(request)
    answered(p)
    ok('custom action, manual context, cancel and byte-for-byte message preview')
    p.locator('#prompt').fill('追问草稿')
    p.locator('#prompt').press('Shift+Enter')
    p.locator('#prompt').press_sequentially('ok')
    assert len(service.calls)==2
    p.locator('#prompt').press('Enter')
    preview(p);p.locator('#preview').get_by_text('取消',exact=True).click()
    expect(p.locator('#prompt')).to_have_value('追问草稿\nok')
    p.locator('#prompt').press('Enter');wire(p,service);answered(p,2)
    assert len(notes(app))==1 and len(notes(app)[0]['turns'])==2
    ok('Enter, Shift+Enter, cancel restores draft, continue same record')
    p=paste(lib,'距离','direct')
    expect(p.locator('#prompt')).to_be_enabled()
    assert not p.locator('#preview').is_visible() and len(service.calls)==3
    p.locator('#prompt').fill('这个词是指路程吗？')
    p.locator('#prompt').press('Enter')
    req=wire(p,service);answered(p)
    text=str(req['messages'])
    assert len(req['messages'])==2 and '这个词是指路程吗' in text and '协方差' not in text
    assert notes(app)[0]['turns'][0]['question']=='这个词是指路程吗？'
    ok('direct question skips explanation and unrelated history')
    service.mode='long'
    p=paste(lib,'协方差')
    wire(p,service);answered(p)
    assert p.locator('#scroll').evaluate('n=>n.scrollTop')==0
    p.locator('#prompt').fill('我的第一层草稿')
    p.locator('#scroll').evaluate('n=>n.scrollTop=342')
    old=p.locator('#scroll').evaluate('n=>n.scrollTop')
    p.locator('#shortcuts [data-action=relate]').click()
    p.locator('.pick-row').first.wait_for()
    assert len(service.calls)==5
    p.locator('[aria-label=另一个概念]').fill('相关系数')
    p.get_by_text('看关联',exact=True).click()
    service.mode='normal'
    req=wire(p,service)
    assert '相关系数' in str(req) and '我的第一层草稿' not in str(req) and '距离' not in str(req)
    answered(p);expect(p.locator('.katex').first).to_be_visible()
    p.locator('#prompt').fill('第二层草稿')
    terms(p,'标准差')
    wire(p,service);answered(p)
    assert p.locator('#trail button:not(.back)').all_text_contents()==['协方差','相关系数','标准差']
    p.locator('#trail .back').click();expect(p.locator('#prompt')).to_have_value('第二层草稿')
    p.locator('#trail').get_by_text('协方差',exact=True).click()
    expect(p.locator('#prompt')).to_have_value('我的第一层草稿')
    now=p.locator('#scroll').evaluate('n=>n.scrollTop')
    assert abs(now-old)<3,(old,now)
    ok('long answer starts at top, local candidates, manual pair, three levels, scroll and drafts')
    p.locator('#star').click()
    expect(p.locator('#star')).to_have_attribute('aria-pressed','true')
    lib.locator('#stars').click();expect(lib.locator('.record')).to_have_count(1)
    lib.locator('#find').fill('不存在');expect(lib.locator('.record')).to_have_count(0)
    lib.locator('#find').fill('协方差');expect(lib.locator('.record')).to_have_count(1)
    lib.locator('#source').select_option('手动粘贴')
    lib.locator('.open').first.click()
    expect(p.locator('#term')).to_have_text('协方差')
    p.locator('#prompt').fill('接着问');p.locator('#prompt').press('Enter');wire(p,service);answered(p,2)
    assert notes(app)[0]['starred']
    lib.locator('#all').click();lib.locator('#find').fill('')
    expect(lib.locator('.record')).to_have_count(5)
    lib.locator('.record [title="删除记录"]').last.click();lib.locator('#cancel').click()
    assert len(notes(app))==5
    lib.locator('.record [title="删除记录"]').last.click();lib.locator('#yes').click()
    expect(lib.locator('.record')).to_have_count(4)
    lib.locator('#clear').click();lib.locator('#yes').click()
    expect(lib.locator('.record')).to_have_count(1)
    ok('filter, favorite, history continuation, single delete, keep favorites on bulk delete')
    goto(o,'model')
    o.locator('#forget').click();o.locator('#continue').click()
    expect(o.locator('#connection-notice')).to_contain_text('移除密钥')
    assert not prefs(o)['hasKey']
    expect(o.locator('#remember')).not_to_be_checked()
    goto(o,'instructions')
    o.locator('[data-id=translate]').click()
    expect(o.locator('#action-name')).to_have_value('翻译')
    ok('forgot credential, continued editing actions')
    assert not app.errors,app.errors
def test_errors(app,service):
    o=frontend(app);configure(o,service)
    o.locator('#library').click();lib=app.page('library')
    service.mode='slow'
    p=paste(lib,'慢回答')
    wire(p,service)
    expect(p.locator('.streaming')).to_contain_text('部分回答')
    p.locator('#send').click()
    expect(p.locator('#status')).to_have_text('已停止生成。')
    assert p.locator('[title=复制已收到的部分]').count()==1 and not notes(app)
    assert service.stopped.wait(3),'server still sending after cancel'
    service.mode='normal';p.get_by_text('重试',exact=True).click()
    wire(p,service);answered(p);assert len(notes(app))==1
    ok('stop, partial copy button, stream closed, retry only one saved record')
    for mode,needle in [('401','API Key'),('429','频繁'),('307','跳转'),('broken','中断'),('aborted','提前中断')]:
        service.mode=mode
        p=paste(lib,'失败场景'+mode,discard_partial=mode=='aborted')
        wire(p,service)
        expect(p.locator('#status')).to_contain_text(needle)
        assert 'error-should-not-leak' not in p.locator('body').inner_text()
        assert len(notes(app))==1
    assert len(service.calls)==7
    ok('401, 429, no redirect, incomplete or server-aborted stream fails closed')
    service.mode='json';p=paste(lib,'整包测试',discard_partial=True)
    wire(p,service);answered(p);expect(p.locator('.answer')).to_have_text('整包回答')
    service.mode='math';p=paste(lib,'数学公式')
    wire(p,service);answered(p)
    assert p.locator('.katex').count()>=4 and p.locator('table').count()==1 and p.locator('pre code').count()==1
    assert p.locator('.answer script,.answer img,.answer a,.answer iframe').count()==0
    ok('full JSON, split UTF-8, KaTeX, tables, fenced code and inert HTML')
    privacy(o,False,False,False)
    service.mode='normal'
    p=paste(lib,'先不记录')
    expect(p.locator('.answer')).to_have_count(1)
    expect(p.locator('#save-label')).to_have_text('不自动保存')
    assert len(notes(app))==3
    p.locator('#star').click();expect(p.locator('#star')).to_have_attribute('aria-pressed','true')
    p.locator('#prompt').fill('再说一遍');p.locator('#prompt').press('Enter');answered(p,2)
    assert len(notes(app))==4 and len(notes(app)[0]['turns'])==2 and notes(app)[0]['source']=={}
    ok('auto-save off, explicit favorite and its follow-up, source off')
    assert not app.errors,app.errors
if __name__=='__main__':
    for suite in sys.argv[1:] or ['settings','errors']:
        with Model() as service,App() as app:
            app.launch('--settings')
            try:(test_settings if suite=='settings' else test_errors)(app,service)
            except Exception:
                for page in list(app.pages):
                    if not page.is_closed():app.shot(page,'error-'+page.title().split('·')[-1].strip())
                raise

from app import *
from playwright.sync_api import expect
from PIL import Image,ImageSequence
from mock_model import Model

def test(app):
    page=app.page('guide')
    expect(page.locator('.step')).to_have_count(6)
    expected=json.loads((app.exe.parent/'ui/guide/timing.json').read_text('utf8'))
    assert len(expected)==6
    for i,(name,timings) in enumerate(expected.items()):
        gif=app.exe.parent/'ui/guide'/(name+'.gif')
        with Image.open(gif) as anim:
            assert anim.size==(760,442)
            assert anim.n_frames==len(timings)
            assert anim.info.get('loop')==0
            assert [f.info.get('duration') for f in ImageSequence.Iterator(anim)]==timings
        page.locator('.step').nth(i).click()
        expect(page.locator('#loading')).to_be_hidden()
        assert not page.locator('#fallback').is_visible(),'GIF fallback: '+page.locator('body').inner_text()
        expect(page.locator('#progress')).to_have_attribute('max',str(len(timings)-1))
        if page.locator('#play').get_attribute('title')=='继续播放':page.locator('#play').click()
        wait(lambda:int(page.locator('#progress').input_value())>0)
        page.locator('#play').click()
        at=page.locator('#progress').input_value()
        page.wait_for_timeout(210)
        assert page.locator('#progress').input_value()==at
        target=[15,16,13,30,26,13][i]
        page.locator('#progress').fill(str(target));page.wait_for_timeout(125)
        assert int(page.locator('#progress').input_value())==target
        app.shot(page,'guide-'+str(i+1))
        page.locator('#restart').click()
        expect(page.locator('#play')).to_have_attribute('title','暂停演示')
        assert int(page.locator('#progress').input_value())<target
        print('PASS',name,len(timings),sum(timings),'play pause seek replay',flush=True)
    page.locator('.step').first.click()
    assert page.locator('#choices').is_visible()
    page.locator('[value="msedge.exe"]').check()
    wait(lambda:page.evaluate("async()=> (await shiyiHost.invoke('settings')).extensionApps?.includes('msedge.exe')"))
    page.locator('#next').click();page.locator('#back').click()
    page.wait_for_timeout(420)
    page.locator('#practice').click()
    p=app.page('practice')
    f=p.frame_locator('iframe')
    f.locator('.katex').first.wait_for()
    expect(f.locator('#save-label')).to_have_text('练习不入库')
    p.locator('#dev').click()
    expect(f.locator('.answer')).to_contain_text('测试用例')
    f.locator('.answer strong').filter(has_text='测试用例').evaluate("""n=>{const r=document.createRange();r.selectNodeContents(n);const s=getSelection();s.removeAllRanges();s.addRange(r)}""")
    f.locator('#select-tools').get_by_text('继续解释').click()
    expect(f.locator('#term')).to_have_text('测试用例')
    expect(f.locator('.answer')).to_contain_text('初始条件')
    f.locator('#trail .back').click()
    expect(f.locator('#term')).to_have_text('回归')
    p.locator('#guide').click();g=app.page('guide');assert g==page
    expect(g.locator('#choices')).to_be_hidden()
    g.locator('#skip').click()
    lib=app.page('library')
    expect(lib.locator('#counter')).to_have_text('0 条记录')
    print('PASS offline nested example, coexistence preference, no history')
    assert not app.errors,app.errors
if __name__=='__main__':
    with App() as app:app.launch();test(app)

"""Independently open the one-file GIF manual with all networking disabled."""
from win import *
from playwright.sync_api import sync_playwright,expect
file=Path(sys.argv[1]).resolve() if len(sys.argv)>1 else ROOT/'build'/'拾义新手教程.html'
with sync_playwright() as pw:
    b=pw.chromium.launch(executable_path=str(EDGE),headless=True)
    p=b.new_page(viewport={'width':1080,'height':766})
    p.context.set_offline(True)
    p.set_default_timeout(4500)
    bad=[]
    p.on('pageerror',lambda e:bad.append(str(e)))
    p.on('request',lambda r:bad.append(r.url) if r.url.startswith(('http:','https:')) else None)
    p.goto(file.as_uri())
    expect(p.locator('.step')).to_have_count(6)
    for i in range(6):
        p.locator('.step').nth(i).click()
        expect(p.locator('#loading')).to_be_hidden()
        assert not p.locator('#fallback').is_visible(),bad
        expect(p.locator('#player')).to_be_visible()
        wait(lambda:int(p.locator('#progress').input_value())>0)
        if i==0:
            p.locator('#play').click()
            p.locator('#progress').fill('18')
            p.wait_for_timeout(120)
            p.screenshot(path=QA/'offline-overview.png')
    p.locator('#next').click();expect(p.locator('.step').first).to_have_attribute('aria-current','step')
    for width,height in [(440,670),(620,690),(790,600),(960,640),(1080,760),(1420,920)]:
        p.set_viewport_size({'width':width,'height':height});p.wait_for_timeout(150)
        sizes=p.evaluate("""()=>[document.body.scrollWidth,document.body.scrollHeight,innerWidth,innerHeight]""")
        assert sizes[0]<=width,(width,sizes)
        if width==440:p.screenshot(path=QA/'offline-mobile.png',full_page=True)
        if width>=1080:assert sizes[1]<=height+3,(width,sizes)
        print('PASS offline layout',sizes)
    assert not bad,bad
    b.close()
    print('PASS standalone manual plays 6 locally embedded GIFs, no HTTP requests')

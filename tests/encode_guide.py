"""Render the training captions and cursor on a synthetic recording stage and encode GIFs with FFmpeg."""
from win import *
from playwright.sync_api import sync_playwright
import shutil,subprocess
from PIL import Image,ImageSequence
FF=os.environ.get('FFMPEG') or shutil.which('ffmpeg') or 'ffmpeg'
G=ROOT/'ui/guide'
G.mkdir(exist_ok=True)
R=ROOT/'build/recording'
SHOTS=json.loads((R/'shots.json').read_text(encoding='utf-8'))
STEPS={
'01-explain':[
 ('article','在阅读区划选「协方差」','只划词，不发送请求。',600,False),
 ('selection1','在阅读区划选「协方差」','只划词，不发送请求。',120,False),
 ('selection2','在阅读区划选「协方差」','只划词，不发送请求。',120,False),
 ('selection3','在阅读区划选「协方差」','只划词，不发送请求。',440,False),
 ('bar','松开鼠标，点「解释」','工具条出现在选区旁，不会抢走原窗口的焦点。',960,True),
 ('explain-preview','先看发送范围','默认尽量带上前后段落。展开预览可核对实际消息。',1880,False),
 ('direct-off','想省去下次确认？','打开「以后直接发送」。只选中文字仍不会发送。',1840,True),
 ('direct-enabled','这一次仍需确认','从下一次点学习动作或提交追问起，直接发送。',2100,True),
 ('explain-answer','随时恢复确认','想每次都先核对？在回答页关闭「直接发送」。',2180,True),
 ('direct-reset','从头读回答','下方可以举例、深入，或者继续追问。',2020,False)],
'02-relate':[
 ('relate-start','点击「关联」','从已读过的概念出发，看看它和另一个词有什么关系。',1400,True),
 ('relate-choose','选「相关系数」','候选来自本机。没有想要的词，也可以直接输入。',1840,True),
 ('relate-preview','核对两个概念','确认后再发给模型。',1360,True),
 ('relate-answer','看联系和区别','例如，单位变了，哪个量会跟着变？',2840,False)],
'03-nested':[
 ('relate-answer','划选「标准差」','在回答里遇到生词，也能接着查。',1240,False),
 ('nested-select','点「继续解释」','拾义会为这个词打开下一层回答。',1440,True),
 ('nested-preview','发送新选文','先确认本次请求。',1200,True),
 ('nested-answer','读完再回去','顶部显示你一路看过的概念。',1480,False),
 ('nested-return','点路径里的词','点击「协方差」可以直接回到第一层。',1360,True),
 ('nested-back','接着上次读','原来的回答、滚动位置和草稿都会保留。',2040,False)],
'04-history':[
 ('favorite','点星标收藏','以后想继续看的解释，可以先收藏。',1080,True),
 ('favorite-added','打开阅读记录','点顶部的时钟图标，也可以从托盘进入。',1120,True),
 ('history-all','切到「收藏」','',1040,True),
 ('history-stars','打开想继续看的记录','',1120,True),
 ('history-open','在底部写下追问','',760,True),
 ('history-ask','按 Enter 或点击发送按钮','',1440,True),
 ('history-confirm','检查将要发送的内容','',1240,True),
 ('history-result','新回答保存在同一条记录里','',2320,False)],
'05-paste':[
 ('paste-blank','没有读到选文？','按默认快捷键打开粘贴窗口，\\n或从系统托盘点「粘贴文字解释」。',1960,True,'Ctrl + Alt + J'),
 ('paste-term','自己粘贴选文','把要理解的文字放进第一个输入框。',1360,True,'Ctrl + V'),
 ('paste-text','补上原句','需要时再补充语境。\\n选好动作，点「下一步」。',1800,True),
 ('history-paste','核对选文和补充的原句，再确认发送','',1960,True)],
'06-connect':[
 ('setup-provider','从「设置 → 模型连接」选择服务','这里以 DeepSeek 为例。也可连接兼容接口或本机模型。',1600,True),
 ('setup-enter','填入自己的 API Key','可以通过右侧的链接前往服务商网站获取。',1400,True),
 ('setup-masked','输入时，密钥会被隐藏','教程使用虚构的演示密钥，不含个人凭据。',1120,False),
 ('setup-pref','选择是否记住密钥','默认只在本次使用。勾选后会使用 Windows 当前账户加密。',1800,False),
 ('setup-save','点「保存设置」','保存不调用模型。测试连接会另行确认，可能产生费用。',1600,True),
 ('setup-done','保存成功，回到原文就能用','还没有模型？可以先试试离线练习。',2160,False)]
}
def encode(page,number,name,story):
    where=R/name;where.mkdir(exist_ok=True)
    frames=[];current=(615,312)
    def frame(pt,ms,click=0):
        page.evaluate('args=>window.pointer(args)',[*pt,click])
        prefix='f%04d.png'%len(frames)
        page.screenshot(path=where/prefix)
        frames.append((prefix,ms))
    for item in story:
        source,title,hint,delay,click,*keys=item
        data={**SHOTS[source],'name':source,'title':title,'hint':hint.replace('\\n','\n'),'num':number,'key':keys[0] if keys else ''}
        target=page.evaluate("data=>window.change(data)",data)
        if not target or source=='relate-answer' and number==2:
            frame((-1,-1),delay);continue
        if source.startswith('selection'):
            frame(target,delay);current=target;continue
        if current[0]<0:current=(615,318)
        if data['kind']=='article' and source=='article':current=(300,260)
        if frames and source.endswith('-preview'):current=(606,220)
        frame(current,240)
        for j in range(1,8):
            k=j/7;t=k*k*(3-2*k)
            frame([current[0]+t*(target[0]-current[0]),current[1]+t*(target[1]-current[1])],80)
        frame(target,delay)
        if click:
            for scale in [.53,.82,1.11]:frame(target,120,scale)
        current=target
    commands=['ffconcat version 1.0']
    for filename,delay in frames:
        commands+=["file '"+filename+"'","duration %.3f"%(delay/1000)]
    commands+=["file '"+frames[-1][0]+"'"]
    (where/'timeline.ffconcat').write_text('\n'.join(commands)+'\n',encoding='ascii')
    result=G/(name+'.gif')
    subprocess.run([FF,'-nostdin','-hide_banner','-loglevel','error','-y','-f','concat','-safe','1','-i','timeline.ffconcat','-filter_complex','[0:v]split[a][b];[a]palettegen=stats_mode=full:max_colors=240[p];[b][p]paletteuse=dither=none:diff_mode=rectangle','-fps_mode','vfr','-loop','0','-final_delay','12',str(result)],cwd=where,check=True)
    with Image.open(result) as anim:
        assert anim.format=='GIF' and anim.size==(760,442) and anim.n_frames>20
        ms=[img.info.get('duration',100) for img in ImageSequence.Iterator(anim)]
    print(name,len(ms),sum(ms),result.stat().st_size,flush=True)
    return ms
if __name__=='__main__':
    shutil.copy2(ROOT/'tests/screencast.html',R/'stage.html')
    timeline={}
    with sync_playwright() as pw:
        browser=pw.chromium.launch(executable_path=str(EDGE),headless=True)
        page=browser.new_page(viewport={'width':760,'height':442},device_scale_factor=1)
        page.goto((R/'stage.html').as_uri())
        for i,(name,story) in enumerate(STEPS.items(),1):
            timeline[name]=encode(page,i,name,story)
        browser.close()
    (G/'timing.json').write_text(json.dumps(timeline,separators=(',',':'))+'\n',encoding='utf-8')

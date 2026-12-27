"""Loopback-only streaming fixture. All material is synthetic, no third-party API."""
import json,threading,time
from http.server import BaseHTTPRequestHandler,ThreadingHTTPServer

PLAIN="**协方差**描述两个量相对各自均值一起变化的方向。\n\n### 放回原文\n协方差为零，说明看不出线性关系。两个量仍可能存在其他关系。\n\n### 举个例子\n让 $X$ 等可能地取 $-1,0,1$，并设 $Y=X^2$。此时协方差为零，但 $X$ 决定了 $Y$。"
RELATED="**相关系数**把协方差除以两个变量各自的**标准差**，因此没有单位。\n\n$$\\rho = \\frac{\\operatorname{Cov}(X,Y)}{\\sigma_X\\sigma_Y}$$\n\n例如，身高从米换成厘米，协方差会改变，相关系数却不变。两个标准差都大于零时，这个公式才有意义。"
NESTED="**标准差**衡量一组数围绕均值的分散程度，等于方差的平方根。\n\n例如，2、4、6 的均值为 4。把三个数看成总体，标准差约为 1.63。\n\n数值越大，数据通常越分散。"
FOLLOW="举个小例子。把数字 $-1,0,1$ 分别平方，得到 $1,0,1$。左右对称让线性变化相互抵消，但知道第一个数，仍能确定它的平方。"
MATH=r"""单行 $x^2+1$ 和 \(y=2x\)。矩阵如下。

$$\begin{pmatrix}1&2\\3&4\end{pmatrix}$$

| 名称 | 数值 |
| --- | --- |
| 平均值 | 4 |
| 样本标准差 | 2 |

$$\color{green}{\sigma}=\sqrt{\operatorname{Var}(X)}$$

<script>alert("forbidden")</script> ![安全测试](https://invalid.test/no-image.png)

"""
CODEBLOCK='\x60\x60\x60python\nprint("hello")\n\x60\x60\x60'

def choose_answer(body):
    messages=body['messages']
    if len(messages)==1:return 'OK'
    if len(messages)>2:return FOLLOW
    term=messages[1]['content']
    if '概念 B' in term:return RELATED
    if '标准差' in term:return NESTED
    if '动作":"直接问' in term:return FOLLOW
    return PLAIN
class Model:
    def __init__(self):
        self.calls=[];self.mode='normal';self.stopped=threading.Event();self.first=threading.Event()
        self.wait=threading.Event();self.delay=.016
    def __enter__(self):
        agent=self
        class Handler(BaseHTTPRequestHandler):
            def log_message(self,*args):pass
            def do_POST(self):
                body=json.loads(self.rfile.read(int(self.headers['Content-Length'])))
                agent.calls.append((self.path,self.headers.get('Authorization'),body))
                mode=agent.mode
                if mode in ('401','429','307'):
                    self.send_response(int(mode));self.send_header('Location',agent.url+'/redirect');self.end_headers()
                    self.wfile.write(b'error-should-not-leak');return
                if mode=='json':
                    self.send_response(200);self.send_header('Content-Type','application/json');self.end_headers()
                    self.wfile.write(json.dumps(dict(choices=[dict(message=dict(content="整包回答"))])).encode());return
                self.send_response(200)
                self.send_header('Content-Type','text/event-stream;charset=utf-8');self.send_header('Cache-Control','no-store')
                self.end_headers()
                def event(delta,reason=None):
                    obj={'choices':[{'delta':delta,'finish_reason':reason}]}
                    line=('data: '+json.dumps(obj,ensure_ascii=False)+'\r\n\r\n').encode()
                    for j in range(0,len(line),5):self.wfile.write(line[j:j+5])
                    self.wfile.flush()
                try:
                    text=choose_answer(body)
                    if mode=='math':text=MATH+CODEBLOCK
                    if mode=='long':text=PLAIN+'\n\n'+'\n\n'+'\n\n'.join('第 '+str(i)+' 段，标准差和期望都需要样本。' for i in range(1,65))
                    event({'reasoning_content':'内部测试，不展示'})
                    if mode in ['slow','broken','hang']:
                        event({'content':'这只是部分回答，尚未完成。'})
                        agent.first.set()
                        if mode=='broken':return
                        if mode=='hang':agent.wait.wait(12)
                        if mode=='slow':
                            for i in range(140):
                                if agent.wait.wait(.07):break
                                event({'content':'继续'})
                    stride=96 if mode=='long' else 12
                    for i in range(0,len(text),stride):
                        event({'content':text[i:i+stride]});time.sleep(agent.delay)
                    event({},'aborted' if mode=='aborted' else 'stop')
                    self.wfile.write(b'data: [DONE]\r\n\r\n')
                except (OSError,BrokenPipeError,ConnectionResetError):agent.stopped.set()
        self.http=ThreadingHTTPServer(('127.0.0.1',0),Handler)
        self.url='http://127.0.0.1:'+str(self.http.server_port)+'/v1'
        self.t=threading.Thread(target=self.http.serve_forever,daemon=True)
        self.t.start();return self
    def __exit__(self,*args):
        self.wait.set();self.http.shutdown();self.http.server_close()
def configure(o,server,key='',remember=False,provider='local',name='shiyi-qa'):
    o.locator('[data-provider="'+provider+'"]').click()
    o.locator('#base').fill(server.url)
    o.locator('#custom-model').fill(name)
    o.locator('#key').fill(key)
    o.locator('#remember').set_checked(remember)
    o.locator('#save').click()
    o.locator('#connection-notice.success').wait_for()
def approve(p):
    p.locator('#preview').get_by_text('确认发送',exact=True).click()
def response(p):
    p.locator('.answer').last.wait_for(timeout=8000)
    p.locator('#send:not(.stopping)').wait_for(state='attached')
    p.wait_for_timeout(120)

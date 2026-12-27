export function offlineSeed(i){
  return {term:'回归',context:{heading:i?'版本发布 · 功能验收':'统计学 · 线性模型',paragraph:i?'新版日程支持插入任务。发布前需要进行回归测试，确认已有的重复任务和跨天提醒没有受到影响。':'我们用每周复习时间预测测验成绩。线性回归结果显示，每多复习一小时，模型预测的平均成绩高 4 分。'},source:{},action:'explain'};
}
export async function simulate(i,node,q,signal,onChange){
  let text=i?'这里的**回归**是把改动前正常的功能再测一遍。\n\n### 放回原文\n新功能能成功插入任务，还要确认原来的提醒依旧准时。可以重跑一条旧的 **测试用例**，看动作的结果与之前是否一致。':'这里的**回归**指用一条直线描述复习时长和成绩之间的关系。\n\n### 放回原文\n横轴是每周复习时间，纵轴是预测分数。直线的**斜率**表示复习时长每多一小时，预测分数平均高多少。\n\n$$\\widehat{y}=b_0+4x$$\n\n这里的 $4$ 是斜率。它说明数据里的趋势，单凭这组观察还不能证明因果关系。';
  if(node.term!=='回归'){
    text=node.term.includes('斜率')?'**斜率**描述横坐标每增加一个单位，直线上的纵坐标变化多少。\n\n假设复习 2 小时预测 70 分，3 小时预测 74 分。\n\n$$k=\\frac{74-70}{3-2}=4$$\n\n这一变化量就是每小时 4 分。':node.term.includes('测试用例')?'**测试用例**写明了初始条件、操作步骤和预期结果。\n\n- 每天 9 点有重复任务。\n- 今天增加一项临时任务。\n- 明天的重复任务应当仍是 9 点。':'本页只预写了「回归」「斜率」与「测试用例」的示例解释。连接模型后可对任意选区继续深入。';
  }
  if(node.other)text=i&&node.other.includes('测试用例')?'回归测试是目的，测试用例是为达到这个目的所执行的具体检查。':!i&&node.other.includes('斜率')?'线性回归可以拟合出一条直线，斜率是描述这条直线随横坐标变化快慢的参数。':'已选定两个概念。离线练习不会请求模型，这组组合没有预写答案。';
  if(q||node.action==='example')text=i?'举个例子，插入任务后，明天原定 9 点的提醒如果变成了 10 点，就说明新改动影响了旧功能。':'例如，模型对复习两小时的人预测 70 分，对复习三小时的人预测 74 分。个人基础不同，实际分数可能有较大差异。';
  if(!q&&!['explain','example','relate'].includes(node.action))text='已选「'+node.label+'」。本页只预写了解释、举例和部分关联内容，连接模型后会使用这个动作的提示词。';
  for(let n=0;n<text.length;n+=12){
    await new Promise(r=>setTimeout(r,24));
    if(signal.aborted)throw new DOMException('取消','AbortError');
    onChange(text.slice(0,n+12),'writing');
  }
  return {answer:text,usage:null};
}

import {squash,textContext,trim} from './shared.js';
const clean=s=>squash(s).toLocaleLowerCase();
// Small, editable set of reading pairs. Never used as evidence for a model answer.
const readingPairs=[
  ['回归','相关系数','斜率','残差'],['回归测试','测试用例','单元测试','集成测试'],
  ['导数','极限','切线','变化率'],['积分','微分','原函数','面积'],
  ['偏导数','梯度','方向导数'],['梯度下降','梯度','学习率','损失函数'],
  ['矩阵','行列式','秩','特征值'],['向量','内积','正交','投影'],
  ['方差','标准差','期望','均值'],['协方差','相关系数','方差'],
  ['样本均值','总体均值','抽样误差'],['置信区间','标准误','置信水平'],
  ['显著性','p 值','原假设','效应量'],['条件概率','贝叶斯公式','独立性'],
  ['过拟合','交叉验证','正则化','泛化能力'],['概率密度','分布函数','随机变量'],
  ['线性回归','最小二乘法','残差','回归系数'],['逻辑回归','分类','概率','对数几率'],
  ['递归','调用栈','迭代'],['进程','线程','并发'],['时间复杂度','空间复杂度','算法'],
  ['主动回忆','间隔重复','遗忘曲线'],['工作记忆','认知负荷','长时记忆']
];
const stop=new Set(['可以','这个','点击','如果','什么','怎么','一下','进行','例如','原文','这里','一般含义','放回原文','通过','这些','一个','我们','你可以','这个词','在这','the','with','from','this','that','and','are','for','you','was','will','https','http','www','下一步','上一步','这个','当前','现在','带来','我们','应该','开始','结束','同时','外部','上面','下面','只要','这种','这些','那么','就是','使用','需要','具体','已经','进行','当前语境','不能','可以','还是','表示','为什么','其中','是否','因为','通过','或者','实际','因此','可能','说明','一个人','首先','小明','或者','没有','简单','一下','进一步','带上','继续','知道','哪个','数据里','其他','如何','这个问题','理解','内容','输入','查看','所以','from','when','what','these','then','more','into','can','our','has','had','here','your','each','may','which','not','any','its','also']);
function parts(text){
  const val=clean(text).slice(0,2800);
  const result=new Set();
  for(const [token] of val.matchAll(/[a-z][a-z0-9+_#-]+|[\u4e00-\u9fff]{2,}/gi)){
    if(stop.has(token))continue;
    if(/^[a-z]/.test(token))result.add(token);
    else for(let i=0;i<token.length-1;i++){
      const bi=token.slice(i,i+2);if(!stop.has(bi))result.add(bi);
    }
  }
  return result;
}
function overlap(a,b){
  let n=0;
  for(const t of a)if(b.has(t))n++;
  return n/Math.sqrt((a.size||1)*(b.size||1));
}
export function concepts(term,ctx,notes,answers=''){
  const raw=[ctx?.parent,ctx?.heading,ctx?.paragraph,ctx?.before,ctx?.after,ctx?.manual,trim(answers,2500)].filter(Boolean).join(' ');
  const doc=clean(raw),key=clean(term);
  const target=parts(key+' '+doc);
  const result=new Map();
  function add(value,score,from){
    const label=squash(value).replace(/^[\s#*，。；！？：,.;:「『《（(]+|[\s#*，。；！？：,.;:」』》）)]+$/g,'');
    const k=clean(label);
    if(k===key||!k||label.length>44||stop.has(k)||/^([0-9\s.,-]+|https?:.*)$/.test(k)||!/[\p{L}]/u.test(k))return;
    if(!result.has(k)||score>result.get(k).score)result.set(k,{label,score,from});
  }
  const contextMatchesTesting=/回归测试|测试用例|发布前|版本验收/.test(doc);
  const keyWord=key==='回归'&&contextMatchesTesting?'回归测试':key;
  let count=0;
  for(const group of readingPairs){
    if(!group.includes(keyWord))continue;
    for(const other of group){
      if(other===keyWord||count>=3)continue;
      add(other,1.87-count*.1,'常见关联');count++;
    }
  }
  for(const [i,n] of notes.slice(0,250).entries()){
    for(const word of [n.term,n.other]){
      if(!word||word.length>44||clean(word)===key)continue;
      const match=doc.includes(clean(word));
      const assoc=overlap(target,parts(word+' '+textContext(n.context)));
      const explicit=n.other&&(clean(n.term)===key||clean(n.other)===key);
      const relevant=match||assoc>.045||explicit;
      add(word,(explicit?12:0)+(match?8:0)+6*assoc+(n.starred ? .3 : 0)+.18/(1+i),
        explicit?'已关联':match?'原文与历史':relevant?'历史相近':n.starred?'本机收藏':'最近查过');
    }
  }
  for(const found of raw.matchAll(/\*\*([^*\n]{2,24})\*\*|[「『《“]([^」』》”\n]{2,24})[」』》”]|(?:^|\s)([A-Za-z][A-Za-z0-9_+#-]{2,24})\b/g)){
    add(found[1]||found[2]||found[3],found[3]?0.45:2.5,'当前语境');
  }
  for(const h of (ctx?.heading||'').split(/[\s›>·、\-–—|｜]+/)){
    if(h.length>=2&&h.length<=14&&!/[，。？！：,:与和]|如何|为什么|怎么|关系$/.test(h))add(h,1.95,'章节标题');
  }
  const named=/(?:线性|逻辑|多元|广义|非线性|岭|二次|最小二乘)?回归(?:分析|模型|方程|系数|测试)?|[\u4e00-\u9fff]{1,4}(?:方程|定理|系数|函数|公式|法则|变化率|分布|模型|方差|均值|矩阵|算法|定律|原理|系统|结构|检验|效应|实验|协议|问题|假设|估计|理论|偏差|误差|用例)/gu;
  for(const found of raw.matchAll(named)){
    const name=found[0].replace(/^(?:结合|你的|如何|利用|使用|比较|检查|分析|理解|学习|可以|解释|通过|下一步|一步|表示|这是|这些|一个|这个|当前|这里|数据的|根据|关于|当|与|和|在|对|是|的|了|及|看|用)+/,'');
    if(name.length>=3&&!/[的了是与和在]|什么|怎么|检查|一步|使用|理解|估计$/.test(name))add(name,1.35,'当前语境');
  }
  if(globalThis.Intl?.Segmenter){
    const hits=new Map();
    const seg=new Intl.Segmenter('zh-Hans',{granularity:'word'});
    for(const {segment:t,isWordLike} of seg.segment(raw.slice(0,3400))){
      if(!isWordLike||t.length<2||stop.has(clean(t)))continue;
      hits.set(t,(hits.get(t)||0)+1);
    }
    for(const [t,num] of hits){
      if(t.length===2&&num===1&&/^[a-z]/i.test(t))continue;
      add(t,Math.min(.9,num*.19)+Math.min(.55,t.length*.075),'当前语境');
    }
  }
  for(const value of Array.from(result.values())){
    if(value.from==='当前语境'&&value.label.length===2&&[...result.values()].some(x=>x.label.length<=9&&x.label!==value.label&&x.label.includes(value.label)&&x.score>value.score&&x.from==='章节标题'))result.delete(clean(value.label));
  }
  const ranked=Array.from(result.values()).sort((a,b)=>b.score-a.score);
  const isHistory=s=>!['当前语境','章节标题','常见关联'].includes(s.from);
  const history=ranked.filter(isHistory).slice(0,4);
  const others=ranked.filter(s=>!isHistory(s)).slice(0,Math.max(4,8-history.length));
  return [...history,...others].sort((a,b)=>b.score-a.score);
}

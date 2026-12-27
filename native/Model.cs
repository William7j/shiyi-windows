using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Fields=System.Collections.Generic.Dictionary<string, object>;

namespace Shiyi
{
    // The view can submit a message list. It never receives the saved API key or
    // an unrestricted HTTP client. The endpoint is resolved here on every request.
    sealed class ModelRequest
    {
        internal string Root,Secret,JsonBody;
        internal bool Testing;
        internal static ModelRequest Prepare(Preferences prefs,Fields data,bool testing)
        {
            var config=data.Map("config");
            var root=Preferences.Endpoint(config.Str("base"));
            var model=Preferences.CheckModel(config.Str("model"));
            if(!testing && (root!=prefs.Root || model!=prefs.Values.Str("model","deepseek-flash") ||
               config.Flag("thinking")!=prefs.Values.Flag("thinking") || config.Str("context")!=prefs.Context ||
               config.Flag("review")!=(!prefs.Values.ContainsKey("review")||prefs.Values.Flag("review"))))
                throw new UserNotice("模型或语境设置刚刚改变，请确认后重试。");
            var secret=prefs.ResolveKey(root,testing?data.Str("key"):"");
            if(!Preferences.IsLocal(root)&&secret.Length==0)throw new UserNotice("请先在设置中填写当前接口的 API Key。");
            var official=new Uri(root).GetLeftPart(UriPartial.Authority)==Preferences.Official;
            bool thinking=!testing&&official&&config.Flag("thinking");
            var messages=new List<object>();
            if(testing)messages.Add(new{role="user",content="请仅回复 OK。"});
            else
            {
                int chars=0;
                foreach(var item in data.Items("messages").OfType<Fields>())
                {
                    string role=item.Str("role"),content=item.Str("content");
                    if(role!="system"&&role!="user"&&role!="assistant")throw new UserNotice("消息角色无效。");
                    chars+=content.Length;
                    if(chars>120000||messages.Count>=20)throw new UserNotice("请求内容过长，请缩短提示词。");
                    messages.Add(new{role,content});
                }
                if(messages.Count<2)throw new UserNotice("请先选择学习动作或提交问题。");
            }
            var payload=new Fields
            {
                ["model"]=model,["messages"]=messages,["stream"]=true,
                ["max_tokens"]=testing?64:thinking?8192:3072
            };
            if(official)payload["thinking"]=new{type=thinking?"enabled":"disabled"};
            return new ModelRequest{Root=root,Secret=secret,JsonBody=Json.Encode(payload),Testing=testing};
        }

        static string HttpError(int code)
        {
            string message;
            switch(code)
            {
                case 400:case 422:message="请检查模型名称、接口路径和上下文长度。";break;
                case 401:message="API Key 无效或已过期，请到设置里重新填写。";break;
                case 402:message="账户余额不足，请检查模型服务商的余额。";break;
                case 403:message="接口拒绝访问，请确认模型权限。";break;
                case 404:message="接口或模型不存在，请核对地址和名称。";break;
                case 408:message="接口响应超时，请稍后重试。";break;
                case 413:message="请求内容过长，请减少语境或缩短选区。";break;
                case 429:message="请求过于频繁，请稍后再试。";break;
                default:
                    message=code>=300&&code<400?"接口要求跳转，已停止。请填写最终的接口地址。":
                        code>=500?"模型服务暂时不可用，请稍后再试。":"请求未成功，请检查模型服务。";break;
            }
            return "HTTP "+code+" · "+message;
        }
        sealed class Answer
        {
            readonly Action<string,string> progress;
            readonly StringBuilder text=new StringBuilder();
            object usage;
            string finish="";
            bool reasoning;
            readonly Stopwatch watch=Stopwatch.StartNew();
            internal bool Done;
            internal Answer(Action<string,string> report){progress=report;}
            internal void Accept(string line,bool json)
            {
                line=line.Trim();
                if(!json)
                {
                    if(!line.StartsWith("data:",StringComparison.Ordinal))return;
                    line=line.Substring(5).Trim();
                    if(line.Length==0)return;
                    if(line=="[DONE]"){Done=true;return;}
                }
                Fields obj;
                try{obj=Json.Parse(line)??throw new FormatException();}
                catch{throw new UserNotice("收到的响应格式异常，请确认接口兼容 Chat Completions。");}
                if(obj.Value("error")!=null)throw new UserNotice("模型返回错误，请检查服务状态、模型名和额度。");
                if(obj.Value("usage") is Fields stats)usage=new{input=stats.Num("prompt_tokens"),output=stats.Num("completion_tokens")};
                var choice=obj.Items("choices").FirstOrDefault() as Fields;
                if(choice==null)return;
                var message=choice.Value("delta") as Fields ?? choice.Map("message");
                var part=message.Str("content");
                if(part.Length>0)
                {
                    if(text.Length+part.Length>60000)throw new UserNotice("单次回答过长，已停止接收。");
                    bool first=text.Length==0;
                    text.Append(part);
                    if(first||watch.ElapsedMilliseconds>=36){progress(text.ToString(),"writing");watch.Restart();}
                }
                else if(!reasoning && text.Length==0 && message.Str("reasoning_content").Length>0)
                {
                    reasoning=true;
                    progress("","thinking");
                }
                if(choice.Str("finish_reason").Length>0)finish=choice.Str("finish_reason");
            }
            internal object Finish(bool bundled)
            {
                bool interrupted=finish=="aborted"||finish=="abort"||finish=="cancelled"||finish=="canceled"||finish=="error";
                if((interrupted || !bundled&&!Done&&finish=="") && text.Length>0)progress(text.ToString(),"writing");
                if(interrupted)throw new UserNotice("模型提前中断了回答，已收到的内容不会写入历史。");
                if(!bundled&&!Done&&finish=="")throw new UserNotice(text.Length==0?"未收到有效流式响应，请检查接口地址。":"回答过程中连接中断，已保留收到的部分。");
                if(finish=="content_filter")throw new UserNotice("模型未能回答此问题，请调整提问。");
                if(finish=="insufficient_system_resource")throw new UserNotice("模型服务资源不足，请稍后再试。");
                string body=text.ToString().Trim();
                if(body.Length==0)throw new UserNotice("模型没有返回正文，请换用其他模型或关闭思考模式后重试。");
                return new{answer=body,usage,truncated=finish=="length"};
            }
        }

        internal async Task<object> Run(CancellationToken cancel,Action<string,string> report)
        {
            using(var lifetime=CancellationTokenSource.CreateLinkedTokenSource(cancel))
            using(var idle=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token))
            using(var handler=new HttpClientHandler
            {
                AllowAutoRedirect=false,UseCookies=false,UseDefaultCredentials=false,
                UseProxy=!Preferences.IsLocal(Root),
                AutomaticDecompression=DecompressionMethods.Deflate|DecompressionMethods.GZip
            })
            using(var client=new HttpClient(handler){Timeout=Timeout.InfiniteTimeSpan})
            using(var request=new HttpRequestMessage(HttpMethod.Post,Root+"/chat/completions"))
            {
                lifetime.CancelAfter(Testing?40000:240000);
                int silence=Testing?25000:65000;
                idle.CancelAfter(silence);
                var token=idle.Token;
                request.Headers.Accept.ParseAdd("text/event-stream, application/json");
                request.Headers.CacheControl=new CacheControlHeaderValue{NoStore=true};
                if(Secret.Length>0)request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",Secret);
                request.Content=new StringContent(JsonBody,Encoding.UTF8,"application/json");
                try
                {
                    using(var response=await client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,token).ConfigureAwait(false))
                    {
                        if(!response.IsSuccessStatusCode)throw new UserNotice(HttpError((int)response.StatusCode));
                        var type=response.Content.Headers.ContentType?.MediaType??"";
                        bool json=type.EndsWith("/json",StringComparison.OrdinalIgnoreCase)||type.EndsWith("+json",StringComparison.OrdinalIgnoreCase);
                        var answer=new Answer(report);
                        using(var stream=await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                        using(var close=token.Register(()=>{try{stream.Dispose();}catch{}}))
                        using(var reader=new StreamReader(stream,new UTF8Encoding(false,true),true,4096))
                        {
                            var block=new char[4096];
                            var line=new StringBuilder();
                            int total=0;
                            while(!answer.Done)
                            {
                                int n=await reader.ReadAsync(block,0,block.Length).ConfigureAwait(false);
                                token.ThrowIfCancellationRequested();
                                if(n==0)break;
                                idle.CancelAfter(silence);
                                total+=n;
                                if(total>8000000)throw new UserNotice("服务返回数据过大，已停止接收。");
                                for(int i=0;i<n&&!answer.Done;i++)
                                {
                                    if(!json&&(block[i]=='\n'||block[i]=='\r'))
                                    {
                                        if(line.Length>0){answer.Accept(line.ToString(),false);line.Clear();}
                                    }
                                    else line.Append(block[i]);
                                }
                                if(line.Length>1000000)throw new UserNotice("服务返回格式异常，已停止接收。");
                            }
                            if(line.Length>0&&!answer.Done)answer.Accept(line.ToString(),json);
                            token.ThrowIfCancellationRequested();
                            return answer.Finish(json);
                        }
                    }
                }
                catch(Exception) when(token.IsCancellationRequested)
                {
                    if(cancel.IsCancellationRequested)throw new OperationCanceledException(cancel);
                    throw new UserNotice("等待模型超时，请检查网络或稍后重试。");
                }
                catch(UserNotice){throw;}
                catch(Exception){throw new UserNotice("模型连接中断，请检查网络、接口地址与证书。");}
            }
        }
    }
}

using System;
using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

// Seeduplex 3.0. Unity objects and game state are touched only from the main thread.
public sealed class DoubaoRealtime : IDisposable
{
    const string Endpoint="wss://openspeech.bytedance.com/api/v3/duplex/realtime/dialogue";
    const int Rate=16000, Packet=320;
    readonly ClientWebSocket socket=new();
    internal readonly ParkVoiceLog Log=new();
    readonly CancellationTokenSource stop=new();
    readonly ConcurrentQueue<string> inbound=new(),outbound=new();
    readonly System.Collections.Generic.Queue<string> preRoll=new();
    // Keep only this utterance in RAM. A model can finish an in-flight reply
    // as the previous speaker even after acknowledging session.update.
    readonly System.Collections.Generic.Queue<string> utteranceAudio=new();
    volatile bool transcribing;
    bool transferred;
    float transferDeadline;
    const int PreRollPackets=3*Rate/Packet;
    readonly ConcurrentQueue<float> playback=new();
    readonly StringBuilder replyText=new();
    readonly float[] input=new float[Packet];
    readonly byte[] pcm=new byte[Packet*2];
    readonly AudioSource output;
    readonly AudioClip stream;
    NpcTurns turns;
    readonly Func<ParkShopDialogue.Intent,object> act;
    readonly Action<string> onSpeech;
    readonly string greeting;
    AudioClip mic;
    string partial="",context,voice;
    string replyId,pendingResult;
    int updates;
    bool ready,receivingAudio,replyPending;
    long lastSample;
    readonly double drainSeconds;
    float lastPacket;
    volatile bool disposed;
    float began;
    int read;
    public bool Connected=>ready;
    public bool SessionExpired {get; private set;}
    public bool ConversationVisible {get; private set;}
    public string Failure {get; private set;}
    public string Caption {get; private set;}
    public bool AllowInterruption {get;set;}
    public bool FinishingAction {get;set;}
    // A streaming clip reads ahead of the mixer. An empty queue alone is not audible completion.
    bool Draining
    {
        get
        {
            if(!playback.IsEmpty)return true;
            long readAt=Interlocked.Read(ref lastSample);
            return readAt!=0 && (System.Diagnostics.Stopwatch.GetTimestamp()-readAt)/
                (double)System.Diagnostics.Stopwatch.Frequency < drainSeconds;
        }
    }
    bool ProtectSpeech=>!AllowInterruption && (receivingAudio || Draining);
    public bool ReplyFinished=>!replyPending && !Draining;
    public bool WaitingForActionAudio=>!receivingAudio && !Draining;
    public string Status=>!ready?"正在连接豆包…":transferred?"正在转交刚才的话…":ProtectSpeech?"对方正在说话    V 关闭语音":
        partial.Length>0?"正在听你说话…":"直接说话    V 关闭语音";
    public static string Key
    {
        get
        {
            foreach(string name in new[]{"ARK_API_KEY","DOUBAO_SPEECH_API_KEY"})
            {
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
                var value=Environment.GetEnvironmentVariable(name,EnvironmentVariableTarget.User);
                if(!string.IsNullOrWhiteSpace(value))return value.Trim();
#endif
                var current=Environment.GetEnvironmentVariable(name);
                if(!string.IsNullOrWhiteSpace(current))return current.Trim();
            }
            return null;
        }
    }

    public DoubaoRealtime(AudioSource sink,string key,string prompt,string speaker,
        ParkShopDialogue.Role role,Func<ParkShopDialogue.Intent,object> act,string greeting,bool comforting=false,
        Action<string> onSpeech=null,string[] firstTurn=null)
    {
        if(string.IsNullOrWhiteSpace(key))throw new ArgumentException(nameof(key));
        output=sink;
        context=prompt;
        voice=speaker;
        this.act=act;
        this.onSpeech=onSpeech;
        turns=new NpcTurns(role,act,comforting);
        transferred=firstTurn!=null && firstTurn.Length>0;
        if(transferred)
        {
            foreach(var frame in firstTurn)preRoll.Enqueue(frame);
            transferDeadline=firstTurn.Length*.02f+8;
            Log.Write("Unity 转交原话",$"{role}  {firstTurn.Length} 个音频包");
        }
        ConversationVisible=transferred || !string.IsNullOrEmpty(greeting);
        Caption=this.greeting=greeting;
        socket.Options.Proxy=System.Net.WebRequest.DefaultWebProxy;
        socket.Options.SetRequestHeader("X-Api-Key",key);
        stream=AudioClip.Create("Seeduplex",24000,1,24000,true,Fill);
        AudioSettings.GetDSPBufferSize(out var length,out var buffers);
        drainSeconds=stream.length+.15+length*buffers/(double)Math.Max(1,AudioSettings.outputSampleRate);
        output.clip=stream;output.loop=true;output.Play();
        began=Time.realtimeSinceStartup;
        var config=Config("create",context,voice);
        Log.Write("→ 豆包建连请求",config);
        _=Run(config,stop.Token);
    }

    string Config(string type,string prompt,string speaker)
    {
        return JsonConvert.SerializeObject(new {type="session."+type,session=new {
            model="1.2.6.1",instructions=prompt,
            audio=new {input=new {format=new {type="pcm",rate=Rate}},
                output=new {format=new {type="pcm_s16le",rate=24000},voice=speaker}},
            tools=turns.Tools
        }});
    }

    void UpdateSession()
    {
        updates++;
        QueueControl(Config("update",context,voice));
    }

    void QueueControl(string json)
    {
        Log.Write("→ 豆包发送队列",json);
        outbound.Enqueue(json);
    }

    // Unity selects the voice. Keep the socket and the original audio turn.
    public void ChangeRole(ParkShopDialogue.Role role,string prompt,string speaker)
    {
        context=prompt;
        voice=speaker;
        turns=new NpcTurns(role,act);
        ConversationVisible=false;
        Caption=partial="";
        pendingResult=null;
        FinishingAction=replyPending=receivingAudio=false;
        while(playback.TryDequeue(out _)){}
        UpdateSession();
    }

    async Task Run(string config,CancellationToken token)
    {
        try
        {
            await socket.ConnectAsync(new Uri(Endpoint),token).ConfigureAwait(false);
            await Send(config,token).ConfigureAwait(false);
            Task send=Transmit(token);
            var buf=new byte[32768];
            using var bytes=new System.IO.MemoryStream();
            while(!token.IsCancellationRequested)
            {
                var receive=socket.ReceiveAsync(new ArraySegment<byte>(buf),token);
                if(await Task.WhenAny(receive,send).ConfigureAwait(false)==send){await send;break;}
                var packet=await receive.ConfigureAwait(false);
                if(packet.MessageType==WebSocketMessageType.Close)break;
                bytes.Write(buf,0,packet.Count);
                if(bytes.Length>4000000)break;
                if(!packet.EndOfMessage)continue;
                string message=Encoding.UTF8.GetString(bytes.GetBuffer(),0,(int)bytes.Length);
                bytes.SetLength(0);
                if(!disposed)inbound.Enqueue(message);
                else if((string)JObject.Parse(message)["type"]=="session.closed")
                {
                    await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure,"",token).ConfigureAwait(false);
                    break;
                }
            }
        }
        catch(Exception) { /* UI reports failure without headers or audio. */ }
        finally
        {
            if(!token.IsCancellationRequested)inbound.Enqueue("{\"type\":\"closed\"}");
            stop.Cancel();
            socket.Dispose();
        }
    }

    internal string[] CurrentUtterance()
    {
        lock(utteranceAudio)return utteranceAudio.ToArray();
    }

    void ClearUtterance()
    {
        transcribing=false;
        lock(utteranceAudio)utteranceAudio.Clear();
    }

    async Task Transmit(CancellationToken token)
    {
        var timer=System.Diagnostics.Stopwatch.StartNew();
        long next=0;
        while(!token.IsCancellationRequested)
        {
            if(!outbound.TryDequeue(out var data)){await Task.Delay(4,token).ConfigureAwait(false);continue;}
            if(data.StartsWith("{\"type\":\"input_audio_buffer.append",StringComparison.Ordinal))
            {
                int delay=(int)(next-timer.ElapsedMilliseconds);
                if(delay>0)await Task.Delay(delay,token).ConfigureAwait(false);
                lock(utteranceAudio)
                {
                    int limit=(transcribing?20:2)*Rate/Packet;
                    while(utteranceAudio.Count>=limit)utteranceAudio.Dequeue();
                    utteranceAudio.Enqueue(data);
                }
                next=Math.Max(next+(outbound.Count>10?16:20),timer.ElapsedMilliseconds+16);
            }
            await Send(data,token).ConfigureAwait(false);
            // Keep the receive loop alive until the service acknowledges session.close.
            if(data==CloseFrame)await Task.Delay(Timeout.Infinite,token).ConfigureAwait(false);
        }
    }
    Task Send(string s,CancellationToken token)=>socket.SendAsync(new ArraySegment<byte>(Encoding.UTF8.GetBytes(s)),WebSocketMessageType.Text,true,token);

    void Fill(float[] dst)
    {
        int i=0;
        while(i<dst.Length && playback.TryDequeue(out dst[i]))i++;
        if(i>0)Interlocked.Exchange(ref lastSample,System.Diagnostics.Stopwatch.GetTimestamp());
        if(i<dst.Length)Array.Clear(dst,i,dst.Length-i);
    }

    void BeginReply()
    {
        replyId=null;
        replyText.Clear();
        replyPending=true;
        receivingAudio=false;
        lastPacket=Time.realtimeSinceStartup;
    }

    bool CurrentReply(JObject msg)
    {
        string id=(string)msg["response_id"];
        if(pendingResult!=null || !replyPending)return false;
        if(string.IsNullOrEmpty(id))return true;
        replyId??=id;
        return id==replyId;
    }

    string SuppressedReason()=>
        pendingResult!=null?"等待角色切换，屏蔽回复":!replyPending?"没有待接收的回复，忽略":"回复 ID 不匹配，忽略";

    void PlayChunk(string encoded)
    {
        var audio=Convert.FromBase64String(encoded);
        for(int j=0;j+1<audio.Length;j+=2)playback.Enqueue((short)(audio[j]|audio[j+1]<<8)/32768f);
    }

    public void Tick(string speaker)
    {
        ProcessEvents(speaker);
        if(!disposed && Failure==null && (ready || string.IsNullOrEmpty(greeting)))Capture();
    }

    // Model speech and subtitles use the same response, including turns with no tool call.
    void ProcessEvents(string speaker)
    {
        if(!ready && Time.realtimeSinceStartup-began>15){Failure="豆包连接超时，请检查网络和密钥";return;}
        if(ready && speaker!=voice){voice=speaker;UpdateSession();}
        while(inbound.TryDequeue(out var raw))
        {
            var msg=JObject.Parse(raw);
            string type=(string)msg["type"];
            switch(type)
            {
                case "session.created":
                    Log.Write("← 豆包确认",type);
                    ready=true;
                    if(transferred)transferDeadline+=Time.realtimeSinceStartup;
                    while(preRoll.Count>0)outbound.Enqueue(preRoll.Dequeue());
                    if(!string.IsNullOrEmpty(greeting))
                    {
                        BeginReply();
                        QueueControl(JsonConvert.SerializeObject(new {type="speech_text_buffer.commit",text=greeting}));
                    }
                    break;
                case "session.updated":
                    if(updates>0)updates--;
                    Log.Write("← 豆包确认",$"{type}  未确认的更新={updates}");
                    if(updates==0 && pendingResult!=null)
                    {
                        QueueControl(pendingResult);
                        pendingResult=null;
                        BeginReply();
                    }
                    break;
                case "closed":case "session.closed":case "error":
                    // Renew a long-running idle connection. Never loop on startup/auth failures.
                    string code=(string)(msg["error"] as JObject)?["code"] ?? (string)msg["code"];
                    Log.Write("← 连接事件",$"{type}  code={code}");
                    SessionExpired=ready && Time.realtimeSinceStartup-began>60 &&
                        ((string)msg["type"]!="error" || code=="45000003");
                    Failure="豆包连接中断，请检查网络、音色和语音权限";return;
                case "conversation.item.input_audio_transcription.started":
                    transcribing=true;
                    Log.StartTranscript();
                    partial="";
                    break;
                case "conversation.item.input_audio_transcription.failed":
                    ClearUtterance();
                    transferred=false;
                    Log.Write("← 豆包转写失败",$"item_id={msg["item_id"]} code={(msg["error"] as JObject)?["code"]}");
                    partial="";
                    break;
                case "conversation.item.input_audio_transcription.delta":
                    partial=(string)msg["partial_transcript"] ?? partial+(string)msg["delta"];break;
                case "conversation.item.input_audio_transcription.completed":
                    var text=(string)msg["transcript"] ?? (string)msg["text"] ?? partial;
                    partial="";
                    Log.Transcribed((string)msg["item_id"],text,FinishingAction);
                    // Capture already suppresses speaker echo. A completed utterance can
                    // arrive while buffered audio is draining and must not be discarded.
                    if(FinishingAction || string.IsNullOrWhiteSpace(text)){ClearUtterance();break;}
                    if(AllowInterruption)while(playback.TryDequeue(out _)){}
                    if(!transferred)onSpeech?.Invoke(text);
                    ClearUtterance();
                    if(disposed)return; // A new session owns this turn, including its actions.
                    transferred=false;
                    ConversationVisible=true;
                    turns.TraderContext(Caption);
                    turns.Begin((string)msg["item_id"],text);
                    BeginReply();
                    break;
                case "response.function_call_arguments.done":
                    Log.Tools(msg["items"] as JArray);
                    var result=turns.Answer(msg["items"] as JArray);
                    if(result==null){Log.Write("Unity 忽略函数",turns.IgnoredReason);break;}
                    if(updates>0)
                    {
                        Log.Write("Unity 等待角色切换","收到 session.updated 后回传函数结果");
                        pendingResult=result;
                        BeginReply();
                        break;
                    }
                    BeginReply();
                    QueueControl(result);
                    break;
                case "response.output_text.delta":
                    Log.Reply(type,msg,null);
                    if(!CurrentReply(msg))break;
                    replyText.Append((string)msg["delta"]);
                    Caption=replyText.ToString();
                    break;
                case "response.output_text.done":
                    bool show=CurrentReply(msg);
                    Log.Reply(type,msg,show?null:SuppressedReason());
                    if(!show)break;
                    string transcript=(string)msg["text"];
                    if(!string.IsNullOrWhiteSpace(transcript))Caption=transcript.Trim();
                    turns.FinishDirectReply();
                    break;
                case "response.output_audio.delta":
                    Log.Reply(type,msg,null);
                    string audio=(string)msg["delta"];
                    if(string.IsNullOrEmpty(audio) || !CurrentReply(msg))break;
                    receivingAudio=true;
                    lastPacket=Time.realtimeSinceStartup;
                    PlayChunk(audio);
                    break;
                case "response.output_audio.done":
                    bool play=CurrentReply(msg);
                    Log.Reply(type,msg,play?null:SuppressedReason());
                    if(play)
                    {
                        turns.FinishDirectReply();
                        replyPending=receivingAudio=false;
                    }
                    break;
            }
        }
        if(!ready)return;
        if(transferred && Time.realtimeSinceStartup>transferDeadline)
        {
            transferred=false;
            Log.Write("Unity 转交超时","恢复实时输入");
        }
        if(pendingResult!=null && Time.realtimeSinceStartup-lastPacket>6)
        {
            Failure="豆包切换角色超时，请按 V 重试";
            return;
        }
        if(replyPending && Time.realtimeSinceStartup-lastPacket>12)
            replyPending=receivingAudio=false;
    }

    void Capture()
    {
        if(!mic)
        {
            if(Microphone.devices.Length==0){Failure="没有找到麦克风";return;}
            mic=Microphone.Start(null,true,2,Rate);read=0;
            if(!mic || mic.channels!=1 || mic.frequency!=Rate){Failure="麦克风需要支持单声道 16 kHz";return;}
        }
        int position=Microphone.GetPosition(null);
        if(position<0){Failure="麦克风不可用";return;}
        int available=(position-read+mic.samples)%mic.samples;
        // Keep the service's 20 ms cadence, but don't send loudspeaker echo as a new turn.
        bool silence=transferred || FinishingAction || ProtectSpeech;
        Log.Input(silence,FinishingAction,ready);
        if(silence)Array.Clear(pcm,0,pcm.Length);
        while(available>=Packet)
        {
            if(!silence){mic.GetData(input,read);Log.Signal(input);}
            read=(read+Packet)%mic.samples;available-=Packet;
            if((transferred && (!ready || outbound.Count>5)) || outbound.Count>PreRollPackets+15)continue;
            for(int i=0;!silence && i<Packet;i++)
            {
                short n=(short)(Mathf.Clamp(input[i],-1,1)*32767);
                pcm[2*i]=(byte)n;pcm[2*i+1]=(byte)(n>>8);
            }
            string packet="{\"type\":\"input_audio_buffer.append\",\"audio\":\""+Convert.ToBase64String(pcm)+"\"}";
            if(ready)outbound.Enqueue(packet);
            else
            {
                // Keep only the last three seconds in memory during the initial handshake.
                if(preRoll.Count>=PreRollPackets)preRoll.Dequeue();
                preRoll.Enqueue(packet);
            }
        }
    }

    void EndMic()
    {
        if(!mic)return;
        Microphone.End(null);UnityEngine.Object.Destroy(mic);mic=null;
    }
    const string CloseFrame="{\"type\":\"session.close\"}";
    public void Dispose()
    {
        if(disposed)return;
        disposed=true;
        Log.Close(Failure);
        EndMic();
        preRoll.Clear();
        ClearUtterance();
        while(outbound.TryDequeue(out _)){}
        if(ready && !stop.IsCancellationRequested)
        {
            outbound.Enqueue(CloseFrame);
            stop.CancelAfter(1500);
        }
        else stop.Cancel();
        if(output && output.clip==stream){output.Stop();output.clip=null;}
        UnityEngine.Object.Destroy(stream);
    }
}

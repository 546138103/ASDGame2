using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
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
    readonly CancellationTokenSource stop=new();
    readonly ConcurrentQueue<string> inbound=new(),outbound=new();
    readonly ConcurrentQueue<float> playback=new();
    readonly List<string> heldAudio=new();
    readonly float[] input=new float[Packet];
    readonly byte[] pcm=new byte[Packet*2];
    readonly AudioSource output;
    readonly AudioClip stream;
    readonly ShopTurns shop;
    readonly string greeting;
    AudioClip mic;
    string partial="",context,voice;
    bool muted,ready,allowAudio,checkingText;
    volatile bool disposed;
    float began;
    int read;
    public bool Connected=>ready;
    public string Failure {get; private set;}
    public string Caption {get; private set;}
    public string Status=>!ready?"正在连接豆包…":partial.Length>0?"正在听你说话…":"直接说话    V 关闭语音";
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
        Func<ParkShopDialogue.Intent,string> reply=null,string greeting=null)
    {
        if(string.IsNullOrWhiteSpace(key))throw new ArgumentException(nameof(key));
        output=sink;
        context=prompt;
        voice=speaker;
        if(reply!=null)shop=new ShopTurns(reply);
        Caption=this.greeting=greeting;
        socket.Options.Proxy=System.Net.WebRequest.DefaultWebProxy;
        socket.Options.SetRequestHeader("X-Api-Key",key);
        stream=AudioClip.Create("Seeduplex",24000,1,24000,true,Fill);
        output.clip=stream;output.loop=true;output.Play();
        began=Time.realtimeSinceStartup;
        _=Run(stop.Token);
    }

    internal static string Config(string type,string prompt,string speaker,bool merchant)
    {
        return JsonConvert.SerializeObject(new {type="session."+type,session=new {
            model="1.2.6.1",instructions=prompt,
            audio=new {input=new {format=new {type="pcm",rate=Rate}},
                output=new {format=new {type="pcm_s16le",rate=24000},voice=speaker}},
            tools=merchant?new[]{ShopTurns.Tool}:Array.Empty<object>()
        }});
    }

    async Task Run(CancellationToken token)
    {
        try
        {
            await socket.ConnectAsync(new Uri(Endpoint),token).ConfigureAwait(false);
            await Send(Config("create",context,voice,shop!=null),token).ConfigureAwait(false);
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
                next=Math.Max(next+20,timer.ElapsedMilliseconds+16);
            }
            await Send(data,token).ConfigureAwait(false);
            // Keep the receive loop alive until the service acknowledges session.close.
            if(data==CloseFrame)await Task.Delay(Timeout.Infinite,token).ConfigureAwait(false);
        }
    }
    Task Send(string s,CancellationToken token)=>socket.SendAsync(new ArraySegment<byte>(Encoding.UTF8.GetBytes(s)),WebSocketMessageType.Text,true,token);

    void Fill(float[] dst)
    {
        for(int i=0;i<dst.Length;i++)if(!playback.TryDequeue(out dst[i]))dst[i]=0;
    }

    void ClearVoice()
    {
        while(playback.TryDequeue(out _)){}
        heldAudio.Clear();
        checkingText=allowAudio=false;
    }

    void PlayChunk(string encoded)
    {
        var audio=Convert.FromBase64String(encoded);
        for(int j=0;j+1<audio.Length;j+=2)playback.Enqueue((short)(audio[j]|audio[j+1]<<8)/32768f);
    }

    // The service can start TTS before it finishes the text. Never play an unsolicited
    // shop answer or a clue that hasn't been released by the local story.
    internal static bool Approved(string line,string text)
    {
        if(string.IsNullOrWhiteSpace(line) || string.IsNullOrWhiteSpace(text))return false;
        foreach(var word in new[]{"蟋蟀","彩棚","赚钱","捉虫","宝藏在","宝箱在","东南","西南","地图","探测器","金币","已经买","买好了"})
            if(text.Contains(word) && !line.Contains(word))return false;
        return true;
    }

    public string Tick(string prompt,string speaker,bool pause=false)
    {
        var text=ProcessEvents(prompt,speaker,pause);
        if(ready && !muted && Failure==null)Capture();
        return text;
    }

    string ProcessEvents(string prompt,string speaker,bool pause)
    {
        if(!ready && Time.realtimeSinceStartup-began>15){Failure="豆包连接超时，请检查网络和密钥";return null;}
        string final=null;
        while(inbound.TryDequeue(out var raw))
        {
            var msg=JObject.Parse(raw);
            switch((string)msg["type"])
            {
                case "session.created":
                    ready=true;
                    if(!string.IsNullOrEmpty(greeting))
                    {
                        allowAudio=true;
                        outbound.Enqueue(JsonConvert.SerializeObject(new {type="speech_text_buffer.commit",text=greeting}));
                    }
                    break;
                case "closed":case "session.closed":case "error":
                    Failure="豆包连接中断，请检查网络、音色和语音权限";return null;
                case "response.output_audio.delta":
                    string audio=(string)msg["delta"];
                    if(muted || pause || string.IsNullOrEmpty(audio))break;
                    if(shop==null || allowAudio)PlayChunk(audio);
                    else if(checkingText && heldAudio.Count<128)heldAudio.Add(audio);
                    break;
                case "conversation.item.input_audio_transcription.started":
                    partial="";
                    ClearVoice();
                    shop?.Begin((string)msg["item_id"]);
                    break;
                case "conversation.item.input_audio_transcription.delta":
                    partial=(string)msg["partial_transcript"] ?? partial+(string)msg["delta"];break;
                case "conversation.item.input_audio_transcription.completed":
                    if(!muted && !pause)final=(string)msg["transcript"] ?? (string)msg["text"] ?? partial;
                    partial="";break;
                case "response.function_call_arguments.done" when shop!=null:
                    var result=shop.Answer(msg["items"] as JArray);
                    if(result==null)break;
                    Caption=shop.Line;
                    checkingText=true;
                    outbound.Enqueue(result);
                    break;
                case "response.output_text.done" when shop!=null && checkingText:
                    checkingText=false;
                    allowAudio=Approved(Caption,(string)msg["text"]);
                    if(allowAudio)foreach(var chunk in heldAudio)PlayChunk(chunk);
                    heldAudio.Clear();
                    break;
                case "response.done" when shop!=null:
                    if(shop.Line==null && !allowAudio)Caption="可以再说一遍吗？";
                    allowAudio=false;
                    break;
            }
        }
        if(!ready)return null;
        if(pause!=muted)
        {
            muted=pause;
            outbound.Enqueue(muted?"{\"type\":\"input_audio_mute.commit\"}":"{\"type\":\"input_audio_unmute.commit\"}");
            if(muted){EndMic();ClearVoice();}
        }
        if(muted)return null;
        if(prompt!=context || speaker!=voice)
        {
            if(speaker!=voice)ClearVoice();
            context=prompt;voice=speaker;
            outbound.Enqueue(Config("update",context,voice,shop!=null));
        }
        return final;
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
        while(available>=Packet)
        {
            mic.GetData(input,read);read=(read+Packet)%mic.samples;available-=Packet;
            if(outbound.Count>15)continue;
            for(int i=0;i<Packet;i++)
            {
                short n=(short)(Mathf.Clamp(input[i],-1,1)*32767);
                pcm[2*i]=(byte)n;pcm[2*i+1]=(byte)(n>>8);
            }
            outbound.Enqueue("{\"type\":\"input_audio_buffer.append\",\"audio\":\""+Convert.ToBase64String(pcm)+"\"}");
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
        EndMic();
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

using System;
using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

// Seeduplex 3.0: JSON text frames. Only the main thread accesses the microphone.
public sealed class DoubaoRealtime : IDisposable
{
    const string Endpoint="wss://openspeech.bytedance.com/api/v3/duplex/realtime/dialogue";
    const int Rate=16000, Packet=320;
    [Serializable] class Message
    {
        public string type="",transcript="",delta="",text="",partial_transcript="";
    }
    readonly ClientWebSocket socket=new();
    readonly CancellationTokenSource stop=new();
    readonly ConcurrentQueue<string> inbound=new(),outbound=new();
    readonly ConcurrentQueue<float> playback=new();
    readonly float[] input=new float[Packet];
    readonly byte[] pcm=new byte[Packet*2];
    readonly AudioSource output;
    readonly AudioClip stream;
    AudioClip mic;
    string partial="",context;
    bool muted,ready,disposed;
    float began;
    int read;
    public bool Connected=>ready;
    public string Failure {get; private set;}
    public static string Key => Environment.GetEnvironmentVariable("DOUBAO_SPEECH_API_KEY") ??
        Environment.GetEnvironmentVariable("DOUBAO_SPEECH_API_KEY",EnvironmentVariableTarget.User) ??
        Environment.GetEnvironmentVariable("ARK_API_KEY") ??
        Environment.GetEnvironmentVariable("ARK_API_KEY",EnvironmentVariableTarget.User);

    public DoubaoRealtime(AudioSource sink,string key,string prompt)
    {
        output=sink;
        stream=AudioClip.Create("Seeduplex",24000,1,24000,true,Fill);
        output.clip=stream;output.loop=true;output.Play();
        context=prompt;
        socket.Options.SetRequestHeader("X-Api-Key",key);
        began=Time.realtimeSinceStartup;
        _=Run(stop.Token);
    }

    static string Config(string type,string prompt)
    {
        string s=prompt.Replace("\\","\\\\").Replace("\"","\\\"").Replace("\n"," ").Replace("\r"," ");
        return "{\"type\":\"session."+type+"\",\"session\":{\"model\":\"1.2.6.1\",\"instructions\":\""+s+
          "\",\"audio\":{\"input\":{\"format\":{\"type\":\"pcm\",\"rate\":16000}},"+
          "\"output\":{\"format\":{\"type\":\"pcm\",\"rate\":24000},\"voice\":\"zh_female_vv_jupiter_bigtts\"}}}}";
    }

    async Task Run(CancellationToken token)
    {
        try
        {
            await socket.ConnectAsync(new Uri(Endpoint),token).ConfigureAwait(false);
            await Send(Config("create",context),token).ConfigureAwait(false);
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
                inbound.Enqueue(Encoding.UTF8.GetString(bytes.GetBuffer(),0,(int)bytes.Length));
                bytes.SetLength(0);
            }
        }
        catch(Exception) { /* UI reports failure without headers or audio. */ }
        finally { if(!token.IsCancellationRequested)inbound.Enqueue("{\"type\":\"closed\"}"); }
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
        }
    }
    Task Send(string s,CancellationToken token)=>socket.SendAsync(new ArraySegment<byte>(Encoding.UTF8.GetBytes(s)),WebSocketMessageType.Text,true,token);

    void Fill(float[] dst)
    {
        for(int i=0;i<dst.Length;i++)if(!playback.TryDequeue(out dst[i]))dst[i]=0;
    }

    public string Tick(string prompt,bool pause)
    {
        if(!ready && Time.realtimeSinceStartup-began>15){Failure="豆包连接超时，请检查网络和密钥";return null;}
        string final=null;
        while(inbound.TryDequeue(out var raw))
        {
            Message msg=JsonUtility.FromJson<Message>(raw);
            switch(msg.type)
            {
                case "session.created":ready=true;break;
                case "closed":case "session.closed":case "error":Failure="豆包连接中断，请检查语音权限和密钥";return null;
                case "response.output_audio.delta":
                    if(muted || pause || string.IsNullOrEmpty(msg.delta))break;
                    var audio=Convert.FromBase64String(msg.delta);
                    for(int j=0;j+1<audio.Length;j+=2)playback.Enqueue((short)(audio[j]|audio[j+1]<<8)/32768f);
                    break;
                case "conversation.item.input_audio_transcription.started":
                    partial="";while(playback.TryDequeue(out _)){}break;
                case "conversation.item.input_audio_transcription.delta":
                    partial=!string.IsNullOrEmpty(msg.partial_transcript)?msg.partial_transcript:partial+msg.delta;break;
                case "conversation.item.input_audio_transcription.completed":
                    if(!muted && !pause)final=!string.IsNullOrEmpty(msg.transcript)?msg.transcript:!string.IsNullOrEmpty(msg.text)?msg.text:partial;
                    partial="";break;
            }
        }
        if(!ready)return null;
        if(pause!=muted)
        {
            muted=pause;
            while(outbound.TryDequeue(out _)){}
            outbound.Enqueue(muted?"{\"type\":\"input_audio_mute.commit\"}":"{\"type\":\"input_audio_unmute.commit\"}");
            if(muted){EndMic();while(playback.TryDequeue(out _)){}}
        }
        if(muted)return null;
        if(prompt!=context){context=prompt;outbound.Enqueue(Config("update",context));}
        if(!mic)
        {
            if(Microphone.devices.Length==0){Failure="没有找到麦克风";return null;}
            mic=Microphone.Start(null,true,2,Rate);read=0;
            if(!mic || mic.channels!=1 || mic.frequency!=Rate){Failure="麦克风需要支持单声道 16 kHz";return null;}
        }
        int available=(Microphone.GetPosition(null)-read+mic.samples)%mic.samples;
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
        return final;
    }

    void EndMic()
    {
        if(!mic)return;
        Microphone.End(null);UnityEngine.Object.Destroy(mic);mic=null;
    }
    public void Dispose()
    {
        if(disposed)return;
        disposed=true;EndMic();stop.Cancel();socket.Abort();socket.Dispose();
        if(output){output.Stop();output.clip=null;}
        UnityEngine.Object.Destroy(stream);
        stop.Dispose();
    }
}

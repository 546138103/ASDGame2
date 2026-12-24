using System;
using System.Collections.Concurrent;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

// 网络层只传输音频和文本。三个接口各自鉴权，不接触场景或执行动作。
internal interface IParkSpeech
{
    Task<JObject> Recognize(BlockingCollection<byte[]> frames,CancellationToken token,Action tailSent);
    Task<JObject> Chat(JObject body,CancellationToken token);
    Task<float[]> Synthesize(string line,string voice,CancellationToken token);
}

internal sealed class DoubaoSpeech : IParkSpeech
{
    public const int Rate=16000;
    const string AsrUrl="wss://openspeech.bytedance.com/api/v3/sauc/bigmodel_async";
    const string ChatUrl="https://ark.cn-beijing.volces.com/api/v3/chat/completions";
    const string TtsUrl="https://openspeech.bytedance.com/api/v3/tts/unidirectional";
    static readonly HttpClient Http=new(new HttpClientHandler {AllowAutoRedirect=false,Proxy=WebRequest.DefaultWebProxy});
    readonly string speechKey=Key("HUOSHAN_YINQING_API_KEY");
    readonly string textKey=Key("HUOSHAN_FANGZHOU_API_KEY");
    internal bool CanSynthesize=>speechKey!=null;
    internal bool Configured=>CanSynthesize && textKey!=null;
    static string Key(string name)
    {
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
        string saved=Environment.GetEnvironmentVariable(name,EnvironmentVariableTarget.User);
        if(!string.IsNullOrWhiteSpace(saved))return saved.Trim();
#endif
        string value=Environment.GetEnvironmentVariable(name);
        return string.IsNullOrWhiteSpace(value)?null:value.Trim();
    }

    async Task<string> Post(string url,JObject body,CancellationToken token)
    {
        using var request=new HttpRequestMessage(HttpMethod.Post,url);
        if(url==ChatUrl)
            request.Headers.Authorization=new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer",textKey);
        else
        {
            request.Headers.Add("X-Api-Key",speechKey);
            request.Headers.Add("X-Api-Resource-Id","seed-tts-2.0");
            request.Headers.Add("X-Api-Request-Id",Guid.NewGuid().ToString());
        }
        request.Content=new StringContent(body.ToString(Formatting.None),Encoding.UTF8,"application/json");
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(18000);
        using var response=await Http.SendAsync(request,timeout.Token).ConfigureAwait(false);
        if(!response.IsSuccessStatusCode)throw new InvalidDataException("HTTP "+(int)response.StatusCode);
        return await response.Content.ReadAsStringAsync().ConfigureAwait(false);
    }

    public async Task<JObject> Chat(JObject body,CancellationToken token)
    {
        var json=await Post(ChatUrl,body,token).ConfigureAwait(false);
        return JObject.Parse(json);
    }

    internal static ParkReply ReadReply(JObject response)
    {
        var choice=response["choices"]?.First;
        var message=choice?["message"];
        if((string)choice?["finish_reason"]!="stop" || message?["content"]?.Type!=JTokenType.String)
            throw new JsonException("模型没有返回完整回复");
        return ParkReply.Parse((string)message["content"]);
    }

    // TTS 每行一个 JSON，data 是 Base64 编码的单声道 PCM。等待结束标记后才交给 Unity 播放。
    public async Task<float[]> Synthesize(string line,string voice,CancellationToken token)
    {
        var body=JObject.FromObject(new {req_params=new {text=line,speaker=voice,audio_params=new {format="pcm",sample_rate=Rate}}});
        var data=await Post(TtsUrl,body,token).ConfigureAwait(false);
        return ReadPcm(data);
    }

    internal static float[] ReadPcm(string data)
    {
        using var lines=new StringReader(data);
        using var pcm=new MemoryStream();
        bool done=false;
        while(lines.ReadLine() is string row)
        {
            if(string.IsNullOrWhiteSpace(row))continue;
            var part=JObject.Parse(row);
            int code=(int?)part["code"]??-1;
            if(code!=0 && code!=20000000)throw new InvalidDataException("TTS "+code);
            if(part["data"]?.Type==JTokenType.String)
            {
                var block=Convert.FromBase64String((string)part["data"]);
                pcm.Write(block,0,block.Length);
            }
            if(code==20000000){done=true;break;}
        }
        if(!done || pcm.Length<2 || pcm.Length%2!=0)throw new InvalidDataException("TTS 音频不完整");
        byte[] bytes=pcm.GetBuffer();
        var samples=new float[pcm.Length/2];
        for(int i=0;i<samples.Length;i++)samples[i]=(short)(bytes[2*i]|bytes[2*i+1]<<8)/32768f;
        return samples;
    }

    // ASR 二进制协议。四字节头、带符号大端序号、压缩后的长度、gzip 数据。
    internal static byte[] Frame(int sequence,byte[] data)
    {
        using var packet=new MemoryStream();
        using var writer=new BinaryWriter(packet);
        bool config=sequence==1;
        writer.Write((byte)0x11);
        writer.Write((byte)(config?0x11:sequence<0?0x23:0x21));
        writer.Write((byte)(config?0x11:0x01));
        writer.Write((byte)0);
        writer.Write(IPAddress.HostToNetworkOrder(sequence));
        writer.Write(0);
        using(var gzip=new GZipStream(packet,CompressionLevel.Fastest,true))gzip.Write(data,0,data.Length);
        packet.Position=8;
        writer.Write(IPAddress.HostToNetworkOrder((int)packet.Length-12));
        return packet.ToArray();
    }

    static async Task Upload(ClientWebSocket socket,BlockingCollection<byte[]> frames,CancellationToken token,Action tailSent)
    {
        Task Send(int seq,byte[] data)=>socket.SendAsync(new ArraySegment<byte>(Frame(seq,data)),WebSocketMessageType.Binary,true,token);
        var spec=new {
            user=new {uid="park"},audio=new {format="pcm",codec="raw",rate=Rate,bits=16,channel=1},
            request=new {model_name="bigmodel",enable_itn=true,enable_punc=true,show_utterances=true}
        };
        await Send(1,Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(spec))).ConfigureAwait(false);
        int index=2;
        // 留一帧给负序号尾包；说话时其余帧同步上传。
        byte[] pending=null;
        foreach(var chunk in frames.GetConsumingEnumerable(token))
        {
            if(pending!=null)await Send(index++,pending).ConfigureAwait(false);
            pending=chunk;
        }
        if(pending==null)throw new InvalidDataException("ASR 无音频");
        await Send(-index,pending).ConfigureAwait(false);
        tailSent();
    }

    internal static JObject Decode(byte[] data,out bool final)
    {
        if(data.Length<8 || data[0]>>4!=1)throw new InvalidDataException("ASR 帧无效");
        int type=data[1]>>4,flags=data[1]&15;
        final=(flags&2)!=0;
        int offset=(data[0]&15)*4+((flags&1)!=0?4:0)+((flags&4)!=0?4:0);
        if(offset<4 || offset>data.Length-4)throw new InvalidDataException("ASR 帧头无效");
        int size=IPAddress.NetworkToHostOrder(BitConverter.ToInt32(data,offset));
        if(type==15)throw new InvalidDataException("ASR "+size);
        if(type!=9 || size<=0 || size!=data.Length-offset-4)throw new InvalidDataException("ASR 帧不完整");
        using var payload=new MemoryStream(data,offset+4,size,false);
        using var gzip=(data[2]&15)==1?new GZipStream(payload,CompressionMode.Decompress):null;
        using var reader=new StreamReader((Stream)gzip??payload,Encoding.UTF8);
        var result=JObject.Parse(reader.ReadToEnd());
        int code=(int?)result["code"]??0;
        if(code!=0 && code!=20000000)throw new InvalidDataException("ASR "+code);
        return result;
    }

    static async Task<JObject> Receive(ClientWebSocket socket,CancellationToken token)
    {
        var buffer=new ArraySegment<byte>(new byte[8192]);
        while(true)
        {
            using var packet=new MemoryStream();
            WebSocketReceiveResult read;
            do
            {
                read=await socket.ReceiveAsync(buffer,token).ConfigureAwait(false);
                if(read.MessageType!=WebSocketMessageType.Binary || packet.Length+read.Count>1048576)
                    throw new InvalidDataException("ASR 响应异常");
                packet.Write(buffer.Array,0,read.Count);
            }while(!read.EndOfMessage);
            // result 存放了孩子说话的临时转写，完成后清空。只允许最后一包进入文本模型。
            var result=Decode(packet.ToArray(),out bool final);
            if(final)return result;
        }
    }

    public async Task<JObject> Recognize(BlockingCollection<byte[]> frames,CancellationToken token,Action tailSent)
    {
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(32000);
        using var socket=new ClientWebSocket();
        socket.Options.Proxy=WebRequest.DefaultWebProxy;
        socket.Options.SetRequestHeader("X-Api-Key",speechKey);
        socket.Options.SetRequestHeader("X-Api-Resource-Id","volc.seedasr.sauc.duration");
        socket.Options.SetRequestHeader("X-Api-Request-Id",Guid.NewGuid().ToString());
        await socket.ConnectAsync(new Uri(AsrUrl),timeout.Token).ConfigureAwait(false);
        var receive=Receive(socket,timeout.Token);
        var send=Task.Run(()=>Upload(socket,frames,timeout.Token,tailSent),timeout.Token);
        try
        {
            var first=await Task.WhenAny(send,receive).ConfigureAwait(false);
            await first.ConfigureAwait(false);
            if(first==receive && !frames.IsAddingCompleted)throw new InvalidDataException("ASR 提前结束");
            await send.ConfigureAwait(false);
            return await receive.ConfigureAwait(false);
        }
        finally
        {
            timeout.Cancel();
            socket.Abort();
            try{await Task.WhenAll(send,receive).ConfigureAwait(false);}catch{ /* 主请求已报告错误。 */ }
        }
    }
}

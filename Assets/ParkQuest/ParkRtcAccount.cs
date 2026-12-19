#if UNITY_EDITOR_WIN
using System;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

// Trusted development PC only. Never bundle cloud signing credentials in a player.
internal sealed class ParkRtcAccount
{
    const string Host="rtc.volcengineapi.com", User="Explorer", Bot="ParkShop";
    static readonly HttpClient Client=new(new HttpClientHandler{AllowAutoRedirect=false})
        {Timeout=TimeSpan.FromSeconds(7)};
    static string Read(string key)=>(Environment.GetEnvironmentVariable(key,EnvironmentVariableTarget.User)
        ?? Environment.GetEnvironmentVariable(key))?.Trim();
    public readonly string app=Read("VOLC_RTC_APP_ID"), room="park_"+Guid.NewGuid().ToString("N");
    readonly string key=Read("VOLC_RTC_APP_KEY"), access=Read("VOLC_ACCESSKEY"), secret=Read("VOLC_SECRETKEY");
    public bool Ready=>!string.IsNullOrEmpty(app) && !string.IsNullOrEmpty(key) &&
        !string.IsNullOrEmpty(access) && !string.IsNullOrEmpty(secret);
    static byte[] Utf(string value)=>Encoding.UTF8.GetBytes(value);
    static byte[] Sign(byte[] key,byte[] bytes)
    {
        using var mac=new HMACSHA256(key);
        return mac.ComputeHash(bytes);
    }
    static string Hex(byte[] bytes)=>BitConverter.ToString(bytes).Replace("-","").ToLowerInvariant();

    // RTC Token v001. Byte arrays and privilege IDs use little-endian 16-bit prefixes.
    public string Token()
    {
        using var buf=new MemoryStream();
        using var w=new BinaryWriter(buf);
        void Bytes(byte[] bytes){w.Write((ushort)bytes.Length);w.Write(bytes);}
        uint now=(uint)DateTimeOffset.UtcNow.ToUnixTimeSeconds(),expires=now+300;
        var nonce=new byte[4];
        using(var rng=RandomNumberGenerator.Create())rng.GetBytes(nonce);
        w.Write(nonce);w.Write(now);w.Write(expires);
        Bytes(Utf(room));Bytes(Utf(User));
        w.Write((ushort)5);
        for(ushort i=0;i<5;i++){w.Write(i);w.Write(expires);}
        byte[] payload=buf.ToArray();
        buf.SetLength(0);buf.Position=0;
        Bytes(payload);Bytes(Sign(Utf(key),payload));
        return "001"+app+Convert.ToBase64String(buf.ToArray());
    }

    public JObject Request(bool start,string model,string speaker,string welcome)
    {
        var request=new JObject{{"AppId",app},{"RoomId",room},{"TaskId",room}};
        if(!start)return request;
        var tool=new {
            type="function",function=new {
                name="shop_turn",description="每轮判断孩子这句话的唯一意图，由游戏给出商人的回答。",
                parameters=new {type="object",properties=new {
                    intent=new {type="string",@enum=Enum.GetNames(typeof(ParkShopDialogue.Intent))}
                },required=new[]{"intent"}}
            }
        };
        request["Config"]=JObject.FromObject(new {
            ASRConfig=new {Provider="volcano",ProviderParams=new {Mode="bigmodel",StreamMode=2,
                Credential=new {ApiResourceId="volc.seedasr.sauc.duration"},VolcanoASRParameters="{}"}},
            LLMConfig=new {Mode="ArkV3",ModelName=model,ThinkingType="disabled",HistoryLength=8,
                SystemMessages=new[]{ParkShopDialogue.Instructions},Tools=new[]{tool},EnableParallelToolCalls=false},
            TTSConfig=new {Provider="volcano_bidirection",ProviderParams=new {
                Credential=new {ResourceId="seed-tts-2.0"},
                VolcanoTTSParameters=JsonConvert.SerializeObject(new {req_params=new {speaker,audio_params=new {speech_rate=-5}}})}},
            SubtitleConfig=new {DisableRTSSubtitle=false,SubtitleMode=1},InterruptMode=0
        });
        request["AgentConfig"]=JObject.FromObject(new {UserId=Bot,TargetUserId=new[]{User},
            WelcomeMessage=welcome,IdleTimeout=5});
        return request;
    }

    // A nonempty result is a sanitized error. Never log the response body, requests or transcripts.
    public async Task<string> Call(bool start,string model="",string speaker="",string welcome="")
    {
        try
        {
            string query="Action="+(start?"Start":"Stop")+"VoiceChat&Version=2025-06-01";
            string stamp=DateTime.UtcNow.ToString("yyyyMMdd'T'HHmmss'Z'",System.Globalization.CultureInfo.InvariantCulture);
            string day=stamp.Substring(0,8),scope=day+"/cn-north-1/rtc/request";
            byte[] body=Utf(Request(start,model,speaker,welcome).ToString(Formatting.None));
            using var sha=SHA256.Create();
            string hash=Hex(sha.ComputeHash(body));
            const string names="content-type;host;x-content-sha256;x-date";
            string headers=$"content-type:application/json\nhost:{Host}\nx-content-sha256:{hash}\nx-date:{stamp}\n";
            string canonical=$"POST\n/\n{query}\n{headers}\n{names}\n{hash}";
            string input=$"HMAC-SHA256\n{stamp}\n{scope}\n"+Hex(sha.ComputeHash(Utf(canonical)));
            byte[] signing=Utf(secret);
            foreach(var part in scope.Split('/'))signing=Sign(signing,Utf(part));
            string sig=Hex(Sign(signing,Utf(input)));
            using var req=new HttpRequestMessage(HttpMethod.Post,"https://"+Host+"/?"+query);
            req.Content=new ByteArrayContent(body);
            req.Content.Headers.ContentType=new System.Net.Http.Headers.MediaTypeHeaderValue("application/json");
            req.Headers.Add("X-Date",stamp);
            req.Headers.Add("X-Content-Sha256",hash);
            req.Headers.TryAddWithoutValidation("Authorization",$"HMAC-SHA256 Credential={access}/{scope}, SignedHeaders={names}, Signature={sig}");
            using var response=await Client.SendAsync(req).ConfigureAwait(false);
            var json=JObject.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
            var code=(string)json["ResponseMetadata"]?["Error"]?["Code"];
            if(code!=null && System.Text.RegularExpressions.Regex.IsMatch(code,@"^[\w.\-]{1,72}$"))return code;
            return response.IsSuccessStatusCode && json["ResponseMetadata"]!=null && code==null ? null : "HTTP "+(int)response.StatusCode;
        }
        catch(Exception){return "网络或鉴权请求失败";}
    }
}
#endif

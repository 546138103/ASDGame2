using System;
using System.Collections.Generic;
using System.Text;
using Newtonsoft.Json.Linq;
using UnityEngine;
#if UNITY_EDITOR_WIN
using System.Runtime.InteropServices;
using System.Threading.Tasks;
#endif

internal sealed class ParkMerchantRtc : IDisposable
{
    public string Caption {get;private set;}
    public string Status {get;private set;}="正在连接装备商人…";
    public string Error {get;private set;}
    public bool Connected {get;private set;}
    public int Turns {get;private set;}
    readonly Func<ParkShopDialogue.Intent,string> reply;
    readonly HashSet<string> seen=new();
    float lastActivity;
    bool disposed;

    public ParkMerchantRtc(Func<ParkShopDialogue.Intent,string> reply,string welcome)
    {
        this.reply=reply;
        Caption=welcome;
    }
    public static bool Configured
    {
        get
        {
#if UNITY_EDITOR_WIN
            return new ParkRtcAccount().Ready;
#else
            return false;
#endif
        }
    }
    public static byte[] Packet(string tag,string text)
    {
        byte[] json=Encoding.UTF8.GetBytes(text),data=new byte[8+json.Length];
        Encoding.ASCII.GetBytes(tag,0,4,data,0);
        for(int i=0;i<4;i++)data[7-i]=(byte)(json.Length>>(8*i));
        Buffer.BlockCopy(json,0,data,8,json.Length);
        return data;
    }

    // RTC callbacks carry a 4-byte tag, big-endian byte count and UTF-8 JSON.
    internal byte[] Receive(byte[] bytes,int size)
    {
        if(disposed || size<8 || size>bytes.Length || size>65536)return null;
        int len=0;
        for(int i=4;i<8;i++)len=(len<<8)|bytes[i];
        if(len!=size-8)return null;
        string tag=Encoding.ASCII.GetString(bytes,0,4);
        if(tag!="tool" && tag!="subv")return null;
        try
        {
            var data=JObject.Parse(Encoding.UTF8.GetString(bytes,8,len));
            if(tag=="subv")
            {
                if(data["data"] is JArray lines)
                foreach(var line in lines)
                {
                    string text=(string)line["text"];
                    if(string.IsNullOrWhiteSpace(text))continue;
                    if((string)line["userId"]=="Explorer")
                    {
                        lastActivity=Time.realtimeSinceStartup;
                        Status="听到了，正在想…";
                    }
                    if((string)line["userId"]=="ParkShop")Status="正在对话    V 结束";
                }
                return null;
            }
            var call=(data["tool_calls"] as JArray)?[0];
            string id=(string)call?["id"];
            if(string.IsNullOrWhiteSpace(id) || seen.Contains(id) ||
                (string)call["function"]?["name"]!="shop_turn")return null;
            var args=call["function"]["arguments"];
            var obj=args is JObject value?value:JObject.Parse((string)args??"{}");
            string intent=(string)obj["intent"];
            if(!Enum.TryParse(intent,true,out ParkShopDialogue.Intent action) || !Enum.IsDefined(typeof(ParkShopDialogue.Intent),action) ||
                !string.Equals(intent,action.ToString(),StringComparison.OrdinalIgnoreCase))return null;
            seen.Add(id);
            lastActivity=Time.realtimeSinceStartup;
            Turns++;
            Caption=reply(action);
            Status="正在对话    V 结束";
            // Speak the approved game line directly. Never use generated arguments as dialogue.
            return Packet("ctrl",new JObject{{"Command","ExternalTextToSpeech"},{"Message",Caption},
                {"InterruptMode",2}}.ToString(Newtonsoft.Json.Formatting.None));
        }
        catch(Newtonsoft.Json.JsonException){return null;}
        catch(InvalidCastException){return null;}
        catch(ArgumentException){return null;}
        catch(InvalidOperationException){return null;}
    }

#if UNITY_EDITOR_WIN
    const string Plugin="ParkRtc";
    [DllImport(Plugin)] static extern int ParkOpen(string app,string room,string token,
        [MarshalAs(UnmanagedType.LPUTF8Str)]string logs,int synthetic);
    [DllImport(Plugin)] static extern int ParkRead(out int code,[Out] byte[] buf,out int len);
    [DllImport(Plugin)] static extern int ParkSend(byte[] bytes,int len);
    [DllImport(Plugin)] static extern void ParkClose();
    [DllImport(Plugin)] internal static extern int ParkPush(byte[] pcm);
    readonly byte[] buf=new byte[65536];
    readonly ParkRtcAccount account=new();
    Task<string> start;
    bool ownsEngine;
    string model,speaker;
    float opened;
    internal Task<string> Shutdown {get;private set;}
    public void Open(string model,string speaker,bool synthetic=false)
    {
        if(!account.Ready){Error="RTC 凭据未配置";return;}
        this.model=model;this.speaker=speaker;
        string logs=System.IO.Path.GetFullPath("Temp");
        int code=ParkOpen(account.app,account.room,account.Token(),logs,synthetic?1:0);
        ownsEngine=code!=-101;
        if(code!=0)Error="RTC 初始化失败 "+code;
        opened=lastActivity=Time.realtimeSinceStartup;
    }
    public void Tick()
    {
        if(disposed || !ownsEngine || Error!=null)return;
        for(int i=0;i<32;i++)
        {
            int kind=ParkRead(out int code,buf,out int length);
            if(kind==0)break;
            if(kind<0){Error="RTC 连接中断 "+code;return;}
            if(kind==1 && start==null)
            {
                Status="正在邀请装备商人…";
                start=account.Call(true,model,speaker,Caption);
            }
            if(kind==2)
            {
                Connected=true;
                Status="正在对话    V 结束";
            }
            if(kind!=3 || start==null)continue;
            var speech=Receive(buf,length);
            if(speech!=null && ParkSend(speech,speech.Length)!=0)Error="商人语音发送失败";
        }
        if(start!=null && start.IsCompleted && start.Result!=null)Error="RTC "+start.Result;
        if(!Connected && Time.realtimeSinceStartup-opened>15)Error="商人连接超时";
        if(Time.realtimeSinceStartup-lastActivity>50 || Time.realtimeSinceStartup-opened>240)
            Error="对话已结束，按 V 重连";
    }
    async Task<string> StopAgent()
    {
        await start.ConfigureAwait(false);
        string result=await account.Call(false).ConfigureAwait(false);
        if(result!=null)result=await account.Call(false).ConfigureAwait(false);
        return result;
    }
#else
    public void Open(string model,string speaker,bool synthetic=false)=>Error="仅限 Windows 编辑器测试";
    public void Tick(){}
#endif
    public void Dispose()
    {
        if(disposed)return;
        disposed=true;
#if UNITY_EDITOR_WIN
        if(start!=null)Shutdown=StopAgent();
        if(ownsEngine)ParkClose();
#endif
    }
}

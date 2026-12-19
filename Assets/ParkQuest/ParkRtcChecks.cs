#if UNITY_EDITOR_WIN
using System;
using System.Text;
using System.Diagnostics;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using Debug=UnityEngine.Debug;

internal static class ParkRtcChecks
{
    static void Check(bool ok,string test)
    {
        if(!ok)throw new InvalidOperationException("装备店自检失败 · "+test);
    }

    [MenuItem("Park Quest/装备店语音/离线剧情自检")]
    public static void Verify()
    {
        var story=new ParkShopDialogue();
        bool bought=false,clue=false;
        int coins=0,sequence=0;
        using var call=new ParkMerchantRtc(intent=>story.Reply(intent,5,ref coins,ref bought,ref clue),ParkShopDialogue.Greeting);
        string Turn(string intent)
        {
            var tool=new {id="call_"+sequence++,type="function",function=new {
                name="shop_turn",arguments=JsonConvert.SerializeObject(new {intent})}};
            var packet=ParkMerchantRtc.Packet("tool",JsonConvert.SerializeObject(new {tool_calls=new[]{tool}}));
            Check(call.Receive(packet,packet.Length-1)==null,"忽略截断的消息");
            var result=call.Receive(packet,packet.Length);
            Check(result!=null && Encoding.ASCII.GetString(result,0,4)=="ctrl","TTS 消息头");
            Check(call.Receive(packet,packet.Length)==null,"重复消息");
            var command=JObject.Parse(Encoding.UTF8.GetString(result,8,result.Length-8));
            Check((string)command["Command"]=="ExternalTextToSpeech" &&
                (string)command["Message"]==call.Caption,"字幕和合成文本一致");
            return call.Caption;
        }
        Check(Turn("Hello")==ParkShopDialogue.Greeting && !clue,"问候");
        Check(Turn("IceCream").Contains("冰淇淋") && !story.knowsPrice,"跑题");
        Check(!Turn("Location").Contains("彩棚"),"不能提前透露");
        Check(Turn("Gear").Contains("地图") && Turn("Usage").Contains("响声"),"装备");
        Check(Turn("Price").Contains("5") && !clue,"询价");
        Turn("Buy");Check(!bought && coins==0 && !clue,"余额不足");
        Check(Turn("ShortOfMoney").Contains("蟋蟀") && clue && Turn("Location").Contains("彩棚"),"解锁线索");
        Turn("Leave");story.ResetVisit();coins=7;
        Turn("Buy");Turn("Cancel");Turn("Confirm");Check(!bought && coins==7,"取消");
        Turn("Buy");story.ResetVisit();Turn("Confirm");Check(!bought,"重新入店不能沿用确认");
        Turn("Buy");Turn("Confirm");Turn("Confirm");Check(bought && coins==2,"确认后只扣款一次");
        Debug.Log("[Park] PASS 装备店剧情与 RTC 消息自检");
    }

    // Explicit editor action only. Always use an external PCM source for this test.
    static bool running;
    [MenuItem("Park Quest/装备店语音/在线合成语音自检（会消耗额度）")]
    public static async void TestOnline()
    {
        if(running || Application.isPlaying || !ParkMerchantRtc.Configured)
        {
            Debug.LogWarning("请在编辑模式配置好四项 RTC 环境变量后测试。");return;
        }
        var q=UnityEngine.Object.FindFirstObjectByType<ParkQuest>();
        if(!q)return;
        running=true;
        var story=new ParkShopDialogue();
        int coins=0;bool bought=false,clue=false;
        var call=new ParkMerchantRtc(i=>story.Reply(i,5,ref coins,ref bought,ref clue),"你好呀！");
        try
        {
            byte[] sample=await Task.Run(Sample);
            if(!q || EditorApplication.isPlayingOrWillChangePlaymode)return;
            var clock=Stopwatch.StartNew();
            call.Open(q.merchantModel,q.merchantVoice,true);
            long next=0;
            int offset=0;
            var block=new byte[320];
            while(clock.ElapsedMilliseconds<20500)
            {
                call.Tick();
                Check(call.Error==null,call.Error);
                if(call.Connected && next==0)next=clock.ElapsedMilliseconds+1600;
                while(next!=0 && clock.ElapsedMilliseconds>=next && offset<sample.Length)
                {
                    Array.Clear(block,0,block.Length);
                    Buffer.BlockCopy(sample,offset,block,0,Math.Min(320,sample.Length-offset));
                    Check(ParkMerchantRtc.ParkPush(block)==0,"推送测试语音");
                    next+=10;offset+=320;
                }
                if(story.knowsPrice && clue)break;
                await Task.Delay(10);
            }
            Check(call.Connected && story.knowsPrice && clue,"未完成询价及线索解锁，回合数 "+call.Turns);
            Debug.Log("[Park] PASS RTC 语音询价和蟋蟀线索");
        }
        catch(Exception e){Debug.LogError("[Park] "+(e is InvalidOperationException?e.Message:e.GetType().Name));}
        finally
        {
            call.Dispose();
            if(call.Shutdown!=null && await call.Shutdown!=null)Debug.LogWarning("RTC 停止请求未确认，请核对控制台用量。");
            running=false;
        }
    }
    static byte[] Sample()
    {
        using var process=Process.Start(new ProcessStartInfo("powershell.exe",
            "-NoProfile -NonInteractive -File Tools/ParkRtc/Sample.ps1"){
            UseShellExecute=false,RedirectStandardOutput=true,CreateNoWindow=true
        });
        byte[] bytes=Convert.FromBase64String(process.StandardOutput.ReadToEnd());
        if(bytes.Length<32000)throw new InvalidOperationException("未生成中文测试语音");
        return bytes;
    }
}
#endif

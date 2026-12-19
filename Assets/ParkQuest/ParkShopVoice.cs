using System;
using UnityEngine;

public sealed partial class ParkQuest
{
    [Header("装备店 · RTC 模块化对话（Windows 编辑器）")]
    [Tooltip("进入探索后按 V 启用。离开交互范围后关闭通话。")]
    public bool merchantRtc=true;
    [Tooltip("勾选后进入商人范围会直接打开麦克风，并可能产生云端费用。")]
    public bool autoMerchantMic;
    public string merchantModel="doubao-seed-2-1-turbo-260628";
    public string merchantVoice="zh_female_vv_uranus_bigtts";
    [Min(1)] public float introSeconds=6;
    readonly ParkShopDialogue shopStory=new();
    ParkMerchantRtc shopCall;
    bool armed,waitForExit,introShowing;
    float farewellUntil,introRemaining;
    bool AtShop=>mode==Mode.Walk && !Calibrating && NearbyMerchant==shopMerchant;

    void StartExploring()
    {
        introShowing=false;
        started=true;
        Walk();
        if(!armed)Speak("start");
    }

    bool TickIntro(float delta,bool move)
    {
        if(!introShowing)return false;
        // Don't count editor loading stalls against the time available to read the prompt.
        introRemaining-=Mathf.Min(delta,.1f);
        if(move)StartExploring();
        else if(introRemaining<=0)
        {
            introShowing=false;
            started=true;
            mode=Mode.Walk; // Let the teacher's recording finish in the background.
        }
        return introShowing;
    }

    static bool MoveRequested()=>Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.A) ||
        Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.UpArrow) ||
        Input.GetKey(KeyCode.DownArrow) || Input.GetKey(KeyCode.LeftArrow) || Input.GetKey(KeyCode.RightArrow);

    string ShopTurn(ParkShopDialogue.Intent intent)
    {
        if(shopStory.leaving)return "再见啦！";
        bool owned=equipped;
        string line=shopStory.Reply(intent,price,ref coins,ref equipped,ref offer);
        met|=shopStory.knowsPrice;
        if(!owned && equipped){sinceGear=0;nextMap=mapEvery;}
        if(shopStory.leaving)farewellUntil=Time.unscaledTime+4;
        return line;
    }

    void EndShopCall()
    {
        var call=shopCall;
        shopCall=null;
        call?.Dispose();
    }

    void ToggleMerchant()
    {
        armed=!armed;
        waitForExit=false;
        if(!armed){EndShopCall();Note("商人语音已关闭");return;}
        StopVoice();
        if(!ParkMerchantRtc.Configured)
        {
            armed=false;
            Note("未配置 RTC，按 E 使用本地对话");
        }
        else if(!AtShop)Note("商人语音已开启，靠近装备店即可交谈");
    }

    void PumpMerchant()
    {
        if(!AtShop || !merchantRtc || !armed || !Application.isFocused)
        {
            if(mode==Mode.Walk && NearbyMerchant!=shopMerchant)waitForExit=false;
            EndShopCall();
            return;
        }
        if(waitForExit)return;
        if(shopCall!=null && shopStory.leaving && Time.unscaledTime>=farewellUntil)
        {
            waitForExit=true;
            EndShopCall();
            return;
        }
        try
        {
            if(shopCall==null)
            {
                StopVoice();StopMapAudio();
                shopStory.ResetVisit();
                shopCall=new ParkMerchantRtc(ShopTurn,equipped?"又见面啦，装备还好用吗？":ParkShopDialogue.Greeting);
                shopCall.Open(merchantModel,merchantVoice);
            }
            shopCall.Tick();
            if(shopCall.Error==null)return;
            Note(shopCall.Error+"，按 E 使用本地对话");
        }
        catch(Exception e){Note("语音启动失败，按 E 使用本地对话");Debug.LogWarning("RTC "+e.GetType().Name);}
        armed=false;
        EndShopCall();
    }
}

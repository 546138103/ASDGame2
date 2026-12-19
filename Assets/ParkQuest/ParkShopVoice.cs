using System;
using UnityEngine;

public sealed partial class ParkQuest
{
    [Header("豆包 3.0 · 实时语音")]
    [Tooltip("进入装备店范围自动使用麦克风，可能产生云端费用。关闭时按 V 开启。")]
    public bool autoMerchantMic;
    [Tooltip("默认等装备商人说完再接收语音，避免外放回声打断。戴耳机时可开启插话。")]
    public bool allowMerchantInterruption;
    [Tooltip("装备商人 · 可在对话中修改音色 ID。")]
    public string merchantVoice="zh_female_vv_uranus_bigtts";
    [Tooltip("彩棚商人")]
    public string traderVoice="zh_male_m191_uranus_bigtts";
    [Tooltip("小乐")]
    public string leVoice="zh_male_naiqimengwa_uranus_bigtts";
    [Tooltip("小美")]
    public string meiVoice="zh_female_tuanzi_uranus_bigtts";
    [Tooltip("老师")]
    public string teacherVoice="zh_female_xiaohe_uranus_bigtts";
    [Min(1)] public float introSeconds=6;
    readonly ParkShopDialogue shopStory=new();
    DoubaoRealtime shopCall;
    bool armed,waitForExit,introShowing;
    float introRemaining;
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
        if(string.IsNullOrEmpty(DoubaoRealtime.Key))
        {
            armed=false;
            Note("未配置豆包语音密钥，按 E 使用本地对话");
        }
        else if(!AtShop)Note("商人语音已开启，靠近装备店即可交谈");
    }

    void PumpMerchant()
    {
        if(!AtShop || !armed || !Application.isFocused)
        {
            if(mode==Mode.Walk && NearbyMerchant!=shopMerchant)waitForExit=false;
            EndShopCall();
            return;
        }
        if(waitForExit)return;
        if(shopCall!=null && shopStory.leaving && shopCall.ReplyFinished)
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
                if(!streamOutput)streamOutput=gameObject.AddComponent<AudioSource>();
                shopCall=new DoubaoRealtime(streamOutput,DoubaoRealtime.Key,ParkShopDialogue.Instructions,
                    merchantVoice,ShopTurn,equipped?"又见面啦，装备还好用吗？":ParkShopDialogue.Greeting);
            }
            shopCall.AllowInterruption=allowMerchantInterruption && !shopStory.leaving;
            shopCall.Tick(ParkShopDialogue.Instructions,merchantVoice);
            if(shopCall.Failure==null)return;
            Note(shopCall.Failure+"，按 E 使用本地对话");
        }
        catch(Exception e){Note("语音启动失败，按 E 使用本地对话");Debug.LogWarning("豆包语音 "+e.GetType().Name);}
        armed=false;
        EndShopCall();
    }
}

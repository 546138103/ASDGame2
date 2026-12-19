using System;
using UnityEngine;
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
using UnityEngine.Windows.Speech;
#endif
using Role=ParkShopDialogue.Role;

public sealed partial class ParkQuest
{
    [Header("豆包 3.0 · 实时语音")]
    [InspectorName("默认启用语音"),Tooltip("探索时在本机识别招呼和伙伴名字。进入对话后使用豆包语音，可能产生费用。")]
    public bool voiceOnStart=true;
    [InspectorName("允许插话"),Tooltip("外放时建议关闭，戴耳机时可开启。")]
    public bool allowMerchantInterruption;
    [InspectorName("探险家哥哥 · 音色")]
    public string explorerVoice="zh_male_taocheng_uranus_bigtts";
    [InspectorName("蟋蟀商人 · 音色")]
    public string traderVoice="zh_male_m191_uranus_bigtts";
    [InspectorName("小乐 · 音色")]
    public string leVoice="zh_male_naiqimengwa_uranus_bigtts";
    [InspectorName("小美 · 音色")]
    public string meiVoice="zh_female_tuanzi_uranus_bigtts";
    [Min(1)] public float introSeconds=6;
    DoubaoRealtime call;
    AudioSource streamOutput;
    bool armed,introShowing;
    float introRemaining;
    Role activeRole;
    string wakePhrase;
    bool wakeUnavailable;
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
    KeywordRecognizer wakeListener;
    static readonly string[] wakeWords={"你好","您好","你好呀","哈喽","嗨","你好啊","探险家哥哥你好","蟋蟀商人你好",
        "你好探险家哥哥","你好蟋蟀商人","探险家哥哥你好呀","蟋蟀商人你好呀",
        "小乐","小乐小乐","小乐你好","你好小乐","小美","小美小美","小美你好","你好小美"};
    void HeardWakeWord(PhraseRecognizedEventArgs evt)=>System.Threading.Interlocked.Exchange(ref wakePhrase,evt.text);
#endif
    void StopWake()
    {
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
        if(wakeListener!=null)
        {
            wakeListener.OnPhraseRecognized-=HeardWakeWord;
            if(wakeListener.IsRunning)wakeListener.Stop();
            wakeListener.Dispose();
            wakeListener=null;
        }
#endif
        System.Threading.Interlocked.Exchange(ref wakePhrase,null);
    }

    void ListenForGreeting()
    {
        if(wakeUnavailable || voice.isPlaying)return;
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
        if(wakeListener!=null)return;
        try
        {
            if(PhraseRecognitionSystem.isSupported)
            {
                wakeListener=new KeywordRecognizer(wakeWords,ConfidenceLevel.Medium);
                wakeListener.OnPhraseRecognized+=HeardWakeWord;
                wakeListener.Start();
                if(wakeListener.IsRunning)return;
            }
        }
        catch(Exception){ /* Keyboard access stays available without Windows speech. */ }
        StopWake();
#endif
        wakeUnavailable=true;
        Note("本机语音唤醒不可用，按 E 互动，1、2 找伙伴");
    }

    Role WakeTarget(string phrase)
    {
        if(string.IsNullOrEmpty(phrase) || mode!=Mode.Walk || Calibrating || MenuOpen || !armed)return Role.None;
        if(phrase.Contains("小乐"))return Role.Le;
        if(phrase.Contains("小美"))return Role.Mei;
        var nearby=NearbyRole;
        if(phrase.Contains("探险家哥哥") && nearby!=Role.Explorer || phrase.Contains("蟋蟀商人") && nearby!=Role.Trader)return Role.None;
        return phrase.Contains("你好") || phrase is "您好" or "哈喽" or "嗨"
            ? nearby : Role.None;
    }
    bool listening=>call!=null;
    Role NearbyRole=>NearbyMerchant==shopMerchant?Role.Explorer:NearbyMerchant==traderMerchant?Role.Trader:Role.None;
    Role CurrentRole
    {
        get
        {
            if(mode==Mode.Walk && !Calibrating)return NearbyRole;
            if(mode!=Mode.Talk || introShowing || string.IsNullOrEmpty(who))return Role.None;
            if(who.StartsWith("小美"))return Role.Mei;
            if(who.StartsWith("小乐"))return Role.Le;
            if(who=="探险家哥哥")return Role.Explorer;
            if(who=="蟋蟀商人")return Role.Trader;
            return Role.None;
        }
    }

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

    string SpeakerVoice(Role role)=>role switch {
        Role.Explorer=>explorerVoice,Role.Trader=>traderVoice,
        Role.Le=>leVoice,Role.Mei=>meiVoice,_=>throw new ArgumentException(nameof(role))
    };

    string VoicePrompt(Role role)
    {
        var prompt=ParkShopDialogue.Instructions(role,price);
        if(role==Role.Mei && Crying)return ParkShopDialogue.ComfortPrompt(rounds,ComfortGoal);
        if(role==Role.Mei)prompt+="现在心情平静，可以和朋友聊天。";
        if(role==Role.Le)
        {
            prompt+=equipped?"现在有寻宝图。明确请你打开地图、确认当前位置时先调用 Map，再用一句话提醒孩子选一次。平时可以闲聊，不要主动打开。":
                "暂时没有寻宝图，先到凉亭购买装备才能定位。";
            if(broken)prompt+="现在探测仪坏了，孩子明确请你修理时必须先调用 Repair。";
        }
        if(role==Role.Explorer || role==Role.Trader)
        {
            prompt+=$"当前余额{coins}枚寻宝币。"+(equipped?"已经买过装备，不要重复出售。":
                $"购买一套还差{Mathf.Max(0,price-coins)}枚寻宝币。");
            prompt+="不要主动报余额和差额。工具返回的数据更新时以新数据为准。";
        }
        return prompt;
    }

    string Opening(Role role)
    {
        // Brief entry cues only. Subsequent replies are generated by the active NPC.
        if(mode==Mode.Talk && role==Role.Trader && refreshCoinDialog!=null)return speech+"要再玩一轮吗？";
        if(Crying)return rounds==0?"找不到路了，我好着急……":"我还有点担心……";
        if(role==Role.Le && broken)return "我来啦，要一起修吗？";
        if(role==Role.Le && repaired && !heavy && speech.StartsWith("探测仪修好"))return "探测仪修好啦！";
        return role switch {
            Role.Explorer=>equipped?"又见面啦，装备还好用吗？":"你好呀！入园探险需要装备哦。",
            Role.Trader=>"嘿，小朋友！想帮我捉蟋蟀吗？",
            Role.Le=>"我来啦！有什么事呀？",
            Role.Mei=>"我在呢，想和我说什么呀？",
            _=>""
        };
    }

    void StopVoice()
    {
        StopWake();
        var old=call;
        call=null;
        activeRole=Role.None;
        confirmingPurchase=false;
        afterReply=AfterReply.None;
        old?.Dispose();
    }

    void ToggleMic()
    {
        armed=!armed;
        wakeUnavailable=false;
        if(!armed)
        {
            StopVoice();
            if(Crying){Note("语音已暂停，按 V 继续安慰小美");return;}
            Note("角色语音已关闭");
            return;
        }
        if(string.IsNullOrEmpty(DoubaoRealtime.Key))
        {
            armed=false;
            Note("未配置豆包语音密钥，可用本地对话");
        }
        else if(CurrentRole==Role.None)Note("靠近商人说你好，或喊小乐、小美");
    }

    void PumpVoice()
    {
        if(InComfort && rounds>=ComfortGoal && (!listening || !armed || !Application.isFocused))
        {
            Walk();
            return;
        }
        if(!armed || !Application.isFocused || (mode==Mode.Walk && Calibrating))
        {
            StopVoice();
            return;
        }
        var role=CurrentRole;
        if(listening && role!=activeRole)StopVoice();
        if(mode==Mode.Walk && !listening)
        {
            ListenForGreeting();
            role=WakeTarget(System.Threading.Interlocked.Exchange(ref wakePhrase,null));
            if(role==Role.None)return;
            StopWake();
            if(role==Role.Le || role==Role.Mei)Friend(role==Role.Le);
        }
        else if(role==Role.None){StopWake();return;}
        try
        {
            if(!listening)
            {
                StopMapAudio();
                activeRole=role;
                if(!streamOutput)streamOutput=gameObject.AddComponent<AudioSource>();
                call=new DoubaoRealtime(streamOutput,DoubaoRealtime.Key,VoicePrompt(role),SpeakerVoice(role),
                    role,VoiceAction,Opening(role),Crying);
            }
            call.AllowInterruption=allowMerchantInterruption && afterReply==AfterReply.None;
            call.Tick(SpeakerVoice(role));
            if(TryFinishVoiceAction())return;
            if(call.Failure==null)return;
            Note(call.Failure+"，可用本地对话");
        }
        catch(Exception e){Note("语音启动失败，可用本地对话");Debug.LogWarning("豆包语音 "+e.GetType().Name);}
        armed=false;
        StopVoice();
        if(Crying)Note("请检查网络和豆包密钥，按 V 继续安慰小美");
    }
}

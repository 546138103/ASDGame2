using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using System;
using UnityEngine;
using Role=ParkShopDialogue.Role;

public sealed partial class ParkQuest
{
    [Header("豆包 · 语音识别、结构化对话和语音合成")]
    [InspectorName("默认启用语音"),Tooltip("探索和交谈时检测到声音后向豆包发送本句音频，可能产生费用。按 V 关闭。")]
    public bool voiceOnStart=true;
    [InspectorName("允许插话"),Tooltip("外放时建议关闭，戴耳机时可开启。")]
    public bool allowMerchantInterruption;

    // 豆包 TTS 2.0 音色只在这里设置，场景中的旧值不会覆盖它们。
    const string explorerVoice="zh_male_taocheng_uranus_bigtts"; // 探险家哥哥 · 小天
    const string traderVoice="zh_male_m191_uranus_bigtts"; // 蟋蟀商人 · 云舟
    const string leVoice="zh_male_lanyinmianbao_uranus_bigtts"; // 小乐 · 懒音绵宝
    const string meiVoice="ICL_uranus_zh_female_yuanqitianmei_tob"; // 小美 · 元气甜妹
    const string ThoughtVoice="zh_male_tiancaitongsheng_uranus_bigtts"; // 心声 · 天才童声

    ParkVoiceCache fixedAudio;
    [Min(1)] public float introSeconds=6;
    [InspectorName("方舟文本模型")] public string dialogueModel="doubao-seed-2-1-lite-260915";
    [InspectorName("开始说话音量 (RMS)"),Tooltip("最低音量门槛，环境底噪偏高时自动上调。"),Range(.001f,.08f)] public float voiceThreshold=.012f;
    [InspectorName("停顿断句时长（秒）"),Range(.3f,2)] public float voiceSilence=.8f;
    const float RuleTimeoutSeconds=4f;
    ParkVoiceSession call;
    DoubaoSpeech provider;
    AudioSource streamOutput;
    bool armed,introShowing;
    Role activeRole;
    Role selectedRole=Role.Mei,companion=Role.Mei,observedMerchant;
    float spawnMerchantDistance;
    bool promptedAtStone,promptedBroken;
    bool listening=>call!=null && (mode==Mode.Talk || call.ConversationVisible);
    Role NearbyRole=>NearbyMerchant==shopMerchant?Role.Explorer:NearbyMerchant==traderMerchant?Role.Trader:Role.None;
    Role CurrentRole
    {
        get
        {
            if(InComfort)return Role.Mei;
            if(mode==Mode.Walk && !Calibrating)
                return selectedRole;
            if(mode!=Mode.Talk || introShowing || string.IsNullOrEmpty(who))return Role.None;
            if(who.StartsWith("小美"))return Role.Mei;
            if(who.StartsWith("小乐"))return Role.Le;
            if(who=="探险家哥哥")return Role.Explorer;
            if(who=="蟋蟀商人")return Role.Trader;
            return Role.None;
        }
    }

    static bool MoveRequested()=>Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.A) ||
        Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.UpArrow) ||
        Input.GetKey(KeyCode.DownArrow) || Input.GetKey(KeyCode.LeftArrow) || Input.GetKey(KeyCode.RightArrow);

    string SpeakerVoice(Role role)=>role switch {
        Role.Explorer=>explorerVoice,Role.Trader=>traderVoice,
        Role.Le=>leVoice,Role.Mei=>meiVoice,_=>throw new ArgumentException(nameof(role))
    };

    (string slot,string text) Opening(Role role)
    {
        // 结算包含本局捕获数和金币数，不能当成固定台词。
        if(mode==Mode.Talk && role==Role.Trader && refreshCoinDialog!=null)return (null,speech+"要再玩一轮吗？");
        if(Crying)
        {
            string cue=ParkShopDialogue.ComfortTurn.Opening(rounds,ComfortGoal);
            return (ParkShopDialogue.ComfortTurn.Slot(cue),cue);
        }
        if(AtStone && (role==Role.Le || role==Role.Mei))return ("stone-"+role,"我在呢！需要帮忙吗？");
        if(role==Role.Le && broken)return ("le-broken","我来啦，要一起修吗？");
        if(role==Role.Le && repaired && !heavy && speech.StartsWith("探测仪修好"))return ("le-repaired","探测仪修好啦！");
        return role switch {
            Role.Explorer when equipped=>("explorer-equipped","又见面啦，装备还好用吗？"),
            Role.Explorer=>("explorer","你好呀！入园探险需要装备哦。"),
            Role.Trader=>("trader","嘿，小朋友！想帮我捉蟋蟀吗？"),
            Role.Le=>("le","我来啦！有什么事呀？"),
            Role.Mei=>("mei","我在呢，想和我说什么呀？"),
            _=>throw new ArgumentException(nameof(role))
        };
    }

    ParkVoiceSession taskNarration;
    float narrationDeadline;

    void StopNarration()
    {
        taskNarration?.Dispose();
        taskNarration=null;
    }

    void EnterNarratedGame()
    {
        var session=call;
        var reply=session.GameReply;
        if(reply==null)return;
        ApplyReply(reply);
        // 小游戏立即开始，讲解使用固定台词，不播放本轮模型的过渡语。
        session.Log.Write("Unity 执行动作",$"{activeRole}  {afterReply}  同步讲解");
        session.DetachNarration();
        call=null;
        try
        {
            FinishAction(true);
            StartRules(session);
        }
        catch{session.Dispose();throw;}
    }

    // 语音、键盘和地图区域触发都走这里。没开语音时只读本地，缺失则用内置录音。
    void StartRules(ParkVoiceSession session=null)
    {
        var (line,speaker)=mode switch {
            Mode.Hunt=>(ParkShopDialogue.Prompts.Hunt,Role.Trader),
            Mode.Map=>(ParkShopDialogue.Prompts.Map,Role.Le),
            Mode.Fix=>(ParkShopDialogue.Prompts.Repair,Role.Le),
            _=>throw new InvalidOperationException("未知小游戏")
        };
        var manual=ManualRecording(line);
        if(manual || string.IsNullOrWhiteSpace(line))
        {
            session?.Dispose();
            if(manual){voice.clip=manual;voice.Play();}
            else PlayLocalRules();
            return;
        }
        if(session==null)
        {
            if(!streamOutput)streamOutput=gameObject.AddComponent<AudioSource>();
            session=new ParkVoiceSession(FixedSpeechSource(),streamOutput,false,fixedAudio);
        }
        taskNarration=session;
        narrationDeadline=Time.realtimeSinceStartup+RuleTimeoutSeconds;
        session.Speak(line.Trim(),SpeakerVoice(speaker),"rule-"+mode);
    }

    IParkSpeech FixedSpeechSource()
    {
        if(!armed)return null;
        provider??=new DoubaoSpeech();
        return provider.CanSynthesize?provider:null;
    }

    void PumpNarration()
    {
        if(taskNarration==null)return;
        try
        {
            if(!taskNarration.PlayReadyAudio(null)){StopNarration();PlayLocalRules();return;}
            if(taskNarration.ConversationVisible)
            {
                if(!taskNarration.Speaking)StopNarration();
            }
            else if(Time.realtimeSinceStartup>=narrationDeadline)
            {
                taskNarration.Log.Write("规则讲解","等待超时，切换为本地录音");
                StopNarration();
                PlayLocalRules();
            }
        }
        catch(Exception e)
        {
            Debug.LogWarning("[豆包] 游戏讲解未能播放 "+e.GetType().Name);
            StopNarration();
            PlayLocalRules();
        }
    }

    void StopVoice()
    {
        StopNarration();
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
        if(!armed)
        {
            StopVoice();
            if(Crying){Note("语音已暂停，按 V 继续安慰小美");return;}
            Note("角色语音已关闭");
            return;
        }
        provider=new DoubaoSpeech();
        if(!provider.Configured)
        {
            armed=false;
            Note("请配置方舟和语音密钥，可用本地对话");
        }
        else Note("豆包正在聆听，按 V 关闭语音");
    }

    string VoiceContext()=>
        $"附近={NearbyRole}  当前角色={activeRole}  模式={mode}  "+
        $"蟋蟀商人宽×深={TraderZone.width:F2}×{TraderZone.height:F2}m 范围内={TraderZone.Contains(Pos)}  "+
        $"探险家哥哥宽×深={ShopZone.width:F2}×{ShopZone.height:F2}m 范围内={ShopZone.Contains(Pos)}";

    float MerchantDistance(Role role)=>Vector2.Distance(Pos,role==Role.Trader?TraderPoint:ShopPoint);

    void InitializeSpeaker()
    {
        selectedRole=companion=Role.Mei;
        observedMerchant=NearbyRole;
        // Main starts just inside the pavilion. Let the player approach directly.
        spawnMerchantDistance=observedMerchant==Role.None?0:MerchantDistance(observedMerchant);
    }

    void SelectSpeaker(Role target)
    {
        if(target is Role.Le or Role.Mei)companion=target;
        selectedRole=target;
        observedMerchant=NearbyRole;
        spawnMerchantDistance=0;
    }

    void SyncWalkRole()
    {
        var nearby=NearbyRole;
        if(nearby!=observedMerchant)
        {
            SelectSpeaker(nearby==Role.None?companion:nearby);
        }
        else if(spawnMerchantDistance>0 && MerchantDistance(nearby)<=spawnMerchantDistance-.2f)
            SelectSpeaker(nearby);

        if(call==null || afterReply!=AfterReply.None)return;
        if(activeRole!=selectedRole || promptedAtStone!=AtStone || promptedBroken!=broken)
        {
            // 边走边说、刚进范围时，保留麦克风预录和正在转写的原话。
            // 若已按旧角色发给方舟，取消旧请求，禁止迟到的回复影响新角色。
            if(!call.CanRetarget){StopVoice();return;}
            activeRole=selectedRole;
            confirmingPurchase=false;
            promptedAtStone=AtStone;
            promptedBroken=broken;
            call.History.Clear();
            call.Log.Write("Unity 更新范围",VoiceContext());
        }
    }

    JObject RequestReply(string text)
    {
        ClearThought();
        if(InComfort)
        {
            study?.Utterance();
            call.Comfort=new ParkShopDialogue.ComfortTurn(rounds,ComfortGoal,call.Caption);
            call.Log.Write("→ 小美陪伴",$"进度 {rounds}/{ComfortGoal}");
            return call.Comfort.Request(dialogueModel,call.History,text);
        }
        var state=new {
            current=activeRole.ToString(),nearby=NearbyRole.ToString(),
            coins,price,missing=equipped?0:Mathf.Max(0,price-coins),equipped,
            pendingPurchase=confirmingPurchase,lastCatch,broken,insideSignal=InsideSignal,atStone=AtStone,askedLe,askedMei
        };
        call.Log.Write("→ 方舟",$"{VoiceContext()} 金币={coins} 缺少={state.missing} 装备={equipped} 故障={broken} 石头旁={AtStone}");
        return ParkShopDialogue.Request(dialogueModel,state,call.History,text);
    }

    sealed class InvalidNpcReply : Exception {}

    string ChooseVoice(ParkReply reply)
    {
        if(!Allowed(reply))throw new InvalidNpcReply();
        return InComfort?meiVoice:SpeakerVoice(reply.speaker);
    }

    void OpenVoice()
    {
        provider??=new DoubaoSpeech();
        if(!provider.Configured)throw new InvalidOperationException("请配置方舟和语音密钥");
        activeRole=CurrentRole;
        if(mode==Mode.Talk)
        {
            if(!InComfort)SelectSpeaker(activeRole);
            StopMapAudio();
        }
        promptedAtStone=AtStone;
        promptedBroken=broken;
        if(!streamOutput)streamOutput=gameObject.AddComponent<AudioSource>();
        call=new ParkVoiceSession(provider,streamOutput,true,fixedAudio);
        call.Log.Write("Unity 当前范围",VoiceContext());
        if(InComfort)call.Comfort=new ParkShopDialogue.ComfortTurn(rounds,ComfortGoal,"");
        if(mode==Mode.Talk)
        {
            var (slot,line)=Opening(activeRole);
            call.Speak(line,SpeakerVoice(activeRole),slot);
        }
    }

    void PumpVoice()
    {
        if(InComfort && rounds>=ComfortGoal && (!listening || !armed || !Application.isFocused))
        {
            Walk();
            return;
        }
        if(!armed || !Application.isFocused || MenuOpen || (mode==Mode.Walk && Calibrating))
        {
            if(call!=null)StopVoice();
            return;
        }
        if(mode!=Mode.Walk && CurrentRole==Role.None)
        {
            if(call!=null)StopVoice();
            return;
        }
        try
        {
            if(mode==Mode.Walk)
            {
                SyncWalkRole();
                if(!listening && (voice.isPlaying || pendingThought!=null))
                {
                    if(call!=null)StopVoice();
                    return;
                }
            }
            else if(call!=null && activeRole!=CurrentRole)StopVoice();
            if(call==null)OpenVoice();
            if(afterReply!=AfterReply.None)
            {
                if(!call.Speaking)FinishAction();
                return;
            }
            call.Tick(voiceThreshold,voiceSilence,allowMerchantInterruption,RequestReply,ChooseVoice,ApplyReply);
            EnterNarratedGame();
        }
        catch(Exception e) when(call!=null && (e is InvalidNpcReply || (call.Stage=="方舟" && e is Newtonsoft.Json.JsonException)))
        {
            confirmingPurchase=false;
            call.DiscardReply();
            call.Log.Write("Unity 忽略本轮",e.GetType().Name);
            Note("刚才没听明白，请再说一次");
        }
        catch(Exception e)
        {
            // 不重试有计费的请求。网络故障保留键盘交互，可按 V 再启用。
            string stage=call?.Stage??"启动";
            string detail=e is System.IO.InvalidDataException || (call==null && e is InvalidOperationException)?e.Message:e.GetType().Name;
            study?.Event("语音异常",stage+" "+e.GetType().Name);
            Debug.LogWarning($"[豆包] {stage} {detail}");
            armed=false;
            StopVoice();
            Note(Crying?"请检查网络和豆包密钥，按 V 继续安慰小美":"语音暂不可用，按 V 重试或使用本地对话");
        }
    }
}

// 每帧 20ms。用近期音量的低分位数估计底噪，避免单个响声抬高门槛。
internal sealed class ParkVoiceGate
{
    readonly float[] window=new float[80],sorted=new float[80];
    int cursor,filled,hot,quiet;
    float startGate,peak,previous;
    internal float Threshold {get;private set;}
    internal float Noise {get;private set;}
    internal float Level {get;private set;}

    // 未录音时返回是否开口，录音期间返回是否断句。
    internal bool Step(float rms,float minimum,float pause,bool recording)
    {
        Level=rms;
        window[cursor]=rms;
        cursor=(cursor+1)%window.Length;
        filled=Math.Min(filled+1,window.Length);
        Array.Copy(window,sorted,filled);
        Array.Sort(sorted,0,filled);
        Noise=sorted[filled/5];

        if(!recording)
        {
            // 首次启动用 200ms 估计底噪，这段音频仍在预录缓冲区内。
            Threshold=Mathf.Max(minimum,Noise*1.65f);
            hot=rms>=Threshold?hot+1:0;
            if(filled<10 || hot<3)return false;
            startGate=Threshold;
            previous=peak=rms;
            hot=quiet=0;
            return true;
        }

        // 只用连续响声更新峰值。限制自适应门槛，避免把持续说话学成底噪。
        peak=Mathf.Max(peak,Mathf.Min(previous,rms));
        previous=rms;
        Threshold=Mathf.Max(startGate,Mathf.Min(Noise*1.55f,peak*.6f));
        if(rms>=Threshold)
        {
            // 一两个 20ms 尖峰只暂停计时。连续 60ms 说明孩子又开始说话。
            if(++hot>=3)quiet=0;
            return false;
        }
        hot=0;
        return ++quiet>=Mathf.CeilToInt(Mathf.Max(.25f,pause)*50);
    }

    internal void ResetPause()=>hot=quiet=0;
}

// 一个对象拥有本次交谈的麦克风、取消令牌和待处理的三个异步请求。
// Tick 只在 Unity 主线程运行。切换场景或退出对话后，旧请求没有回写入口。
internal sealed class ParkVoiceSession : IDisposable
{
    internal readonly ParkVoiceLog Log=new();
    internal readonly JArray History=new();
    internal ParkShopDialogue.ComfortTurn Comfort;
    readonly IParkSpeech api;
    readonly ParkVoiceCache cache;
    readonly AudioSource output;
    readonly CancellationTokenSource cancel=new();
    const int Rate=DoubaoSpeech.Rate, Block=Rate/50;
    readonly float[] samples=new float[Block];
    readonly Queue<byte[]> preRoll=new();
    readonly byte[] packet=new byte[Block*2*10];
    BlockingCollection<byte[]> frames;
    AudioClip mic;
    int offset,count,used;
    readonly ParkVoiceGate gate=new();
    readonly System.Diagnostics.Stopwatch inputClock=new();
    int sentAt=-1;
    bool loggedSend;
    float playingUntil;
    Task<JObject> asr,chat;
    Task<float[]> tts;
    string heard,line;
    internal string CurrentSpeech=>heard;
    ParkReply pending;
    internal string Caption {get;private set;}="";
    internal bool ConversationVisible {get;private set;}
    internal bool CanRetarget=>!ConversationVisible && chat==null && tts==null;
    internal bool Connected=>mic!=null;
    internal bool Speaking=>output.isPlaying || Time.realtimeSinceStartup<playingUntil;
    internal string Status=>Speaking?"对方正在说话    V 关闭语音":tts!=null?"正在准备语音…":
        chat!=null?"正在想一想…":asr!=null?"正在听你说话…":
        Comfort!=null?"小美还需要你的陪伴    V 关闭语音":"直接说话    V 关闭语音";
    internal string Stage=>asr!=null?"ASR":chat!=null?"方舟":tts!=null?"TTS":"麦克风";

    internal ParkVoiceSession(IParkSpeech service,AudioSource source,bool useMic=true,ParkVoiceCache cache=null)
    {
        this.cache=cache;
        api=service;
        output=source;
        if(!useMic)return;
        if(Microphone.devices.Length==0)throw new InvalidOperationException("没有找到麦克风");
        mic=Microphone.Start(null,true,2,Rate);
        if(!mic)throw new InvalidOperationException("无法启动麦克风");
    }

    internal void Speak(string text,string speaker,string slot=null)
    {
        line=text;
        if(pending==null)Caption=line;
        if(slot!=null && cache!=null)
        {
            tts=cache.Load(slot,text,speaker,api);
            return;
        }
        Log.Write("→ TTS",speaker+"  "+text);
        tts=Task.Run(()=>api.Synthesize(text,speaker,cancel.Token));
    }

    // 20ms 检查一次音量，连续三帧过线才上送，保留开口前约 240ms，避免截掉名字的第一个字。
    void Capture(float threshold,float silence,bool interrupt)
    {
        if(!mic)return;
        int end=Microphone.GetPosition(null);
        if(end<0)return;
        if(chat!=null || tts!=null || (Speaking && !interrupt) ||
            (frames!=null && frames.IsAddingCompleted))
        {
            offset=end;
            preRoll.Clear();
            gate.ResetPause();
            return;
        }
        while((end-offset+mic.samples)%mic.samples>=Block)
        {
            mic.GetData(samples,offset);
            offset=(offset+Block)%mic.samples;
            float energy=0,sum=0;
            var pcm=new byte[Block*2];
            for(int i=0;i<Block;i++)
            {
                float f=samples[i];
                energy+=f*f;
                sum+=f;
                short v=(short)(Mathf.Clamp(f,-1,1)*32767);
                pcm[i*2]=(byte)v;
                pcm[i*2+1]=(byte)(v>>8);
            }
            // 去除直流偏置，仅影响分段，不改变交给 ASR 的原始音频。
            float mean=sum/Block;
            float rms=Mathf.Sqrt(Mathf.Max(0,energy/Block-mean*mean));
            bool boundary=gate.Step(rms,threshold,silence,frames!=null);
            if(frames==null)
            {
                preRoll.Enqueue(pcm);
                if(preRoll.Count>15)preRoll.Dequeue();
                if(!boundary)continue;
                if(Speaking)ReleaseAudio();
                StartInput();
                while(preRoll.Count>0)Append(preRoll.Dequeue());
                continue;
            }
            Append(pcm);
            if(boundary || count>=900)
            {
                EndInput();
                break;
            }
        }
    }

    internal void StartInput()
    {
        Log.Begin();
        inputClock.Restart();
        loggedSend=false;
        sentAt=-1;
        Log.Write("→ ASR 开始识别",$"音量={gate.Level:F4} 底噪={gate.Noise:F4} 门槛={gate.Threshold:F4}");
        count=used=0;
        var input=frames=new BlockingCollection<byte[]>();
        asr=Task.Run(()=>api.Recognize(input,cancel.Token,()=>Volatile.Write(ref sentAt,(int)inputClock.ElapsedMilliseconds)));
    }

    internal void Append(byte[] chunk)
    {
        Buffer.BlockCopy(chunk,0,packet,used,chunk.Length);
        used+=chunk.Length;
        count++;
        if(used==packet.Length)
        {
            frames.Add((byte[])packet.Clone());
            used=0;
        }
    }

    internal void EndInput()
    {
        if(used>0)frames.Add(new ArraySegment<byte>(packet,0,used).ToArray());
        frames.CompleteAdding();
        string reason=count>=900?"达到18秒上限":"检测到停顿";
        Log.Write("本地断句",$"{reason}，音频含预录 {count*.02f:F2}s 音量={gate.Level:F4} 底噪={gate.Noise:F4} 门槛={gate.Threshold:F4}");
    }

    internal void DiscardReply()
    {
        pending=null;
        heard=null;
        chat=null;
        tts=null;
        ReleaseAudio();
        if(mic)offset=Mathf.Max(0,Microphone.GetPosition(null));
    }

    internal void Tick(float threshold,float silence,bool interrupt,Func<string,JObject> request,
        Func<ParkReply,string> chooseVoice,Action<ParkReply> apply)
    {
        bool completed=asr!=null && asr.IsCompleted;
        int sent=Volatile.Read(ref sentAt);
        if(asr!=null && sent>=0 && !loggedSend)
        {
            loggedSend=true;
            Log.Write("→ ASR 已发送尾包",$"开口后 {sent/1000f:F2}s");
        }
        if(completed)
        {
            var result=asr.GetAwaiter().GetResult();
            // 判断孩子已经说完，返回最终转写。空转写不会调用文本模型。
            heard=(string)result["result"]?["text"];
            Log.LogRawJson("← ASR",result);
            Log.Write("← ASR 最终转写",$"尾包后 {(inputClock.ElapsedMilliseconds-sent)/1000f:F2}s  {heard}");
            frames.Dispose();
            frames=null;
            asr=null;
            if(!string.IsNullOrWhiteSpace(heard))
            {
                var body=request(heard);
                Log.LogRawJson("→ 方舟",body);
                chat=Task.Run(()=>api.Chat(body,cancel.Token));
            }
        }
        if(chat!=null && chat.IsCompleted)
        {
            var result=chat.GetAwaiter().GetResult();
            Log.LogRawJson("← 方舟",result);
            pending=DoubaoSpeech.ReadReply(result);
            Log.Decision(pending);
            // 先锁定小美并过滤本轮无关动作，再选音色、合成和判断小游戏。
            if(Comfort!=null)
            {
                pending=Comfort.Resolve(pending);
                Log.Write("Unity 陪伴判定",$"小美  有效={pending.isComfort}  {pending.reply}");
            }
            string voice=chooseVoice(pending);
            chat=null;
            if(GameReply!=null)return;
            Speak(pending.reply,voice,Comfort==null?null:ParkShopDialogue.ComfortTurn.Slot(pending.reply));
        }
        if(tts!=null && tts.IsCompleted){PlayReadyAudio(apply);return;}
        Capture(Mathf.Max(.0001f,threshold),silence,interrupt);
    }

    internal ParkReply GameReply=>pending!=null &&
        (pending.wantCatchCricket || pending.wantOpenMap || pending.wantRepair)?pending:null;

    internal void DetachNarration()
    {
        CloseMic();
        ReleaseAudio();
        pending=null;
        Caption="";
        ConversationVisible=false;
        History.Clear();
    }

    internal bool PlayReadyAudio(Action<ParkReply> apply)
    {
        if(tts==null || !tts.IsCompleted)return true;
        var data=tts.GetAwaiter().GetResult();
        if(data==null)return false;
        ReleaseAudio();
        output.clip=ParkVoiceCache.Clip("NPC",data);
        if(pending!=null)apply(pending);
        Caption=line;
        ConversationVisible=true;
        if(Comfort==null || pending?.isComfort==true)
        {
            History.Add(new JObject {["speech"]=heard,["speaker"]=pending?.speaker.ToString()??"current",["reply"]=line});
            if(History.Count>6)History.RemoveAt(0);
        }
        pending=null;
        heard=null;
        tts=null;
        if(mic)offset=Mathf.Max(0,Microphone.GetPosition(null));
        output.Play();
        AudioSettings.GetDSPBufferSize(out int size,out int buffers);
        playingUntil=Time.realtimeSinceStartup+output.clip.length+(float)size*buffers/Mathf.Max(1,AudioSettings.outputSampleRate)+.08f;
        Log.Write("语音播放",$"{output.clip.length:F2} 秒");
        return true;
    }

    void ReleaseAudio()
    {
        playingUntil=0;
        output.Stop();
        if(!output.clip)return;
        var clip=output.clip;
        output.clip=null;
        UnityEngine.Object.Destroy(clip);
    }

    void CloseMic()
    {
        if(mic)
        {
            Microphone.End(null);
            UnityEngine.Object.Destroy(mic);
            mic=null;
        }
    }

    public void Dispose()
    {
        cancel.Cancel();
        CloseMic();
        ReleaseAudio();
        // 网络层仍可能读取 token；等请求退出再回收资源。
        var job=(Task)asr??(Task)chat??tts;
        if(job==null)cancel.Dispose();
        else job.ContinueWith(t=>{_ = t.Exception;frames?.Dispose();cancel.Dispose();},TaskScheduler.Default);
    }
}

using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;


[DisallowMultipleComponent]
public sealed partial class ParkQuest : MonoBehaviour
{
    [Header("队员 · 直接引用 Main 中的角色")]
    public Transform player, le, mei;
    public Camera view;
    [Header("起点和宝藏 (X, Z)")]
    public Vector2 start=new(-26,13.55f), treasure=new(17,-7.35f);
    // Keep the saved coordinates as fallback for scenes created before the NPCs were added.
    [HideInInspector] public Vector2 shop=new(-26,16.2f), trader=new(-27.8f,22.6f);
    [Min(1)] public float speed=3.8f;
    [InspectorName("装备售价（寻宝币）"),Min(1)] public int equipmentPrice=8;
    int price=>equipmentPrice;

    [Serializable]
    public sealed class Merchant : ISerializationCallbackReceiver
    {
        [InspectorName("商人角色")] public Transform npc;
        [InspectorName("标签挂点")] public Transform labelAnchor;
        [InspectorName("交互宽度 X（米）"),Min(.1f)] public float width=6.7f;
        [InspectorName("交互深度 Z（米）"),Min(.1f)] public float depth=6.7f;

        // 老场景只保存了半径。首次读入时用原直径初始化矩形，后续保留独立的宽和深。
        [SerializeField,HideInInspector] float radius;
        public void OnBeforeSerialize() {}
        public void OnAfterDeserialize()
        {
            if(radius<=0)return;
            width=depth=2f*radius;
            radius=0;
        }

        public Rect Area(Vector2 center)=>Zone(center,new Vector2(width,depth));
        public Vector2 Position(Vector2 fallback) => npc ? new Vector2(npc.position.x,npc.position.z) : fallback;
        public Vector3 LabelPosition(Vector2 fallback)
        {
            if(!npc)return World(fallback,1.25f);
            if(labelAnchor && labelAnchor.IsChildOf(npc))return labelAnchor.position;
            return npc.position+Vector3.up*1.35f;
        }
    }

    [Header("商人 · 标签与交互")]
    [InspectorName("探险家哥哥")] public Merchant shopMerchant=new();
    [InspectorName("蟋蟀商人")] public Merchant traderMerchant=new();
    [InspectorName("始终显示的凉亭'已经移除'")] public Transform merchantGazebo;
    [InspectorName("在 Scene 中显示商人交互范围")] public bool showMerchantZones=true;
    public Vector2 ShopPoint => shopMerchant.Position(shop);
    public Vector2 TraderPoint => traderMerchant.Position(trader);
    public Rect ShopZone => shopMerchant.Area(ShopPoint);
    public Rect TraderZone => traderMerchant.Area(TraderPoint);
    [Header("捉蟋蟀 · 一只一枚寻宝币")]
    [Min(1)] public float huntSeconds=30;
    [Min(.2f)] public float lifetime=1;
    [Range(1,12)] public int perSecond=3;
    [Header("探测和修理")]
    [Min(.5f)] public float signalRadius=6, faultRadius=2.4f, hitRadius=1.35f;
    [Min(1)] public float repairSeconds=60;
    [Min(1)] public int required=3;
    [Header("地图与安慰 · 从拿到装备起计时（秒）")]
    [Min(1)] public float mapEvery=180, firstComfort=300, secondComfort=600;
    [Min(.5f)] public float mapTolerance=3.5f;
    [Header("伙伴触发区 · 拿到装备后每局各触发一次")]
    [InspectorName("在 Scene 中显示触发区"),Tooltip("蓝框触发小乐地图，粉框触发小美哭泣。关闭显示不影响触发。")]
    public bool showCompanionZones=true;
    [InspectorName("小乐地图 · 中心 (X, Z)")] public Vector2 leMapCenter=new(6.9f,16.1f);
    [InspectorName("小乐地图 · 宽深 (X, Z)")] public Vector2 leMapSize=new(6.9f,7.2f);
    [InspectorName("小美哭泣 · 中心 (X, Z)")] public Vector2 meiCryCenter=new(-25f,-4.3f);
    [InspectorName("小美哭泣 · 宽深 (X, Z)")] public Vector2 meiCrySize=new(6.2f,5.3f);
    [Header("任务输入")]
    public bool useCamera=true;
    [Min(0)] public int cameraIndex;
    public bool readAloud=true;
    [Header("小乐 · 地图录音（可留空）")]
    public AudioClip 邀请定位,思考,答对,答错;
    [Header("小乐 · 正确方向（上北下南）")]
    public AudioClip 前方,右前方,右方,右后方,后方,左后方,左方,左前方;

    void StopMapAudio()
    {
        if(speaking!=null)StopCoroutine(speaking);
        pendingThought=null;
        if(voice)voice.Stop();
        if(generatedThought)
        {
            if(voice && voice.clip==generatedThought)voice.clip=null;
            Destroy(generatedThought);
            generatedThought=null;
        }
    }
    float MapAudio(params AudioClip[] clips)
    {
        StopMapAudio();
        float t=0;
        if(readAloud)
        {
            foreach(var c in clips)if(c)t+=c.length+.22f;
            speaking=StartCoroutine(ReadMap(clips));
        }
        return t;
    }
    IEnumerator ReadMap(AudioClip[] clips)
    {
        foreach(var c in clips)
        {
            if(!c)continue;
            voice.clip=c;voice.Play();
            yield return new WaitForSeconds(c.length+.22f);
        }
    }
    enum Mode { Talk, Walk, Hunt, Fix, Map, Reveal, Win }
    Mode mode;
    bool equipped,broken,repaired,lit,heavy,askedLe,askedMei,met,offer,started;
    bool leMapTriggered,meiCryTriggered;
    int coins,comforts,rounds;
    float elapsed,sinceGear,nextMap,beep,toastUntil,untilChoice;
    string toast,who,speech;
    readonly string[] responses=new string[3];
    readonly Action[] choices=new Action[3];
    Action refreshCoinDialog;
    readonly ParkHands hands=new();
    AudioSource voice,fx;
    AudioClip ping,ding;
    [SerializeField,HideInInspector] AudioClip grabPop,placePop;
    AudioSource gripSource;

    void PlayGrab()
    {
        if(!grabPop)return;
        // 这条泡泡音前约 99 ms 是静音，保留起音余量。单独播放，不打断放置音或旁白。
        gripSource.timeSamples=Mathf.Min(grabPop.samples-1,Mathf.RoundToInt(grabPop.frequency*.08f));
        gripSource.Play();
    }
    Coroutine speaking;
    static readonly string[] compass={"前方","右前方","右方","右后方","后方","左后方","左方","左前方"};
    string Clock => $"{(int)elapsed/60:00}:{(int)elapsed%60:00}";
    bool Playing => mode==Mode.Hunt || mode==Mode.Fix || mode==Mode.Map;
    Vector2 Pos => new(player.position.x,player.position.z);
    float Distance => Vector2.Distance(Pos,treasure);
    Merchant NearbyMerchant=>MerchantAt(Pos);
    Merchant MerchantAt(Vector2 p)
    {
        var shopArea=ShopZone;
        var traderArea=TraderZone;
        if(!shopArea.Contains(p))return traderArea.Contains(p)?traderMerchant:null;
        if(!traderArea.Contains(p))return shopMerchant;
        // 只有两个矩形都命中时，才按到 NPC 的距离决定优先级。
        return (p-traderArea.center).sqrMagnitude<(p-shopArea.center).sqrMagnitude?traderMerchant:shopMerchant;
    }
    string Mission => !equipped ? (!offer ? "和探险家哥哥聊一聊" : coins<price?"去找蟋蟀商人":"回去购买装备")
        : broken?"探测仪坏了，找小乐帮忙":lit ? StoneMission
        : Distance<signalRadius?"好像越来越近了":"沿小路探索，听听探测仪的声音";

    void Start()
    {
        voice=gameObject.AddComponent<AudioSource>();
        fx=gameObject.AddComponent<AudioSource>();
        ping=Chime(780,false); ding=Chime(880,true);
        PrepareWorld();
        PrepareArt();
        InitializeSpeaker();
        fixedAudio=new ParkVoiceCache();
        armed=false;
#if UNITY_EDITOR
        CollectParkAudio();
#endif
        gripSource=gameObject.AddComponent<AudioSource>();
        gripSource.clip=grabPop;
        gripSource.volume=.85f;
        if(placePop)placePop.LoadAudioData();
        if(grabPop)grabPop.LoadAudioData();
        if(enabled)ShowRegistration();
    }

    const string IntroThought="老师把宝藏藏在公园里啦！和小乐、小美组成寻宝小队去寻宝吧！";
    const string LimitThought="老师说过，没有装备不可以探险哦！";
    const string FaultThought="呀，探测仪怎么不亮了？是不是坏了？";
    const string StoneThought="呀，石头太重我搬不动";
    [Min(1),InspectorName("心声最短显示时间（秒）")] public float thoughtSeconds=3.5f;
    [SerializeField,HideInInspector] AudioClip[] thoughtClips;
    System.Threading.Tasks.Task<float[]> pendingThought;
    AudioClip generatedThought;
    string thought;
    float thoughtRemaining;

    static string ThoughtKey(string text)=>new string(Array.FindAll(text.ToCharArray(),
        c=>!char.IsWhiteSpace(c) && !char.IsPunctuation(c)));

#if UNITY_EDITOR
    // Called in Play Mode and on the build's scene copy. No generated manifest or Resources copy.
    public void CollectParkAudio()
    {
        grabPop=UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Music/universfield-bubble-pop-02-293341.mp3");
        placePop=UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Music/freesound_community-pop-1-35897.mp3");
        const string folder="Assets/Music/TTS";
        var clips=new List<AudioClip>();
        if(UnityEditor.AssetDatabase.IsValidFolder(folder))
        {
            foreach(var id in UnityEditor.AssetDatabase.FindAssets("t:AudioClip",new[]{folder}))
            {
                string path=UnityEditor.AssetDatabase.GUIDToAssetPath(id);
                string key=ThoughtKey(System.IO.Path.GetFileNameWithoutExtension(path));
                if(key!=ThoughtKey(IntroThought) && key!=ThoughtKey(LimitThought) &&
                    key!=ThoughtKey(FaultThought) && key!=ThoughtKey(StoneThought) &&
                    key!=ThoughtKey(ParkShopDialogue.Prompts.Hunt) && key!=ThoughtKey(ParkShopDialogue.Prompts.Map) &&
                    key!=ThoughtKey(ParkShopDialogue.Prompts.Repair))continue;
                var clip=UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                if(clip)clips.Add(clip);
            }
        }
        thoughtClips=clips.ToArray();
    }
#endif

    void Intro()
    {
        Say("我的心声",IntroThought,null,null);
        introShowing=true;
        Thought(IntroThought);
    }

    void Thought(string line)
    {
        StopMapAudio();
        thought=line;
        thoughtRemaining=Mathf.Max(1,introShowing?introSeconds:thoughtSeconds);
        if(!readAloud)return;
        var clip=ManualRecording(line);
        if(clip){PlayThought(clip);return;}
        string slot=line switch {
            IntroThought=>"thought-intro",LimitThought=>"thought-limit",
            FaultThought=>"thought-fault",StoneThought=>"thought-stone",
            _=>throw new ArgumentException(nameof(line))
        };
        pendingThought=fixedAudio.Load(slot,line,ThoughtVoice,FixedSpeechSource());
    }

    AudioClip ManualRecording(string line)
    {
        if(thoughtClips==null)return null;
        var exact=Array.Find(thoughtClips,c=>c && c.name==line);
        if(exact)return exact;
        return Array.Find(thoughtClips,c=>c && ThoughtKey(c.name)==ThoughtKey(line));
    }

    void PlayThought(AudioClip clip)
    {
        voice.clip=clip;
        voice.Play();
        thoughtRemaining=Mathf.Max(thoughtRemaining,clip.length+.15f);
    }

    void ClearThought()
    {
        if(thought==null)return;
        thought=null;
        StopMapAudio();
    }

    void TickThought(float delta,bool skip)
    {
        if(thought==null)return;
        if(!skip && pendingThought!=null && pendingThought.IsCompleted)
        {
            var task=pendingThought;
            pendingThought=null;
            try
            {
                var data=task.GetAwaiter().GetResult();
                if(data!=null)
                {
                    generatedThought=ParkVoiceCache.Clip(thought,data);
                    PlayThought(generatedThought);
                }
            }
            catch(Exception e){Debug.LogWarning("[心声] 保留文字提示 "+e.GetType().Name);}
        }
        thoughtRemaining-=Mathf.Min(delta,.1f);
        if(!skip && thoughtRemaining>0)return;
        ClearThought();
        if(!introShowing)return;
        introShowing=false;
        started=true;
        Walk();
    }

    void Help()=>Say("探险手册",poseActive
        ?"左右交替踏步前进，转肩改变方向，回正就停止转向。点击右上角骨架或按 R 重新校准，按 F3 恢复键鼠。"
        :"默认和小美说话，喊名字换伙伴，走近商人自动切换。V 开关语音，E 互动，1、2 找伙伴。C 切换视角，鼠标环视，WASD 移动，Tab 切换鼠标。F3 踏步体感。任务中握拳抓，张手放。","知道了",started?Walk:Intro);

    void Say(string name,string line,string a,Action first,string b=null,Action second=null,string clip=null,string c=null,Action third=null)
    {
        study?.EndRound("中断",coins);
        ClearThought();
        introShowing=false;
        inComfort=false;
        StopVoice();
        if(Playing) { hands.Dispose(); StopMapAudio(); }
        mode=Mode.Talk;
        refreshCoinDialog=null;
        who=name;speech=line;
        responses[0]=a; responses[1]=b; responses[2]=c;
        choices[0]=first;choices[1]=second;choices[2]=third;
        untilChoice=Time.unscaledTime+.18f;
        Speak(clip);
    }

    float resumeEventsAt;
    void Walk()=>ReturnToPark(false);
    void ReturnToPark(bool continueMapAudio)
    {
        study?.EndRound("中断",coins);
        bool finishedTask=InComfort || mode==Mode.Map;
        if(mode==Mode.Map)
        {
            review=false;
            nextMap=sinceGear+mapEvery;
            if(LeMapZone.Contains(Pos))leMapTriggered=true;
        }
        if(InComfort && MeiCryZone.Contains(Pos))meiCryTriggered=true;
        if(finishedTask)resumeEventsAt=Time.unscaledTime+6f;
        ClearThought();
        introShowing=false;
        inComfort=false;
        StopVoice();
        if(Playing) { hands.Close(poseActive && poseMovement); if(!continueMapAudio)StopMapAudio(); }
        mode=Mode.Walk;
        who=speech="";
        refreshCoinDialog=null;
        Array.Clear(choices,0,choices.Length);
        toastUntil=0;
        if(!continueMapAudio)Speak(null);
    }

    void Note(string t,string clip=null)
    {
        toast=t;toastUntil=Time.time+3.2f;
        if(clip!=null) Speak(clip);
    }

    //这些是按钮点击会出现的固定对话内容
    void Shop()
    {
        if(equipped){Say("探险家哥哥","寻宝图和探测仪都在背包里。祝你们寻宝顺利！","谢谢",Walk);return;}
        if(met){Quote();return;}
        Say("探险家哥哥","你好呀！这里有专门给探险小队准备的装备。","有什么用？",()=>
            Say("探险家哥哥","在寻宝图上找到自己的位置，小乐会告诉你往哪走。离宝藏越近，探测仪的声音就越急。","要多少钱？",Quote,"等会儿再来",Walk),"先看看",Walk,"shop");
    }

    void Quote()
    {
        met=true;
        string PriceLine()=>$"一套寻宝图和探测仪要 {price} 枚寻宝币。你们现在有 {coins} 枚。";
        string BuyLabel()=>coins>=price?"买一套":"钱不够怎么办？";
        Say("探险家哥哥",PriceLine(),BuyLabel(),()=>
        {
            if(coins<price)
            {
                offer=true;
                Say("探险家哥哥","有位蟋蟀商人在寻找珍贵的蟋蟀，或许你们可以去帮帮他，得到寻宝币哦！","去问问他",Walk,null,null,"money");
                return;
            }
            BuyEquipment();
            Say("探险家哥哥","寻宝图和探测仪收好啦！按 M 看地图，沿小路走过喷泉，留心探测仪的声音。","开始探险",Walk,null,null,"gear");
        },"等会儿再来",Walk);
        refreshCoinDialog=()=>{speech=PriceLine();responses[0]=BuyLabel();};
    }

    void Trader()
    {
        Say("蟋蟀商人","哎呀，草地里的珍贵蟋蟀跳得太快了！我急着找它们呢。","我能帮你吗？",()=>
        {
            offer=true;
            Say("蟋蟀商人","你们每捉到一只蟋蟀，放进右下角的口袋，我就给你们一枚寻宝币！\n（这样就能赚到装备钱啦！）","我要玩",()=>Begin(Mode.Hunt),"下次再来",Walk,"bug");
        },"先等等",Walk,"bug");
    }

    void Friend(bool isLe)
    {
        string name=isLe?"小乐":"小美";
        if(broken && isLe)
        {
            Say(name,$"探测仪坏了，我可以修理！帮我把形状和大小都对的螺丝放进孔里，装好 {required} 颗就行。","一起修",()=>Begin(Mode.Fix),"等一等",Walk,"repair");
            return;
        }
        if(AtStone)
        {
            if(isLe?askedLe:askedMei){Note(StoneMission);return;}
            Say(name,"我在这里！需要我做什么？","一起搬石头",()=>
            {
                InviteHelper(isLe);
                Walk();
            },"等一下",Walk);
            return;
        }
        Say(name,broken?"小乐很会修东西，叫他来看看吧！":InsideSignal?"听，探测仪有声音了！我们跟着声音找找吧。":equipped?"我们一起看看寻宝图，找找附近的标志吧！":offer?"好像就在前面，沿着道路走吧。":"就在前面，我们先问问探险家哥哥吧。","一起走",Walk);
    }

    // The second coordinate is world Z. Both Scene gizmos and gameplay use these bounds.
    static Rect Zone(Vector2 center,Vector2 size)
    {
        size=Vector2.Max(Vector2.zero,size);
        return new Rect(center-size*.5f,size);
    }
    public Rect LeMapZone => Zone(leMapCenter,leMapSize);
    public Rect MeiCryZone => Zone(meiCryCenter,meiCrySize);

    bool TryCompanionZone()
    {
        if(!equipped || InsideSignal || mode!=Mode.Walk)return false;
        if(!leMapTriggered && LeMapZone.Contains(Pos))
        {
            leMapTriggered=true;
            nextMap=sinceGear+mapEvery;
            Begin(Mode.Map);
            return true;
        }
        if(!meiCryTriggered && MeiCryZone.Contains(Pos))
        {
            meiCryTriggered=true;
            Comfort();
            return true;
        }
        return false;
    }

    const int ComfortGoal=3;
    bool inComfort;
    bool InComfort=>inComfort && mode==Mode.Talk;
    void Comfort(bool debug=false)
    {
        if(InsideSignal)return;
        if(!debug)
        {
            comforts++;
            if(MeiCryZone.Contains(Pos))meiCryTriggered=true;
        }
        rounds=0;
        Say("小美","怎么一直找不到路呀？我好着急……","开启语音 V",ToggleMic);
        inComfort=true;
        study?.StartRound("安慰",debug,coins);
    }

    // Gameplay cues use the current camera heading. The map and its recorded
    // compass clips keep their original north-up coordinate system.
    int ViewDirection(Vector2 destination)
    {
        Vector2 diff=destination-Pos;
        float yaw=Mathf.Atan2(diff.x,diff.y)*Mathf.Rad2Deg;
        return (Mathf.RoundToInt(Mathf.DeltaAngle(ViewYaw,yaw)/45f)+8)%8;
    }

    int Direction => (Mathf.RoundToInt(Mathf.Atan2(treasure.x-Pos.x,treasure.y-Pos.y)*Mathf.Rad2Deg/45)+8)%8;

    void Sense()
    {
        float d=Distance;
        if(!equipped || broken) return;
        if(!repaired && d<=faultRadius)
        {
            broken=true;lit=false;
            Thought(FaultThought);
            return;
        }
        if(repaired && d<=hitRadius)
        {
            if(!lit){ fx.PlayOneShot(ding);lit=true; }
            return;
        }
        lit=false;
        if(d<signalRadius && Time.time>=beep)
        {
            fx.PlayOneShot(ping,.6f);
            beep=Time.time+Mathf.Lerp(.15f,1.2f,Mathf.InverseLerp(hitRadius,signalRadius,d));//越近越快Mathf.Lerp(.15f,1.2f,Mathf.InverseLerp(hitRadius,signalRadius,d))越小，下一次来的越快
        }
    }

    void Interact()
    {
        if(mode!=Mode.Walk)return;
        if(AtStone)StoneInteract();
        else
        {
            var nearbyMerchant=NearbyMerchant;
            if(nearbyMerchant==shopMerchant)Shop();
            else if(nearbyMerchant==traderMerchant)Trader();
            else Note(Mission);
        }
    }

    bool movingWhenSpeechBegan;
    bool CanWalkAway=>!Crying && !introShowing && (listening || mode==Mode.Talk);

    void WalkAway()
    {
        if(!CanWalkAway)return;
        call?.Log.Write("Unity 退出对话","检测到移动");
        started=true;
        // Movement can skip the farewell, but cannot cancel an accepted task.
        if(afterReply!=AfterReply.None && afterReply!=AfterReply.Walk)FinishAction();
        else Walk();
    }

    void Update()
    {
        if(registering){RegistrationKeys();return;}
        if(HandleCheatMenu())
        {
            StopVoice();
            if(poseCamera!=null)StopPoseCapture(false);
            return;
        }
        if(mode==Mode.Reveal){AdvanceFinale(Time.deltaTime,Input.GetKeyDown(KeyCode.E));return;}
        TickThought(Time.unscaledDeltaTime,introShowing && (MoveRequested() || Input.GetKeyDown(KeyCode.V) ||
            Input.GetKeyDown(KeyCode.F3) || Input.GetKeyDown(KeyCode.E)));
        if(introShowing)
        {
            if(Input.GetKeyDown(KeyCode.F1))Help();
            return;
        }
        if(mode==Mode.Walk && HandlePoseCalibration()){StopVoice();return;}
        if(Input.GetKeyDown(KeyCode.V) && !Playing) ToggleMic();
        if(CanWalkAway)
        {
            if(poseActive && poseConfirmed)MoveByPose(0,true);
            bool moving=MoveRequested() || (poseActive && poseMotion.Walking);
            if(!moving)movingWhenSpeechBegan=false;
            else if(!movingWhenSpeechBegan)WalkAway();
        }
        else movingWhenSpeechBegan=false;
        bool talkingBeforePump=listening;
        PumpVoice();
        if(!talkingBeforePump && listening)
            movingWhenSpeechBegan=MoveRequested() || (poseActive && poseMotion.Walking);
        if(Input.GetKeyDown(KeyCode.H) && Playing) SwitchHands();
        if(started && mode!=Mode.Win && mode!=Mode.Reveal)
        {
            elapsed+=Time.deltaTime;
            if(equipped && !InsideSignal && mode==Mode.Walk && !listening)sinceGear+=Time.deltaTime;
        }
        if(listening)
        {
            if(Input.GetKeyDown(KeyCode.Escape)){ToggleMic();return;}
            if(Input.GetKeyDown(KeyCode.E))
            {
                if(AtStone && CanWalkAway && (afterReply==AfterReply.None || afterReply==AfterReply.Walk))
                {
                    WalkAway();
                    Interact();
                    return;
                }
                ToggleMic();
                if(mode==Mode.Walk)Interact();
                return;
            }
            if(afterReply==AfterReply.None && !InComfort)
            {
                if(Input.GetKeyDown(KeyCode.Alpha1)){Friend(true);return;}
                if(Input.GetKeyDown(KeyCode.Alpha2)){Friend(false);return;}
            }
            if(mode==Mode.Walk && InFirstPerson && !poseActive)LookAround();
            return;
        }
        if(mode==Mode.Talk)
        {
            if(InComfort || Time.unscaledTime<untilChoice) return;
            if(Input.GetKeyDown(KeyCode.Return)||Input.GetKeyDown(KeyCode.Space)||Input.GetKeyDown(KeyCode.Alpha1)) choices[0]?.Invoke();
            else if(Input.GetKeyDown(KeyCode.Alpha2)||Input.GetKeyDown(KeyCode.Escape)) choices[1]?.Invoke();
            return;
        }
        if(Playing){ PlayFrame();return; }
        if(mode!=Mode.Walk) return;
        if(Input.GetKeyDown(KeyCode.C))TogglePerspective();
        bool allowEvents=Time.unscaledTime>=resumeEventsAt && thought==null && !lit && !InsideSignal;
        if(equipped && allowEvents)
        {
            if(comforts<2 && sinceGear>=(comforts==0?firstComfort:secondComfort)){Comfort();return;}
            if(sinceGear>=nextMap)
            {
                nextMap=sinceGear+mapEvery;
                Begin(Mode.Map);return;
            }
        }
        if(Input.GetKeyDown(KeyCode.Alpha1)){Friend(true);return;}
        if(Input.GetKeyDown(KeyCode.Alpha2)){Friend(false);return;}
        if(Input.GetKeyDown(KeyCode.M) && equipped && !InsideSignal){Begin(Mode.Map);return;}
        if(Input.GetKeyDown(KeyCode.E)){Interact();return;}
        if(Input.GetKeyDown(KeyCode.F1)){Help();return;}
        MoveTeam();
        if(allowEvents && TryCompanionZone())return;
        Sense();
    }

    void Speak(params string[] keys)
    {
        if(speaking!=null) StopCoroutine(speaking);
        voice.Stop();
        if(!listening && !(armed && mode==Mode.Talk && CurrentRole!=ParkShopDialogue.Role.None) && readAloud && keys!=null && keys.Length>0 && keys[0]!=null) speaking=StartCoroutine(Read(keys));
    }
    IEnumerator Read(string[] keys)
    {
        foreach(var key in keys)
        {
            voice.clip=Resources.Load<AudioClip>("Park/Voice/"+key);
            if(!voice.clip)continue;
            voice.Play();
            yield return new WaitForSeconds(voice.clip.length+.16f);
        }
    }

    static AudioClip Chime(float f,bool chord)
    {
        int n=chord?22050:4800;
        n = n * 1;
        var clip=AudioClip.Create("Beacon",n,1,22050,false);
        var samples=new float[n];
        for(int i=0;i<n;i++)
        {
            float t=i/22050f;
            float x=t*2*Mathf.PI*f;
            samples[i]=(
                .3f*Mathf.Sin(x)+(
                chord?.18f*Mathf.Sin(1.5f*x):0
                )
                )*Mathf.Exp(-6f*i/n)*Mathf.Min(1,t*120);
        }
        clip.SetData(samples,0);return clip;
    }

    void OnApplicationQuit()=>study?.Finish(mode==Mode.Win,coins,elapsed);
    void OnDestroy()
    {
        study?.Finish(mode==Mode.Win,coins,elapsed);
        StopMapAudio();
        entrance?.Dispose();
        hands.Dispose();
        StopVoice();
        if(ping)Destroy(ping);
        if(ding)Destroy(ding);
        treasureEffects?.Dispose();
        ReleaseArt();
    }
}

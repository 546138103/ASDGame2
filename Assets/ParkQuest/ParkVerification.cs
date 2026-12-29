#if UNITY_EDITOR
using UnityEngine;
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Concurrent;
using Newtonsoft.Json.Linq;
using Role=ParkShopDialogue.Role;
public sealed partial class ParkQuest
{
    public void VerifyRoute()
    {
        void Check(bool ok,string item){if(!ok)throw new InvalidOperationException("[Park] "+item);}
        void Yes()=>choices[0]();
        armed=useCamera=readAloud=false;
        if(registering){voiceOnStart=false;StartAdventure();}
        Check(!!hopper && !!atlas && !!chest && !!stone,"art");
        Check(party.All(a=>a.height>.5f),"rig");
        Debug.Log("[Park] heights "+string.Join(", ",party.Select(a=>a.height))+" chest="+chest.GetComponentInChildren<MeshRenderer>(true).bounds);
        if(introShowing)
        {
            Check(thought==IntroThought,"opening thought");
            TickThought(0,true);
        }
        Check(started && mode==Mode.Walk,"opening closes");
        var exit=entrance.Clamp(new Vector2(-26f,10f));
        player.position=World(exit+Vector2.up*.1f);
        MoveInDirection(Vector2.down,.16f);
        Check(Vector2.Distance(Pos,exit)<.001f && thought==null && mode==Mode.Walk,"no instant boundary thought");
        // 从零开始模拟时钟，避免实际帧时间的小数误差改变恰好两秒的断言。
        entrance.Hide();
        const double t=0;
        bool Near(float gap,double seconds)=>entrance.Approach(exit+Vector2.up*gap,Vector2.zero,t+seconds,.75f,2);
        Check(!Near(1,0) && !Near(.5f,0) && !Near(.5f,1.99) && Near(.5f,2) && !Near(.5f,6),"stationary boundary once");
        Check(!Near(1,7) && !Near(.3f,8) && !Near(1,9) && !Near(.3f,10),"leave resets reminder");
        entrance.Hide();
        Check(!Near(.3f,12) && Near(.3f,14),"interrupted boundary attempt");
        Near(1,15);
        player.position=World(ShopPoint);Interact();Yes();Yes();Yes();Yes();
        Check(!equipped && offer && coins==0 && mode==Mode.Walk,"price gate");
        player.position=World(TraderPoint);
        Interact();Yes();Yes();
        Check(mode==Mode.Hunt,"trader");
        for(int i=0;i<price;i++)
        {
            Hatch();
            Grab(bugs[0].at);Release(pocket.center);
            Check(coins==i+1 && flying.Count==i+1,"one reward per catch");
            if(i==0 && price>1){LeaveTask();Check(coins==1,"bank");Yes();}
        }
        LeaveTask();choices[1]();
        player.position=World(ShopPoint);
        Interact();Yes();Yes();
        Check(equipped && coins==0 && mode==Mode.Walk,"purchase");
        player.position=World(exit);
        MoveInDirection(Vector2.down,.1f);
        Check(Pos.y<exit.y && thought==null,"equipment opens path");
        // The rotated Players parent previously caused continuous drift beside the fountain.
        player.position=World(new Vector2(11.26206f,3.351059f));
        for(int i=0;i<400 && (i==0 || walking.Any(w=>w));i++)MoveInDirection(Vector2.zero,.08f);
        var resting=party.Select(a=>a.root.localPosition).ToArray();
        float stoppedStride=stride;
        for(int i=0;i<120;i++)
        {
            MoveInDirection(Vector2.zero,1f/60);
            Check(!walking.Any(w=>w) && stride==stoppedStride,"idle incorrectly reported as walking");
            for(int j=0;j<party.Length;j++)
                Check(party[j].root.localPosition.Equals(resting[j]),"idle position drift");
        }
        player.position=World(leMapCenter);
        Check(TryCompanionZone() && mode==Mode.Map,"Le map zone");
        Walk();Check(!TryCompanionZone(),"Le map zone once");
        player.position=World(start);
        Begin(Mode.Map);Grab(MapPoint(treasure));Check(!correct,"wrong pin");
        Grab(MapPoint(Pos));Check(!correct,"no second choice");
        Display();
        Check(review && answerTime-Time.unscaledTime>=mapReviewSeconds-.01f,"review delay");
        Check(actualPin.gameObject.activeInHierarchy && Vector2.Distance(UI.ToStage(actualPin.position),MapPoint(Pos))<.1f &&
              Vector2.Distance(UI.ToStage(UI["answer"].rect.position),answer)<.1f,"map pins");
        Check(searchArea.rect.Contains(searchArea.InverseTransformPoint(UI.FromStage(MapPoint(treasure)))),"treasure in shaded area");
        answerTime=0;PlayFrame();Display();
        Check(mode==Mode.Walk && !review && !listening && !UI["talk"].rect.gameObject.activeSelf,"wrong pin closes map");
        Begin(Mode.Map);Grab(MapPoint(Pos));Check(correct && Direction==3,"map bearing");
        answerTime=0;PlayFrame();Check(mode==Mode.Walk,"correct pin closes map");
        player.position=World(meiCryCenter);
        Check(TryCompanionZone() && Crying,"Mei comfort zone");
        VerifyComfortTurns();
        Check(!TryCompanionZone(),"Mei comfort zone once");
        player.position=World(treasure+Vector2.up*Mathf.Lerp(StoneClearance,faultRadius,.75f));Sense();
        Check(broken && !lit && !repaired && thought==FaultThought,"fault");
        thoughtRemaining=.01f;TickThought(.02f,false);
        Check(thought==null && mode==Mode.Walk,"thought expires without input");
        Friend(true);Yes();
        Check(mode==Mode.Fix,"repair");
        LeaveTask();Yes();
        for(int i=0;i<required;i++)
        {
            Check(tray.Count(a=>a==target)==1,"unique");
            Grab(Cell(Array.FindIndex(tray,a=>a!=target)).center);Release(hole);
            Check(score==i,"distractor");
            Grab(Cell(Array.IndexOf(tray,target)).center);Release(hole);
        }
        Check(!broken && repaired,"fixed");Yes();
        player.position=World(treasure+Vector2.up*Mathf.Lerp(StoneClearance,hitRadius,.5f));
        Sense();Check(lit,"steady");
        Check(InsideSignal && !TryCompanionZone(),"no companion task near treasure");
        Begin(Mode.Map);Comfort();
        Check(mode==Mode.Walk && !Crying,"signal blocks map and comfort");
        Interact();Check(mode==Mode.Reveal && finaleStep==FinaleStep.TryAlone,"solo effort");
        AdvanceFinale(1.7f,false);
        Check(thought==StoneThought && mode==Mode.Walk,"stone thought");
        Friend(true);Check(thought==null && CanWalkAway,"interrupt thought");WalkAway();
        Check(mode==Mode.Walk && !askedLe,"movement closes dialogue");
        Friend(true);Yes();Check(askedLe && !askedMei && mode!=Mode.Reveal,"one friend");
        Interact();Check(mode==Mode.Walk,"cannot lift with one friend");
        Friend(false);Yes();
        Interact();Check(mode==Mode.Walk && ReadyCount<2,"invitations alone cannot lift");
        for(int i=0;i<1800 && ReadyCount<2;i++)MoveHelpers(.02f);
        Check(ReadyCount==2 && mode==Mode.Walk,"wait for explicit lift");
        player.position=World(treasure+Vector2.up*(signalRadius+.1f));
        MoveInDirection(Vector2.zero,.05f);
        Check(!askedLe && !askedMei && !heavy && walking[1] && walking[2],"resume following outside signal");
        player.position=World(treasure+Vector2.up*hitRadius*.97f);Sense();
        Friend(false);Yes();Friend(true);Yes();
        for(int i=0;i<200 && ReadyCount<2;i++)MoveHelpers(.02f);
        Interact();
        Check(mode==Mode.Reveal && finaleStep==FinaleStep.LineUp,"collaboration");
        for(int i=0;i<350 && finaleStep!=FinaleStep.WaitOpen;i++)AdvanceFinale(.02f,false);
        AdvanceFinale(5,false);
        Check(finaleStep==FinaleStep.WaitOpen && chest.gameObject.activeSelf &&
            Quaternion.Angle(hinge.localRotation,Quaternion.identity)<.01f,"wait for chest key");
        AdvanceFinale(.01f,true);
        for(int i=0;i<180 && mode!=Mode.Win;i++)AdvanceFinale(.02f,false);
        Check(mode==Mode.Win && Quaternion.Angle(hinge.localRotation,Quaternion.identity)>90,"open, cheer, win");
        Debug.Log("[Park] PASS purchase, repeat, map, comfort, fault, repair, treasure");
    }

    static JObject SampleReply(Role speaker,params string[] flags)
    {
        var obj=new JObject {["speaker"]=speaker.ToString(),["reply"]="好呀"};
        foreach(string key in ParkReply.Schema()["required"].Values<string>().Skip(2))obj[key]=false;
        foreach(var flag in flags)obj[flag]=true;
        return obj;
    }

    static ParkReply Example(Role speaker,params string[] flags)=>ParkReply.Parse(SampleReply(speaker,flags).ToString());

    void VerifyComfortTurns()
    {
        activeRole=Role.Mei;
        study?.Utterance();
        ApplyReply(Example(Role.Mei,"endConversation"));
        WalkAway();
        if(!Crying || rounds!=0 || Allowed(Example(Role.Le)))throw new InvalidOperationException("comfort lock");
        for(int i=1;i<=ComfortGoal;i++)
        {
            study?.Utterance();
            ApplyReply(Example(Role.Mei,"isComfort"));
            if(rounds!=i || (i<ComfortGoal)!=(afterReply==AfterReply.None))throw new InvalidOperationException("comfort count");
        }
        FinishAction();
        if(InComfort || mode!=Mode.Walk)throw new InvalidOperationException("comfort exit");
    }

    // 不开麦、不访问云端。模拟三个接口，仍走实际分包、解析、音色选择、播放和动作检查。
    sealed class FakeSpeech : IParkSpeech
    {
        public Role speaker=Role.Le;
        public string[] flags=Array.Empty<string>();
        public int sent,spoken;
        public string voice,spokenText;
        public bool holdSpeech;
        public string transcript="小乐，我们来一起玩吧";
        public JObject lastRequest;
        public Task<JObject> Recognize(BlockingCollection<byte[]> frames,CancellationToken token,Action tailSent)
        {
            var input=frames.GetConsumingEnumerable(token).Single();
            var packet=DoubaoSpeech.Frame(-2,input);
            tailSent();
            if(packet[1]!=0x23 || packet[4]!=255 || packet[7]!=254)throw new Exception("ASR framing");
            var response=DoubaoSpeech.Frame(1,System.Text.Encoding.UTF8.GetBytes(JObject.FromObject(new {result=new {text=transcript}}).ToString()));
            response[1]=0x93;
            var json=DoubaoSpeech.Decode(response,out bool final);
            if(!final)throw new Exception("ASR final");
            return Task.FromResult(json);
        }

        public Task<JObject> Chat(JObject body,CancellationToken token)
        {
            sent++;
            lastRequest=body;
            var user=JObject.Parse((string)body["messages"][1]["content"]);
            if((flags.Length==0 && (string)user["state"]["current"]!="Mei") || (string)user["speech"]!=transcript ||
                body["tools"]!=null || (bool)body["response_format"]["json_schema"]["strict"]!=true)
                throw new Exception("request");
            return Task.FromResult(JObject.FromObject(new {choices=new[]{new {
                finish_reason="stop",message=new {content=SampleReply(speaker,flags).ToString()}
            }}}));
        }

        static async Task<float[]> SlowResponse(CancellationToken token)
        {
            await Task.Delay(Timeout.Infinite,token).ConfigureAwait(false);
            return Array.Empty<float>();
        }

        public Task<float[]> Synthesize(string line,string speaker,CancellationToken token)
        {
            spoken++;
            voice=speaker;
            spokenText=line;
            if(holdSpeech)return SlowResponse(token);
            if(flags.Length==0 && line!="好呀")throw new Exception("TTS caption");
            var row=new JObject {["code"]=0,["data"]=Convert.ToBase64String(new byte[1600])}.ToString(Newtonsoft.Json.Formatting.None);
            return Task.FromResult(DoubaoSpeech.ReadPcm(row+"\n"+row+"\n{\"code\":20000000}"));
        }
    }

    // 在内存里验证缓存，避免写入玩家的真实目录或访问语音服务。
    sealed class MemoryVoiceCache : ParkVoiceCache
    {
        internal readonly System.Collections.Generic.Dictionary<string,byte[]> files=new();
        protected override byte[] Read(string path)=>files.TryGetValue(path,out var bytes)?bytes:null;
        protected override void Write(string path,byte[] bytes)=>files[path]=bytes;
        protected override void Remove(string path)=>files.Remove(path);
    }

    public static void VerifyFixedAudio()
    {
        void Check(bool ok,string message){if(!ok)throw new Exception(message);}
        var cache=new MemoryVoiceCache();
        var fake=new FakeSpeech {flags=new[]{"isComfort"}};
        Task<float[]> Fetch(string line,string speaker=ThoughtVoice)=>cache.Load("thought-stone",line,speaker,fake);
        const string changed="石头真重呀！";
        var both=Task.WhenAll(Fetch(StoneThought),Fetch(StoneThought)).GetAwaiter().GetResult();
        Check(fake.spoken==1 && both[0].SequenceEqual(both[1]) && both[1].Length==1600,"duplicate synthesis");
        string AudioFile()=>cache.files.Keys.Single(p=>p.EndsWith(".wav"));
        Check(System.IO.Path.GetFileName(AudioFile())==StoneThought+".wav","filename");
        fake.flags=Array.Empty<string>();
        try{Fetch(changed).GetAwaiter().GetResult();throw new Exception("expected failure");}
        catch(Exception e) when(e.Message=="TTS caption"){}
        Check(cache.Load("thought-stone",StoneThought,ThoughtVoice,null).Result.Length==1600,"lost previous clip");
        fake.flags=new[]{"isComfort"};
        Fetch(changed).Wait();
        Check(System.IO.Path.GetFileName(AudioFile())==changed+".wav","stale file");
        Fetch(changed,leVoice).Wait();
        Check(fake.spoken==4 && fake.voice==leVoice,"voice update");
        cache.files[AudioFile()]=new byte[44];
        Fetch(changed,leVoice).Wait();
        Check(fake.spoken==5 && cache.files[AudioFile()].Length==3244,"invalid cache");
        var samples=new[]{-1f,-.25f,0f,.5f,32767/32768f};
        Check(ParkVoiceCache.Decode(ParkVoiceCache.Encode(samples)).SequenceEqual(samples),"WAV round trip");
    }

    // 故意让假模型每轮都回错误角色和开地图动作，验证 Unity 始终只让小美说话。
    void VerifyComfortConversation()
    {
        Comfort(true);
        activeRole=CurrentRole;
        var fake=new FakeSpeech {speaker=Role.Le};
        call=new ParkVoiceSession(fake,streamOutput,false);
        void Turn(string text,bool valid,int expected)
        {
            int before=rounds;
            string last=call.Caption;
            fake.transcript=text;
            fake.flags=valid?new[]{"isComfort","wantOpenMap"}:new[]{"wantOpenMap","endConversation"};
            call.StartInput();call.Append(new byte[640]);call.EndInput();
            var clock=System.Diagnostics.Stopwatch.StartNew();
            while(call.Caption==last && clock.ElapsedMilliseconds<1500)
            {
                call.Tick(.01f,.8f,false,RequestReply,ChooseVoice,ApplyReply);
                EnterNarratedGame();
                if(call==null)throw new Exception("task escaped comfort");
                Thread.Sleep(1);
            }
            if(call.Caption==last || fake.voice!=meiVoice || activeRole!=Role.Mei || !InComfort ||
               rounds!=expected || call.History.Count!=expected || call.Caption!=fake.spokenText)
                throw new Exception("comfort voice, history or progress");
            var request=fake.lastRequest;
            var input=JObject.Parse((string)request["messages"][1]["content"]);
            var fields=request["response_format"]["json_schema"]["schema"]["properties"];
            if((int)input["state"]["comfortCount"]!=before || (string)input["lastQuestion"]!=last ||
               input["history"].Count()!=before || fields["speaker"]["enum"].Count()!=1 ||
               (string)fields["speaker"]["enum"][0]!="Mei" || fields.Count()!=11 ||
               ((string)request["messages"][0]["content"]).Contains("捉蟋蟀"))
                throw new Exception("comfort prompt isolation");
            if(!input[valid?"onComfort":"stillWorried"].Values<string>().Contains(call.Caption) ||
               (expected<ComfortGoal)!=(afterReply==AfterReply.None))
                throw new Exception("comfort stage mismatch");
        }
        Turn("小乐，我们来一起玩吧",false,0);
        Turn("别急，我在呢",true,1);
        Turn("我想吃冰淇淋",false,1);
        Turn("我们慢慢找",true,2);
        Turn("再见",false,2);
        Turn("我会一直陪你",true,3);
        FinishAction();
        if(InComfort || mode!=Mode.Walk || call!=null || ParkReply.Schema()["properties"]["speaker"]["enum"].Count()!=4)
            throw new Exception("ordinary dialogue not restored");
    }

    void VerifySpeechPipeline(string speech="小乐，我们来一起玩吧")
    {
        var fake=new FakeSpeech {transcript=speech};
        if(!streamOutput)streamOutput=gameObject.AddComponent<AudioSource>();
        activeRole=Role.Mei;
        call=new ParkVoiceSession(fake,streamOutput,false);
        try
        {
            call.StartInput();
            call.Append(new byte[640]);
            call.EndInput();
            // FakeSpeech 的任务都在线程池执行，不依赖 Unity 主线程。
            var clock=System.Diagnostics.Stopwatch.StartNew();
            while(!call.ConversationVisible && clock.ElapsedMilliseconds<1500)
            {
                call.Tick(.01f,.8f,false,RequestReply,ChooseVoice,ApplyReply);
                Thread.Sleep(1);
            }
            var body=fake.lastRequest;
            var input=JObject.Parse((string)body["messages"][1]["content"]);
            var state=input["state"];
            var fields=body["response_format"]["json_schema"]["schema"]["properties"];
            if(state["crying"]!=null || state["comfortCount"]!=null || state["comfortGoal"]!=null ||
                input["history"].Count()!=0 || (string)input["speech"]!=speech || fields["speaker"]["enum"].Count()!=4 ||
                ((string)body["messages"][0]["content"]).Contains("达到目标简短道谢"))
                throw new Exception("comfort context leaked into ordinary speech");
            if(activeRole!=Role.Le || fake.sent!=1 || fake.spoken!=1 || fake.voice!=leVoice ||
               call.Caption!="好呀" || streamOutput.clip?.samples!=1600 || afterReply!=AfterReply.None)
                throw new Exception("one turn, one speaker");
        }
        finally{StopVoice();}
        InitializeSpeaker();
    }

    // 只输入音量数值，无麦克风或网络依赖。
    public static void VerifyVoiceGate()
    {
        void Check(bool ok,string item){if(!ok)throw new InvalidOperationException(item);}
        foreach(float room in new[]{.002f,.018f,.026f})
        {
            var gate=new ParkVoiceGate();
            bool Step(float rms,bool recording=true)=>gate.Step(rms,.012f,.8f,recording);
            for(int i=0;i<100;i++)
                Check(!Step(room*(1+.05f*(i%4)),false),"ambient triggered ASR");
            for(int i=0;i<3;i++)Check(Step(.08f,false)==(i==2),"speech start");
            for(int i=0;i<180;i++)Check(!Step(.08f),"continuous speech");
            for(int i=0;i<30;i++)Check(!Step(room),"short pause");
            for(int i=0;i<5;i++)Check(!Step(.07f),"resume");
            int quiet=0;
            for(int i=0;i<55;i++)
            {
                bool spike=i%10==5 || i%10==6;
                if(!spike)quiet++;
                bool stop=Step(spike?.065f:room);
                Check(stop==(quiet==40),"end with short noise spikes");
                if(stop)break;
            }
            Check(quiet==40,"pause never ended");
        }
    }

    void VerifyNarratedGame(Role speaker,string flag,Mode expected,bool delay=false)
    {
        var fake=new FakeSpeech {speaker=speaker,flags=new[]{flag},holdSpeech=delay};
        activeRole=CurrentRole;
        call=new ParkVoiceSession(fake,streamOutput,false);
        call.StartInput();call.Append(new byte[640]);call.EndInput();
        var clock=System.Diagnostics.Stopwatch.StartNew();
        while(call!=null && clock.ElapsedMilliseconds<1500)
        {
            call.Tick(.01f,.8f,false,RequestReply,ChooseVoice,ApplyReply);
            EnterNarratedGame();
            Thread.Sleep(1);
        }
        if(mode!=expected || taskNarration==null || taskNarration.ConversationVisible || call!=null)
            throw new Exception("game must open before speech playback");
        if(delay)
        {
            var previous=readAloud;
            var muted=voice.mute;
            try
            {
                readAloud=true;
                voice.mute=true;
                narrationDeadline=Time.realtimeSinceStartup-1;
                PumpNarration();
                if(taskNarration!=null || !RuleClip() || voice.clip!=RuleClip())throw new Exception("missing timeout fallback");
                StopMapAudio();
            }
            finally{readAloud=previous;voice.mute=muted;}
            return;
        }
        while(taskNarration!=null && !taskNarration.ConversationVisible && clock.ElapsedMilliseconds<2000)
        {
            PumpNarration();
            Thread.Sleep(1);
        }
        Display();
        if(taskNarration==null || !taskNarration.ConversationVisible || fake.spokenText!=ParkShopDialogue.Prompts.Instruction(Example(speaker,flag)) || fake.spoken!=1 || fake.voice!=SpeakerVoice(speaker) ||
            UI["talk"].rect.gameObject.activeSelf || !UI["tools"].rect.gameObject.activeSelf)
            throw new Exception("game narration and UI");
    }

    public void VerifyNpcRoute()
    {
        void Check(bool ok,string item){if(!ok)throw new InvalidOperationException("[Park] "+item);}
        VerifyVoiceGate();
        VerifyFixedAudio();
        var noTasks=ParkShopDialogue.Prompts.GameInstructions(new JObject {["nearby"]="None"});
        Check(!noTasks.Contains(ParkShopDialogue.Prompts.Hunt) && !noTasks.Contains(ParkShopDialogue.Prompts.Map) && !noTasks.Contains(ParkShopDialogue.Prompts.Repair),"inactive games excluded");
        void Turn(Role role,params string[] flags)
        {
            if(mode==Mode.Walk)SyncWalkRole();
            activeRole=CurrentRole;
            var r=Example(role,flags);
            Check(ChooseVoice(r)==SpeakerVoice(role),"speaker");
            ApplyReply(r);
        }
        void Reject(Action<JObject> edit)
        {
            var obj=SampleReply(Role.Mei);
            edit(obj);
            try{ParkReply.Parse(obj.ToString());}
            catch(Newtonsoft.Json.JsonException){return;}
            throw new InvalidOperationException("invalid reply accepted");
        }
        Reject(o=>o.Remove("isComfort"));
        Reject(o=>o["confirmPurchase"]="true");
        Reject(o=>o["speaker"]="Unknown");
        Reject(o=>o["invented"]=true);
        Check(ParkReply.Schema()["required"].Count()==11,"uniform schema");
        Check(((JObject)ParkReply.Schema()["properties"]).Properties().All(p=>!string.IsNullOrWhiteSpace((string)p.Value["description"])),"schema descriptions");
        if(registering){voiceOnStart=readAloud=false;StartAdventure();}
        armed=introShowing=useCamera=readAloud=false;
        StopVoice();Walk();player.position=World(start);
        InitializeSpeaker();SyncWalkRole();
        Check(CurrentRole==Role.Mei,"default companion");
        VerifySpeechPipeline();
        player.position=World(ShopPoint);SyncWalkRole();
        Check(CurrentRole==Role.Explorer,"approach from spawn");
        Turn(Role.Le);SyncWalkRole();
        Check(CurrentRole==Role.Le,"explicit override holds");
        player.position=World(TraderPoint);SyncWalkRole();
        Check(CurrentRole==Role.Trader,"merchant entry");
        player.position=World(treasure);SyncWalkRole();
        Check(CurrentRole==Role.Le,"return to companion");
        player.position=World(ShopPoint);
        Turn(Role.Explorer);
        Check(!offer && met,"price alone");
        Turn(Role.Explorer,"wantBuyEquipment");
        Check(!confirmingPurchase && !equipped && !Allowed(Example(Role.Explorer,"confirmPurchase")),"insufficient funds");
        Turn(Role.Explorer,"expressMoneyShortage");
        Check(offer && !equipped && !Allowed(Example(Role.Trader,"wantCatchCricket")),"clue/range");
        player.position=World(TraderPoint);
        Turn(Role.Trader);
        Check(!Allowed(Example(Role.Trader,"wantCatchCricket","endConversation")),"conflict");
        Check(!Allowed(Example(Role.Le,"wantCatchCricket")),"wrong role");
        Check(!Allowed(Example(Role.Le,"wantOpenMap")),"no equipment");
        Turn(Role.Trader,"wantCatchCricket");
        Check(afterReply==AfterReply.Hunt && !Allowed(Example(Role.Trader,"wantCatchCricket")),"no repeat");
        FinishAction();
        Check(mode==Mode.Hunt,"hunt");
        for(int i=0;i<=price;i++){held=0;Release(pocket.center);}
        LeaveTask();
        Check(coins==price+1 && lastCatch==coins,"reward");
        VerifyNarratedGame(Role.Trader,"wantCatchCricket",Mode.Hunt);
        Check(mode==Mode.Hunt && score==0,"replay");
        LeaveTask();Check(coins==price+1,"replay reward");
        Turn(Role.Trader,"endConversation");FinishAction();
        player.position=World(ShopPoint);
        Turn(Role.Explorer);
        Check(!Allowed(Example(Role.Explorer,"confirmPurchase")),"premature confirmation");
        Turn(Role.Explorer,"wantBuyEquipment");Turn(Role.Explorer);
        Check(!Allowed(Example(Role.Explorer,"confirmPurchase")),"cancel");
        Turn(Role.Explorer,"wantBuyEquipment");
        Check(!equipped && confirmingPurchase && coins==price+1,"purchase pending");
        Turn(Role.Explorer,"confirmPurchase");
        Check(!Allowed(Example(Role.Explorer,"confirmPurchase")),"duplicate payment");
        FinishAction();
        Check(equipped && coins==1 && gearNotice && gearNotice.gameObject.activeSelf && mapBadge && detectorBadge,"purchase notice");
        gearReceivedAt-=GearNoticeSeconds+1;UpdateGearNotice();
        Check(!gearNotice.gameObject.activeSelf,"notice expires");
        Friend(true);VerifyNarratedGame(Role.Le,"wantOpenMap",Mode.Map);
        Check(mode==Mode.Map,"map");
        OnApplicationFocus(false);
        Grab(MapPoint(Pos));
        Check(taskNarration!=null && mapFeedbackPending && review,"early choice preserves narration");
        StopNarration();PlayFrame();
        Check(!mapFeedbackPending,"map feedback resumes");Walk();
        SelectSpeaker(Role.Mei);
        VerifyComfortConversation();
        Check(CurrentRole==Role.Mei,"default addressee after comfort");
        VerifySpeechPipeline("小乐，你在干嘛？");
        broken=true;Friend(true);VerifyNarratedGame(Role.Le,"wantRepair",Mode.Fix);
        Check(mode==Mode.Fix && RuleClip(),"repair fallback");Walk();
        Friend(true);VerifyNarratedGame(Role.Le,"wantRepair",Mode.Fix,true);Walk();
        broken=false;lit=repaired=true;
        player.position=World(treasure+Vector2.up*hitRadius*.9f);
        Friend(true);Turn(Role.Le,"wantMoveStone");FinishAction();
        Friend(false);Turn(Role.Mei,"wantMoveStone");
        FinishAction();
        Check(askedLe && askedMei && AtStone && mode==Mode.Walk,"spoken invitations wait for player");
        activeRole=CurrentRole;
        Check(!Allowed(Example(Role.Le,"wantOpenMap")),"no voice map during signal");
        Check(CalledBoth("小乐、小美，帮我搬石头！") && !CalledBoth("小美，帮我叫小乐"),"joint invitation");
        StopVoice();
    }
}
#endif

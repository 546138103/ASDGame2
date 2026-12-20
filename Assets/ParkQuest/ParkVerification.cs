#if UNITY_EDITOR
using UnityEngine;
using System;
using System.Linq;
using Newtonsoft.Json.Linq;
using Intent=ParkShopDialogue.Intent;
using Role=ParkShopDialogue.Role;
public sealed partial class ParkQuest
{
    public void VerifyRoute()
    {
        void Check(bool ok,string item){if(!ok)throw new InvalidOperationException("[Park] "+item);}
        void Yes()=>choices[0]();
        armed=useCamera=readAloud=false;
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
        double t=Time.unscaledTimeAsDouble;
        bool Push(double seconds)=>entrance.Approach(exit,Vector2.down,t+seconds);
        Check(!Push(2.9),"early reminder");
        entrance.Approach(exit,Vector2.zero,t+3);
        Check(!Push(4) && !Push(7) && Push(7.01) && !Push(11),"hold for over three seconds once");
        entrance.Approach(exit,Vector2.right,t+12);
        Check(!Push(13) && !Push(15),"parallel movement resets reminder");
        entrance.Hide();
        Check(!Push(20),"interrupted boundary attempt");
        entrance.Approach(exit,Vector2.zero,t+21);
        player.position=World(ShopPoint);Interact();Yes();Yes();Yes();Yes();
        Check(!equipped && offer && coins==0 && mode==Mode.Walk,"price gate");
        player.position=World(TraderPoint);
        Interact();Yes();Yes();
        Check(mode==Mode.Hunt,"trader");
        for(int i=0;i<price;i++)
        {
            Hatch();
            Grab(bugs[0].at);Release(pocket.center);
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
        Interact();Check(thought==StoneThought && mode==Mode.Walk,"stone thought");
        Friend(true);Check(thought==null && CanWalkAway,"interrupt thought");WalkAway();
        Check(mode==Mode.Walk && !askedLe,"movement closes dialogue");
        Friend(true);Yes();Check(askedLe && !askedMei && mode!=Mode.Reveal,"one friend");
        Yes();Friend(false);Yes();
        Check(mode==Mode.Reveal,"collaboration");
        Debug.Log("[Park] PASS purchase, repeat, map, comfort, fault, repair, treasure");
    }
    void VerifyComfortTurns()
    {
        activeRole=Role.Mei;
        var turns=new NpcTurns(Role.Mei,VoiceAction,true);
        turns.Begin("a","别难过，我会陪着你");turns.FinishDirectReply();
        WalkAway();
        if(!Crying)throw new InvalidOperationException("comfort skipped");
        if(rounds!=0)throw new InvalidOperationException("local comfort verdict");
        for(int i=0;i<=ComfortGoal;i++)
        {
            turns.Begin("u"+i,"合成测试输入");
            var batch=new JArray(new JObject{["call_id"]="id"+i,["name"]="judge_comfort",
                ["arguments"]=new JObject{["comforting"]=i>0}.ToString()});
            turns.Answer(batch);turns.Answer(batch);
            if(rounds!=i || (i<ComfortGoal && (!Crying || afterReply!=AfterReply.None)))
                throw new InvalidOperationException("comfort verdict or duplicate");
        }
        if(afterReply!=AfterReply.Walk)throw new InvalidOperationException("comfort completion");
        if(!CanWalkAway)throw new InvalidOperationException("movement still locked");
        FinishAction();
        Display();
        if(mode!=Mode.Walk || InComfort || listening || UI["talk"].rect.gameObject.activeSelf)
            throw new InvalidOperationException("comfort dialogue still open");
    }
    static void VerifyDialogueTools()
    {
        const string original="小乐，你帮我看看地图吧。";
        int starts=0,actions=0,exits=0;
        object Act(Intent i)
        {
            if(i==Intent.Map)actions++;
            if(i==Intent.Leave)exits++;
            return new {ok=true};
        }
        var le=new NpcTurns(Role.Le,Act);
        var standby=new NpcTurns(Role.None,Act,false,(target,intent,text)=>{
            if(target!=Role.Le || text!=original)throw new InvalidOperationException("lost first utterance");
            starts++;
            return le.FirstAction(intent,text);
        });
        foreach(var nearby in new[]{Role.None,Role.Explorer,Role.Trader})
        {
            var tool=JObject.FromObject(standby.ToolsFor(nearby).Single());
            var target=tool["parameters"]["properties"]["target"];
            var expected=nearby==Role.None?new[]{"Le","Mei"}:new[]{nearby.ToString(),"Le","Mei"};
            if(!target["enum"].Values<string>().SequenceEqual(expected))
                throw new InvalidOperationException("standby target scope");
            if(nearby!=Role.None && (!((string)target["description"]).Contains("target="+nearby) ||
                !ParkShopDialogue.Standby(nearby).Contains("target="+nearby+",intent=State")))
                throw new InvalidOperationException("greeting target");
        }
        JArray Tool(string id,string name,string args="{}")=>new JArray(new JObject{
            ["call_id"]=id,["name"]=name,["arguments"]=args});
        standby.Begin("1","我觉得小美好可爱");standby.FinishDirectReply();
        standby.Answer(Tool("invalid","park_turn","{\"intent\":\"Map\"}"));
        if(starts+actions+exits!=0)throw new InvalidOperationException("standby acted without invitation");
        standby.Begin("2",original);
        var start=Tool("open","start_dialogue","{\"target\":\"Le\",\"intent\":\"Map\"}");
        standby.Answer(start);standby.Answer(start);
        le.Begin("3","再见");le.FinishDirectReply();
        if(starts!=1 || actions!=1 || exits!=0)throw new InvalidOperationException("entry, action or local exit");
        le.Begin("4","我们下次再聊吧");
        var end=Tool("close","end_dialogue");
        le.Answer(end);le.Answer(end);
        if(exits!=1)throw new InvalidOperationException("exit tool");
    }

    public void VerifyNpcRoute()
    {
        VerifyDialogueTools();
        void Check(bool ok,string item){if(!ok)throw new InvalidOperationException("[Park] "+item);}
        void Turn(Role role,Intent intent)
        {
            Check(CurrentRole==role && ParkShopDialogue.Actions(role).Contains(intent),role+" "+intent);
            activeRole=role;
            VoiceAction(intent);
        }
        armed=introShowing=useCamera=readAloud=false;
        StopVoice();Walk();player.position=World(ShopPoint);
        Turn(Role.Explorer,Intent.Price);
        Check(!offer && met,"price alone");
        var explorer=new NpcTurns(Role.Explorer,VoiceAction);
        explorer.Begin("1","我没有足够的寻宝币，怎么才能赚到呢？");
        explorer.FinishDirectReply();
        Check(offer && !equipped,"earn clue");
        player.position=World(TraderPoint);
        activeRole=Role.Trader;
        int starts=0;
        var traderTurns=new NpcTurns(Role.Trader,intent=>{
            if(intent==Intent.Hunt)starts++;
            return VoiceAction(intent);
        });
        JArray StartCall(string id)=>new JArray(new JObject{
            ["call_id"]=id,["name"]="start_cricket_hunt",["arguments"]="{}"});
        traderTurns.Begin("2","怎么开始抓蟋蟀？");traderTurns.Answer(StartCall("rules"));
        traderTurns.Begin("3","我不想玩");traderTurns.Answer(StartCall("no"));
        Check(starts==0 && afterReply==AfterReply.None,"rules and refusal");
        traderTurns.TraderContext(Opening(Role.Trader));
        traderTurns.Begin("4","好呀！");
        Check(starts==1 && afterReply==AfterReply.Hunt,"accept invitation");
        traderTurns.Answer(StartCall("yes"));traderTurns.Answer(StartCall("yes"));
        traderTurns.FinishDirectReply();
        Check(starts==1,"duplicate hunt");
        FinishAction();
        Check(mode==Mode.Hunt,"hunt");
        score=price+1;LeaveTask();
        Check(coins==price+1 && lastCatch==coins,"reward");
        activeRole=Role.Trader;
        var replay=new NpcTurns(Role.Trader,VoiceAction);
        replay.Begin("5","咱们再去草地上找一回吧！");
        replay.Answer(StartCall("again"));
        Check(afterReply==AfterReply.Hunt,"dedicated tool");
        FinishAction();Check(mode==Mode.Hunt && score==0,"replay");
        LeaveTask();Check(coins==price+1,"replay reward");
        Turn(Role.Trader,Intent.Leave);FinishAction();
        player.position=World(ShopPoint);
        Turn(Role.Explorer,Intent.Confirm);Check(!equipped,"premature confirmation");
        Turn(Role.Explorer,Intent.Buy);Turn(Role.Explorer,Intent.Cancel);
        Turn(Role.Explorer,Intent.Confirm);Check(!equipped,"cancel");
        Turn(Role.Explorer,Intent.Buy);Turn(Role.Explorer,Intent.Confirm);FinishAction();
        Check(equipped && coins==1,"purchase");
        Friend(true);Turn(Role.Le,Intent.Map);FinishAction();
        Check(mode==Mode.Map,"map");Walk();
        Comfort();VerifyComfortTurns();
        broken=true;Friend(true);Turn(Role.Le,Intent.Repair);FinishAction();
        Check(mode==Mode.Fix,"repair");Walk();
        broken=false;lit=heavy=repaired=true;
        player.position=World(treasure+Vector2.up*hitRadius*.9f);
        Friend(true);Turn(Role.Le,Intent.Lift);FinishAction();
        Friend(false);Turn(Role.Mei,Intent.Lift);
        Check(askedLe && askedMei && NeedsTeam,"team");
        StopVoice();
    }
}
#endif

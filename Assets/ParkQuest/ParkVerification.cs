#if UNITY_EDITOR
using UnityEngine;
using System;
using System.Linq;
using Intent=ParkShopDialogue.Intent;
using Role=ParkShopDialogue.Role;
public sealed partial class ParkQuest
{
    public void VerifyRoute()
    {
        void Check(bool ok,string item){if(!ok)throw new InvalidOperationException("[Park] "+item);}
        void Yes()=>choices[0]();
        useCamera=readAloud=false;
        Check(!!hopper && !!atlas && !!chest && !!stone,"art");
        Check(party.All(a=>a.height>.5f),"rig");
        Debug.Log("[Park] heights "+string.Join(", ",party.Select(a=>a.height))+" chest="+chest.GetComponentInChildren<MeshRenderer>(true).bounds);
        Yes();Interact();Yes();Yes();Yes();Yes();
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
        player.position=World(start);
        Interact();Yes();Yes();
        Check(equipped && coins==0 && mode==Mode.Walk,"purchase");
        player.position=World(leMapCenter);
        Check(TryCompanionZone() && mode==Mode.Map,"Le map zone");
        Walk();Check(!TryCompanionZone(),"Le map zone once");
        player.position=World(start);
        Begin(Mode.Map);Grab(MapPoint(treasure));Check(!correct,"wrong pin");
        Grab(MapPoint(Pos));Check(correct && Direction==3,"map bearing");Walk();
        player.position=World(meiCryCenter);
        Check(TryCompanionZone() && mode==Mode.Talk && who.StartsWith("小美  /"),"Mei comfort zone");
        choices[1]();Check(rounds==0,"negative comfort");
        foreach(var line in kind)Yes();
        Check(rounds==4,"comfort");Yes();
        Check(!TryCompanionZone(),"Mei comfort zone once");
        player.position=World(treasure+Vector2.up*Mathf.Lerp(StoneClearance,faultRadius,.75f));Sense();
        Check(broken && !lit && !repaired,"fault");Yes();Friend(true);Yes();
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
        Interact();Yes();Friend(true);Yes();Check(askedLe && !askedMei && mode!=Mode.Reveal,"one friend");
        Yes();Friend(false);Yes();
        Check(mode==Mode.Reveal,"collaboration");
        Debug.Log("[Park] PASS purchase, repeat, map, comfort, fault, repair, treasure");
    }
    public void VerifyNpcRoute()
    {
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
        Turn(Role.Trader,Intent.Hunt);FinishAction();
        Check(mode==Mode.Hunt,"hunt");
        score=price+1;LeaveTask();
        Check(coins==price+1 && lastCatch==coins,"reward");
        Turn(Role.Trader,Intent.Leave);FinishAction();
        player.position=World(ShopPoint);
        Turn(Role.Explorer,Intent.Confirm);Check(!equipped,"premature confirmation");
        Turn(Role.Explorer,Intent.Buy);Turn(Role.Explorer,Intent.Cancel);
        Turn(Role.Explorer,Intent.Confirm);Check(!equipped,"cancel");
        Turn(Role.Explorer,Intent.Buy);Turn(Role.Explorer,Intent.Confirm);FinishAction();
        Check(equipped && coins==1,"purchase");
        Friend(true);Turn(Role.Le,Intent.Map);FinishAction();
        Check(mode==Mode.Map,"map");Walk();
        Comfort();Turn(Role.Mei,Intent.State);Check(rounds==0,"no comfort");
        var meiTurns=new NpcTurns(Role.Mei,VoiceAction);
        meiTurns.Begin("1","我不想陪你");meiTurns.FinishDirectReply();
        Check(rounds==0,"declined comfort");
        meiTurns.Begin("2","别难过，我会一直陪着你");meiTurns.FinishDirectReply();meiTurns.FinishDirectReply();
        Check(rounds==1,"direct reply counted once");
        for(int i=0;i<3;i++)Turn(Role.Mei,Intent.Comfort);
        Check(rounds==4 && afterReply==AfterReply.Walk,"comfort");FinishAction();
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

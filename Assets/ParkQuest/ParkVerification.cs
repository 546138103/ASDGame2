#if UNITY_EDITOR
using UnityEngine;
using System;
using System.Linq;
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
        Respond("你怎么这么笨");Check(rounds==0,"negative comfort");
        foreach(var line in kind)Respond(line);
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
}
#endif

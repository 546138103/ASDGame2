using UnityEngine;
using Role=ParkShopDialogue.Role;
using Intent=ParkShopDialogue.Intent;

public sealed partial class ParkQuest
{
    enum AfterReply { None, Walk, Hunt, Map, Repair, Lift }
    AfterReply afterReply;
    float actionRequestedAt;
    bool confirmingPurchase;
    bool Crying=>InComfort && rounds<ComfortGoal;
    bool NeedsTeam=>heavy && lit && repaired && Distance<=hitRadius;

    // Only facts and outcomes go back to the model. Ordinary conversation needs no tool.
    object VoiceAction(Intent intent)
    {
        if(afterReply!=AfterReply.None || activeRole==Role.None || activeRole!=CurrentRole)
            return new {执行=false,原因="当前无法操作"};
        if(intent==Intent.Leave)
        {
            if(Crying)return new {仍然难过=true,需要陪伴=true};
            afterReply=AfterReply.Walk;
            actionRequestedAt=Time.realtimeSinceStartup;
            if(call!=null)call.FinishingAction=true;
            return new {结束对话=true};
        }
        if(activeRole==Role.Explorer)
        {
            bool requested=confirmingPurchase;
            confirmingPurchase=false;
            if(!equipped)
            {
                if(intent==Intent.Price || intent==Intent.ShortOfMoney || intent==Intent.Buy)met=true;
                if((intent==Intent.ShortOfMoney || intent==Intent.Buy || (requested && intent==Intent.Confirm)) && coins<price)
                    offer=true;
                if(intent==Intent.Buy && coins>=price)confirmingPurchase=true;
                if(intent==Intent.Confirm && requested && coins>=price)
                {
                    BuyEquipment();
                    afterReply=AfterReply.Walk;
                    actionRequestedAt=Time.realtimeSinceStartup;
                    if(call!=null)call.FinishingAction=true;
                }
            }
            return new {仅出售=ParkShopDialogue.Equipment,整套售价=price,寻宝币余额=coins,还差=equipped?0:Mathf.Max(0,price-coins),
                已有装备=equipped,等待购买确认=confirmingPurchase,本次成交=afterReply==AfterReply.Walk,
                已解锁蟋蟀商人线索=offer};
        }
        if(activeRole==Role.Trader)
        {
            if(intent==Intent.Hunt)
            {
                offer=true;
                afterReply=AfterReply.Hunt;
                actionRequestedAt=Time.realtimeSinceStartup;
                if(call!=null)call.FinishingAction=true;
            }
            return new {每只寻宝币=1,寻宝币余额=coins,装备还差=equipped?0:Mathf.Max(0,price-coins),
                上轮已结算只数=lastCatch,即将开始捉蟋蟀=afterReply==AfterReply.Hunt};
        }
        bool leSpeaking=activeRole==Role.Le;
        if(leSpeaking && intent==Intent.Map && equipped)
        {
            afterReply=AfterReply.Map;
            actionRequestedAt=Time.realtimeSinceStartup;
            if(call!=null)call.FinishingAction=true;
        }
        if(leSpeaking && intent==Intent.Repair && broken)afterReply=AfterReply.Repair;
        if(!leSpeaking && intent==Intent.Comfort && Crying)
        {
            rounds++;
            if(rounds>=ComfortGoal)
            {
                afterReply=AfterReply.Walk;
                actionRequestedAt=Time.realtimeSinceStartup;
                if(call!=null)call.FinishingAction=true;
            }
        }
        if(intent==Intent.Lift && NeedsTeam && !Crying)
        {
            if(leSpeaking)askedLe=true;else askedMei=true;
            afterReply=AfterReply.Lift;
        }
        if(leSpeaking)return new {有寻宝图=equipped,即将看图=afterReply==AfterReply.Map,
            探测仪损坏=broken,即将修理=afterReply==AfterReply.Repair,需要螺丝=required,
            需要搬石头=NeedsTeam,已答应帮忙=askedLe,小美已答应=askedMei};
        return new {正在哭泣=Crying,安慰进度=rounds,安慰目标=ComfortGoal,需要搬石头=NeedsTeam,
            已答应帮忙=askedMei,小乐已答应=askedLe};
    }

    void BuyEquipment()
    {
        if(equipped || coins<price)return;
        coins-=price;equipped=true;sinceGear=0;nextMap=mapEvery;
    }

    // A confirmed hunt should still launch if the service omits the final audio event.
    bool TryFinishVoiceAction()
    {
        if(afterReply==AfterReply.None)return false;
        if(!call.ReplyFinished && call.Failure==null)
        {
            if(afterReply!=AfterReply.Hunt && afterReply!=AfterReply.Walk && afterReply!=AfterReply.Map)return false;
            float elapsed=Time.realtimeSinceStartup-actionRequestedAt;
            if(elapsed<4 || (elapsed<(InComfort?8:15) && !call.WaitingForActionAudio))return false;
        }
        FinishAction();
        return true;
    }

    // Do not destroy the speaker while the last line is still in the audio buffer.
    void FinishAction()
    {
        var action=afterReply;
        if(action==AfterReply.Walk && call!=null && call.Failure==null && armed)
        {
            ReturnToStandby();
            return;
        }
        StopVoice();
        Walk();
        switch(action)
        {
            case AfterReply.Hunt:Begin(Mode.Hunt);break;
            case AfterReply.Map:nextMap=sinceGear+mapEvery;Begin(Mode.Map);break;
            case AfterReply.Repair:Begin(Mode.Fix);break;
            case AfterReply.Lift:
                if(askedLe && askedMei && NeedsTeam)StartCoroutine(Reveal());
                break;
        }
    }
}

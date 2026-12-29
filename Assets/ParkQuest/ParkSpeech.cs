using UnityEngine;
using Role=ParkShopDialogue.Role;

public sealed partial class ParkQuest
{
    enum AfterReply { None, Walk, Hunt, Map, Repair }
    AfterReply afterReply;
    bool confirmingPurchase;
    bool Crying=>InComfort && rounds<ComfortGoal;
    bool AtStone=>lit && repaired && Distance<=hitRadius;
    bool InsideSignal=>equipped && Distance<=signalRadius;

    void QueueAction(AfterReply action)
    {
        call?.Log.Write("Unity 安排动作",$"{activeRole}  {action}");
        afterReply=action;
    }

    // 收到结构化回复后检查一次，等音频准备好，在实际改变游戏之前再检查一次。
    bool Allowed(ParkReply r)
    {
        if(activeRole==Role.None || activeRole!=CurrentRole || afterReply!=AfterReply.None || r.Conflicting)return false;
        if(InComfort)return Crying && r.speaker==Role.Mei && !r.wantOpenMap && !r.wantCatchCricket && !r.wantRepair;
        if(r.speaker is Role.Explorer or Role.Trader && r.speaker!=NearbyRole)return false;
        if(r.confirmPurchase)return r.speaker==Role.Explorer && activeRole==Role.Explorer &&
            confirmingPurchase && !equipped && coins>=price && !r.expressMoneyShortage;
        if(r.wantBuyEquipment)return r.speaker==Role.Explorer && !equipped;
        if(r.wantCatchCricket)return r.speaker==Role.Trader;
        if(r.wantOpenMap)return r.speaker==Role.Le && equipped && !InsideSignal;
        if(r.wantRepair)return r.speaker==Role.Le && broken;
        if(r.wantMoveStone)return (r.speaker is Role.Le or Role.Mei) && AtStone;
        return true;
    }

    // 只在模型已确认是搬石邀请后，区分单人点名和并列点名。
    static bool CalledBoth(string speech)=>!string.IsNullOrWhiteSpace(speech) &&
        System.Text.RegularExpressions.Regex.IsMatch(speech,@"^\s*(小乐[，,、。！!和跟与\s]*小美|小美[，,、。！!和跟与\s]*小乐)");

    void ApplyReply(ParkReply r)
    {
        if(!Allowed(r))throw new InvalidNpcReply();
        if(InComfort)
        {
            // 角色由 Unity 锁定，偏题不扣分、不退出。只有语音就绪才结算这一轮。
            if(r.isComfort)rounds++;
            study?.ComfortResult(r.isComfort);
            if(rounds==ComfortGoal)study?.EndRound("成功",coins);
            call?.Log.Write("Unity 陪伴进度",$"{rounds}/{ComfortGoal}");
            if(rounds>=ComfortGoal)QueueAction(AfterReply.Walk);
            return;
        }
        if(activeRole!=r.speaker)
        {
            // 换角色的关键步骤。只有通过范围检查的说话人可以接管这一轮。
            mode=Mode.Walk;
            SelectSpeaker(r.speaker);
            activeRole=r.speaker;
            call?.Log.Write("Unity 换人",VoiceContext());
        }
        confirmingPurchase=false;
        if(r.endConversation){QueueAction(AfterReply.Walk);return;}
        if(activeRole==Role.Explorer && !equipped)
        {
            met=true;
            if((r.wantBuyEquipment || r.expressMoneyShortage) && coins<price)offer=true;
            if(r.wantBuyEquipment && coins>=price && !r.expressMoneyShortage)confirmingPurchase=true;
            if(r.confirmPurchase)
            {
                BuyEquipment();
                QueueAction(AfterReply.Walk);
            }
        }
        else if(r.wantCatchCricket)
        {
            offer=true;
            QueueAction(AfterReply.Hunt);
        }
        else if(r.wantOpenMap)QueueAction(AfterReply.Map);
        else if(r.wantRepair)QueueAction(AfterReply.Repair);
        else if(r.wantMoveStone)
        {
            bool both=CalledBoth(call?.CurrentSpeech);
            if(both || activeRole==Role.Le)InviteHelper(true);
            if(both || activeRole==Role.Mei)InviteHelper(false);
            QueueAction(AfterReply.Walk);
        }
    }

    void BuyEquipment()
    {
        if(equipped || coins<price)return;
        coins-=price;equipped=true;sinceGear=0;nextMap=mapEvery;
        study?.Bought(coins);
        ShowGearNotice();
    }

    void FinishAction(bool narrated=false)
    {
        var action=afterReply;
        call?.Log.Write("Unity 执行动作",$"{activeRole}  {action}");
        Walk();
        switch(action)
        {
            case AfterReply.Hunt:Begin(Mode.Hunt,narrated);break;
            case AfterReply.Map:nextMap=sinceGear+mapEvery;Begin(Mode.Map,narrated);break;
            case AfterReply.Repair:Begin(Mode.Fix,narrated);break;
        }
    }
}

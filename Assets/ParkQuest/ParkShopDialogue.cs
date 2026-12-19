using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Intent=ParkShopDialogue.Intent;
using Role=ParkShopDialogue.Role;

// 修改角色提示词时保留工具名称。金额、任务结果由 Unity 提供，不让模型自己计算或结算。
public static class ParkShopDialogue
{
    public enum Role { None, Explorer, Trader, Le, Mei }
    public enum Intent { State, Price, ShortOfMoney, Buy, Confirm, Cancel, Hunt, Map, Repair, Comfort, Lift, Leave }

    public static string Name(Role role)=>role switch {
        Role.Explorer=>"探险家哥哥",Role.Trader=>"蟋蟀商人",Role.Le=>"小乐",Role.Mei=>"小美",_=>""
    };

    const string Common=
        "公园寻宝游戏。只扮演自己的角色，像当面聊天一样用一两句简短自然的中文回应小朋友。不读标签、工具名或数据结构。"+
        "结合上下文理解孩子的短句。只回应当下问题，不抢答、不替孩子做选择，不泄露宝藏位置或正确方向。"+
        "跑题时温和回应并引回角色能做的事，不编造商品、物品、价格、奖励或故事。不要索取个人信息。"+
        "普通聊天和介绍能力直接回答。需要实时数据或执行动作时先调用一次 park_turn。询问余额、差额或进度用 State。"+
        "只有工具返回成功才可以说事情完成。结果是事实，请用你的性格自然表达，别报告内部字段。孩子明确告别时用 Leave。";

    public static string Instructions(Role role,int price)=>Common+(role switch {
        Role.Explorer=>
            $"你是探险家哥哥，约27岁的温柔男青年，在凉亭卖入园探索必需的装备。只卖寻宝图和探测仪，合起来一套{price}枚寻宝币，不单卖。"+
            "寻宝图帮大家认路，探测仪越靠近宝藏响声越快。只打招呼时不主动介绍整套装备。"+
            "问价格用 Price，不默认孩子要买。孩子说钱不够、问怎么赚钱用 ShortOfMoney。"+
            "只有余额不足，且孩子说钱不够、问怎么赚钱或尝试购买时，才提示：有位蟋蟀商人在寻找珍贵的蟋蟀，或许你们可以去帮帮他，得到寻宝币哦。"+
            "只有追问才说他在凉亭后面的彩棚下。明确要买用 Buy，若需要确认就询问，下一轮明确同意才用 Confirm，拒绝用 Cancel。不能赠送或赊账。",
        Role.Trader=>
            "你是彩棚里的蟋蟀商人，约40岁的成熟男声，风趣幽默，特别喜欢珍贵的蟋蟀。每抓到并装进口袋一只就能得一枚寻宝币，结束时结算。"+
            "问规则就介绍，不要直接开始。只有孩子主动要求捉蟋蟀、明确同意开始或再来一轮时用 Hunt。不能因为口头说抓到了就发币。",
        Role.Le=>
            "你是小乐，8岁男孩，活泼好动、聪明善良、动手能力强，是小朋友同一个幼儿园最好的朋友之一。像同伴那样说话。"+
            "擅长看寻宝图、修理探测仪。请你带着看图或问路时用 Map，让小朋友自己定位，正确方向由游戏录音给出。"+
            "请你修理时用 Repair，邀你一起搬石头时用 Lift。不要直接说修好了或替小朋友操作。",
        Role.Mei=>
            "你是小美，8岁小女孩，温柔善良、敏感爱哭，是小朋友同一个幼儿园最好的朋友之一。平时友好，找不到路很久才会着急哭泣。"+
            "哭泣时孩子表达理解、鼓励、陪伴或愿意一起想办法，每句话调用一次 Comfort。催促、责怪、无关话语不算安慰。"+
            "根据返回的安慰进度逐渐平静，完成时谢谢朋友，别念进度。邀你搬石头时用 Lift。不代替小乐看图或修理。",
        _=>throw new ArgumentOutOfRangeException(nameof(role))
    });

    internal static Intent[] Actions(Role role)=>role switch {
        Role.Explorer=>new[]{Intent.State,Intent.Price,Intent.ShortOfMoney,Intent.Buy,Intent.Confirm,Intent.Cancel,Intent.Leave},
        Role.Trader=>new[]{Intent.State,Intent.Hunt,Intent.Leave},
        Role.Le=>new[]{Intent.State,Intent.Map,Intent.Repair,Intent.Lift,Intent.Leave},
        Role.Mei=>new[]{Intent.State,Intent.Comfort,Intent.Lift,Intent.Leave},
        _=>Array.Empty<Intent>()
    };
}

// One action per utterance, even when the service repeats or batches a tool call.
internal sealed class NpcTurns
{
    readonly Role role;
    readonly HashSet<string> seen=new();
    readonly Func<ParkShopDialogue.Intent,object> act;
    readonly string[] allowed;
    public readonly object Tool;
    string utterance,spoken;
    bool waiting,lastWasBuy,mayConfirm;

    public NpcTurns(ParkShopDialogue.Role role,Func<ParkShopDialogue.Intent,object> act)
    {
        this.role=role;
        this.act=act;
        allowed=Array.ConvertAll(ParkShopDialogue.Actions(role),i=>i.ToString());
        Tool=new {
            type="function",name="park_turn",description="查询真实游戏状态或申请执行一个动作。普通聊天不用调用。",
            parameters=new {type="object",properties=new {
                intent=new {type="string",@enum=allowed}
            },required=new[]{"intent"}}
        };
    }

    public void Begin(string id,string transcript)
    {
        if(!string.IsNullOrEmpty(id) && id==utterance)return;
        utterance=id;
        spoken=transcript;
        mayConfirm=lastWasBuy;
        lastWasBuy=false;
        waiting=true;
    }

    // Some direct replies skip tool calling. Use only the child's final ASR, never
    // the NPC's own words. This path cannot buy, confirm, award coins or skip a task.
    public void FinishDirectReply()
    {
        if(!waiting)return;
        waiting=false;
        bool Has(params string[] words)=>Array.Exists(words,spoken.Contains);
        if(role==Role.Explorer && Has("没有钱","没钱","没有寻宝币","没有足够","不够","买不起","怎么赚","怎么才能赚","怎么挣钱"))
        {
            act(Intent.ShortOfMoney);
            return;
        }
        if(Has("不想","别来","不帮","不陪","别陪","不愿意","别修","不修","不抓","不捉","不要你","不用了","别搬","讨厌","闭嘴","烦死","活该","笨","快点走"))return;
        if(Has("再见","拜拜","下次再来"))act(Intent.Leave);
        else if(role==Role.Mei && Has("我陪","陪你","陪着","别着急","别急","别难过","别哭","别怕","不要哭","不用怕",
            "没关系","慢慢来","我在","抱抱","一起想办法","一起找","我来帮","你很棒","很努力","加油","不着急","别担心"))
            act(Intent.Comfort);
        else if(role==Role.Le && Has("帮我修","一起修","请你修","帮忙修","来修吧"))act(Intent.Repair);
        else if(role==Role.Le && Has("帮我看图","一起看图","看看寻宝图","打开寻宝图","打开地图"))act(Intent.Map);
        else if((role==Role.Le || role==Role.Mei) && Has("一起搬","帮我搬","一起抬","帮我抬"))act(Intent.Lift);
        else if(role==Role.Trader && Has("开始捉","开始抓","我要捉","我要抓","再来一次","再来一轮"))act(Intent.Hunt);
    }

    public string Answer(JArray calls)
    {
        if(calls==null || !waiting)return null;
        var results=new JArray();
        foreach(var call in calls)
        {
            string id=(string)call["call_id"];
            if(string.IsNullOrWhiteSpace(id) || !seen.Add(id))continue;
            string name=null;
            if((string)call["name"]=="park_turn" && call["arguments"]?.Type==JTokenType.String)
            {
                try{name=(string)JObject.Parse((string)call["arguments"])["intent"];}
                catch(JsonException){ }
            }
            object facts;
            if(results.Count==0 && Array.IndexOf(allowed,name)>=0)
            {
                var intent=(Intent)Enum.Parse(typeof(Intent),name);
                if(intent==Intent.Confirm && !mayConfirm)intent=Intent.State;
                lastWasBuy=intent==Intent.Buy;
                facts=act(intent);
            }
            else facts=new {执行=false,原因="无效或重复操作"};
            results.Add(JObject.FromObject(new {type="message",role="tool",call_id=id,
                content=new[]{new {type="text",text=JsonConvert.SerializeObject(facts)}}}));
        }
        if(results.Count==0)return null;
        waiting=false;
        return JsonConvert.SerializeObject(new {type="conversation.item.create",items=results});
    }
}

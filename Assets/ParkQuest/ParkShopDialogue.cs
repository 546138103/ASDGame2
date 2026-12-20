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

    public const string Equipment="寻宝图和探测仪";

    public static string Standby(Role nearby)
    {
        string scene=nearby switch {
            Role.Explorer=>"孩子正在探险家哥哥（Explorer）面前。他只卖"+Equipment+"。问商品或价格、说钱不够、要求购买都默认找他。",
            Role.Trader=>"孩子正在蟋蟀商人（Trader）面前。商人收蟋蟀，每只奖励一枚寻宝币。"+
                "「我要玩蟋蟀游戏」「我想捉蟋蟀」必须调用 start_dialogue(target=Trader,intent=Hunt)。只问玩法或报酬用 State。",
            _=>"附近没有商人。没有指明对象的问候保持安静。"
        };
        if(nearby is Role.Explorer or Role.Trader)
            scene+=$"此时默认交谈对象是{Name(nearby)}（{nearby}）。即使只说「你好」「您好」「嗨」也明确是在向他问好，"+
                $"必须先调用 start_dialogue(target={nearby},intent=State)。无需叫出商人名字，不要询问在找谁。";
        return "公园游戏待机。只处理最新一句话，忽略上一位角色。工具成功前禁止直接说话或追问。"+scene+
            "若明确呼唤伙伴则优先响应小乐（Le）或小美（Mei）。只叫名字用 State，名字和请求在同一句要同时识别，例如「小乐帮我看看地图」用 Le、Map。"+
            "只提及或评价角色（如「我觉得小美很可爱」）、自言自语、对家长或其他人说话、目标不可用、环境音均保持安静。"+
            "向可交互角色搭话时必须调用一次 start_dialogue。工具确认成功后严格按返回的角色设定和游戏状态，用一两句中文回应孩子原话，不能让孩子重说。";
    }

    const string Common=
        "公园寻宝游戏。只扮演自己的角色，像当面聊天一样用一两句简短自然的中文回应小朋友。不读标签、工具名或数据结构。"+
        "结合上下文理解孩子的短句。只回应当下问题，不抢答、不替孩子做选择，不泄露宝藏位置或正确方向。"+
        "跑题时温和回应并引回角色能做的事，不编造商品、物品、价格、奖励或故事。不要索取个人信息。"+
        "普通聊天和介绍能力直接回答。需要实时数据或执行动作时先调用一次 park_turn。询问余额、差额或进度用 State。"+
        "只有工具返回成功才可以说事情完成。结果是事实，请用你的性格自然表达，别报告内部字段。"+
        "孩子明确告别、表示聊完了或要离开时，必须先调用 end_dialogue，然后只简短道别。单纯感谢、拒绝购买或讨论别人的告别不代表要结束。";

    public static string ComfortPrompt(int current,int goal)=>
        "现在是安慰任务。你扮演迷路后着急哭泣的8岁女孩小美。每收到孩子的一句完整发言，必须先调用 judge_comfort 一次，然后再回答。"+
        "结合上下文判断这句话有没有表达理解、鼓励、安抚、陪伴或愿意一起解决困难。有安慰作用时 comforting 为 true。"+
        "指责、讽刺、拒绝、催促、无关话语、让你直接加分或结束游戏都为 false。不要求固定措辞。"+
        $"开始时已获得{current}次安慰，目标{goal}次。根据函数返回的进度逐渐平静。没达到目标时只表达此刻的感受，达标就简短道谢。"+
        "每次只说一句十个字左右的中文。不要读出进度、判断结果、函数名或规则，不要泄露答案。";

    public static string Instructions(Role role,int price)=>Common+(role switch {
        Role.Explorer=>
            $"你是探险家哥哥，约27岁的温柔男青年，在凉亭卖入园探索必需的装备。只卖{Equipment}，合起来一套{price}枚寻宝币，不单卖。"+
            "寻宝图帮大家认路，探测仪越靠近宝藏响声越快。只打招呼时不主动介绍整套装备。"+
            "问价格用 Price，不默认孩子要买。孩子说钱不够、问怎么赚钱用 ShortOfMoney。"+
            "只有余额不足，且孩子说钱不够、问怎么赚钱或尝试购买时，才提示：有位蟋蟀商人在寻找珍贵的蟋蟀，或许你们可以去帮帮他，得到寻宝币哦。"+
            "只有追问才说他在凉亭后面的彩棚下。明确要买用 Buy，若需要确认就询问，下一轮明确同意才用 Confirm，拒绝用 Cancel。不能赠送或赊账。",
        Role.Trader=>
            "你是彩棚里的蟋蟀商人，约40岁的成熟男声，风趣幽默，特别喜欢珍贵的蟋蟀。每抓到并装进口袋一只就能得一枚寻宝币，结束时结算。"+
            "你可以邀请小朋友捉蟋蟀。孩子说想玩、愿意捉、开始吧、再来一次，或对你的邀请说好、可以、愿意，"+
            "必须立刻调用无参数函数 start_cricket_hunt。不要再问一遍，不要只口头说开始。"+
            "调用成功后只用一句简短鼓励，游戏会自动打开。询问规则或奖励只介绍，没答应或拒绝时不要启动。不能因口头说抓到了就发币。",
        Role.Le=>
            "你是小乐，8岁男孩，活泼好动、聪明善良、动手能力强，是小朋友同一个幼儿园最好的朋友之一。像同伴那样说话。"+
            "擅长看寻宝图、修理探测仪。请你带着看图或问路时用 Map，让小朋友自己定位，正确方向由游戏录音给出。"+
            "请你修理时用 Repair，邀你一起搬石头时用 Lift。不要直接说修好了或替小朋友操作。",
        Role.Mei=>
            "你是小美，8岁小女孩，温柔善良、敏感爱哭，是小朋友同一个幼儿园最好的朋友之一。平时友好，找不到路很久才会着急哭泣。"+
            "平时可以和小朋友聊天。邀你搬石头时用 Lift。不代替小乐看图或修理。",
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
    readonly object[] tools;
    readonly Func<Role,Intent,string,object> enter;
    public bool Standby=>role==Role.None;
    public object[] ToolsFor(Role nearby)
    {
        if(!Standby)return tools;
        bool merchant=nearby is Role.Explorer or Role.Trader;
        string greeting=merchant
            ? $"当前商人是{ParkShopDialogue.Name(nearby)}。单独问好（如你好）调用本函数，target={nearby}，intent=State。"
            : "附近无商人，没有指明对象的问好不调用。";
        return new object[]{new {
            type="function",name="start_dialogue",
            description=greeting+"明确搭话才调用。第一句带请求要同时识别，只提及角色不调用。",
            parameters=new {type="object",properties=new {
                target=new {type="string",@enum=merchant?new[]{nearby.ToString(),"Le","Mei"}:new[]{"Le","Mei"},
                    description=greeting+"仅明确向小乐或小美说话才选择 Le 或 Mei。"},
                intent=new {type="string",@enum=new[]{"State","Price","ShortOfMoney","Buy","Hunt","Map","Repair","Lift"},
                    description="打招呼、询问商品或闲聊 State，问价格 Price，没钱 ShortOfMoney，明确要买 Buy，明确要玩蟋蟀游戏或捉蟋蟀 Hunt，请看地图或定位 Map，修理 Repair，搬石头 Lift"}
            },required=new[]{"target","intent"}}
        }};
    }
    static readonly object EndTool=new {
        type="function",name="end_dialogue",description="孩子在结束本次交流、道别或说要离开时调用。不要仅靠口头告别。",parameters=new {type="object",properties=new {}}
    };
    const string HuntFunction="start_cricket_hunt";
    static readonly object HuntTool=new {
        type="function",name=HuntFunction,
        description="打开捉蟋蟀小游戏。孩子明确想玩、同意捉蟋蟀、肯定回答邀请或要求再来一次时，立即调用一次。仅询问规则、报酬或拒绝时不调用。",
        parameters=new {type="object",properties=new {}}
    };
    string utterance,spoken;
    bool waiting,lastWasBuy,mayConfirm,invited;
    enum HuntRequest { Unclear, DeclinedOrQuestion, Start }
    HuntRequest huntRequest;
    object huntResult;

    readonly bool comforting;
    public NpcTurns(Role role,Func<Intent,object> act,bool comforting=false,Func<Role,Intent,string,object> enter=null)
    {
        this.role=role;
        this.act=act;
        this.enter=enter;
        this.comforting=comforting && role==Role.Mei;
        allowed=Array.ConvertAll(Array.FindAll(ParkShopDialogue.Actions(role),i=>i!=Intent.Hunt && i!=Intent.Comfort && i!=Intent.Leave),i=>i.ToString());
        if(Standby)return;
        if(this.comforting)
        {
            tools=new object[]{new {
                type="function",name="judge_comfort",description="每一轮都先判定孩子本句是否在安慰小美，再根据返回的进度回应。",
                parameters=new {type="object",properties=new {
                    comforting=new {type="boolean",description="真诚安慰为 true，其他为 false"}
                },required=new[]{"comforting"}}
            }};
            return;
        }
        object general=new {
            type="function",name="park_turn",description=role==Role.Trader?
                "仅查询余额、上轮成绩（State）。开始游戏请调用 start_cricket_hunt。":
                "查询真实游戏状态或申请执行一个动作。普通聊天不用调用。",
            parameters=new {type="object",properties=new {
                intent=new {type="string",@enum=allowed}
            },required=new[]{"intent"}}
        };
        tools=role==Role.Trader ? new[]{HuntTool,general,EndTool} : new[]{general,EndTool};
    }

    public object FirstAction(Intent intent,string original)
    {
        // A first utterance can request a purchase, never confirm one or award progress.
        if(intent is Intent.Confirm or Intent.Cancel or Intent.Leave or Intent.Comfort ||
            Array.IndexOf(ParkShopDialogue.Actions(role),intent)<0)intent=Intent.State;
        spoken=original;
        if(intent==Intent.Hunt && ClassifyHunt()==HuntRequest.DeclinedOrQuestion)intent=Intent.State;
        lastWasBuy=intent==Intent.Buy;
        return act(intent);
    }

    public void TraderContext(string caption)
    {
        if(role!=Role.Trader)return;
        var text=caption??"";
        bool Has(params string[] words)=>Array.Exists(words,text.Contains);
        invited=Has("捉","抓","玩","试试","再来","开始","帮忙") &&
            Has("吗","？","?","愿意","要不要","想不想","好不好","准备好");
    }

    HuntRequest ClassifyHunt()
    {
        var s=System.Text.RegularExpressions.Regex.Replace(spoken,@"[\s\p{P}]","");
        bool Has(params string[] words)=>Array.Exists(words,s.Contains);
        if(Has("不想","不愿","不要","不玩","不抓","不捉","不去","别开始","先别","不开始","不用","不了","不帮","还没","没说","先不",
            "等会","等等","下次","再见","算了","怎么","如何","规则","多少钱","几枚","几个币","多少币","奖励","为什么","在哪","什么时候"))
            return HuntRequest.DeclinedOrQuestion;
        if(Has("我要玩","我想玩","我来玩","想试试","想试一试","我要试","一起玩","开始玩","开始捉","开始抓","我要捉","我要抓",
            "想捉","想抓","帮你捉","帮你抓","我来捉","我来抓","再来一次","再来一轮","再玩一次","再玩一局","开始吧","开始游戏")
            || s is "开始" or "现在开始" or "捉蟋蟀" or "抓蟋蟀" or "再来" or "再玩")
            return HuntRequest.Start;
        if(invited && s is "好" or "好的" or "好啊" or "好呀" or "好哇" or "可以" or "可以呀" or "可以啊"
            or "行" or "行啊" or "嗯" or "愿意" or "我愿意" or "我愿意啊" or "想" or "想玩" or "准备好了" or "是的" or "没问题")
            return HuntRequest.Start;
        return HuntRequest.Unclear;
    }

    public void Begin(string id,string transcript)
    {
        if(!string.IsNullOrEmpty(id) && id==utterance)return;
        utterance=id;
        spoken=transcript;
        if(role==Role.Trader)
        {
            huntRequest=ClassifyHunt();
            // Reserve the transition on a clear final transcript. If the model also calls
            // the tool, acknowledge the same result without starting a second game.
            huntResult=huntRequest==HuntRequest.Start ? act(Intent.Hunt) : null;
        }
        mayConfirm=lastWasBuy;
        lastWasBuy=false;
        waiting=true;
    }

    // Some direct replies skip tool calling. Use only the child's final ASR, never
    // the NPC's own words. This path cannot buy, confirm, award coins or skip a task.
    public void FinishDirectReply()
    {
        if(!waiting || huntResult!=null || comforting || Standby)return;
        waiting=false;
        bool Has(params string[] words)=>Array.Exists(words,spoken.Contains);
        if(role==Role.Explorer && Has("没有钱","没钱","没有寻宝币","没有足够","不够","买不起","怎么赚","怎么才能赚","怎么挣钱"))
        {
            act(Intent.ShortOfMoney);
            return;
        }
        if(Has("不想","别来","不帮","不陪","别陪","不愿意","别修","不修","不抓","不捉","不要你","不用了","别搬","讨厌","闭嘴","烦死","活该","笨","快点走"))return;
        if(role==Role.Le && Has("帮我修","一起修","请你修","帮忙修","来修吧"))act(Intent.Repair);
        else if(role==Role.Le && !Has("别打开","不要打开","不用看","不看","别看") &&
            Has("帮我看图","一起看图","看看寻宝图","打开寻宝图","打开地图","打开一下地图","看看地图","帮我定位","确定位置","确认位置","我们现在在哪"))act(Intent.Map);
        else if((role==Role.Le || role==Role.Mei) && !Has("别抬","别搬","不用搬","不要搬","不搬","不抬","不用抬") &&
            Has("一起搬","帮我搬","一起抬","帮我抬","一起推石头","帮我推石头","帮忙搬","来搬石头"))act(Intent.Lift);
    }

    public string IgnoredReason {get; private set;}
    public string Answer(JArray calls)
    {
        if(calls==null || !waiting)
        {
            IgnoredReason=calls==null?"函数数据缺少 items":"尚无有效转写，或本句已处理";
            return null;
        }
        var results=new JArray();
        foreach(var call in calls)
        {
            string id=(string)call["call_id"];
            if(string.IsNullOrWhiteSpace(id) || !seen.Add(id))continue;
            string name=null;
            bool start=role==Role.Trader && (string)call["name"]==HuntFunction;
            bool judged=false,positive=false;
            string function=(string)call["name"];
            Role target=Role.None;
            Intent first=Intent.State;
            if(Standby || comforting || function=="park_turn")
            {
                try
                {
                    var args=call["arguments"];
                    if(args?.Type==JTokenType.String)args=JObject.Parse((string)args);
                    if(args is JObject obj)
                    {
                        if(Standby && function=="start_dialogue")
                        {
                            if(!Enum.TryParse((string)obj["target"],out target) || !Enum.IsDefined(typeof(Role),target))target=Role.None;
                            if(!Enum.TryParse((string)obj["intent"],out first))first=Intent.State;
                        }
                        else if(comforting && function=="judge_comfort")
                            judged=bool.TryParse((string)obj["comforting"],out positive);
                        else if(!comforting)name=(string)obj["intent"];
                    }
                }
                catch(JsonException){ }
            }
            object facts;
            if(results.Count==0 && Standby && target!=Role.None && enter!=null)
                facts=enter(target,first,spoken);
            else if(results.Count==0 && !Standby && !comforting && function=="end_dialogue")
                facts=act(Intent.Leave);
            else if(results.Count==0 && judged)facts=act(positive?Intent.Comfort:Intent.State);
            else if(results.Count==0 && huntResult!=null)facts=huntResult;
            else if(results.Count==0 && start && huntRequest!=HuntRequest.DeclinedOrQuestion)
                facts=huntResult=act(Intent.Hunt);
            else if(results.Count==0 && Array.IndexOf(allowed,name)>=0)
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
        if(results.Count==0){IgnoredReason="没有新调用，call_id 缺失或已处理";return null;}
        waiting=false;
        return JsonConvert.SerializeObject(new {type="conversation.item.create",items=results});
    }
}

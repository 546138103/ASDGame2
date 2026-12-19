using UnityEngine;
using System;

public sealed partial class ParkQuest
{
    DoubaoRealtime cloud;
    AudioSource streamOutput;
    bool listening=>cloud!=null;
    string pending;
    void ToggleMic()
    {
        if(listening){StopVoice();return;}
        if(mode==Mode.Talk && who.StartsWith("装备店"))
        {
            Walk();
            armed=false;
        }
        if(mode==Mode.Walk || introShowing){ToggleMerchant();return;}
        try
        {
            string key=DoubaoRealtime.Key;
            if(string.IsNullOrWhiteSpace(key)){Note("请先配置豆包语音 API Key");return;}
            if(!streamOutput)streamOutput=gameObject.AddComponent<AudioSource>();
            StopMapAudio();
            cloud=new DoubaoRealtime(streamOutput,key,Context(),SpeakerVoice());
        }
        catch(Exception){StopVoice();Note("无法连接豆包语音");}
    }
    string SpeakerVoice()
    {
        if(mode==Mode.Talk)
        {
            if(who.StartsWith("小美"))return meiVoice;
            if(who.StartsWith("小乐"))return leVoice;
            if(who.StartsWith("彩棚"))return traderVoice;
            if(who.StartsWith("装备"))return merchantVoice;
            return teacherVoice;
        }
        if(NearbyMerchant==traderMerchant)return traderVoice;
        return leVoice;
    }
    string Context()
    {
        var nearbyMerchant=NearbyMerchant;
        string role=mode==Mode.Talk?who:nearbyMerchant==shopMerchant?"装备店主":nearbyMerchant==traderMerchant?"彩棚商人":"小乐和小美，谁被叫到谁回答";
        return $"你是幼儿园公园寻宝游戏中的{role}。用简短温和的一句中文回应小朋友，不索取个人信息。"+
          $"当前任务是{Mission}。有{coins}枚金币，装备价格{price}枚。"+
          (mode==Mode.Talk?$"刚说了：{speech}。孩子可以表达这些意思：{responses[0]}、{responses[1]}。":"")+
          "没问价格先别说价格，没说钱不够不要透露赚钱地点。只在游戏内商量，不替玩家选择、不宣布通关，不代替小乐说地图方向。";
    }
    void StopVoice(){cloud?.Dispose();cloud=null;pending=null;}
    static bool Has(string text,params string[] parts)=>Array.Exists(parts,text.Contains);
    void PumpVoice()
    {
        if(!listening)return;
        if(!Application.isFocused || mode==Mode.Reveal || mode==Mode.Win){StopVoice();return;}
        try
        {
            if(AtShop)
            {
                StopVoice();
                armed=true;
                waitForExit=false;
                return;
            }
            string text=cloud.Tick(Context(),SpeakerVoice(),Playing);
            if(cloud.Failure!=null){Note(cloud.Failure);StopVoice();return;}
            if(string.IsNullOrEmpty(text))return;
            if(mode==Mode.Talk){pending=text;return;}
            if(Has(text,"小乐","晓乐","小勒"))pending="小乐";
            else if(Has(text,"小美","晓美"))pending="小美";
            else if(Has(text,"捉","抓","玩") && NearbyMerchant==traderMerchant && offer)pending="我要玩";
            else if(Has(text,"修理","修好"))pending="一起修";
            else if(Has(text,"搬","石头","你好","老板","卖","装备","商人"))pending="你好";
        }
        catch(Exception){StopVoice();Note("语音已断开，可继续使用按钮");}
    }

    void Respond(string p)
    {
        if(who.StartsWith("小美  /"))
        {
            if(!Has(p,"烦死","活该","闭嘴","笨","别来","不想陪","不陪","讨厌","不要你","不帮","快点走") &&
                Has(p,"陪","别急","不用急","别着急","别怕","别难过","别担心","没关系","没事","加油","慢慢","一起","抱抱","辛苦","很棒","努力","放心","我在","我来帮","理解","深呼吸","休息","不要哭","不怪你","不用怕","不要怕","不着急","不怕"))Kind();
            else Note("试着说一句让小美安心的话。");
            return;
        }
        if(Has(p,"等会","等一等","稍后","下次","不玩","不想","回公园","先走","再见"))
        {choices[1]?.Invoke();return;}
        string a=responses[0];
        bool yes=a switch
        {
            "有什么用？"=>Has(p,"作用","干什么","用途","介绍","有什么","看看","装备","卖什么"),
            "要多少钱？"=>Has(p,"多少钱","价格","怎么卖","几个","几枚","贵"),
            "钱不够怎么办？"=>Has(p,"没钱","没有钱","钱不够","不够","怎么办","没带钱","买不起","赚","没有金币"),
            "买一套"=>Has(p,"买","换","我要","给我"),
            "我能帮你吗？"=>Has(p,"帮","怎么了","什么事","着急","需要","愿意","捉","抓","玩"),
            "我要玩" or "再来一次"=>Has(p,"再来","玩","愿意","抓","捉","好","可以","开始"),
            "一起修"=>Has(p,"帮助","帮忙","帮我","修","玩","可以","好"),
            "一起搬石头"=>Has(p,"帮","搬","抬","一起","石头"),
            _=>Has(p,"好","行","出发","知道","可以","走","去","谢谢","明白","继续","开始","乐","美","帮忙")
        };
        if(yes)choices[0]?.Invoke();
    }
}

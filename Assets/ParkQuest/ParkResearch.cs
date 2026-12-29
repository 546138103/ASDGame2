using System;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

// 一次登记对应一个目录。只保存可读事件和统计，不存音频、图片、密钥或服务端 JSON。
internal sealed class ParkResearch
{
    static readonly UTF8Encoding Utf8=new(true);
    readonly System.Diagnostics.Stopwatch clock=new();
    readonly string id,folder;
    StreamWriter events,rounds,voice;
    double Now=>clock.Elapsed.TotalSeconds;
    public bool Failed { get; private set; }
    bool ended,usedDebug;
    double? bought,exited;
    int hunts,fixes,maps,comforts,comfortSuccess,comfortSentences,comfortValid;
    int huntAttempts,huntHeld,earned,fixAttempts,fixHeld,fixErrors,fixMisses,fixWins;
    double? fixSeconds;
    double mapError;
    int selections;
    string task="";
    bool practice;
    double began;
    int sequence,attempts,held,success,wrong,misses,lost,sentences,valid;
    float? error;
    Vector2? pin,actualPoint;

    static string Cell(object value)
    {
        string s=value is double d?d.ToString("F3",CultureInfo.InvariantCulture):
            value is float f?f.ToString("F3",CultureInfo.InvariantCulture):
            Convert.ToString(value,CultureInfo.InvariantCulture)??"";
        if(value is string && s.Length>0 && "=+-@\t\r".IndexOf(s[0])>=0)s="'"+s;
        return "\""+s.Replace("\"","\"\"")+"\"";
    }
    static string Row(params object[] values)=>string.Join(",",Array.ConvertAll(values,Cell));
    string FilePath(string file)=>Path.Combine(folder,file);
    StreamWriter Open(string file)=>new(new FileStream(FilePath(file),FileMode.CreateNew,FileAccess.Write,FileShare.Read),Utf8){AutoFlush=true};

    public ParkResearch(string name,string gender,int age)
    {
        var now=DateTimeOffset.Now;
        id=now.ToString("yyyyMMdd_HHmmss_fff",CultureInfo.InvariantCulture)+"_"+Guid.NewGuid().ToString("N").Substring(0,8);
#if UNITY_EDITOR
        folder=Path.GetFullPath(Path.Combine(Application.dataPath,"../UserSettings/ResearchData",id));
#else
        folder=Path.Combine(Application.persistentDataPath,"ResearchData",id);
#endif
        try
        {
            Directory.CreateDirectory(folder);
            using(var info=Open("participant.csv"))
            {
                info.WriteLine("场次,被试姓名,性别,年龄,登记时间,程序版本");
                info.WriteLine(Row(id,name,gender,age,now.ToString("O"),Application.version));
            }
            events=Open("events.csv");
            events.WriteLine("场次,距开始秒,任务,轮次编号,F2练习,事件,说明");
            rounds=Open("tasks.csv");
            rounds.WriteLine("场次,轮次编号,任务,F2练习,开始秒,结束秒,耗时秒,结果,握拳尝试,抓住次数,成功放置,错配次数,投放落空,手势丢失,金币余额,转写句数,有效安慰,定位误差米,选点X,选点Z,实际X,实际Z,螺丝错误合计");
            voice=Open("dialogue.log");
            clock.Start();
            Event("开始寻宝","登记完成");
            if(Failed)throw new IOException("Cannot start session");
            ParkVoiceLog.Record+=WriteVoice;
        }
        catch { CloseFiles();throw; }
    }

    void Save(Action write)
    {
        if(ended || Failed)return;
        try { write(); }
        catch(Exception e) when(e is IOException || e is UnauthorizedAccessException || e is ObjectDisposedException)
        {
            Failed=true;
            Debug.LogError("[采集] 写入失败，请检查磁盘空间与文件权限。"+e.GetType().Name);
        }
    }
    void WriteVoice(string line)=>Save(()=>voice.WriteLine($"[{Now:F3}s] {line.Replace('\n',' ').Replace('\r',' ')}"));
    public void Event(string label,string detail="")
    {
        if(ended)return;
        double t=Now;
        Save(()=>events.WriteLine(Row(id,t,task,task==""?null:sequence,practice?1:0,label,detail)));
        Debug.LogFormat(LogType.Log,LogOption.NoStacktrace,null,"[采集][{0:F3}s][{1}] {2} {3}",t,task,label,detail);
    }

    public void DebugUse(string action)
    {
        usedDebug=true;
        Event("F2",action);
    }
    public void StartRound(string title,bool debug,int balance)
    {
        EndRound("中断",balance);
        task=title;practice=debug;sequence++;began=Now;
        attempts=held=success=wrong=misses=lost=sentences=valid=0;
        error=null;
        pin=actualPoint=null;
        if(debug)DebugUse(title);
        else switch(title)
        {
            case "蟋蟀":hunts++;break;
            case "螺丝":fixes++;break;
            case "地图":maps++;break;
            case "安慰":comforts++;break;
        }
        Event("进入",debug?"F2练习":$"本场第 {sequence} 个任务");
    }
    public void Grip(bool caught,bool hand)
    {
        attempts++;
        if(caught)held++;
        if(!practice)
        {
            if(task=="蟋蟀"){huntAttempts++;if(caught)huntHeld++;}
            if(task=="螺丝"){fixAttempts++;if(caught)fixHeld++;}
        }
        Event(caught?"抓住":"空抓",$"{(hand?"手势":"鼠标")} 尝试={attempts} 抓住={held}");
    }
    public void Deposit(int balance)
    {
        success++;
        if(task=="蟋蟀" && !practice)earned++;
        Event(task=="蟋蟀"?"入袋":"装入螺孔",$"本轮成功={success} 金币余额={balance}");
    }
    public void Miss(bool mismatch)
    {
        if(mismatch)wrong++;else misses++;
        if(!practice && task=="螺丝"){if(mismatch)fixErrors++;else fixMisses++;}
        Event(mismatch?"螺丝错配":"投放落空",$"错配={wrong} 落空={misses}");
    }
    public void LostGrip(){lost++;Event("手势丢失");}
    public void Map(Vector2 selected,Vector2 actual,float distance,bool correct)
    {
        pin=selected;actualPoint=actual;
        error=distance;mapError+=distance;selections++;
        Event("地图选点",FormattableString.Invariant($"选择XZ={selected.x:F3}/{selected.y:F3} 实际XZ={actual.x:F3}/{actual.y:F3} 误差米={distance:F3} 正确={correct}"));
    }
    public void Utterance()
    {
        sentences++;
        if(!practice)comfortSentences++;
        Event("安慰发言",$"第{sentences}句");
    }
    public void ComfortResult(bool accepted)
    {
        if(accepted){valid++;if(!practice)comfortValid++;}
        Event("安慰判断",$"有效={accepted} 累计有效={valid} 累计发言={sentences}");
    }
    public void Bought(int balance)
    {
        bought=Now;
        Event("获得装备",$"金币余额={balance}");
    }
    public void Outside()
    {
        if(!bought.HasValue || exited.HasValue)return;
        exited=Now;
        Event("首次离开限制区",$"购置后用时={exited-bought:F3}秒");
    }
    public void EndRound(string outcome,int balance)
    {
        if(task=="" || ended)return;
        double end=Now,duration=end-began;
        if(!practice && outcome=="成功")
        {
            if(task=="安慰")comfortSuccess++;
            if(task=="螺丝"){fixWins++;fixSeconds=duration;}
        }
        Event(outcome,$"耗时={duration:F3}秒 尝试={attempts} 抓住={held} 成功放置={success} 错配={wrong} 落空={misses} 金币={balance} 发言={sentences} 有效安慰={valid}");
        Save(()=>rounds.WriteLine(Row(id,sequence,task,practice?1:0,began,end,duration,outcome,attempts,held,success,wrong,misses,lost,balance,sentences,valid,error,pin?.x,pin?.y,actualPoint?.x,actualPoint?.y,task=="螺丝"?wrong+misses:null)));
        task="";practice=false;
    }

    public void Finish(bool win,int balance,float gameSeconds)
    {
        if(ended)return;
        clock.Stop();
        EndRound("中断",balance);
        string result=win?"通关":"提前结束";
        Event(result,$"总时长={Now:F3}秒 游戏计时={gameSeconds:F3}秒 蟋蟀轮数={hunts} 获币={earned} 余额={balance} 螺丝轮数={fixes} 安慰成功={comfortSuccess}/{comforts}");
        Save(()=>
        {
            using var summary=Open("summary.csv");
            summary.WriteLine("场次,结果,总时长秒,通关秒,游戏计时秒,使用F2,蟋蟀轮数,蟋蟀握拳尝试,蟋蟀抓住,入袋获币,金币余额,购装备时间秒,首次出区时间秒,购装备到出区秒,地图轮数,地图选点次数,平均误差米,安慰轮数,安慰成功轮数,安慰发言句数,有效安慰句数,螺丝轮数,螺丝握拳尝试,螺丝抓住,螺丝错配,螺丝投放落空,螺丝错误合计,螺丝通关次数,最近螺丝通关秒");
            summary.WriteLine(Row(id,result,Now,win?Now:null,gameSeconds,usedDebug?1:0,hunts,huntAttempts,huntHeld,earned,balance,bought,exited,exited-bought,maps,selections,selections>0?mapError/selections:null,comforts,comfortSuccess,comfortSentences,comfortValid,fixes,fixAttempts,fixHeld,fixErrors,fixMisses,fixErrors+fixMisses,fixWins,fixSeconds));
        });
        ParkVoiceLog.Record-=WriteVoice;
        CloseFiles();
        ended=true;
    }
    void CloseFiles()
    {
        foreach(var writer in new[]{events,rounds,voice})
            try{writer?.Dispose();}catch(IOException){Failed=true;}
    }
}

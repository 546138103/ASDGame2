using UnityEngine;
using System.Collections.Generic;

public sealed partial class ParkQuest
{
    [Header("地图反馈")]
    [InspectorName("选点后停留（秒）"),Min(1)] public float mapReviewSeconds=6;
    [InspectorName("寻宝范围中心 (X, Z)")] public Vector2 mapSearchCenter=new(1.15f,-3.6f);
    [InspectorName("寻宝范围宽深 (X, Z)")] public Vector2 mapSearchSize=new(23.8f,13.2f);
    [InspectorName("寻宝范围颜色")] public Color searchTint=new Color32(236,54,61,74);
    [Header("装备区提醒")]
    [InspectorName("边界提醒距离（米）"),Min(.05f)] public float entranceDistance=.75f;
    [InspectorName("靠近停留（秒）"),Min(.1f)] public float entranceSeconds=2;

    struct Bug {public Vector2 at;public float born;}
    readonly List<Bug> bugs=new();
    readonly int[] tray=new int[16];
    Vector2 MapPoint(Vector2 p)=>new(atlasRect.x+(p.x+33.25f)/54*atlasRect.width,
        atlasRect.y+(34.25f-p.y)/46*atlasRect.height);
    int lastCatch,score,target,held=-1;
    float timeLeft,spawn,ready,answerTime;
    Vector2 pointer,answer;
    bool lastGrip,handDrag,correct,review;
    bool mapFeedbackPending;
    AudioClip RuleClip()=>mode switch {
        Mode.Map=>邀请定位?邀请定位:Resources.Load<AudioClip>("Park/Voice/map"),
        Mode.Hunt=>Resources.Load<AudioClip>("Park/Voice/play"),
        Mode.Fix=>Resources.Load<AudioClip>("Park/Voice/repair"),
        _=>null
    };

    void PlayLocalRules()
    {
        if(!readAloud)return;
        var clip=RuleClip();
        if(!clip){Debug.LogWarning($"[公园寻宝] 缺少 {mode} 规则录音");return;}
        StopMapAudio();
        voice.clip=clip;
        voice.Play();
    }

    void PlayMapFeedback()
    {
        mapFeedbackPending=false;
        AudioClip[] directions={前方,右前方,右方,右后方,后方,左后方,左方,左前方};
        float duration=correct?MapAudio(思考,答对,directions[Direction]):MapAudio(思考,答错);
        answerTime=Mathf.Max(answerTime,Time.unscaledTime+duration);
    }

    // F2 复用正常修理流程，但练习和重试均不改变主线探测仪状态。
    bool repairPractice;
    void BeginRepairPractice()
    {
        StartTask(Mode.Fix,false,true);
    }

    void Begin(Mode game,bool narrated=false)=>StartTask(game,narrated,false);

    void StartTask(Mode game,bool narrated,bool practice)
    {
        if(game==Mode.Map && InsideSignal)return;
        ClearThought();
        StopVoice();
        StopMapAudio();
        mode=game;
        repairPractice=practice;
        study?.StartRound(game==Mode.Hunt?"蟋蟀":game==Mode.Fix?"螺丝":"地图",practice,coins);
        mapFeedbackPending=false;
        bugs.Clear();score=0;held=-1;lastGrip=handDrag=review=false;
        toastUntil=0;
        ready=Time.time+.65f;
        if(game==Mode.Hunt){timeLeft=huntSeconds;spawn=0;}
        if(game==Mode.Fix){timeLeft=repairSeconds;FillTray();}
        if(!narrated && readAloud)StartRules();
        StopPoseCapture(useCamera);
        if(useCamera)hands.Open(cameraIndex,webcam);
    }
    void SwitchHands()
    {
        useCamera=!useCamera;
        study?.Event("切换输入",useCamera?"摄像头":"鼠标");
        held=-1;handDrag=lastGrip=false;
        if(useCamera)hands.Open(cameraIndex,webcam);else hands.Dispose();
    }
    void FillTray()
    {
        target=Random.Range(0,9);
        int right=Random.Range(0,16);
        for(int i=0;i<16;i++)tray[i]=i==right?target:(target+1+i%8)%9;
    }
    void Hatch()
    {
        var area=UI.Area("spawn");
        var exclude=pocket;
        float padding=UI.Area("sample").width*.68f;
        exclude.xMin-=padding;exclude.xMax+=padding;exclude.yMin-=padding;exclude.yMax+=padding;
        for(int i=0;i<perSecond;i++)
        {
            Vector2 p=default;
            for(int attempt=0;attempt<24;attempt++)
            {
                p=new Vector2(Random.Range(area.xMin,area.xMax),Random.Range(area.yMin,area.yMax));
                if(exclude.Contains(p))continue;
                if(!bugs.Exists(b=>(b.at-p).sqrMagnitude<4*padding*padding*.54f)) break;
            }
            if(!exclude.Contains(p))bugs.Add(new Bug{at=p,born=Time.time});
        }
    }
    void PlayFrame()
    {
        PumpNarration();
        if(Input.GetKeyDown(KeyCode.Escape) && !review) {LeaveTask();return;}
        if(review)
        {
            if(mapFeedbackPending)
            {
                // 先显示选点，再等规则读完才播放答题录音，两条语音不会互相打断。
                if(taskNarration!=null || voice.isPlaying)return;
                PlayMapFeedback();
            }
            if(Time.unscaledTime>=answerTime)
            {
                ReturnToPark(true);
            }
            return;
        }
        if(useCamera)hands.Poll();
        bool mouse=Input.GetMouseButton(0);
        bool hand=hands.visible && !mouse && (held<0 || handDrag);
        if(handDrag && !hands.visible){study?.LostGrip();held=-1;handDrag=false;lastGrip=false;}
        pointer=hand?new Vector2(Mathf.Clamp01(hands.cursor.x)*UI.stage.rect.width,Mathf.Clamp01(hands.cursor.y)*UI.stage.rect.height):Mouse;
        bool grip=hand?hands.closed:mouse;
        if(Time.time<ready){lastGrip=grip;return;}
        if(mode!=Mode.Map)
        {
            timeLeft-=Time.deltaTime;
            if(timeLeft<=0){study?.EndRound("到时",coins);LeaveTask();return;}
            if(mode==Mode.Hunt)
            {
                bugs.RemoveAll(b=>Time.time-b.born>=lifetime);
                if(Time.time>=spawn){spawn=Time.time+1;Hatch();}
            }
        }
        if(!lastGrip && grip){Grab(pointer,hand);handDrag=hand && held>=0;}
        if(lastGrip && !grip && held>=0){Release(pointer);handDrag=false;}
        lastGrip=grip;
    }

    void Grab(Vector2 p,bool hand=false)
    {
        if(held>=0)return;
        if(mode==Mode.Hunt)
        {
            for(int i=bugs.Count-1;i>=0;i--)
                if(Vector2.Distance(p,bugs[i].at)<UI.Area("hopper").width*.51f)
                {held=0;bugs.RemoveAt(i);break;}
        }
        else if(mode==Mode.Fix)
        {
            for(int i=0;i<16;i++)if(UI.Contains(cells[i],p)){held=i;toastUntil=0;break;}
        }
        else if(mode==Mode.Map && !review && atlasRect.Contains(p))
        {
            PlayGrab();
            answer=p;
            var delta=MapPoint(Pos)-p;
            var offset=Vector2.Scale(delta,new Vector2(54/atlasRect.width,-46/atlasRect.height));
            correct=offset.magnitude<=mapTolerance;
            study?.Map(Pos-offset,Pos,offset.magnitude,correct);
            study?.EndRound(correct?"正确":"错误",coins);
            review=true;
            answerTime=Time.unscaledTime+Mathf.Max(mapReviewSeconds,1f);
            mapFeedbackPending=taskNarration!=null || voice.isPlaying;
            if(!mapFeedbackPending)PlayMapFeedback();
            if(correct)fx.PlayOneShot(ding);
        }
        if(mode==Mode.Hunt || mode==Mode.Fix)study?.Grip(held>=0,hand);
        if(held>=0)PlayGrab();
    }

    bool OverSocket(Vector2 p)=>UI.Contains("hole",p) || Vector2.Distance(p,hole)<UI.Area("hole").height*.72f;

    void ScorePlacement()
    {
        score++;
        if(placePop)fx.PlayOneShot(placePop,.68f);
    }

    void Release(Vector2 p)
    {
        int item=held;held=-1;
        if(item<0)return;
        if(mode==Mode.Hunt && UI.Contains("pocket",p))
        {
            ScorePlacement();
            RewardCoin();
            study?.Deposit(coins);
            return;
        }
        if(mode==Mode.Fix && OverSocket(p))
        {
            if(tray[item]!=target)
            {
                study?.Miss(true);
                Note(tray[item]/3==target/3?"形状对啦！再比一比大小。":"再看看螺丝和小孔的形状吧！");
                return;
            }
            ScorePlacement();
            study?.Deposit(coins);
            if(score>=required)
            {
                study?.EndRound("成功",coins);
                if(repairPractice)
                {
                    Say("小乐","螺丝都装好啦！还想再练一次吗？","再来一次",BeginRepairPractice,"回公园",Walk);
                    return;
                }
                broken=false;repaired=true;
                Say("小乐","探测仪修好啦！走近石头，等指示灯一直亮着再搬。","去看看",Walk,null,null,"fixed");
            }
            else FillTray();
            return;
        }
        study?.Miss(false);
    }
    void LeaveTask()
    {
        study?.EndRound("提前退出",coins);
        if(mode==Mode.Hunt)
        {
            lastCatch=score;
            // 入袋时已逐只到账，结束时只汇报本轮战果。
            string Result()=>$"这一轮收到了 {score} 只蟋蟀，给你 {score} 枚寻宝币。你们共有 {coins} 枚。"+
                (coins<price?$"买装备还差 {price-coins} 枚。":"");
            Say("蟋蟀商人",Result(),"再来一次",()=>Begin(Mode.Hunt),"回公园",Walk);
            refreshCoinDialog=()=>speech=Result();
        }
        else if(mode==Mode.Fix && repairPractice)
            Say("小乐",$"这次装好了 {score} / {required} 颗螺丝。","再来一次",BeginRepairPractice,"回公园",Walk);
        else if(mode==Mode.Fix)
            Say("小乐",$"装好了 {score} / {required} 颗。我们还可以一起再试一次。","再来一次",()=>Begin(Mode.Fix),"稍后再修",Walk);
        else Walk();
    }
}

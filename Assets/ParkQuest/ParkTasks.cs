using UnityEngine;
using System.Collections.Generic;

public sealed partial class ParkQuest
{
    struct Bug {public Vector2 at;public float born;}
    readonly List<Bug> bugs=new();
    readonly int[] tray=new int[16];
    static readonly Rect pocket=new(1004,475,222,174), atlasRect=new(310,104,660,562);
    static readonly Vector2 hole=new(640,601);
    static Rect Cell(int i)=>new(391+(i%4)*126,112+(i/4)*102,118,94);
    static Vector2 MapPoint(Vector2 p)=>new(atlasRect.x+(p.x+33.25f)/54*atlasRect.width,
        atlasRect.y+(34.25f-p.y)/46*atlasRect.height);
    int score,target,held=-1;
    float timeLeft,spawn,ready,answerTime;
    Vector2 pointer,answer;
    bool lastGrip,handDrag,correct,review;
    void Begin(Mode game)
    {
        mode=game;
        bugs.Clear();score=0;held=-1;lastGrip=handDrag=review=false;
        toastUntil=0;
        ready=Time.time+.65f;
        if(game==Mode.Hunt){timeLeft=huntSeconds;spawn=0;Speak("play");}
        if(game==Mode.Fix){timeLeft=repairSeconds;FillTray();Speak(null);}
        if(game==Mode.Map) MapAudio(邀请定位);
        if(useCamera)hands.Open(cameraIndex);
    }
    void SwitchHands()
    {
        useCamera=!useCamera;
        held=-1;handDrag=lastGrip=false;
        if(useCamera)hands.Open(cameraIndex);else hands.Dispose();
    }
    void FillTray()
    {
        target=Random.Range(0,9);
        int right=Random.Range(0,16);
        for(int i=0;i<16;i++)tray[i]=i==right?target:(target+1+i%8)%9;
    }
    void Hatch()
    {
        for(int i=0;i<perSecond;i++)
        {
            Vector2 p=default;
            for(int attempt=0;attempt<24;attempt++)
            {
                p=new Vector2(Random.Range(85,1195),Random.Range(177,612));
                if(p.x>930 && p.y>416)continue;
                if(!bugs.Exists(b=>(b.at-p).sqrMagnitude<11664)) break;
            }
            if(p.x<=930 || p.y<=416)bugs.Add(new Bug{at=p,born=Time.time});
        }
    }
    void PlayFrame()
    {
        if(Input.GetKeyDown(KeyCode.Escape) && !review) {LeaveTask();return;}
        if(review)
        {
            if(Time.time>=answerTime)
            {
                if(correct) Walk();
                else {review=false;lastGrip=true;ready=Time.time+.35f;}
            }
            return;
        }
        if(useCamera)hands.Poll();
        bool mouse=Input.GetMouseButton(0);
        bool hand=hands.visible && !mouse && (held<0 || handDrag);
        if(handDrag && !hands.visible){held=-1;handDrag=false;lastGrip=false;}
        pointer=hand?new Vector2(Mathf.Clamp01(hands.cursor.x)*1280,Mathf.Clamp01(hands.cursor.y)*720):Mouse;
        bool grip=hand?hands.closed:mouse;
        if(Time.time<ready){lastGrip=grip;return;}
        if(mode!=Mode.Map)
        {
            timeLeft-=Time.deltaTime;
            if(timeLeft<=0){LeaveTask();return;}
            if(mode==Mode.Hunt)
            {
                bugs.RemoveAll(b=>Time.time-b.born>=lifetime);
                if(Time.time>=spawn){spawn=Time.time+1;Hatch();}
            }
        }
        if(!lastGrip && grip){Grab(pointer);handDrag=hand && held>=0;}
        if(lastGrip && !grip && held>=0){Release(pointer);handDrag=false;}
        lastGrip=grip;
    }

    void Grab(Vector2 p)
    {
        if(mode==Mode.Hunt)
        {
            for(int i=bugs.Count-1;i>=0;i--)
                if(Vector2.Distance(p,bugs[i].at)<62)
                {held=0;bugs.RemoveAt(i);break;}
        }
        else if(mode==Mode.Fix)
        {
            for(int i=0;i<16;i++)if(Cell(i).Contains(p)){held=i;break;}
        }
        else if(mode==Mode.Map && atlasRect.Contains(p))
        {
            answer=p;
            correct=Vector2.Distance(MapPoint(Pos),p)<=mapTolerance*atlasRect.width/54;
            review=true;
            AudioClip[] directions={前方,右前方,右方,右后方,后方,左后方,左方,左前方};
            float duration=correct?MapAudio(思考,答对,directions[Direction]):MapAudio(思考,答错);
            answerTime=Time.time+Mathf.Max(3.2f,duration+.4f);
            if(correct)fx.PlayOneShot(ding);
        }
    }
    void Release(Vector2 p)
    {
        int item=held;held=-1;
        if(mode==Mode.Hunt && pocket.Contains(p))
        {
            score++;fx.PlayOneShot(ping);
        }
        if(mode==Mode.Fix && Vector2.Distance(p,hole)<78)
        {
            if(tray[item]!=target){Note("再看一看形状和大小。");return;}
            score++;fx.PlayOneShot(ping);
            if(score>=required)
            {
                broken=false;repaired=true;
                Say("小乐","探测器修好啦！走近石头，等指示灯一直亮着再搬。","去看看",Walk,null,null,"fixed");
            }
            else FillTray();
        }
    }
    void LeaveTask()
    {
        if(mode==Mode.Hunt)
        {
            coins+=score;
            Say("彩棚商人",$"这一轮收到了 {score} 只蟋蟀，给你 {score} 枚金币。你们共有 {coins} 枚。"+
                (coins<price?$"买装备还差 {price-coins} 枚。":""),
                "再来一次",()=>Begin(Mode.Hunt),"回公园",Walk);
        }
        else if(mode==Mode.Fix)
            Say("小乐",$"装好了 {score} / {required} 颗。我们还可以一起再试一次。","再来一次",()=>Begin(Mode.Fix),"稍后再修",Walk);
        else Walk();
    }
}

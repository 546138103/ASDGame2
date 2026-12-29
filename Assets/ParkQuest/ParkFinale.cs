using UnityEngine;

// 石头边的三人协作。答应、走到位置和玩家按键是三个不同的条件。
public sealed partial class ParkQuest
{
    enum FinaleStep { None, TryAlone, LineUp, Carry, WaitOpen, Open }
    FinaleStep finaleStep;
    float actionTime;
    Quaternion formation;
    Vector3 stoneStart;
    Quaternion stoneRotation;
    Transform hinge;
    ParkTreasureEffects treasureEffects;
    bool resumeEyes;
    float savedPitch;
    bool wasInside;

    bool Helping(int i)=>i==1?askedLe:i==2 && askedMei;
    Vector3 Station(float x,float z)=>World(treasure)+formation*new Vector3(x,0,z);
    Vector3 Place(int i)=>i==0?Station(0,.88f):Station(i==1?-1f:1f,.03f);
    bool Ready(int i)=>Helping(i) && (party[i].root.position-Place(i)).sqrMagnitude<.03f*.03f &&
        Vector3.Angle(party[i].root.forward,World(treasure)-Place(i))<6;
    int ReadyCount=>(Ready(1)?1:0)+(Ready(2)?1:0);
    string StoneMission=>!heavy?"试着搬开石头":ReadyCount==2?"伙伴已就位  2/2":
        (askedLe && askedMei?"等待伙伴就位":askedLe?"邀请小美帮忙":askedMei?"邀请小乐帮忙":"邀请小乐和小美帮忙")+$"  {ReadyCount}/2";
    string StoneAction=>!heavy?"E   试着搬石头":ReadyCount==2?"E   一起搬开石头":
        askedLe && askedMei?"伙伴正在赶来…":"喊名字，请伙伴帮忙";

    void CheckSignalExit()
    {
        bool inside=InsideSignal;
        if(!inside && (wasInside || heavy || askedLe || askedMei))
        {
            askedLe=askedMei=heavy=lit=false;
            if(thought==StoneThought)ClearThought();
            resumeEventsAt=Time.unscaledTime+6;
        }
        wasInside=inside;
    }

    void ChooseFormation()
    {
        var side=player.position-World(treasure);
        side.y=0;
        formation=side.sqrMagnitude>.001f?Quaternion.LookRotation(side):Quaternion.identity;
        stoneStart=stone.position;
        stoneRotation=stone.rotation;
        heavy=true;
    }

    void InviteHelper(bool isLe)
    {
        if(!AtStone)return;
        if(!heavy)ChooseFormation();
        if(isLe)askedLe=true;else askedMei=true;
        CheckSignalExit();
    }

    // 路径被大石头挡住时，沿着石头外圈走，不从石头中间穿过去。
    bool ApproachStone(int i,float dt)
    {
        var root=party[i].root;
        var center=World(treasure);
        var target=Place(i);
        var delta=root.position-center;
        delta.y=0;
        var radial=target-center;
        float angle=Vector3.SignedAngle(delta,radial,Vector3.up);
        var goal=target;
        if(Mathf.Abs(angle)>20 && delta.sqrMagnitude>.001f)
        {
            var edge=Quaternion.AngleAxis(Mathf.Clamp(angle,-19,19),Vector3.up)*delta.normalized;
            goal=center+edge*1.06f;
        }
        Vector3 move=goal-root.position;
        bool walking=move.sqrMagnitude>.0001f;
        if(walking)root.position=Vector3.MoveTowards(root.position,goal,dt*(i==0?2.6f:2.15f));
        var look=walking?move:-radial;
        look.y=0;
        if(look.sqrMagnitude>.00001f)
            root.rotation=Quaternion.RotateTowards(root.rotation,Quaternion.LookRotation(look),640*dt);
        return walking;
    }

    void MoveHelpers(float dt)
    {
        for(int i=1;i<3;i++)
            if(Helping(i))walking[i]=ApproachStone(i,dt);
    }

    void StoneInteract()
    {
        if(heavy && ReadyCount<2){Note(StoneMission);return;}
        if(!heavy)ChooseFormation();
        ClearThought();
        StopVoice();
        StopMapAudio();
        toastUntil=0;
        movement=Vector3.zero;
        resumeEyes=InFirstPerson;
        savedPitch=eyePitch;
        SetEyeView(false);
        mode=Mode.Reveal;
        SetStep(ReadyCount==2?FinaleStep.LineUp:FinaleStep.TryAlone);
    }

    void SetStep(FinaleStep step)
    {
        finaleStep=step;
        actionTime=0;
    }

    // 复用第一视角的运行时输出修正，保留场景中 Cinemachine 跟随参数。
    void FrameTreasure()
    {
        if(!eyes)return;
        float zoom=finaleStep==FinaleStep.Open?Ease(actionTime,0,1):0;
        float high=finaleStep==FinaleStep.Carry?Ease(actionTime,.12f,1.32f)*(1-Ease(actionTime,2.23f,3.8f)):0;
        eyes.eye=Station(0,-4.13f+zoom*.45f+high*.33f)+Vector3.up*(2.32f-zoom*.25f+high*.84f);
        eyes.look=Quaternion.LookRotation(World(treasure,.47f)-eyes.eye);
        eyes.fieldOfView=43;
        eyes.enabled=true;
    }

    void RestoreShot()
    {
        if(finaleStep==FinaleStep.None || !eyes)return;
        eyes.enabled=false;
        if(!resumeEyes)return;
        cameraTarget.rotation=Quaternion.Euler(0,eyeYaw,0);
        SetEyeView(true);
        eyePitch=savedPitch;
    }

    void PrepareChest()
    {
        // 缩低岩石的厚度，抬起时能看到底部，准备姿势下孩子的头也能露出来。
        stone.localScale=Vector3.Scale(stone.localScale,new Vector3(.91f,.55f,1.06f));
        stone.position=World(treasure,.16f);
        var pivot=new GameObject("箱盖 · 铰链").transform;
        pivot.SetParent(chest,false);
        pivot.localPosition=new Vector3(0,.69f,-.42f);
        foreach(var name in new[]{"Lid","Band.002","Gem","Latch"})
        {
            var part=chest.Find(name);
            if(part)part.SetParent(pivot,true);
        }
        hinge=pivot;
        chest.localScale*=.56f;
    }

    static float Ease(float t,float from,float to)=>Mathf.SmoothStep(0,1,Mathf.InverseLerp(from,to,t));

    void AdvanceFinale(float dt,bool press)
    {
        actionTime+=dt;
        float t=actionTime;
        switch(finaleStep)
        {
            case FinaleStep.TryAlone:
                player.rotation=Quaternion.RotateTowards(player.rotation,formation*Quaternion.Euler(0,180,0),720*dt);
                float strain=Ease(t,.36f,.67f)*(1-Ease(t,1.02f,1.24f));
                stone.position=stoneStart+Vector3.up*(strain*.06f);
                stone.rotation=Quaternion.AngleAxis(strain*2.3f*Mathf.Sin(27*t),formation*Vector3.forward)*stoneRotation;
                if(t<1.65f)return;
                RestoreShot();
                SetStep(FinaleStep.None);
                Walk();
                Thought(StoneThought);
                break;
            case FinaleStep.LineUp:
                if(!ApproachStone(0,dt) && Vector3.Angle(player.forward,formation*Vector3.back)<5)
                    SetStep(FinaleStep.Carry);
                break;
            case FinaleStep.Carry:
                CarryStone(t);
                if(t>=3.9f)SetStep(FinaleStep.WaitOpen);
                break;
            case FinaleStep.WaitOpen:
                if(press)SetStep(FinaleStep.Open);
                break;
            case FinaleStep.Open:
                OpenTreasure(t);
                if(t>=3.5f)
                {
                    Speak("end");
                    mode=Mode.Win;
                    study?.Finish(true,coins,elapsed);
                }
                break;
        }
    }

    void CarryStone(float t)
    {
        float lift=Ease(t,.78f,1.45f);
        float step=Ease(t,1.38f,2.22f);
        float roll=Ease(t,2.10f,3.12f);
        float fall=Mathf.Clamp01((t-2.13f)/.45f);
        float shake=Ease(t,.36f,.8f)*(1-lift);
        float bounce=Mathf.Sin(Mathf.PI*Mathf.Clamp01((t-2.58f)/.24f));
        stone.position=Station(roll*1.86f,-.88f*step-.74f*roll)+
            Vector3.up*(.16f+lift*.37f-fall*fall*.37f+.052f*bounce);
        stone.rotation=Quaternion.AngleAxis(3*shake*Mathf.Sin(30*t)-roll*180,formation*Vector3.forward)*
            Quaternion.AngleAxis(-10*step*(1-roll),formation*Vector3.right)*stoneRotation;
        float back=Ease(t,2.18f,3.5f);
        for(int i=0;i<3;i++)
        {
            var root=party[i].root;
            var carry=Place(i)-formation*Vector3.forward*(step*(i==0?.42f:.82f));
            var goal=i==0?Station(0,.82f):Station(i==1?-1.32f:1.32f,.13f);
            root.position=Vector3.Lerp(carry,goal,back);
            root.rotation=Quaternion.LookRotation(Vector3.Lerp(formation*(i==0?Vector3.back:i==1?Vector3.right:Vector3.left),
                (World(treasure)-goal).normalized,back));
        }
        if(t>=2.48f)
        {
            if(!chest.gameObject.activeSelf)
            {
                chest.rotation=formation*Quaternion.Euler(0,180,0);
                chest.gameObject.SetActive(true);
                treasureEffects=new ParkTreasureEffects(transform);
                fx.PlayOneShot(ping,.38f);
            }
            chest.position=World(treasure)-Vector3.up*(.62f*(1-Ease(t,2.56f,3.38f)));
            treasureEffects.Dust(Station(1.12f,-1.27f),t-2.58f,view.transform);
        }
    }

    void OpenTreasure(float t)
    {
        float reach=Ease(t,0,.64f);
        float retreat=Ease(t,1.05f,1.69f);
        player.position=Vector3.Lerp(Vector3.Lerp(Station(0,.82f),Station(-.60f,.11f),reach),Station(-.69f,.28f),retreat);
        player.rotation=Quaternion.LookRotation((World(treasure)-player.position).normalized);
        float open=Ease(t,.68f,1.43f);
        hinge.localRotation=Quaternion.Euler(-103*open+5*Ease(t,1.43f,1.64f),0,0);
        treasureEffects.Glow(World(treasure,.435f),t-.84f,view.transform);
        if(!rewardRang && t>=.88f){rewardRang=true;fx.PlayOneShot(ding);}
        float face=Ease(t,1.42f,1.87f);
        foreach(var a in party)
        {
            var toChest=World(treasure)-a.root.position;
            a.root.rotation=Quaternion.Slerp(Quaternion.LookRotation(toChest),formation*Quaternion.Euler(0,180,0),face);
        }
    }

    bool rewardRang;

    void PoseFinale(int i)
    {
        float t=actionTime;
        var a=party[i];
        switch(finaleStep)
        {
            case FinaleStep.TryAlone:
                if(i==0)a.Effort(Ease(t,.15f,.51f)*(1-.6f*Ease(t,.55f,.94f))*(1-Ease(t,1.24f,1.62f)),
                    Ease(t,.15f,.50f)*(1-Ease(t,1.16f,1.60f)),Ease(t,.51f,.91f)*(1-Ease(t,1.04f,1.28f)));
                break;
            case FinaleStep.LineUp:
                if(i==0)a.Pose(Mathf.Sin(15*t),false);
                else a.Effort(.28f,.57f);
                break;
            case FinaleStep.Carry:
                float grip=Ease(t,0,.48f)*(1-Ease(t,2.08f,2.47f));
                float crouch=grip*(1-Ease(t,.78f,1.5f)*.92f);
                float foot=Ease(t,1.38f,1.54f)*(1-Ease(t,3.32f,3.49f))*Mathf.Sin(16*t);
                a.Effort(crouch,grip,Ease(t,.78f,1.45f)*grip,foot);
                break;
            case FinaleStep.Open:
                if(i==0 && t<1.65f)
                {
                    float reach=Ease(t,.36f,.68f)*(1-Ease(t,1.12f,1.60f));
                    a.Effort(.42f*reach,reach,reach*Ease(t,.67f,1.13f),Mathf.Sin(14*t)*(1-reach));
                }
                else a.Cheer(t-1.75f-i*.09f);
                break;
        }
    }

    partial class Actor
    {
        Transform spine;
        Quaternion spineRest;
        readonly Transform[] elbows=new Transform[2],knees=new Transform[2],feet=new Transform[2];
        readonly Quaternion[] elbowRest=new Quaternion[2],kneeRest=new Quaternion[2],footRest=new Quaternion[2];

        void PrepareJoints(System.Func<string,Transform> bone)
        {
            spine=bone("Spine");
            if(spine)spineRest=spine.localRotation;
            for(int i=0;i<2;i++)
            {
                string side=i==0?"Left":"Right";
                elbows[i]=bone(side+"ForeArm");
                knees[i]=bone(side+"Leg");
                feet[i]=bone(side+"Foot");
                elbowRest[i]=elbows[i].localRotation;
                kneeRest[i]=knees[i].localRotation;
                footRest[i]=feet[i].localRotation;
            }
        }

        void ResetJoints()
        {
            if(spine)spine.localRotation=spineRest;
            for(int i=0;i<2;i++)
            {
                elbows[i].localRotation=elbowRest[i];
                knees[i].localRotation=kneeRest[i];
                feet[i].localRotation=footRest[i];
            }
        }

        // 以整个人的右侧为屈伸轴。根据大腿和小腿长度解膝关节，让下蹲时鞋底留在地面。
        void Bend(float amount,float step)
        {
            float drop=height*.093f*amount;
            for(int i=0;i<2;i++)
            {
                var thigh=legs[i];
                var knee=knees[i];
                var foot=feet[i];
                float upper=Vector3.Distance(thigh.position,knee.position);
                float lower=Vector3.Distance(knee.position,foot.position);
                float span=Mathf.Max(.01f,upper+lower-drop);
                float a=Mathf.Acos(Mathf.Clamp((span*span+upper*upper-lower*lower)/(2*span*upper),-1,1))*Mathf.Rad2Deg;
                float b=Mathf.Acos(Mathf.Clamp((span*span+lower*lower-upper*upper)/(2*span*lower),-1,1))*Mathf.Rad2Deg;
                var sole=foot.rotation;
                thigh.rotation=Quaternion.AngleAxis(-a+step*(i==0?18:-18),root.right)*thigh.rotation;
                knee.rotation=Quaternion.AngleAxis(a+b,root.right)*knee.rotation;
                foot.rotation=sole;
            }
            hips.position-=Vector3.up*drop;
        }

        public void Effort(float crouch,float reach,float lift=0,float step=0)
        {
            if(!spine)return;
            Bend(crouch,step);
            spine.rotation=Quaternion.AngleAxis(15*crouch-7*lift,root.right)*spine.rotation;
            head.rotation=Quaternion.AngleAxis(-11*crouch+8*lift,root.right)*head.rotation;
            for(int i=0;i<2;i++)
            {
                arms[i].rotation=Quaternion.AngleAxis(-72*reach-24*lift,root.right)*arms[i].rotation;
                elbows[i].rotation=Quaternion.AngleAxis(-26*reach-12*lift,root.right)*elbows[i].rotation;
            }
        }

        public void Cheer(float t)
        {
            if(!spine || t<=0)return;
            float phase=t<1.24f?t%.62f:0;
            float flight=Mathf.Clamp01((phase-.12f)/.38f);
            float jump=4*flight*(1-flight);
            float bend=phase<.12f?Mathf.Sin(Mathf.PI*phase/.12f):
                Mathf.Sin(Mathf.PI*Mathf.InverseLerp(.5f,.62f,phase));
            Bend(bend*.56f,0);
            hips.position+=Vector3.up*(.175f*jump);
            for(int i=0;i<2;i++)
                arms[i].rotation=Quaternion.AngleAxis((i==0?-1:1)*133*Ease(t,0,.21f),root.forward)*
                    Quaternion.AngleAxis(-18*jump,root.right)*arms[i].rotation;
        }
    }
}

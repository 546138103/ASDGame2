using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed partial class ParkQuest
{
    [Header("场景中的 uGUI")]
    public ParkCanvas interfaceView;
    ParkCanvas UI=>interfaceView;
    readonly List<RectTransform> swarm=new();
    readonly string[] cells=new string[16],parts=new string[16];
    static readonly Color yellow=new Color32(255,205,88,255),red=new Color32(215,76,71,255),
        green=new Color32(8,127,112,255);
    Color timerNormal;
    float speakerWidth;
    TMPro.TextMeshProUGUI movementHint;
    TMPro.TextMeshProUGUI talkHint;
    string originalTalkHint;
    string thirdPersonHint;
    Vector2 Mouse=>UI.FromScreen(Input.mousePosition);
    Rect pocket=>UI.Area("pocket");
    Rect atlasRect=>UI.Area("atlas");
    Vector2 hole=>UI.Area("hole").center;
    Rect Cell(int i)=>UI.Area(cells[i]);
    Texture hopper=>UI["hopper"].rect.GetComponent<UnityEngine.UI.RawImage>().texture;
    Texture atlas=>UI["atlas"].rect.GetComponent<UnityEngine.UI.RawImage>().texture;
    void PrepareArt()
    {
        if(!interfaceView)interfaceView=FindFirstObjectByType<ParkCanvas>();
        if(!interfaceView){Debug.LogError("Main 缺少寻宝 Canvas，请使用 Park Quest 菜单创建。");enabled=false;return;}
        for(int i=0;i<16;i++)
        {
            cells[i]="cell"+i;parts[i]="part"+i;
        }
        timerNormal=UI["timer"].text.color;
        speakerWidth=UI["speaker"].rect.rect.width;
        // Keep the existing scene's manual anchor offset and widen only undersized tags.
        var merchantLabel=UI["tag2"].text;
        var panel=(RectTransform)merchantLabel.rectTransform.parent;
        float minWidth=merchantLabel.GetPreferredValues("探险家哥哥").x+20;
        if(panel.rect.width<minWidth)panel.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal,minWidth);
        UI.EnsureViewButton();
        PrepareTaskFeedback();
        talkHint=UI["talk"].rect.Find("键盘操作提示")?.GetComponent<TMPro.TextMeshProUGUI>();
        if(talkHint)originalTalkHint=talkHint.text;
        posePanel=Instantiate(Resources.Load<ParkPosePanel>("Park/PoseCalibration"),UI.stage,false);
        posePanel.start.onClick.AddListener(StartPoseCalibration);
        posePanel.preview.onClick.AddListener(StartPoseCalibration);
        posePanel.finish.onClick.AddListener(FinishPoseCalibration);
        posePanel.cancel.onClick.AddListener(ExitPose);
        movementHint=UI["le"].rect.parent.Find("移动说明")?.GetComponent<TMPro.TextMeshProUGUI>();
        if(movementHint)thirdPersonHint=movementHint.text;
        UI.Bind("perspective",()=>
        {
            if(!poseActive){TogglePerspective();return;}
            ExitPose();
        });
        UI.Bind("mic",ToggleMic);
        UI.Bind("yes",()=>Choose(0));UI.Bind("no",()=>Choose(1));
        UI.Bind("le",()=>Friend(true));UI.Bind("mei",()=>Friend(false));
        UI.Bind("open",()=>Begin(Mode.Map));UI.Bind("interact",()=>{if(!AtStone)Interact();});
        UI.Bind("camera",SwitchHands);UI.Bind("exit",()=>{if(Playing)LeaveTask();});
        UI.Bind("restart",()=>SceneManager.LoadScene(SceneManager.GetActiveScene().path));
        UI.Show("sample",false);
        // Existing Main canvases still contain the old destination pin and its caption.
        if(UI.bindings.Exists(b=>b.key=="end"))UI.Show("end",false);
        UI.Screen("talk",true);
        Canvas.ForceUpdateCanvases();
        UI.refresh=Display;
    }
    void ReleaseArt()
    {
        if(interfaceView)UI.refresh=null;
        if(posePanel)Destroy(posePanel.gameObject);
    }
    void Choose(int i)
    {
        if(mode==Mode.Talk && !introShowing && !listening && !InComfort && Time.unscaledTime>=untilChoice)choices[i]?.Invoke();
    }
    // Refresh before the normal Canvas rebuild, after movement and UI events.
    void Display()
    {
        if(!this || registering || !isActiveAndEnabled || !interfaceView || who==null)return;
        if(study?.Failed==true && recordingAlert)recordingAlert.SetActive(true);
        bool calibrating=mode==Mode.Walk && Calibrating;
        UI.Screen(mode switch{ Mode.Talk=>"talk", Mode.Walk=>calibrating?"":"walk", Mode.Hunt=>"hunt", Mode.Map=>"map",
            Mode.Fix=>"fix",Mode.Win=>"win",_=>"" },mode==Mode.Talk && !started);
        posePanel.gameObject.SetActive(true);
        posePanel.Render(mode==Mode.Walk && !MenuOpen,poseActive,poseConfirmed,poseMotion,poseFrame,poseSettings.confidence);
        bool note=!calibrating && Time.time<toastUntil && !string.IsNullOrEmpty(toast);
        UI.Show("tip",note && mode==Mode.Talk);
        // 反馈占用原说明栏，不遮挡最后一排待选螺丝。
        bool repairHint=note && mode==Mode.Fix;
        UI.Show("hint",repairHint);
        UI.Show("guide",!repairHint);
        if(repairHint)UI["hint"].rect.position=UI["guide"].rect.position;
        UI.Show("notice",note && mode!=Mode.Talk && mode!=Mode.Fix);
        if(mode==Mode.Reveal)
        {
            UI.Show("notice",finaleStep==FinaleStep.WaitOpen);
            if(finaleStep==FinaleStep.WaitOpen)UI.Label("notice","石头搬开啦！    按 E 打开宝箱");
        }
        else if(note)UI.Label(mode==Mode.Talk?"tip":mode==Mode.Fix?"hint":"notice",toast);
        if(introShowing)UI.Show("mic",false);
        UI.Label("mic",call!=null?(call.Connected?(listening?"关闭语音 V":ParkShopDialogue.Name(activeRole)+"  V"):"连接中 V"):armed?"关闭语音 V":"角色语音 V");
        DisplayRewards();
        UpdateGearNotice();
        bool sad=Crying;
        UI.Show("tears",sad);
        bool voiceTalking=listening && !calibrating;
        bool thinking=thought!=null && !calibrating && !voiceTalking;
        if(voiceTalking || thinking)
        {
            UI.Show("talk",true);UI.Show("hud",false);
            UI.Show("mic",!introShowing);
        }
        if(mode==Mode.Talk || voiceTalking || thinking)
        {
            bool buttons=!thinking && !voiceTalking && !InComfort;
            UI.Show("yes",buttons);
            UI.Show("no",buttons && choices[1]!=null);
            if(talkHint)talkHint.text=voiceTalking?
                (afterReply==AfterReply.Hunt?"正在准备捉蟋蟀…":call.Status):thinking?(introShowing?"移动即可出发":""):originalTalkHint;
            if(InComfort && talkHint)talkHint.text=rounds>=ComfortGoal?"谢谢你的陪伴，准备出发":
                voiceTalking?call.Status:armed?"正在连接小美…":"按 V 开启语音，继续安慰小美";
            UI.Label("body",thinking?thought:voiceTalking?call.Caption:speech);
            if(buttons)UI.Label("yes",responses[0]);
            if(buttons && choices[1]!=null)UI.Label("no",responses[1]);
            var name=UI["speaker"];
            string speaker=thinking?"我的心声":InComfort?$"小美  /  陪伴 {rounds} / {ComfortGoal}":voiceTalking?ParkShopDialogue.Name(activeRole):who;
            if(name.text.text!=speaker)
            {
                name.text.text=speaker;
                name.rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal,
                    Mathf.Max(speakerWidth,name.text.GetPreferredValues(speaker).x+44));
            }
            if(sad)
            {
                // Mei often walks behind the first-person camera. Keep the tears visible by her name.
                var head=mei.position+Vector3.up*party[2].height;
                var point=ScreenAt(head);
                var label=UI.Area("speaker");
                if(view.WorldToViewportPoint(head).z<=0 || point.x<24 || point.x>UI.stage.rect.width-24 ||
                    point.y<24 || point.y+48>label.yMin)
                    point=new Vector2(label.xMax+32,label.yMin);
                UI.Move("tears",point);
                for(int i=0;i<2;i++)UI[i==0?"tear0":"tear1"].rect.anchoredPosition=new Vector2(5+i*34,-34-Mathf.Repeat(Time.time*72+i*13,28));
            }
        }
        else if(mode==Mode.Walk && !calibrating)DisplayHud();
        else if(Playing)DisplayTask();
        else if(mode==Mode.Win)UI.Label("result",$"你和小乐、小美一起找到了宝藏！     用时  {Clock}");
    }
    Vector2 ScreenAt(Vector3 world)=>UI.FromScreen(view.WorldToScreenPoint(world));
    void Tag(string id,Vector3 anchor,bool enabled=true)
    {
        if(view.WorldToViewportPoint(anchor).z<=0){UI.Show(id,false);return;}
        Vector2 p=ScreenAt(anchor);
        UI.Show(id,enabled && p.x>=50 && p.x<=1230 && p.y>=103 && p.y<=584);
        UI.Move(id,p);
    }
    void DisplayHud()
    {
        if(movementHint)movementHint.text=poseActive ? PoseHint : !InFirstPerson ? thirdPersonHint :
            cursorFree ? "Tab 恢复环视    A/D 横移" : "W/S 前后   A/D 横移   Tab 鼠标";
        UI.Show("perspective",eyes!=null);
        UI.Label("perspective",poseActive?"退出体感 F3":InFirstPerson?"第三人称  C":"第一人称  C");
        UI.Label("clock","寻宝小队    /    "+Clock);UI.Label("mission",Mission);
        UI.Label("coins",coins+"  寻宝币");UI.Show("detector",equipped);
        if(equipped)
        {
            bool flash=Distance<signalRadius && beep-Time.time<.12f;
            UI["lamp"].shape.color=broken?red:lit||flash?yellow:green;
            UI.Label("signal","探测仪  /  "+(broken?"故障":lit?"找到了":Distance<signalRadius?"有信号":"搜索中"));
        }
        Tag("tag0",le.position+Vector3.up*(party[1].height+.22f));
        Tag("tag1",mei.position+Vector3.up*(party[2].height+.22f));
        var nearbyMerchant=NearbyMerchant;
        if(equipped)
        {
            UI.Show("tag2",false);
            UI.Show("route",false);
        }
        else
        {
            bool needCoins=offer && coins<price;
            var merchant=needCoins?traderMerchant:shopMerchant;
            var destination=needCoins?TraderPoint:ShopPoint;
            string name=needCoins?"蟋蟀商人":"探险家哥哥";
            Tag("tag2",merchant.LabelPosition(destination),nearbyMerchant==merchant || Vector2.Distance(Pos,destination)<6f);
            UI.Label("tag2",name);
            bool showRoute=nearbyMerchant!=merchant;
            UI.Show("route",showRoute);
            if(showRoute)UI.Label("route",name+"   /   "+compass[ViewDirection(destination)]);
        }
        UI.Show("interact",lit || nearbyMerchant!=null);
        UI.Label("interact",lit?StoneAction:armed?(activeRole==NearbyRole?"直接说话    E  互动":"E  找"+ParkShopDialogue.Name(NearbyRole)):"V  开启语音    E  互动");
        UI.Show("open",equipped && !InsideSignal);UI.Show("progress",!equipped && (met || offer));
        UI.Label("progress",$"装备进度     {Mathf.Min(coins,price)}  /  {price}  枚寻宝币");
    }
    void DisplayTask()
    {
        bool hunt=mode==Mode.Hunt,map=mode==Mode.Map;
        UI.Label("taskName",hunt?"草地捉蟋蟀":map?"我们在哪儿":"修理探测仪");
        UI.Label("guide",hunt?"握住蟋蟀，移到口袋后松开":map?"在你现在的位置握拳或点击":$"找形状和大小一样的螺丝，放进下方的孔    {score} / {required}");
        UI.Show("timer",!map);
        if(map)
        {
            UI.Show("exit",!review);
            if(review)UI.Label("guide",mapFeedbackPending?"已选择位置，看看两个点吧":"已选择位置，"+Mathf.Max(1,Mathf.CeilToInt(answerTime-Time.unscaledTime))+" 秒后返回公园");
        }
        else UI.Show("exit",true);
        UI.Label("timer",Mathf.CeilToInt(Mathf.Max(0,timeLeft))+" 秒");
        UI["timer"].text.color=timeLeft<6?red:timerNormal;
        UI.Label("camera",useCamera?"切到鼠标":"开相机");UI.Label("exit",map?"返回":"结束本轮");
        UI.Show("taskHint",!review);
        UI.Label("taskHint",hands.status+"     /     H  切换输入     ·     掌心瞄准，握拳抓取，张手松开     ·     鼠标拖放");
        if(taskNarration!=null && !review)UI.Label("taskHint",taskNarration.Caption);
        bool drawHand=!review && hands.visible && !Input.GetMouseButton(0);
        UI.Show("hand",drawHand);
        if(drawHand){UI.Move("hand",pointer);UI["hand"].shape.Track(hands);}
        if(hunt)
        {
            UI.Label("count","口袋   "+score);
            var template=UI["sample"].rect;
            while(swarm.Count<bugs.Count)
            {
                var next=Instantiate(template,template.parent);
                next.SetSiblingIndex(template.GetSiblingIndex());
                swarm.Add(next);
            }
            for(int i=0;i<swarm.Count;i++)
            {
                var t=swarm[i];
                if(t.gameObject.activeSelf!=(i<bugs.Count))t.gameObject.SetActive(i<bugs.Count);
                if(i<bugs.Count)t.position=UI.FromStage(bugs[i].at+Vector2.up*(6*Mathf.Sin((Time.time-bugs[i].born)*10)));
            }
            UI.Show("bugDrag",held>=0);if(held>=0)UI.Move("bugDrag",pointer);
        }
        else if(map)
        {
            ShowSearchArea();
            UI.Show("answer",review);
            actualPin.gameObject.SetActive(review);
            if(review)
            {
                ShowMapAnswer();
            }
            UI.Label("clue",review?(correct?"答对啦！\n宝藏在你的\n"+compass[Direction]:"看看两个点\n附近的路和树\n有什么不同？"):"红色是寻宝范围\n\n看看周围的景物\n找出你的位置");
        }
        else
        {
            for(int i=0;i<16;i++)
            {
                UI[cells[i]].shape.SetToolState(held<0 && UI.Contains(cells[i],pointer),held==i);
                UI.Show(parts[i],held!=i);UI[parts[i]].shape.SetSpecimen(tray[i]);
            }
            UI["hole"].shape.SetToolState(held>=0 && OverSocket(pointer));
            UI["socket"].shape.SetSpecimen(target);
            UI.Show("screwDrag",held>=0);
            if(held>=0){UI.Move("screwDrag",pointer);UI["screwDrag"].shape.SetSpecimen(tray[held]);}
        }
    }

    RectTransform searchArea,actualPin,wallet,walletIcon;
    TMPro.TextMeshProUGUI actualText,walletText;
    readonly List<(RectTransform coin,float began)> flying=new();
    readonly Stack<RectTransform> storedCoins=new();
    float lastDeposit=-10f;

    static ParkShape Badge(Transform parent,string title,Color color,Vector2 size,float radius)
    {
        var go=new GameObject(title,typeof(RectTransform),typeof(ParkShape));
        var shape=go.GetComponent<ParkShape>();
        shape.rectTransform.SetParent(parent,false);
        shape.rectTransform.sizeDelta=size;
        shape.radius=radius;
        shape.color=color;
        shape.raycastTarget=false;
        return shape;
    }

    // 复用场景中已经调过的徽章和标签，所有新图形都不拦截手势或点击。
    void PrepareTaskFeedback()
    {
        searchArea=Badge(UI["atlas"].rect,"寻宝范围",searchTint,Vector2.zero,6).rectTransform;
        var pin=UI["answer"].rect;
        actualPin=Instantiate(pin,pin.parent);
        actualPin.SetSiblingIndex(pin.GetSiblingIndex());
        actualPin.name="实际位置";
        actualText=actualPin.GetComponentInChildren<TMPro.TextMeshProUGUI>(true);
        actualPin.Find(UI["answerDot"].rect.name).GetComponent<ParkShape>().color=green;
        UI["answerDot"].shape.color=new Color32(41,102,209,255);
        wallet=Instantiate((RectTransform)UI["coins"].rect.parent,UI.stage);
        wallet.name="小游戏 · 寻宝币";
        walletIcon=(RectTransform)wallet.GetChild(0);
        walletText=wallet.GetComponentInChildren<TMPro.TextMeshProUGUI>(true);
        wallet.gameObject.SetActive(false);
    }

    void ShowSearchArea()
    {
        var size=Vector2.Max(Vector2.one,mapSearchSize);
        Rect zone=Zone(mapSearchCenter,size);
        var map=atlasRect;
        Vector2 a=Vector2.Max(map.min,MapPoint(new Vector2(zone.xMin,zone.yMax)));
        Vector2 b=Vector2.Min(map.max,MapPoint(new Vector2(zone.xMax,zone.yMin)));
        searchArea.sizeDelta=Vector2.Max(Vector2.zero,b-a);
        searchArea.position=UI.FromStage((a+b)*.5f);
        searchArea.GetComponent<ParkShape>().color=searchTint;
    }

    void ShowMapAnswer()
    {
        var actual=MapPoint(Pos);
        var selected=UI["answer"].rect;
        float distance=Vector2.Distance(actual,answer);
        // 两点很近时让蓝点缩小，绿色外圈和蓝色中心仍能同时看到。
        bool overlap=distance<24;
        UI.Move("answer",answer);
        actualPin.position=UI.FromStage(actual);
        var dot=UI["answerDot"].rect;
        dot.localScale=Vector3.one*(overlap?.5f:1f);
        selected.GetComponent<ParkShape>().color=overlap?Color.clear:Color.white;
        UI.Label("answer","你选的");
        actualText.text="你在这里";
        var map=atlasRect;
        void Place(TMPro.TextMeshProUGUI label,Vector2 p,Vector2 other,bool above)
        {
            var tag=(RectTransform)label.rectTransform.parent;
            Vector2 pos=p+Vector2.up*(above?-38:38);
            if(pos.y<map.yMin+16 || pos.y>map.yMax-16)
            {
                // 靠边时把标签移到点的侧面，给另一个点和上方工具栏留空间。
                float dx=p.x<=other.x?-74:74;
                pos=p+Vector2.right*dx;
            }
            tag.position=UI.FromStage(pos);
        }
        Place(actualText,actual,answer,actual.y<=answer.y);
        Place(UI["answer"].text,answer,actual,actual.y>answer.y);
    }

    void RewardCoin()
    {
        coins++;
        var coin=storedCoins.Count>0?storedCoins.Pop():NewCoin();
        coin.position=UI.FromStage(pocket.center);
        coin.gameObject.SetActive(true);
        coin.SetAsLastSibling();
        flying.Add((coin,Time.unscaledTime));
    }

    RectTransform NewCoin()
    {
        var coin=Badge(UI.stage,"入袋奖励",new Color32(196,111,16,255),Vector2.one*35,18).rectTransform;
        Badge(coin,"金币",yellow,Vector2.one*30,15);
        Badge(coin,"内圈",new Color32(242,158,25,255),Vector2.one*22,11);
        Badge(coin,"高光",new Color32(255,242,151,255),new Vector2(6,15),3);
        return coin;
    }

    void DisplayRewards()
    {
        bool show=mode==Mode.Hunt || (mode==Mode.Talk && who=="蟋蟀商人" && refreshCoinDialog!=null) ||
            flying.Count>0 || Time.unscaledTime-lastDeposit<.35f;
        if(wallet.gameObject.activeSelf!=show)wallet.gameObject.SetActive(show);
        if(!show)return;
        var target=UI.Area("pocket");
        wallet.position=UI.FromStage(new Vector2(target.center.x,128));
        float now=Time.unscaledTime;
        for(int i=flying.Count-1;i>=0;i--)
        {
            var (coin,began)=flying[i];
            float t=Mathf.Clamp01((now-began)/.65f);
            float arc=Mathf.Sin(t*Mathf.PI);
            var p=Vector2.Lerp(target.center,UI.ToStage(walletIcon.position),t);
            coin.position=UI.FromStage(p+Vector2.left*(115*arc));
            coin.localScale=new Vector3(.74f+.26f*Mathf.Cos(t*4*Mathf.PI),1,1)*(1+.35f*arc);
            if(t<1)continue;
            coin.gameObject.SetActive(false);
            storedCoins.Push(coin);
            flying.RemoveAt(i);
            lastDeposit=now;
        }
        walletText.text=Mathf.Max(0,coins-flying.Count)+"  寻宝币";
        wallet.localScale=Vector3.one*(1+.13f*Mathf.Sin(Mathf.PI*Mathf.Clamp01((now-lastDeposit)/.28f)));
    }

    const float GearNoticeSeconds=4f;
    CanvasGroup gearNotice;
    RectTransform mapBadge,detectorBadge;
    float gearReceivedAt;

    void ShowGearNotice()
    {
        gearReceivedAt=Time.unscaledTime;
        if(!gearNotice)BuildGearNotice();
        gearNotice.gameObject.SetActive(true);
        gearNotice.transform.SetAsLastSibling();
        UpdateGearNotice();
    }

    void BuildGearNotice()
    {
        Color ink=new Color32(21,65,68,255);
        var panel=Badge(UI.stage,"获得装备",new Color32(255,249,231,255),new Vector2(542,120),28);
        gearNotice=panel.gameObject.AddComponent<CanvasGroup>();
        gearNotice.blocksRaycasts=false;
        var shadow=panel.gameObject.AddComponent<UnityEngine.UI.Shadow>();
        shadow.effectColor=new Color(0,.12f,.13f,.26f);
        shadow.effectDistance=new Vector2(0,-6);
        var root=panel.rectTransform;
        RectTransform Part(string name,float x,float y,float width,float height,Color color,float radius)
        {
            var part=Badge(root,name,color,new Vector2(width,height),radius);
            part.rectTransform.anchoredPosition=new Vector2(x,y);
            return part.rectTransform;
        }
        void Label(string text,float x,float y,int size,Color color,bool center=false)
        {
            var label=Instantiate(UI["coins"].text,root);
            var rect=label.rectTransform;
            rect.anchorMin=rect.anchorMax=rect.pivot=Vector2.one*.5f;
            rect.sizeDelta=new Vector2(center?196:162,34);
            rect.anchoredPosition=new Vector2(x,y);
            label.name=label.text=text;
            label.raycastTarget=false;
            label.fontSize=size;
            label.color=color;
            label.alignment=center?TMPro.TextAlignmentOptions.Center:TMPro.TextAlignmentOptions.MidlineLeft;
        }
        Part("标题底色",0,58,202,42,green,21);
        Label("获得探险装备",0,58,22,Color.white,true);
        Part("分隔线",0,-6,2,60,new Color32(218,219,194,255),1);
        mapBadge=Part("寻宝图图标",-211,-6,76,76,new Color32(255,231,158,255),38);
        detectorBadge=Part("探测仪图标",56,-6,76,76,new Color32(197,241,224,255),38);
        mapBadge.GetComponent<ParkShape>().kind=ParkShape.Kind.TreasureMap;
        detectorBadge.GetComponent<ParkShape>().kind=ParkShape.Kind.Detector;
        Label("寻宝图",-76,9,24,ink);
        Label("看看你在哪里",-76,-22,17,green);
        Label("探测仪",190,9,24,ink);
        Label("越近响得越快",190,-22,17,green);
        fx.PlayOneShot(ding);
    }

    void UpdateGearNotice()
    {
        if(!gearNotice || !gearNotice.gameObject.activeSelf)return;
        float t=Time.unscaledTime-gearReceivedAt;
        float left=GearNoticeSeconds-t;
        if(left<=0 || Playing || mode==Mode.Win || mode==Mode.Reveal)
        {
            gearNotice.gameObject.SetActive(false);
            return;
        }
        float appear=Mathf.SmoothStep(0,1,t/.22f);
        float fade=Mathf.SmoothStep(0,1,left/.28f);
        gearNotice.alpha=appear*fade;
        gearNotice.transform.position=UI.FromStage(new Vector2(640,209-26*(1-appear)-18*(1-fade)));
        float Pop(float elapsed)
        {
            float u=Mathf.Clamp01(elapsed/.32f);
            return Mathf.SmoothStep(.5f,1,u)+.22f*Mathf.Sin(u*Mathf.PI);
        }
        mapBadge.localScale=Vector3.one*Pop(t-.06f);
        detectorBadge.localScale=Vector3.one*Pop(t-.22f);
    }
}

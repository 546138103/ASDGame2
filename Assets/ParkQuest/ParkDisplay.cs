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
    readonly Color[] cellColors=new Color[16];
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
            cellColors[i]=UI[cells[i]].shape.color;
        }
        timerNormal=UI["timer"].text.color;
        speakerWidth=UI["speaker"].rect.rect.width;
        // Keep the existing scene's manual anchor offset and widen only undersized tags.
        var merchantLabel=UI["tag2"].text;
        var panel=(RectTransform)merchantLabel.rectTransform.parent;
        float minWidth=merchantLabel.GetPreferredValues("探险家哥哥").x+20;
        if(panel.rect.width<minWidth)panel.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal,minWidth);
        UI.EnsureViewButton();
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
        UI.Bind("open",()=>Begin(Mode.Map));UI.Bind("interact",Interact);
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
        if(!this || !isActiveAndEnabled || !interfaceView || who==null)return;
        bool calibrating=mode==Mode.Walk && Calibrating;
        UI.Screen(mode switch{ Mode.Talk=>"talk", Mode.Walk=>calibrating?"":"walk", Mode.Hunt=>"hunt", Mode.Map=>"map",
            Mode.Fix=>"fix",Mode.Win=>"win",_=>"" },mode==Mode.Talk && !started);
        posePanel.gameObject.SetActive(true);
        posePanel.Render(mode==Mode.Walk && !MenuOpen,poseActive,poseConfirmed,poseMotion,poseFrame,poseSettings.confidence);
        bool note=!calibrating && Time.time<toastUntil && !string.IsNullOrEmpty(toast);
        UI.Show("tip",note && mode==Mode.Talk);UI.Show("hint",note && mode==Mode.Fix);
        UI.Show("notice",note && mode!=Mode.Talk && mode!=Mode.Fix);
        if(note)UI.Label(mode==Mode.Talk?"tip":mode==Mode.Fix?"hint":"notice",toast);
        if(introShowing)UI.Show("mic",false);
        UI.Label("mic",call!=null?(call.Connected?(listening?"关闭语音 V":ParkShopDialogue.Name(activeRole)+"  V"):"连接中 V"):armed?"关闭语音 V":"角色语音 V");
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
            Tag("tag2",merchant.LabelPosition(destination),Vector2.Distance(Pos,destination)<Mathf.Max(6,merchant.radius));
            UI.Label("tag2",name);
            bool showRoute=nearbyMerchant!=merchant;
            UI.Show("route",showRoute);
            if(showRoute)UI.Label("route",name+"   /   "+compass[ViewDirection(destination)]);
        }
        UI.Show("interact",lit || nearbyMerchant!=null);
        UI.Label("interact",lit?"E   搬开石头":armed?(activeRole==NearbyRole?"直接说话    E  互动":"E  找"+ParkShopDialogue.Name(NearbyRole)):"V  开启语音    E  互动");
        UI.Show("open",equipped);UI.Show("progress",!equipped && (met || offer));
        UI.Label("progress",$"装备进度     {Mathf.Min(coins,price)}  /  {price}  枚寻宝币");
    }
    void DisplayTask()
    {
        bool hunt=mode==Mode.Hunt,map=mode==Mode.Map;
        UI.Label("taskName",hunt?"草地捉蟋蟀":map?"我们在哪儿":"修理探测仪");
        UI.Label("guide",hunt?"握住蟋蟀，移到口袋后松开":map?"在你现在的位置握拳或点击":$"找大小和形状都相同的螺丝    {score} / {required}");
        UI.Show("timer",!map);
        if(map)
        {
            UI.Show("exit",!review);
            if(review)UI.Label("guide","已选择位置，"+Mathf.Max(1,Mathf.CeilToInt(answerTime-Time.unscaledTime))+" 秒后返回公园");
        }
        else UI.Show("exit",true);
        UI.Label("timer",Mathf.CeilToInt(Mathf.Max(0,timeLeft))+" 秒");
        UI["timer"].text.color=timeLeft<6?red:timerNormal;
        UI.Label("camera",useCamera?"切到鼠标":"开相机");UI.Label("exit",map?"返回":"结束本轮");
        UI.Show("taskHint",!review);
        UI.Label("taskHint",hands.status+"     /     H  切换输入     ·     掌心瞄准，握拳抓取，张手松开     ·     鼠标拖放");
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
            UI.Show("answer",review);
            if(review)
            {
                UI.Move("answer",correct?MapPoint(Pos):answer);
                UI["answerDot"].shape.color=correct?green:red;UI.Label("answer",correct?"你在这里":"位置不对");
            }
            UI.Label("clue",review?(correct?"答对啦！\n宝藏在你的\n"+compass[Direction]:"下次再看看\n路和树的位置。"):"上方是前方\n\n看看周围的景物\n\n找出你的位置");
        }
        else
        {
            for(int i=0;i<16;i++)
            {
                UI[cells[i]].shape.color=held==i?green:cellColors[i];
                UI.Show(parts[i],held!=i);UI[parts[i]].shape.SetSpecimen(tray[i]);
            }
            UI["socket"].shape.SetSpecimen(target);
            UI.Show("screwDrag",held>=0);
            if(held>=0){UI.Move("screwDrag",pointer);UI["screwDrag"].shape.SetSpecimen(tray[held]);}
        }
    }
}

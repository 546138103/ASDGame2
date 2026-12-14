using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;
using Object=UnityEngine.Object;

[CustomEditor(typeof(ParkCanvas))]
public sealed class ParkCanvasInspector:Editor
{
    public override void OnInspectorGUI()
    {
        var ui=(ParkCanvas)target;
        EditorGUILayout.HelpBox("编辑模式下切换预览。在层级中选中控件，按 T 拖动 Rect Transform。进入游戏自动切换到开场。",MessageType.Info);
        using(new EditorGUI.DisabledScope(Application.isPlaying))
        {
            void Preview(string label,string state,string focus,bool intro=false)
            {
                if(!GUILayout.Button(label))return;
                Undo.RegisterFullObjectHierarchyUndo(ui.gameObject,"预览寻宝界面");
                ui.Screen(state,intro);
                foreach(string id in new[]{"tears","bugDrag","screwDrag","hand","answer","tip","notice","hint","progress"})ui.Show(id,false);
                ui.Show("timer",state!="map");
                ui.Show("sample",state=="hunt");
                ui.Show("taskHint",true);
                ui.Label("taskName",state=="hunt"?"草地捉蟋蟀":state=="map"?"我们在哪儿":"修理探测器");
                ui.Label("guide",state=="hunt"?"握住蟋蟀，移到口袋后松开":state=="map"?"在你现在的位置握拳或点击":"找大小和形状都相同的螺丝    0 / 3");
                ui.Label("exit",state=="map"?"返回":"结束本轮");
                ui.Label("speaker",intro?"老师":"彩棚商人");
                ui.Label("body",intro?"老师把宝藏藏在公园里啦！和小乐、小美组成寻宝小队，先到凉亭看看装备吧。":"这一轮收到了 9 只蟋蟀，给你 9 枚金币。你们共有 10 枚。");
                ui.Label("yes",intro?"一起出发":"再来一次");ui.Label("no",intro?"怎么玩":"回公园");
                EditorSceneManager.MarkSceneDirty(ui.gameObject.scene);
                EditorGUIUtility.PingObject(ui[focus].rect.gameObject);
                var view=SceneView.lastActiveSceneView;
                if(view)
                {
                    view.in2DMode=true;
                    view.Frame(new Bounds(ui.stage.position,ui.stage.lossyScale.x*new Vector3(1280,720,1)),true);
                }
            }
            GUILayout.BeginHorizontal(); Preview("开场","talk","title",true);Preview("对话","talk","talk");Preview("探索","walk","hud");GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal(); Preview("蟋蟀","hunt","hunt");Preview("修理","fix","fix");Preview("地图","map","map");Preview("证书","win","win");GUILayout.EndHorizontal();
        }
        EditorGUILayout.Space();
        if(GUILayout.Button("定位到对话框"))Selection.activeGameObject=ui["talk"].rect.gameObject;
        if(GUILayout.Button("定位到界面布局"))Selection.activeGameObject=ui.stage.gameObject;
        DrawDefaultInspector();
    }
}

static class ParkUISetup
{
    static Color C(string s){ColorUtility.TryParseHtmlString("#"+s,out var value);return value;}
    static readonly Color ink=C("173F43"),jade=C("087F70"),sun=C("FFCD58"),paper=C("FFF8E5"),sky=C("BEEFEA"),white=Color.white;
    static TMP_FontAsset font;
    static ParkCanvas ui;
    static RectTransform stage;
    static RectTransform Node(Transform parent,string name,float x,float y,float w,float h,string id=null)
    {
        var t=new GameObject(name,typeof(RectTransform)).GetComponent<RectTransform>();
        t.SetParent(parent,false);t.anchorMin=t.anchorMax=new Vector2(0,1);
        t.sizeDelta=new Vector2(w,h);t.anchoredPosition=new Vector2(x+w/2,-y-h/2);
        if(id!=null)ui.bindings.Add(new ParkCanvas.Slot{key=id,rect=t});
        return t;
    }
    static void Stretch(RectTransform t,float margin=0)
    {
        t.anchorMin=Vector2.zero;t.anchorMax=Vector2.one;
        t.offsetMin=Vector2.one*margin;t.offsetMax=-Vector2.one*margin;
    }
    static void Centre(RectTransform t)
    {
        t.anchorMin=t.anchorMax=Vector2.one*.5f;t.anchoredPosition=Vector2.zero;
    }
    static void RightBottom(RectTransform t,float right,float bottom)
    {
        t.anchorMin=t.anchorMax=Vector2.right;
        t.anchoredPosition=new Vector2(-right-t.rect.width/2,bottom+t.rect.height/2);
    }
    static ParkCanvas.Slot Slot(string id)=>ui.bindings.First(x=>x.key==id);
    static ParkShape Paint(RectTransform t,Color c,float radius,bool shadow=false,string id=null)
    {
        var s=t.gameObject.AddComponent<ParkShape>();s.color=c;s.radius=radius;s.raycastTarget=false;
        if(shadow)
        {
            var effect=t.gameObject.AddComponent<Shadow>();
            effect.effectDistance=new Vector2(0,-5);effect.effectColor=new Color(0,.11f,.13f,.24f);
        }
        if(id!=null)Slot(id).shape=s;
        return s;
    }
    static RectTransform Panel(Transform parent,string id,string name,float x,float y,float w,float h,Color c,float r=22,bool shadow=true)
    {
        var t=Node(parent,name,x,y,w,h,id);Paint(t,c,r,shadow,id);return t;
    }
    static TextMeshProUGUI Label(Transform parent,string id,string name,float x,float y,float w,float h,string value,float size,Color c,bool bold=true,bool left=false)
    {
        var t=Node(parent,name,x,y,w,h);
        var txt=t.gameObject.AddComponent<TextMeshProUGUI>();
        txt.font=font;txt.fontSize=size;txt.fontStyle=bold?FontStyles.Bold:FontStyles.Normal;
        txt.color=c;txt.raycastTarget=false;txt.richText=false;
        txt.alignment=left?TextAlignmentOptions.MidlineLeft:TextAlignmentOptions.Midline;
        txt.text=value;
        if(id!=null)
        {
            var slot=ui.bindings.Find(b=>b.key==id);
            if(slot==null){slot=new ParkCanvas.Slot{key=id,rect=t};ui.bindings.Add(slot);}
            slot.text=txt;
        }
        return txt;
    }
    static void Caption(Transform parent,string id,string value,float size,Color color)
    {
        var txt=Label(parent,id,"文字",0,0,10,10,value,size,color);
        Stretch(txt.rectTransform,2);
    }
    static RectTransform Button(Transform parent,string id,string name,float x,float y,float w,float h,string value,bool primary=true)
    {
        var t=Panel(parent,id,name,x,y,w,h,white,16);
        var shape=Slot(id).shape;shape.raycastTarget=true;
        var b=t.gameObject.AddComponent<UnityEngine.UI.Button>();
        b.targetGraphic=shape;b.navigation=new Navigation{mode=Navigation.Mode.None};
        var cb=b.colors;cb.normalColor=cb.selectedColor=primary?sun:white;cb.highlightedColor=sky;cb.pressedColor=C("83D8CB");cb.fadeDuration=.08f;b.colors=cb;
        Slot(id).button=b;Caption(t,id,value,22,ink);
        return t;
    }
    static RectTransform Photo(RectTransform p,string id,string name,float x,float y,float w,float h,string resource)
    {
        var t=Node(p,name,x,y,w,h,id);
        var img=t.gameObject.AddComponent<RawImage>();img.raycastTarget=false;img.texture=Resources.Load<Texture2D>("Park/"+resource);
        return t;
    }

    static void Dialog()
    {
        var title=Panel(stage,"title","01 开场标题",32,30,412,100,ink);
        Label(title,null,"副标题",12,8,388,32,"幼 儿 园   /   小 队 挑 战",17,sun);
        Label(title,null,"主标题",12,37,388,53,"公园寻宝大冒险",35,paper);
        var talk=Panel(stage,"talk","02 对话框",132,472,1016,220,paper,28);
        talk.anchorMin=talk.anchorMax=new Vector2(.5f,0);talk.anchoredPosition=new Vector2(0,138);
        var speaker=Panel(talk,"speaker","说话人",31,-33,165,58,jade,21,false);
        speaker.pivot=new Vector2(0,.5f);speaker.anchoredPosition=new Vector2(31,4);
        Caption(speaker,"speaker","彩棚商人",22,white);
        var body=Label(talk,"body","对话正文",42,32,934,94,"这一轮收到了 9 只蟋蟀，给你 9 枚金币。你们共有 10 枚。",25,ink,false,true);
        body.rectTransform.anchorMin=Vector2.zero;body.rectTransform.anchorMax=Vector2.one;
        body.rectTransform.offsetMin=new Vector2(42,94);body.rectTransform.offsetMax=new Vector2(-40,-32);
        RightBottom(Button(talk,"yes","选项 1 · 确认",716,138,262,58,"再来一次"),38,24);
        RightBottom(Button(talk,"no","选项 2 · 返回",432,138,262,58,"回公园",false),322,24);
        var key=Label(talk,null,"键盘操作提示",44,142,346,48,"Enter  继续     /     1、2  选择",17,jade,false,true);
        key.rectTransform.anchorMin=key.rectTransform.anchorMax=Vector2.zero;key.rectTransform.anchoredPosition=new Vector2(217,54);
        var tear=Node(stage,"小美泪滴",0,0,44,44,"tears");
        for(int i=0;i<2;i++)Panel(tear,"tear"+i,"泪滴 "+i,34*i,10,10,10,sky,5,false);
    }
    static void Hud()
    {
        var hud=Node(stage,"03 公园探索",0,0,1280,720,"hud");
        var mission=Panel(hud,null,"当前任务",23,21,464,79,ink);
        Label(mission,"clock","小队时间",22,3,424,27,"寻宝小队    /    00:00",17,sun,true,true);
        Label(mission,"mission","目标",22,29,425,43,"到凉亭问问装备的价格",24,white,true,true);
        var cash=Panel(hud,null,"金币",914,22,161,46,paper);
        Panel(cash,null,"图标",15.5f,10.5f,25,25,sun,13,false);
        Label(cash,"coins","数量",46,0,112,46,"10  金币",21,ink);
        var detector=Panel(hud,"detector","探测器",971,83,283,62,ink);
        Panel(detector,"lamp","信号灯",18.5f,15.5f,31,31,sun,16,false);
        Label(detector,"signal","探测状态",59,1,211,60,"探测器  /  有信号",19,white);
        var route=Panel(hud,"route","方向指引",25,115,262,49,paper);Caption(route,"route","彩棚商人   /   左前方",20,ink);
        for(int i=0;i<3;i++)
        {
            string id="tag"+i;string value=i==0?"小乐":i==1?"小美":"装备店";
            var anchor=Node(hud,value+" · 跟随点",i==0?752:i==1?465:640,i==2?205:295,0,0,id);
            var tag=Panel(anchor,null,"标签偏移",i==2?-45:-35,-19,i==2?90:70,38,i==2?sun:ink,13,false);
            Caption(tag,id,value,19,i==2?ink:white);
        }
        Button(hud,"interact","互动",456,547,368,55,"E   和装备店主说话");
        var bar=Panel(hud,null,"底部操作栏",24,633,1232,68,ink);
        Label(bar,null,"移动说明",13,0,348,68,"WASD  /  方向键移动     F1  帮助",19,white);
        Button(bar,"le","找小乐",383,10,195,46,"1    找小乐",false);
        Button(bar,"mei","找小美",593,10,195,46,"2    找小美",false);
        Button(bar,"open","打开藏宝图",947,10,270,46,"M    打开藏宝图");
        Label(bar,"progress","装备进度",813,2,397,64,"装备进度     0  /  5  枚金币",21,sun);
    }
    static void Tasks()
    {
        var hunt=Node(stage,"04 草地捉蟋蟀",0,0,1280,720,"hunt");
        var grass=Panel(hunt,"grass","草丛",0,0,1280,720,C("64A658"),0,false);
        Slot("grass").shape.kind=ParkShape.Kind.Grass;
        Node(hunt,"随机出现区域",85,177,1110,435,"spawn");
        var pocket=Panel(hunt,"pocket","口袋 · 投放区",1004,475,222,174,C("CA7636"));
        var inside=Panel(pocket,null,"袋口",9,9,204,113,C("663824"),22,false);
        var flap=Panel(pocket,null,"袋面",0,62,222,107,sun,22,false);
        inside.anchorMin=new Vector2(0,.3f);inside.anchorMax=Vector2.one;
        inside.offsetMin=new Vector2(9,0);inside.offsetMax=new Vector2(-9,-9);
        flap.anchorMin=Vector2.zero;flap.anchorMax=new Vector2(1,.615f);flap.offsetMin=new Vector2(0,5);flap.offsetMax=Vector2.zero;
        Caption(flap,"count","口袋   0",31,ink);
        var sample=Panel(hunt,"sample","蟋蟀模板 · 大小",490,304,109,109,C("CCEB8E"),60,false);
        Stretch(Photo(sample,"hopper","蟋蟀",0,0,122,122,"Hopper"),-6.5f);
        Photo(hunt,"bugDrag","手中蟋蟀",0,0,116,116,"Hopper");

        var fix=Node(stage,"05 修理探测器",0,0,1280,720,"fix");
        var tray=Node(fix,"工具盘 · 4×4",391,112,496,400,"tray");
        for(int i=0;i<16;i++)
        {
            var cell=Panel(tray,"cell"+i,"工具格 "+(i+1).ToString("00"),i%4*126,i/4*102,118,94,paper,13);
            var lo=new Vector2(i%4*126f/496,1-(i/4*102+94)/400f);
            var hi=new Vector2((i%4*126+118)/496f,1-i/4*102f/400);
            cell.anchorMin=lo;cell.anchorMax=hi;cell.offsetMin=cell.offsetMax=Vector2.zero;
            var screw=Panel(cell,"part"+i,"螺丝",19,7,80,80,C("85B7C4"),0,false);
            Centre(screw);
            var s=Slot("part"+i).shape;s.kind=ParkShape.Kind.Screw;s.accent=C("D5F2EF");s.specimen=i==6?4:(i%8+5)%9;
        }
        var hole=Panel(fix,"hole","螺孔 · 投放区",516,547,248,108,jade,26,false);
        Centre(Panel(hole,"socket","目标螺孔",0,0,80,80,ink,0,false));
        Slot("socket").shape.kind=ParkShape.Kind.Socket;Slot("socket").shape.specimen=4;
        Label(hole,null,"说明",255,25,147,52,"放在这里",20,sun);
        Panel(fix,"screwDrag","手中螺丝",0,0,80,80,C("85B7C4"),0,false);
        Slot("screwDrag").shape.kind=ParkShape.Kind.Screw;Slot("screwDrag").shape.accent=C("D5F2EF");

        var map=Node(stage,"06 地图定位",0,0,1280,720,"map");
        var frame=Panel(map,"mapFrame","地图边框",303,97,674,576,paper,8);
        Stretch(Photo(frame,"atlas","地图 · 定位区",7,7,660,562,"Atlas"),7);
        for(int i=0;i<2;i++)
        {
            var id=i==0?"end":"answer";
            var pin=Panel(map,id,i==0?"终点":"定位反馈",i==0?909:406,i==0?597:310,30,30,white,15,false);
            Stretch(Panel(pin,id+"Dot","标记",5,5,20,20,i==0?sun:jade,11,false),4.5f);
            Caption(Panel(pin,null,"说明",-35,-38,100,34,ink,16,false),id,i==0?"终点":"你在这里",18,white);
        }
        Label(map,"clue","小乐的提示",35,175,238,285,"上方是前方\n\n黄色是终点\n\n找找身边的景物",24,paper);

        var tools=Node(stage,"07 小游戏通用栏",0,0,1280,720,"tools");
        var bar=Panel(tools,null,"顶部操作栏",20,15,1240,73,paper);
        Label(bar,"taskName","任务名称",20,0,198,73,"草地捉蟋蟀",28,ink);
        Label(bar,"guide","任务说明",225,0,552,73,"握住蟋蟀，移到口袋后松开",21,jade);
        Label(bar,"timer","剩余时间",784,0,133,73,"30 秒",24,ink);
        Button(bar,"camera","切换输入",929,11,151,50,"切到鼠标",false);
        Button(bar,"exit","结束本轮",1091,11,134,50,"结束本轮",false);
        Label(tools,"taskHint","手势提示",33,662,1214,52,"鼠标     /     H  切换输入     ·     掌心瞄准，握拳抓取，张手松开     ·     鼠标拖放",18,white);
        Panel(tools,"hand","手部关键点",0,0,430,242,sky,0,false);
        Slot("hand").shape.kind=ParkShape.Kind.Hand;
    }
    static void Extras()
    {
        var win=Panel(stage,"win","08 探险家资格证",225,423,830,271,paper,34);
        Caption(Panel(win,null,"成功标记",217,-25,396,52,jade,16,false),null,"公园寻宝大冒险   /   挑战成功",21,white);
        Label(win,null,"证书标题",16,38,798,75,"探险家资格证",44,ink);
        Label(win,"result","用时",20,116,790,46,"你和小乐、小美一起找到了宝藏！     用时  00:00",23,jade,true);
        Button(win,"restart","重新开始",286,185,258,57,"再探险一次");
        Button(stage,"mic","09 豆包语音",1090,22,164,46,"豆包语音 V",false);
        for(int i=0;i<3;i++)
        {
            string id=i==0?"notice":i==1?"tip":"hint";
            Caption(Panel(stage,id,"10 提示 · "+(i==0?"探索":i==1?"对话":"修理"),384,i==0?115:i==1?365:466,512,54,ink),id,"再看一看形状和大小。",21,white);
        }
    }

    static TMP_FontAsset ChineseFont()
    {
        const string path="Assets/ParkQuest/ParkChinese.asset";
        var f=AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
        if(f)return f;
        f=TMP_FontAsset.CreateFontAsset("Microsoft YaHei UI","Regular",46);
        if(!f)f=TMP_FontAsset.CreateFontAsset("Microsoft YaHei","Regular",46);
        if(!f)throw new InvalidOperationException("需要微软雅黑字体");
        f.name="ParkChinese";
        f.boldStyle=.46f;f.boldSpacing=2;
        f.material.SetFloat("_WeightBold",f.boldStyle);
        AssetDatabase.CreateAsset(f,path);
        AssetDatabase.AddObjectToAsset(f.material,f);
        AssetDatabase.AddObjectToAsset(f.atlasTexture,f);
        EditorUtility.SetDirty(f);
        AssetDatabase.SaveAssets();
        return f;
    }
    [MenuItem("Park Quest/创建寻宝界面（仅在缺失时）")]
    static void Create()
    {
        var scene=SceneManager.GetActiveScene();
        if(scene.path!=ParkAtlas.ScenePath || EditorApplication.isPlayingOrWillChangePlaymode || Object.FindFirstObjectByType<ParkCanvas>(FindObjectsInactive.Include))return;
        var q=Object.FindFirstObjectByType<ParkQuest>();
        if(!q)return;
        font=ChineseFont();
        var root=new GameObject("Canvas · 公园寻宝",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster),typeof(ParkCanvas));
        Undo.RegisterCreatedObjectUndo(root,"创建寻宝界面");
        ui=root.GetComponent<ParkCanvas>();
        root.GetComponent<Canvas>().renderMode=RenderMode.ScreenSpaceOverlay;
        var scaler=root.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution=new Vector2(1280,720);scaler.screenMatchMode=CanvasScaler.ScreenMatchMode.Expand;
        Stretch(Panel(root.transform,"dark","背景 · 地图和修理",0,0,1280,720,ink,0,false));
        Stretch(Panel(root.transform,"field","背景 · 草地",0,0,1280,720,C("427F49"),0,false));
        stage=ui.stage=Node(root.transform,"界面布局 1280×720",0,0,1280,720);Centre(stage);
        Dialog();Hud();Tasks();Extras();
        if(!Object.FindFirstObjectByType<EventSystem>())
        {
            var es=new GameObject("EventSystem",typeof(EventSystem),typeof(StandaloneInputModule));
            es.GetComponent<EventSystem>().sendNavigationEvents=false;
            Undo.RegisterCreatedObjectUndo(es,"创建事件系统");
        }
        ui.Screen("talk");
        foreach(string id in new[]{"tears","bugDrag","screwDrag","hand","answer","tip","notice","hint","progress"})ui.Show(id,false);
        q.interfaceView=ui;
        EditorUtility.SetDirty(q);EditorUtility.SetDirty(ui);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Selection.activeGameObject=root;
        Debug.Log("[Park UI] Canvas saved, controls "+ui.bindings.Count);
    }
}

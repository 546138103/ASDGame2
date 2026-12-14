using UnityEngine;
using UnityEngine.SceneManagement;
using System;

public sealed partial class ParkQuest
{
    static Color Hex(string s){ColorUtility.TryParseHtmlString("#"+s,out var c);return c;}
    static readonly Color ink=Hex("173F43"),jade=Hex("087F70"),sun=Hex("FFCD58"),paper=Hex("FFF8E5"),
        sky=Hex("BEEFEA"),berry=Hex("D74C47"),white=Color.white,shade=new(0,.11f,.13f,.24f);
    static readonly int[] edges={0,1,1,2,2,3,3,4,0,5,5,6,6,7,7,8,5,9,9,10,10,11,11,12,9,13,13,14,14,15,15,16,13,17,17,18,18,19,19,20,0,17};
    Font font;
    Texture2D atlas,hopper;
    GUIStyle style;
    readonly Texture2D[] forms=new Texture2D[3];
    float Scale=>Mathf.Min(Screen.width/1280f,Screen.height/720f);
    Vector2 Offset=>new((Screen.width-1280*Scale)/2,(Screen.height-720*Scale)/2);
    Vector2 Mouse=>(new Vector2(Input.mousePosition.x,Screen.height-Input.mousePosition.y)-Offset)/Scale;
    void PrepareArt()
    {
        font=Font.CreateDynamicFontFromOSFont(new[]{"Microsoft YaHei UI","Microsoft YaHei","SimHei"},32);
        atlas=Resources.Load<Texture2D>("Park/Atlas");
        hopper=Resources.Load<Texture2D>("Park/Hopper");
        for(int j=0;j<3;j++)
        {
            var t=forms[j]=new Texture2D(128,128,TextureFormat.RGBA32,false);
            for(int y=0;y<128;y++)for(int x=0;x<128;x++)
            {
                float u=Mathf.Abs(x-63.5f)/64,v=(y-63.5f)/64;
                bool inside=j==0?u*u+v*v<=.97f:j==1?Mathf.Max(u,Mathf.Abs(v))<.9f:Mathf.Abs(v)<.94f && 1.91f*u+v<.96f;
                t.SetPixel(x,y,inside?white:Color.clear);
            }
            t.Apply();
        }
    }
    void ReleaseArt()
    {
        foreach(var f in forms)if(f)Destroy(f);
        if(font)Destroy(font);
    }
    static Rect R(float x,float y,float w,float h)=>new(x,y,w,h);
    static Rect Center(Vector2 p,float w,float h)=>R(p.x-w/2,p.y-h/2,w,h);
    static void Box(Rect r,Color c,float radius=16)=>GUI.DrawTexture(r,Texture2D.whiteTexture,ScaleMode.StretchToFill,true,0,c,0,radius);
    static void Dot(Vector2 p,float d,Color c)=>Box(Center(p,d,d),c,d/2);
    static void Card(Rect r,Color color,float rad=22)
    {
        Box(R(r.x,r.y+5,r.width,r.height),shade,rad);Box(r,color,rad);
    }
    void Text(Rect r,string s,float size,Color color,bool bold=false,TextAnchor align=TextAnchor.MiddleCenter)
    {
        style??=new GUIStyle{font=font,wordWrap=true,richText=false};
        style.normal.textColor=color;
        style.fontSize=Mathf.RoundToInt(size);
        style.fontStyle=bold?FontStyle.Bold:FontStyle.Normal;
        style.alignment=align;
        GUI.Label(r,s,style);
    }
    bool Button(Rect r,string title,bool bright=true)
    {
        bool hover=r.Contains(Mouse);
        Card(r,hover?sky:bright?sun:white,16);
        Text(r,title,22,ink,true);
        return GUI.Button(r,GUIContent.none,GUIStyle.none);
    }
    static void Stroke(Vector2 a,Vector2 b,float width,Color c)
    {
        var m=GUI.matrix;
        GUIUtility.RotateAroundPivot(Mathf.Atan2(b.y-a.y,b.x-a.x)*Mathf.Rad2Deg,a);
        Box(R(a.x,a.y-width/2,Vector2.Distance(a,b),width),c,0);
        GUI.matrix=m;
    }
    void OnGUI()
    {
        if(!font || Scale<=0)return;
        var m=GUI.matrix;
        GUI.matrix=Matrix4x4.TRS(Offset,Quaternion.identity,new Vector3(Scale,Scale,1));
        if(Playing) DrawTask();
        else if(mode==Mode.Win) Certificate();
        else if(mode!=Mode.Reveal)
        {
            if(mode==Mode.Walk)Hud();
            else Dialog();
            if(mode==Mode.Walk || mode==Mode.Talk)
            {
                if(Button(R(1090,22,164,46),listening?(cloud.Connected?"关闭语音 V":"连接中 V"):"豆包语音 V",false))ToggleMic();
            }
        }
        if(Time.time<toastUntil && !string.IsNullOrEmpty(toast))
        {
            float y=mode==Mode.Talk?365:mode==Mode.Fix?466:115;
            Card(R(384,y,512,54),ink);
            Text(R(384,y,512,54),toast,21,white,true);
        }
        GUI.matrix=m;
    }
    void Dialog()
    {
        if(!started)
        {
            Card(R(32,30,412,100),ink);
            Text(R(44,38,388,32),"幼 儿 园   /   小 队 挑 战",17,sun,true);
            Text(R(44,67,388,53),"公园寻宝大冒险",35,paper,true);
        }
        if(who.StartsWith("小美  /"))
        {
            var pos=ScreenAt(mei.position+Vector3.up*party[2].height);
            for(int i=0;i<2;i++)Dot(pos+new Vector2(i==0?-17:17,12+Mathf.Repeat(Time.time*72+i*13,28)),10,sky);
        }
        Card(R(132,472,1016,220),paper,28);
        float w=Mathf.Max(165,who.Length*23+44);
        Box(R(163,439,w,58),jade,21);
        Text(R(163,439,w,58),who,22,white,true);
        Text(R(174,504,934,94),speech,25,ink,false,TextAnchor.MiddleLeft);
        int count=choices[1]==null?1:2;
        for(int i=count-1;i>=0;i--)
        {
            if(Button(R(848-i*284,610,262,58),responses[i],i==0) && Time.unscaledTime>=untilChoice)
            {choices[i]?.Invoke();break;}
        }
        Text(R(176,614,346,48),"Enter  继续     /     1、2  选择",17,jade,false,TextAnchor.MiddleLeft);
    }
    Vector2 ScreenAt(Vector3 world)
    {
        Vector3 v=view.WorldToScreenPoint(world);
        return (new Vector2(v.x,Screen.height-v.y)-Offset)/Scale;
    }
    void Tag(Vector3 anchor,string s,bool focus=false)
    {
        var p=ScreenAt(anchor);
        if(p.x<50 || p.x>1230 || p.y<103 || p.y>584)return;
        var r=Center(p,s.Length*20+30,38);
        Box(r,focus?sun:ink,13);Text(r,s,19,focus?ink:white,true);
    }
    void Hud()
    {
        Card(R(23,21,464,79),ink);
        Text(R(45,24,424,27),$"寻宝小队    /    {Clock}",17,sun,true,TextAnchor.MiddleLeft);
        Text(R(45,50,425,43),Mission,24,white,true,TextAnchor.MiddleLeft);
        Card(R(914,22,161,46),paper);
        Dot(new Vector2(942,45),25,sun);
        Text(R(960,22,112,46),coins+"  金币",21,ink,true);
        if(equipped)
        {
            Card(R(971,83,283,62),ink);
            bool blink=Distance<signalRadius && beep-Time.time<.12f;
            Dot(new Vector2(1005,114),31,broken?berry:lit || blink?sun:jade);
            Text(R(1030,84,211,60),broken?"探测器  /  故障":lit?"探测器  /  找到了":Distance<signalRadius?"探测器  /  有信号":"探测器  /  搜索中",19,white,true);
        }
        Tag(le.position+Vector3.up*(party[1].height+.22f),"小乐");
        Tag(mei.position+Vector3.up*(party[2].height+.22f),"小美");
        if(Vector2.Distance(Pos,Goal)<6)Tag(World(Goal,1.25f),GoalName,true);
        if(!Near(Goal))
        {
            var diff=Goal-Pos;
            string way=compass[(Mathf.RoundToInt(Mathf.Atan2(diff.x,diff.y)*Mathf.Rad2Deg/45)+8)%8];
            Card(R(25,115,262,49),paper);
            Text(R(25,115,262,49),GoalName+"   /   "+way,20,ink,true);
        }
        if(lit || Near(shop) || Near(trader))
            if(Button(R(456,547,368,55),lit?"E   搬开石头":Near(shop)?"E   和装备店主说话":"E   和彩棚商人说话"))Interact();
        Card(R(24,633,1232,68),ink);
        Text(R(37,633,348,68),"WASD  /  方向键移动     F1  帮助",19,white);
        if(Button(R(407,643,195,46),"1    找小乐",false))Friend(true);
        if(Button(R(617,643,195,46),"2    找小美",false))Friend(false);
        if(equipped){if(Button(R(971,643,270,46),"M    打开藏宝图"))Begin(Mode.Map);}
        else Text(R(837,635,397,64),$"装备进度     {Mathf.Min(coins,price)}  /  {price}  枚金币",21,sun,true);
    }

    void DrawTask()
    {
        bool hunt=mode==Mode.Hunt,map=mode==Mode.Map;
        Box(R(-5000,-5000,10000,10000),hunt?Hex("427F49"):ink,0);
        if(hunt)
        {
            for(int i=0;i<135;i++)
            {
                Vector2 grass=new((i*419)%1280,110+(i*107)%620);
                Stroke(grass,grass+new Vector2(-5,-11),4,Hex("64A658"));
                Stroke(grass,grass+new Vector2(5,-14),4,Hex("64A658"));
            }
            Card(pocket,Hex("CA7636"));
            Box(R(1013,484,204,113),Hex("663824"),22);
            Box(R(1004,537,222,107),sun,22);
            Text(R(1004,553,222,77),"口袋   "+score,31,ink,true);
            foreach(var b in bugs)
            {
                var p=b.at+Vector2.up*(6*Mathf.Sin((Time.time-b.born)*10));
                Dot(p,109,Hex("CCEB8E"));
                GUI.DrawTexture(Center(p,122,122),hopper);
            }
            if(held>=0)GUI.DrawTexture(Center(pointer,116,116),hopper);
        }
        else if(map) MapView();
        else ToolsView();
        Card(R(20,15,1240,73),paper);
        Text(R(40,15,198,73),hunt?"草地捉蟋蟀":map?"我们在哪儿":"修理探测器",28,ink,true);
        Text(R(245,15,552,73),hunt?"握住蟋蟀，移到口袋后松开":map?"在你现在的位置握拳或点击":$"找大小和形状都相同的螺丝    {score} / {required}",21,jade,true);
        if(!map)Text(R(804,15,133,73),Mathf.CeilToInt(Mathf.Max(0,timeLeft))+" 秒",24,timeLeft<6?berry:ink,true);
        if(Button(R(949,26,151,50),useCamera?"切到鼠标":"开相机",false))SwitchHands();
        if(Button(R(1111,26,134,50),map?"返回":"结束本轮",false)){LeaveTask();return;}
        if(!review)
        {
            Text(R(33,662,1214,52),$"{hands.status}     /     H  切换输入     ·     掌心瞄准，握拳抓取，张手松开     ·     鼠标拖放",18,white,true);
            if(hands.visible && !Input.GetMouseButton(0))
            {
                Vector2 Joint(int i)=>pointer+Vector2.Scale(hands.joints[i]-hands.cursor,new Vector2(430,242));
                for(int i=0;i<edges.Length;i+=2)Stroke(Joint(edges[i]),Joint(edges[i+1]),3,sky);
                for(int i=0;i<21;i++)Dot(Joint(i),7,sun);
                Dot(pointer,26,ink);Dot(pointer,18,hands.closed?sun:white);
            }
        }
    }
    void MapView()
    {
        Card(R(303,97,674,576),paper,8);
        GUI.DrawTexture(atlasRect,atlas);
        void Pin(Vector2 p,Color c,string label)
        {
            Dot(p,30,white);Dot(p,21,c);
            var r=Center(p+new Vector2(0,-36),100,34);
            Box(r,ink);Text(r,label,18,white,true);
        }
        Pin(MapPoint(treasure),sun,"终点");
        if(review)
        {
            if(!correct)Pin(answer,berry,"再试试");
            else Pin(MapPoint(Pos),jade,"你在这里");
        }
        Text(R(35,175,238,285),review?(correct?"答对啦！\n宝藏在你的\n"+compass[Direction]:"再看看路和树，\n我们在哪儿？"):"上方是前方\n\n黄色是终点\n\n找找身边的景物",24,paper,true);
    }
    void Form(Vector2 p,int k,bool socket)
    {
        float w=40+k%3*17;
        void Layer(float d,Color c)=>GUI.DrawTexture(Center(p,d,d),forms[k/3],ScaleMode.StretchToFill,true,0,c,0,0);
        Layer(w+5,socket?sun:ink);
        Layer(w,socket?ink:Hex("85B7C4"));
        if(!socket)
        {
            Layer(w-8,Hex("D5F2EF"));
            Box(Center(p,w*.42f,5),ink,1);Box(Center(p,5,w*.42f),ink,1);
        }
    }
    void ToolsView()
    {
        for(int i=0;i<16;i++)
        {
            var r=Cell(i);Card(r,held==i?jade:paper,13);
            if(held!=i)Form(r.center,tray[i],false);
        }
        Box(Center(hole,248,108),jade,26);
        Form(hole,target,true);
        Text(R(771,572,147,52),"放在这里",20,sun,true);
        if(held>=0) Form(pointer,tray[held],false);
    }
    void Certificate()
    {
        Card(R(225,423,830,271),paper,34);
        Box(R(442,398,396,52),jade);
        Text(R(442,398,396,52),"公园寻宝大冒险   /   挑战成功",21,white,true);
        Text(R(241,461,798,75),"探险家资格证",44,ink,true);
        Text(R(245,539,790,46),$"你和小乐、小美一起找到了宝藏！     用时  {Clock}",23,jade,true);
        if(Button(R(511,608,258,57),"再探险一次"))SceneManager.LoadScene(SceneManager.GetActiveScene().path);
    }
}

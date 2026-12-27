using UnityEngine;
using UnityEngine.UI;

// Independent of screen resolution. The geometry follows the RectTransform.
[RequireComponent(typeof(CanvasRenderer))]
public sealed class ParkShape : MaskableGraphic
{
    public enum Kind { Panel, Grass, Screw, Socket, Hand, Pose, TreasureMap, Detector, ToolTray, ToolCell, SocketBase }
    public Kind kind;
    [Min(0)] public float radius=16;
    [Range(0,8)] public int specimen;
    public Color edge=new Color32(23,63,67,255);
    public Color accent=new Color32(255,205,88,255);
    readonly Vector2[] joints=new Vector2[21];
    static readonly int[] links={0,1,1,2,2,3,3,4,0,5,5,6,6,7,7,8,5,9,9,10,10,11,11,12,9,13,13,14,14,15,15,16,13,17,17,18,18,19,19,20,0,17};
    bool closed,highlight,empty;
    public void SetToolState(bool lit,bool vacant=false)
    {
        if(highlight==lit && empty==vacant)return;
        highlight=lit;
        empty=vacant;
        SetVerticesDirty();
    }
    static readonly int[] bodyLinks={
        11,12, 11,13, 13,15, 12,14, 14,16, 15,17, 15,19, 17,19, 16,18, 16,20, 18,20,
        11,23, 12,24, 23,24, 23,25, 24,26, 25,27, 26,28, 27,29, 29,31, 27,31, 28,30, 30,32, 28,32
    };
    ParkPoseFrame pose;
    int poseRevision=-1;
    float poseThreshold;
    public void TrackPose(ParkPoseFrame frame,float threshold)
    {
        if(pose==frame && poseRevision==frame.revision && poseThreshold==threshold)return;
        pose=frame;
        poseRevision=frame.revision;
        poseThreshold=threshold;
        SetVerticesDirty();
    }
    public void SetSpecimen(int k)
    {
        if(specimen==k)return;
        specimen=k;SetVerticesDirty();
    }
    public void Track(ParkHands hands)
    {
        closed=hands.closed;
        for(int i=0;i<21;i++)joints[i]=hands.joints[i]-hands.cursor;
        SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        Rect r=rectTransform.rect;
        Vector2 p=r.center;
        void Vertex(Vector2 v,Color c)=>vh.AddVert(v,c,Vector2.zero);
        void Line(Vector2 a,Vector2 b,float w,Color c)
        {
            var v=Vector2.Perpendicular(b-a).normalized*w*.5f;
            int n=vh.currentVertCount;
            Vertex(a+v,c);Vertex(b+v,c);Vertex(b-v,c);Vertex(a-v,c);
            vh.AddTriangle(n,n+1,n+2);vh.AddTriangle(n,n+2,n+3);
        }
        void Panel(Vector2 center,Vector2 size,float corner,Color c)
        {
            float rad=Mathf.Min(corner,Mathf.Min(size.x,size.y)*.5f);
            int n=vh.currentVertCount;
            Vertex(center,c);
            int steps=rad>0?9:1;
            for(int i=0;i<4;i++)
            {
                Vector2 offset=new Vector2(i==0||i==3?1:-1,i<2?1:-1);
                offset=Vector2.Scale(offset,size*.5f-Vector2.one*rad);
                for(int j=0;j<=steps;j++)
                {
                    float a=(i+j/(float)steps)*Mathf.PI*.5f;
                    Vertex(center+offset+new Vector2(Mathf.Cos(a),Mathf.Sin(a))*rad,c);
                }
            }
            int count=vh.currentVertCount-n-1;
            for(int i=0;i<count;i++)vh.AddTriangle(n,n+1+(i+1)%count,n+1+i);
        }
        void Dot(Vector2 at,float size,Color c)=>Panel(at,Vector2.one*size,size*.5f,c);
        if(kind==Kind.Panel){Panel(p,r.size,radius,color);return;}
        if(kind==Kind.TreasureMap || kind==Kind.Detector)
        {
            Color ink=new Color32(21,65,68,255),gold=new Color32(255,197,66,255);
            Color jade=new Color32(9,133,114,255),mint=new Color32(124,237,197,255);
            Dot(p,76,color);
            Vector2 At(float x,float y)=>p+new Vector2(x,y);
            if(kind==Kind.TreasureMap)
            {
                // 三折地图和一条小路。
                for(int i=0;i<3;i++)
                {
                    float x=-25+i*16;
                    float y=i==1?4:-2,dy=i==1?-6:6;
                    int n=vh.currentVertCount;
                    Color paper=i==1?gold:new Color32(255,233,157,255);
                    Vertex(At(x,y+17),paper);Vertex(At(x+16,y+dy+17),paper);
                    Vertex(At(x+16,y+dy-17),paper);Vertex(At(x,y-17),paper);
                    vh.AddTriangle(n,n+1,n+2);vh.AddTriangle(n,n+2,n+3);
                    Line(At(x,y+17),At(x+16,y+dy+17),2,ink);
                    Line(At(x,y-17),At(x+16,y+dy-17),2,ink);
                }
                Line(At(-25,-19),At(-25,15),2,ink);Line(At(23,-13),At(23,21),2,ink);
                for(int i=0;i<7;i++)Dot(At(-18+4*i,-6+5*Mathf.Sin(i*1.1f)),3,ink);
                Dot(At(12,9),14,new Color32(226,78,56,255));Dot(At(12,9),5,Color.white);
            }
            else
            {
                Line(At(0,11),At(0,24),4,ink);Dot(At(0,25),8,gold);
                Panel(At(0,-3),new Vector2(34,45),9,ink);
                Panel(At(0,-3),new Vector2(29,40),7,jade);
                Dot(At(0,4),22,ink);Dot(At(0,4),15,jade);Dot(At(0,4),6,mint);
                Line(At(0,4),At(7,11),2,mint);
                Panel(At(0,-14),new Vector2(12,4),2,gold);
                for(int sign=-1;sign<=1;sign+=2)
                {
                    Line(At(sign*9,21),At(sign*16,26),3,jade);
                    Line(At(sign*11,16),At(sign*21,17),3,jade);
                }
            }
            return;
        }
        if(kind==Kind.Grass)
        {
            for(int i=0;i<135;i++)
            {
                var a=r.min+Vector2.Scale(r.size,new Vector2(i*419%1280/1280f,1-(110+i*107%620)/720f));
                Line(a,a+new Vector2(-5,11),4,color);Line(a,a+new Vector2(5,14),4,color);
            }
            return;
        }
        if(kind==Kind.Hand)
        {
            Vector2 Joint(int i)=>p+Vector2.Scale(joints[i],new Vector2(r.width,-r.height));
            for(int i=0;i<links.Length;i+=2)Line(Joint(links[i]),Joint(links[i+1]),3,color);
            foreach(var v in joints)Dot(p+Vector2.Scale(v,new Vector2(r.width,-r.height)),7,accent);
            Dot(p,26,edge);Dot(p,18,closed?accent:Color.white);return;
        }
        if(kind==Kind.Pose)
        {
            float unit=Mathf.Clamp(r.height/420f,.47f,1.5f);
            var guide=new Color(color.r,color.g,color.b,.5f);
            for(int i=0;i<4;i++)
            {
                var dir=new Vector2(i<2?1:-1,i%2==0?1:-1);
                var corner=p-Vector2.Scale(dir,r.size*.5f-Vector2.one*(10*unit));
                Line(corner,corner+Vector2.right*dir.x*23*unit,3*unit,guide);
                Line(corner,corner+Vector2.up*dir.y*23*unit,3*unit,guide);
            }
            if(pose==null || !pose.visible)return;
            float height=Mathf.Min(r.height-22*unit,(r.width-22*unit)/pose.aspect);
            bool Visible(int i)=>pose.points[i].z>=poseThreshold;
            Vector2 Joint(int i)
            {
                var pt=pose.points[i];
                // Mirror only the preview. Turning uses the original world landmarks.
                return p+new Vector2((.5f-pt.x)*pose.aspect,.5f-pt.y)*height;
            }
            for(int i=0;i<bodyLinks.Length;i+=2)
            {
                int a=bodyLinks[i],b=bodyLinks[i+1];
                if(Visible(a) && Visible(b))Line(Joint(a),Joint(b),unit*(b>=29 || b>=17 && b<=20?3:5),color);
            }
            if(Visible(0))
            {
                var head=Joint(0);
                if(Visible(11) && Visible(12))Line(head,(Joint(11)+Joint(12))*.5f,5*unit,color);
                Dot(head,22*unit,color);Dot(head,14*unit,accent);
            }
            for(int i=11;i<=32;i++)
            {
                if(i==21 || i==22 || !Visible(i))continue;
                bool tip=i>=29 || i>=17 && i<=20;
                var at=Joint(i);
                if(!tip)Dot(at,15*unit,edge);
                Dot(at,(tip?6:10)*unit,accent);
            }
            return;
        }
        // 玩具工具箱：高光来自左上，底边较厚。零件和插孔共享同一个轮廓。
        static Color32 Paint(int rgb)=>new((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb,255);
        var navy=Paint(0x123E50);
        var teal=Paint(0x088779);
        var goldRim=Paint(0xFFC849);
        var cream=Paint(0xFFF9E7);
        if(kind==Kind.ToolTray)
        {
            // 低对比度的电路引线延伸到工具盘两侧，交互区仍然仅限原有的 16 个格子。
            for(int side=-1;side<=1;side+=2)
            {
                Vector2 Pin(float x,float y)=>p+new Vector2((r.width*.5f+x)*side,y);
                var trace=new Color32(104,215,195,37);
                void Wire(float y,float length,float rise,float end)
                {
                    var a=Pin(0,y);
                    var b=Pin(length,y);
                    var c=Pin(length+Mathf.Abs(rise),y+rise);
                    var tip=Pin(end,y+rise);
                    Line(a,b,4,trace);Line(b,c,4,trace);Line(c,tip,4,trace);
                    Dot(tip,17,trace);Dot(tip,8,new Color32(23,63,67,255));
                }
                Wire(109,87,71,256);
                Wire(78,104,49,196);
                Wire(47,172,35,324);
                Wire(-58,68,-52,246);
                Wire(-89,51,-68,181);
            }
            Panel(p+Vector2.down*5,r.size+Vector2.one*37,32,navy);
            Panel(p,r.size+Vector2.one*34,31,Paint(0x65DFCB));
            Panel(p+Vector2.down*2,r.size+Vector2.one*27,27,teal);
            Panel(p,r.size+Vector2.one*14,21,Paint(0x126366));
            return;
        }
        if(kind==Kind.ToolCell)
        {
            var up=Vector2.up;
            Panel(p-up*2,r.size,17,navy);
            Panel(p,r.size,17,empty?Paint(0x379690):highlight?goldRim:Paint(0xD9CBA9));
            Panel(p+up*2,r.size-new Vector2(1,5),16,empty?Paint(0x1E7774):highlight?goldRim:Color.white);
            Panel(p+up,r.size-Vector2.one*(highlight?10:6),13,empty?Paint(0x34938B):highlight?Paint(0xFFF0AA):cream);
            return;
        }
        if(kind==Kind.SocketBase)
        {
            float unit=Mathf.Min(r.width/248,r.height/108);
            Vector2 At(float x,float y)=>p+new Vector2(x,y)*unit;
            var bright=highlight?Paint(0x8EFF95):goldRim;
            Panel(At(0,-2),r.size,32,navy);
            Panel(p,r.size-Vector2.one*5*unit,30,highlight?teal:Paint(0xDB7726));
            Panel(At(0,3),r.size-new Vector2(6,12)*unit,29,highlight?Paint(0xC9FFD8):Paint(0xFFF3A8));
            Panel(At(0,1),r.size-new Vector2(11,17)*unit,26,bright);
            for(int sign=-1;sign<=1;sign+=2)
            {
                // 两侧防滑握把、铆钉和朝向插孔的箭头。
                Panel(At(sign*102,0),new Vector2(30,76)*unit,14*unit,navy);
                Panel(At(sign*102,1),new Vector2(25,68)*unit,11*unit,teal);
                for(int j=-1;j<=1;j++)
                    Panel(At(sign*102,j*9),new Vector2(15,4)*unit,2*unit,Paint(0x66DECA));
                for(int j=-1;j<=1;j+=2)
                {
                    Dot(At(sign*102,j*24),8*unit,navy);
                    Dot(At(sign*102,j*24+1),5*unit,cream);
                    var a=At(sign*74,j*10);
                    var b=At(sign*64,0);
                    Line(a,b,6*unit,navy);
                    Dot(a,6*unit,navy);Dot(b,6*unit,navy);
                }
            }
            Panel(p,new Vector2(108,106)*unit,24*unit,navy);
            Panel(p,new Vector2(102,100)*unit,21*unit,highlight?Color.white:Paint(0x74DCCC));
            Panel(p,new Vector2(95,93)*unit,18*unit,teal);
            Panel(At(0,-1),new Vector2(90,87)*unit,16*unit,cream);
            return;
        }
        float scale=Mathf.Min(r.width,r.height)/80;
        float d=(38+16*(specimen%3))*scale;
        int family=specimen/3;
        Color face=Paint(family==0?0x38B6FF:family==1?0xFF7367:0xFFC331);
        Color rim=Paint(family==0?0x174B85:family==1?0xA63146:0x974918);
        Color shade=Paint(family==0?0x187BCF:family==1?0xE74846:0xEE861C);
        Color shine=Color.Lerp(face,Color.white,.66f);
        void Form(Vector2 center,float width,Color bottom,Color top)
        {
            // 圆角三角形使用三个圆弧，十字槽随三角形重心下移。
            int n=vh.currentVertCount;
            Vertex(center,Color.Lerp(bottom,top,.5f));
            void Point(float x,float y)=>Vertex(center+new Vector2(x,y)*width,Color.Lerp(bottom,top,y+.5f));
            if(family==2)
            {
                for(int i=0;i<3;i++)
                {
                    float x=i==0?0:i==1?-.41f:.41f;
                    float y=i==0?.398f:-.38f;
                    float start=i==0?28:i==1?152:270;
                    float span=i==0?124:118;
                    for(int j=0;j<=9;j++)
                    {
                        float a=(start+span*j/9)*Mathf.Deg2Rad;
                        Point(x+.08f*Mathf.Cos(a),y+.08f*Mathf.Sin(a));
                    }
                }
            }
            else
            {
                float arc=family==0?.5f:.14f;
                float corner=family==0?0:.46f-arc;
                for(int i=0;i<4;i++)
                for(int j=0;j<=10;j++)
                {
                    float a=(i+j*.1f)*Mathf.PI*.5f;
                    Point((i==0 || i==3?corner:-corner)+arc*Mathf.Cos(a),
                        (i<2?corner:-corner)+arc*Mathf.Sin(a));
                }
            }
            int count=vh.currentVertCount-n-1;
            for(int j=0;j<count;j++)vh.AddTriangle(n,n+1+(j+1)%count,n+1+j);
        }
        var upStep=Vector2.up*scale;
        if(kind==Kind.Socket)
        {
            Form(p,d+13*scale,rim,rim);
            Form(p,d+10*scale,shade,face);
            Form(p,d,Paint(0x14354A),Paint(0x092032));
            Form(p-upStep*2,d-8*scale,Paint(0x31566D),Paint(0x0B263A));
            return;
        }
        Form(p-3*upStep,d+4*scale,rim,rim);
        Form(p-2*upStep,d,shade,rim);
        Form(p+2*upStep,d+4*scale,rim,rim);
        Form(p+2*upStep,d,shade,shine);
        Form(p+upStep,d-6*scale,shade,face);
        Form(p+upStep,d-10*scale,face,Color.Lerp(face,Color.white,.25f));
        var slot=p+upStep-Vector2.up*(family==2?.137f*d:0);
        float arm=d*(family==2?.36f:.48f);
        float groove=arm*.32f;
        void Cross(Vector2 center,Color c)
        {
            Panel(center,new Vector2(arm,groove),groove*.28f,c);
            Panel(center,new Vector2(groove,arm),groove*.28f,c);
        }
        Cross(slot-1.6f*upStep,shine);
        Cross(slot,Color.Lerp(rim,navy,.45f));
        var glint=p+new Vector2(family==2?-.045f:-.22f,family==2?.208f:.29f)*d+upStep;
        Dot(glint,.091f*d,Color.white);
        Dot(glint+new Vector2(.098f,.053f)*d,.049f*d,Color.white);
    }
}

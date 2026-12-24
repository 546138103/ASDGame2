using UnityEngine;
using UnityEngine.UI;

// Independent of screen resolution. The geometry follows the RectTransform.
[RequireComponent(typeof(CanvasRenderer))]
public sealed class ParkShape : MaskableGraphic
{
    public enum Kind { Panel, Grass, Screw, Socket, Hand, Pose, TreasureMap, Detector }
    public Kind kind;
    [Min(0)] public float radius=16;
    [Range(0,8)] public int specimen;
    public Color edge=new Color32(23,63,67,255);
    public Color accent=new Color32(255,205,88,255);
    readonly Vector2[] joints=new Vector2[21];
    static readonly int[] links={0,1,1,2,2,3,3,4,0,5,5,6,6,7,7,8,5,9,9,10,10,11,11,12,9,13,13,14,14,15,15,16,13,17,17,18,18,19,19,20,0,17};
    bool closed;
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
        float scale=Mathf.Min(r.width,r.height)/80;
        float d=(40+17*(specimen%3))*scale;
        void Form(float diameter,Color c)
        {
            if(specimen<3)Dot(p,diameter,c);
            else if(specimen<6)Panel(p,Vector2.one*diameter*.9f,0,c);
            else
            {
                int n=vh.currentVertCount;
                Vertex(p+Vector2.up*diameter*.47f,c);
                Vertex(p+new Vector2(.49f,-.47f)*diameter,c);
                Vertex(p+new Vector2(-.49f,-.47f)*diameter,c);
                vh.AddTriangle(n,n+1,n+2);
            }
        }
        bool socket=kind==Kind.Socket;
        Form(d+5*scale,socket?accent:edge);
        if(socket){Form(d,edge);return;}
        Form(d,color);Form(d-8*scale,accent);
        Line(p-Vector2.right*.21f*d,p+Vector2.right*.21f*d,5*scale,edge);
        Line(p-Vector2.up*.21f*d,p+Vector2.up*.21f*d,5*scale,edge);
    }
}

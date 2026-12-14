using UnityEngine;
using UnityEngine.UI;

// Independent of screen resolution. The geometry follows the RectTransform.
[RequireComponent(typeof(CanvasRenderer))]
public sealed class ParkShape : MaskableGraphic
{
    public enum Kind { Panel, Grass, Screw, Socket, Hand }
    public Kind kind;
    [Min(0)] public float radius=16;
    [Range(0,8)] public int specimen;
    public Color edge=new Color32(23,63,67,255);
    public Color accent=new Color32(255,205,88,255);
    readonly Vector2[] joints=new Vector2[21];
    static readonly int[] links={0,1,1,2,2,3,3,4,0,5,5,6,6,7,7,8,5,9,9,10,10,11,11,12,9,13,13,14,14,15,15,16,13,17,17,18,18,19,19,20,0,17};
    bool closed;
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

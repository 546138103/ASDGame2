using System.Collections.Generic;
using UnityEngine;

// The same rectangle drives movement, the voice reminder and the visible tape.
// No colliders: buying the equipment releases all four sides immediately.
internal sealed class ParkEntrance
{
    static readonly Rect Area=Rect.MinMaxRect(-31.5f,12.65f,-20f,28.5f);
    static readonly Vector2[] Outward={Vector2.left,Vector2.right,Vector2.down,Vector2.up};
    const float Preview=3f;
    const double ReminderDelay=3;
    readonly bool[] approaching=new bool[4];
    readonly float[] fades=new float[4];
    double? pushingSince;
    int lastInputFrame;
    bool reminded;

    public Vector2 Clamp(Vector2 p)=>new(Mathf.Clamp(p.x,Area.xMin,Area.xMax),Mathf.Clamp(p.y,Area.yMin,Area.yMax));

    static float Gap(Vector2 p,int side)=>side switch {
        0=>p.x-Area.xMin,1=>Area.xMax-p.x,2=>p.y-Area.yMin,_=>Area.yMax-p.y
    };

    public bool Approach(Vector2 p,Vector2 step,double now)
    {
        bool pushing=false;
        var direction=step.normalized;
        for(int i=0;i<4;i++)
        {
            float distance=Gap(p,i);
            float towards=Vector2.Dot(direction,Outward[i]);
            if(distance>Preview || towards<-.05f)approaching[i]=false;
            if(distance>Preview || towards<=.05f)continue;
            approaching[i]=true;
            // p is the actual position after clamping and collision checks.
            if(distance<=0)pushing=true;
        }
        if(!pushing || Time.frameCount-lastInputFrame>1)pushingSince=null;
        lastInputFrame=Time.frameCount;
        if(!pushing)return false;
        if(!pushingSince.HasValue)
        {
            pushingSince=now;
            reminded=false;
        }
        if(reminded || now-pushingSince.Value<=ReminderDelay)return false;
        reminded=true;
        return true;
    }

    readonly Mesh mesh=new Mesh {name="装备区 · 警示带"};
    readonly MeshRenderer renderer;
    readonly List<Vector3> vertices=new(1200);
    readonly List<Color32> colors=new(1200);
    readonly List<int> triangles=new(1800);
    static Color32 Paint(byte r,byte g,byte b)
    {
        Color c=new Color32(r,g,b,255);
        return QualitySettings.activeColorSpace==ColorSpace.Linear?c.linear:c;
    }
    readonly Color32 ink=Paint(17,67,67),gold=Paint(255,185,39),cream=Paint(255,249,218);

    public ParkEntrance(Transform parent)
    {
        var obj=new GameObject("装备区 · 靠近提示",typeof(MeshFilter),typeof(MeshRenderer));
        obj.transform.SetParent(parent,true);
        mesh.MarkDynamic();
        obj.GetComponent<MeshFilter>().sharedMesh=mesh;
        renderer=obj.GetComponent<MeshRenderer>();
        renderer.sharedMaterial=UnityEngine.UI.Graphic.defaultGraphicMaterial;
        renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows=false;
        Hide();
    }

    public void Dispose()
    {
        if(renderer)Object.Destroy(renderer.gameObject);
        Object.Destroy(mesh);
    }

    public void Hide()
    {
        pushingSince=null;
        if(renderer)renderer.enabled=false;
        System.Array.Clear(fades,0,fades.Length);
        System.Array.Clear(approaching,0,approaching.Length);
    }

    public void Draw(Vector2 p,Transform camera,bool firstPerson)
    {
        vertices.Clear();colors.Clear();triangles.Clear();
        for(int i=0;i<4;i++)
        {
            var normal=Outward[i];
            float gap=Gap(p,i);
            bool facing=firstPerson && Vector3.Dot(camera.forward,new Vector3(normal.x,0,normal.y))>.35f;
            float target=approaching[i] || facing ? Mathf.Clamp01((Preview-gap)/1.3f) : 0;
            fades[i]=Mathf.MoveTowards(fades[i],target,Time.unscaledDeltaTime*5f);
            if(fades[i]<=0)continue;
            var tangent=i<2?Vector3.forward:Vector3.right;
            float length=i<2?Area.height:Area.width;
            float along=i<2?p.y-Area.yMin:p.x-Area.xMin;
            Vector2 edge=p+gap*normal;
            Vector3 origin=new Vector3(edge.x,.065f,edge.y)-along*tangent;
            Vector3 outside=new(normal.x,0,normal.y);
            int bays=Mathf.CeilToInt(length/2.5f);
            float width=length/bays;
            for(int j=0;j<bays;j++)
            {
                float distance=Mathf.Abs((j+.5f)*width-along);
                float alpha=fades[i]*Mathf.Clamp01((4.6f-distance)/1.9f);
                if(alpha<=0)continue;
                Bay(origin+j*width*tangent,tangent,outside,width,alpha,camera,firstPerson);
            }
        }
        renderer.enabled=vertices.Count>0;
        if(!renderer.enabled)return;
        mesh.Clear();
        mesh.SetVertices(vertices);
        mesh.SetColors(colors);
        mesh.SetTriangles(triangles,0);
    }

    void Bay(Vector3 start,Vector3 across,Vector3 outside,float width,float alpha,Transform camera,bool firstPerson)
    {
        // Ground dashes mark the exact limit. Set the ribbon just beyond it so
        // that the player can still see it while standing at the limit in first person.
        var up=Vector3.up;
        var basePoint=start+outside*(firstPerson?.52f:.16f);
        var band=basePoint+up*(firstPerson?.44f:.23f);
        for(int n=0;n<6;n++)
            Quad(start+across*((n+.14f)*width/6)-outside*.05f,across*(width*.12f),outside*.1f,gold,alpha);

        Quad(band-up*.014f,across*width,up*.17f,ink,alpha);
        Quad(band,across*width,up*.142f,gold,alpha);
        var slant=up*.142f+across*.095f;
        for(int n=0;n<7;n++)
            Quad(band+across*((n+.08f)*width/7),across*(width*.059f),slant,cream,alpha);

        // A round lock badge faces the camera even when looking along a side.
        var right=camera.right;
        var top=camera.up;
        var centre=band+across*(width*.5f)+up*.09f;
        float scale=firstPerson?.77f:1;
        right*=scale;top*=scale;
        Disc(centre,right,top,.217f,ink,alpha);
        Disc(centre,right,top,.194f,cream,alpha);
        Disc(centre,right,top,.173f,ink,alpha);
        Disc(centre+top*.059f,right,top,.078f,gold,alpha);
        Disc(centre+top*.059f,right,top,.045f,ink,alpha);
        Quad(centre-right*.10f-top*.098f,right*.2f,top*.133f,gold,alpha);
        Disc(centre-top*.022f,right,top,.025f,ink,alpha);
        Quad(centre-right*.012f-top*.067f,right*.024f,top*.04f,ink,alpha);
    }

    void Quad(Vector3 a,Vector3 x,Vector3 y,Color32 color,float alpha)
    {
        int k=vertices.Count;
        vertices.Add(a);vertices.Add(a+x);vertices.Add(a+x+y);vertices.Add(a+y);
        color.a=(byte)(255*alpha);
        for(int n=0;n<4;n++)colors.Add(color);
        triangles.Add(k);triangles.Add(k+1);triangles.Add(k+2);
        triangles.Add(k);triangles.Add(k+2);triangles.Add(k+3);
    }

    void Disc(Vector3 c,Vector3 x,Vector3 y,float radius,Color32 color,float alpha)
    {
        const int sides=20;
        int k=vertices.Count;
        color.a=(byte)(255*alpha);
        for(int n=0;n<sides;n++)
        {
            float angle=n*2*Mathf.PI/sides;
            vertices.Add(c+radius*(x*Mathf.Cos(angle)+y*Mathf.Sin(angle)));
            colors.Add(color);
            if(n<2)continue;
            triangles.Add(k);triangles.Add(k+n-1);triangles.Add(k+n);
        }
    }
}

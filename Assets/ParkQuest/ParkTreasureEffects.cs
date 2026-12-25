using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// 世界空间中的尘土、光束和星光。所有图形共用一个动态网格，避免给每颗粒子创建对象。
internal sealed class ParkTreasureEffects : System.IDisposable
{
    readonly Mesh mesh=new Mesh {name="宝箱 · 星光"};
    readonly MeshRenderer renderer;
    readonly List<Vector3> points=new(800);
    readonly List<Color32> colors=new(800);
    readonly List<int> indices=new(1800);
    readonly Color gold=new(1,.68f,.08f);
    readonly Color warm=new(1,.95f,.53f);
    readonly Color dust=new(.86f,.72f,.48f);

    internal ParkTreasureEffects(Transform parent)
    {
        var obj=new GameObject("宝箱 · 特效",typeof(MeshFilter),typeof(MeshRenderer));
        obj.transform.SetParent(parent,true);
        obj.GetComponent<MeshFilter>().sharedMesh=mesh;
        renderer=obj.GetComponent<MeshRenderer>();
        renderer.sharedMaterial=UnityEngine.UI.Graphic.defaultGraphicMaterial;
        renderer.shadowCastingMode=ShadowCastingMode.Off;
        renderer.receiveShadows=false;
        mesh.MarkDynamic();
    }

    void Point(Vector3 pos,Color color,float alpha)
    {
        points.Add(pos);
        color.a=Mathf.Clamp01(alpha);
        colors.Add(color);
    }

    void Fan(Vector3 center,Vector3 right,Vector3 up,Color color,float opacity,bool star=false)
    {
        const int sides=12;
        int n=points.Count;
        Point(center,color,opacity);
        for(int i=0;i<sides;i++)
        {
            float angle=i*2*Mathf.PI/sides;
            float size=star && i%3!=0?.23f:1;
            Point(center+size*(right*Mathf.Cos(angle)+up*Mathf.Sin(angle)),color,star?opacity:0);
            indices.Add(n);indices.Add(n+1+(i+1)%sides);indices.Add(n+i+1);
        }
    }

    void Flush()
    {
        mesh.Clear();
        renderer.enabled=points.Count>0;
        if(!renderer.enabled)return;
        mesh.SetVertices(points);
        mesh.SetColors(colors);
        mesh.SetTriangles(indices,0);
        points.Clear();colors.Clear();indices.Clear();
    }

    internal void Dust(Vector3 center,float t,Transform camera)
    {
        for(int i=0;i<18;i++)
        {
            float f=(t-i%4*.045f)/.91f;
            if(f<0 || f>=1)continue;
            float angle=i*2.4f;
            Vector3 pos=center+new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle))*(.34f+.72f*f)+Vector3.up*(.08f+.29f*f);
            Fan(pos,camera.right*(.23f+f*.26f),camera.up*(.13f+f*.25f),dust,.78f*(1-f));
        }
        Flush();
    }

    internal void Glow(Vector3 center,float t,Transform camera)
    {
        if(t<0)return;
        float power=Mathf.SmoothStep(0,1,t/.38f);
        var x=camera.right;
        var y=camera.up;
        Fan(center,x*.75f,y*.46f,warm,.9f*power);
        for(int i=0;i<9;i++)
        {
            float angle=(i-4)*.26f+.07f*Mathf.Sin(t*3+i);
            var end=center+(y*Mathf.Cos(angle)+x*Mathf.Sin(angle))*(.89f+.24f*Mathf.Cos(i*7+t*4))*power;
            int n=points.Count;
            Point(center,warm,.66f*power);Point(end-x*.09f,gold,0);Point(end+x*.09f,gold,0);
            indices.Add(n);indices.Add(n+1);indices.Add(n+2);
        }
        for(int i=0;i<32;i++)
        {
            float time=t-.034f*i;
            if(time<0)break;
            float f=Mathf.Repeat(time*(.82f+.06f*(i%5)),1);
            float a=Mathf.Sin(Mathf.PI*f);
            var pos=center+x*(Mathf.Sin(8.5f*i)*(.17f+.85f*f))+Vector3.up*f*(.86f+.20f*(i%4));
            float size=(.045f+.018f*(i%3))*a;
            var spin=Quaternion.AngleAxis(65*time+i*17,camera.forward);
            Fan(pos,x*size*2.2f,y*size*2.2f,gold,a*.48f);
            Fan(pos,spin*x*size,spin*y*size*1.42f,i%2==0?warm:gold,a,true);
        }
        Flush();
    }

    public void Dispose()
    {
        if(renderer)Object.Destroy(renderer.gameObject);
        Object.Destroy(mesh);
    }
}

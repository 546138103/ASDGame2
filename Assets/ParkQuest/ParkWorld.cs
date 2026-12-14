using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class ParkQuest
{
    static Vector3 World(Vector2 p,float y=.04f)=>new(p.x,y,p.y);
    readonly List<Renderer> tall=new();
    readonly List<Bounds> obstacles=new();
    Transform stone,chest;
    Actor[] party;
    float stride,limitTime;
    Vector3 movement;
    class Actor
    {
        public Transform root,head,hips;
        public Transform[] arms=new Transform[2], legs=new Transform[2];
        public Quaternion[] shoulders=new Quaternion[2],thighs=new Quaternion[2];
        public Quaternion nod;
        public Vector3 rest;
        public float height;
        public Actor(Transform t)
        {
            root=t;
            var rig=t.GetComponentsInChildren<Transform>(true);
            Transform Bone(string suffix)=>System.Array.Find(rig,x=>x.name.EndsWith("_"+suffix));
            head=Bone("Head");hips=Bone("Hips");
            if(!head || !hips)return;
            rest=hips.localPosition;nod=head.localRotation;
            height=head.position.y-root.position.y+.35f;
            for(int i=0;i<2;i++)
            {
                string side=i==0?"Left":"Right";
                var arm=arms[i]=Bone(side+"Arm");
                var leg=legs[i]=Bone(side+"UpLeg");
                var elbow=Bone(side+"ForeArm");
                var v=root.TransformDirection((i==0?Vector3.left:Vector3.right)*.23f+Vector3.down);
                arm.rotation=Quaternion.FromToRotation(elbow.position-arm.position,v)*arm.rotation;
                shoulders[i]=arm.localRotation;thighs[i]=leg.localRotation;
            }
        }
        public void Pose(float walk,bool sad,bool lift)
        {
            if(!head||!hips)return;
            head.localRotation=nod*Quaternion.Euler(sad?21+4*Mathf.Sin(Time.time*10):2*Mathf.Sin(Time.time*2),0,sad?8:0);
            hips.localPosition=rest+hips.parent.InverseTransformVector(Vector3.up*(.043f*Mathf.Abs(walk)+.009f*Mathf.Sin(Time.time*3)));
            for(int i=0;i<2;i++)
            {
                var arm=arms[i];var leg=legs[i];
                float a=(i==0?1:-1)*walk;
                var axis=arm.parent.InverseTransformDirection(root.right);
                arm.localRotation=Quaternion.AngleAxis(lift?-115:sad?-58:24*a,axis)*shoulders[i];
                leg.localRotation=Quaternion.AngleAxis(-26*a,leg.parent.InverseTransformDirection(root.right))*thighs[i];
            }
        }
    }

    void PrepareWorld()
    {
        player.position=World(start);
        le.position=player.position+new Vector3(1.18f,0,-.58f);
        mei.position=player.position+new Vector3(-1.18f,0,-.58f);
        party=new[]{new Actor(player),new Actor(le),new Actor(mei)};
        foreach(var a in party) a.root.rotation=Quaternion.Euler(0,180,0);
        view.orthographic=false;
        view.fieldOfView=43;
        view.nearClipPlane=.08f;
        view.farClipPlane=95;
        view.clearFlags=CameraClearFlags.SolidColor;
        view.backgroundColor=new Color32(148,190,132,255);
        foreach(var r in FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
        {
            var b=r.bounds;
            if(b.max.y<.55f || b.min.y>5) continue;
            string n=r.name;
            if(b.max.y>1.2f && b.size.x<12 && b.size.z<12)tall.Add(r);
            if(n.Contains("Tree") || n.Contains("Lamp"))
                obstacles.Add(new Bounds(b.center,new Vector3(.85f,1,.85f)));
            else if(n.Contains("Seat")||n.Contains("Table")||n.Contains("Ride")||n.Contains("Rocker")||n.Contains("Bin")||n.Contains("Balloon"))
            {
                b.Expand(.35f);obstacles.Add(b);
            }
        }
        stone=Prop("Stone");chest=Prop("Chest");
        chest.gameObject.SetActive(false);
        FollowView();
    }

    Transform Prop(string id)
    {
        var obj=Instantiate(Resources.Load<GameObject>("Park/"+id),World(treasure),Quaternion.identity,transform);
        obj.name=id;
        foreach(var r in obj.GetComponentsInChildren<MeshRenderer>())
        {
            Color c=id=="Stone"?new Color32(121,114,106,255):
                r.name.StartsWith("Case")?new Color32(156,62,39,255):
                r.name.StartsWith("Lid")?new Color32(225,91,34,255):
                r.name.StartsWith("Gem")?new Color32(12,175,139,255):new Color32(255,181,36,255);
            var block=new MaterialPropertyBlock();
            block.SetColor("_BaseColor",c);block.SetColor("_Color",c);
            r.SetPropertyBlock(block);
        }
        return obj.transform;
    }

    bool Free(Vector2 p)
    {
        if(p.x< -31.6f || p.x>19.2f || p.y< -9.4f || p.y>31.8f) return false;
        if((p.x> -23 && p.y>19.4f) || (p.x> -7.1f && p.x<10.3f && p.y<2.35f && p.y> -5.3f))return false;
        if(Vector2.Distance(p,new Vector2(8,8.7f))<3.05f || Vector2.Distance(p,treasure)<.87f)return false;
        if(Vector2.Distance(p,new Vector2(-23.5f,1.9f))<4.3f || Vector2.Distance(p,new Vector2(-18.8f,-1.6f))<4f)return false;
        if(Vector2.Distance(p,new Vector2(-26,18.25f))<1.8f)return false;
        foreach(var b in obstacles) if(b.Contains(World(p,b.center.y)))return false;
        return true;
    }

    void MoveTeam()
    {
        Vector2 axis=new((Input.GetKey(KeyCode.D)||Input.GetKey(KeyCode.RightArrow)?1:0)-(Input.GetKey(KeyCode.A)||Input.GetKey(KeyCode.LeftArrow)?1:0),
            (Input.GetKey(KeyCode.W)||Input.GetKey(KeyCode.UpArrow)?1:0)-(Input.GetKey(KeyCode.S)||Input.GetKey(KeyCode.DownArrow)?1:0));
        var p=Pos;
        var step=axis.normalized*(speed*Mathf.Min(Time.deltaTime,.08f));
        Vector2 want=p+step;
        if(!equipped)
        {
            want=new Vector2(Mathf.Clamp(want.x,-31.5f,-20),Mathf.Clamp(want.y,12.65f,28.5f));
            if((want-p-step).sqrMagnitude>.000001f && Time.time>limitTime)
            {
                limitTime=Time.time+4;
                Note("老师说过，没有装备不可以进行探险的。","limit");
            }
        }
        if(Free(new Vector2(want.x,p.y)))p.x=want.x;
        if(Free(new Vector2(p.x,want.y)))p.y=want.y;
        var old=player.position;
        player.position=World(p);
        movement=player.position-old;
        stride+=movement.magnitude*4.8f;
        for(int i=0;i<3;i++)
        {
            var a=party[i].root;
            Vector3 delta=movement;
            if(i!=0)
            {
                var goal=player.position+new Vector3(i==1?1.16f:-1.16f,0,-.54f);
                goal.x=Mathf.Clamp(goal.x,-31.8f,19.5f);
                goal.z=Mathf.Max(-9.65f,goal.z);
                var next=Vector3.MoveTowards(a.position,goal,speed*1.23f*Time.deltaTime);
                delta=next-a.position;
                a.position=next;
            }
            var facing=delta.sqrMagnitude>.000001f?delta:Vector3.back;
            a.rotation=Quaternion.RotateTowards(a.rotation,Quaternion.LookRotation(facing),Time.deltaTime*650);
        }
    }

    void LateUpdate()
    {
        if(party==null)return;
        for(int i=0;i<party.Length;i++)
        {
            bool walk=mode==Mode.Walk && movement.sqrMagnitude>.000001f;
            party[i].Pose(walk?Mathf.Sin(stride+i*.65f):0,mode==Mode.Talk && i==2 && who.StartsWith("小美  /"),mode==Mode.Reveal || mode==Mode.Win);
        }
        FollowView();
    }

    void FollowView()
    {
        var target=player.position+Vector3.up*.78f;
        bool finale=mode==Mode.Reveal || mode==Mode.Win;
        if(finale)target=World(treasure,.85f);
        view.transform.SetPositionAndRotation(target+new Vector3(0,4,-6.1f),Quaternion.Euler(33,0,0));
        foreach(var r in tall)
        {
            bool hidden=false;
            foreach(var a in party)
            {
                Vector3 ray=a.root.position+Vector3.up*.85f-view.transform.position;
                if(r.bounds.IntersectRay(new Ray(view.transform.position,ray.normalized),out float d) && d<ray.magnitude-.25f){hidden=true;break;}
            }
            r.forceRenderingOff=hidden;
        }
    }

    IEnumerator Reveal()
    {
        mode=Mode.Reveal;
        for(int i=0;i<3;i++)
        {
            party[i].root.position=World(treasure+new Vector2(i==0?0:i==1?1.25f:-1.25f,1.1f));
            party[i].root.rotation=Quaternion.Euler(0,180,0);
        }
        chest.gameObject.SetActive(true);
        for(float t=0;t<1;t+=Time.deltaTime*.62f)
        {
            stone.position=World(treasure)+Vector3.up*(Mathf.Sin(t*Mathf.PI)*2.2f)+Vector3.right*(t*t*4);
            stone.Rotate(0,0,-170*Time.deltaTime,Space.World);
            chest.localScale=Vector3.one*Mathf.SmoothStep(.15f,1,t*1.4f);
            yield return null;
        }
        stone.gameObject.SetActive(false);chest.localScale=Vector3.one;
        fx.PlayOneShot(ding);Speak("end");mode=Mode.Win;
    }
}

using Unity.Cinemachine;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class ParkQuest
{
    [Header("宝箱 · Scene 范围")]
    public bool showTreasureGizmos=true;
    [Tooltip("石头阻挡半径（米）。实际值会给故障和找到宝箱的触发范围至少留出 0.1 米。")]
    [Min(0)] public float stoneRadius=.87f;
    public float StoneClearance => Mathf.Clamp(stoneRadius,0,Mathf.Min(hitRadius,faultRadius)-.1f);

    [Header("游乐设施通行")]
    [Tooltip("只阻挡孩子身体碰到的设备。取消勾选可直接穿过游乐设施。")]
    public bool blockPlaygroundEquipment=true;
    [Tooltip("孩子通过设备间隙时的身体半径（米），越小越容易穿过窄缝。")]
    [Range(.12f,.35f)] public float playgroundRadius=.19f;
    [Tooltip("北侧滑板场有下沉地形。取消勾选可以进入，角色仍按平地高度行走。")]
    public bool blockSkatePark=true;

    static Vector3 World(Vector2 p,float y=.04f)=>new(p.x,y,p.y);
    readonly List<Renderer> tall=new();
    readonly List<Bounds> obstacles=new();
    readonly HashSet<Collider> equipment=new();
    readonly Collider[] nearby=new Collider[32];
    Transform stone,chest;
    Actor[] party;
    float stride;
    ParkEntrance entrance;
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
            head.localRotation=sad?nod*Quaternion.Euler(21+4*Mathf.Sin(Time.time*10),0,8):nod;
            hips.localPosition=rest+hips.parent.InverseTransformVector(Vector3.up*(.043f*Mathf.Abs(walk)));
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
        cameraTarget.SetPositionAndRotation(player.position+Vector3.up*cameraTargetHeight,Quaternion.identity);
        PrepareFirstPerson();
        view.clearFlags=CameraClearFlags.SolidColor;
        view.backgroundColor=new Color32(148,190,132,255);
        PrepareObstacles();
        entrance=new ParkEntrance(transform);
        stone=Prop("Stone");chest=Prop("Chest");
        chest.gameObject.SetActive(false);
    }

    // The pack uses both spellings (including "Plaground" on the swings).
    static bool IsEquipment(string n) =>
        n.StartsWith("SM_Prop_Playground_") || n.StartsWith("SM_Prop_Plaground_") ||
        n.Contains("Ride") || n.Contains("Rocker") || n.Contains("Tyre_Swing");

    void PrepareObstacles()
    {
        tall.Clear();
        obstacles.Clear();
        equipment.Clear();
        foreach(var c in FindObjectsByType<Collider>(FindObjectsSortMode.None))
            if(IsEquipment(c.name))equipment.Add(c);
        foreach(var r in FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
        {
            if(r.transform.IsChildOf(player))continue;
            var b=r.bounds;
            if(b.max.y<.55f || b.min.y>5) continue;
            string n=r.name;
            // The roof and the floor supporting the merchant are a single mesh.
            if(b.max.y>1.2f && b.size.x<12 && b.size.z<12 &&
               (!merchantGazebo || !r.transform.IsChildOf(merchantGazebo)))tall.Add(r);
            if(IsEquipment(n))continue;
            if(n.Contains("Tree") || n.Contains("Lamp"))
                obstacles.Add(new Bounds(b.center,new Vector3(.85f,1,.85f)));
            else if(n.Contains("Seat")||n.Contains("Table")||n.Contains("Bin")||n.Contains("Balloon"))
            {
                b.Expand(.35f);obstacles.Add(b);
            }
        }
    }

    bool HitsEquipment(Vector2 p)
    {
        // Allow low ground trim and overhead beams. Only test the child's body.
        float r=playgroundRadius;
        int count=Physics.OverlapCapsuleNonAlloc(World(p,.14f+r),World(p,.94f-r),r,
            nearby,Physics.AllLayers,QueryTriggerInteraction.Ignore);
        for(int i=0;i<count;i++)if(equipment.Contains(nearby[i]))return true;
        return false;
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
        if(blockSkatePark && p.x> -23 && p.y>19.4f)return false;
        if(Vector2.Distance(p,new Vector2(8,8.7f))<3.05f || Vector2.Distance(p,treasure)<StoneClearance)return false;
        if(Vector2.Distance(p,new Vector2(-23.5f,1.9f))<4.3f || Vector2.Distance(p,new Vector2(-18.8f,-1.6f))<4f)return false;
        if(Vector2.Distance(p,new Vector2(-26,18.25f))<1.8f)return false;
        foreach(var b in obstacles) if(b.Contains(World(p,b.center.y)))return false;
        return !blockPlaygroundEquipment || !HitsEquipment(p);
    }

    [Header("Cinemachine · 跟随与停步转身")]
    public Transform cameraTarget;
    [Min(0)] public float cameraTargetHeight=.78f;
    [Tooltip("关闭时镜头只跟着小队平移，朝向固定。开启后镜头转到主角背后。")]
    public bool followBehind=false;
    [Tooltip("只在 Follow Behind 开启时控制镜头转速。")]
    [Min(1)] public float cameraTurnSpeed=360f;
    [Min(1)] public float idleTurnSpeed=540f;
    [Min(0)] public float idleTurnDelay=.15f;
    [Tooltip("按下方向键时，以当时的镜头朝向为前方。关掉后使用原来的地图方向。")]
    public bool cameraRelativeMovement=true;

    [Header("第一人称 · C 键切换")]
    [Tooltip("探索时按 C 切换。鼠标环视，A/D 或左右方向键横移，Tab 切换鼠标操作。")]
    public bool firstPerson;
    [Range(.3f,2f)] public float eyeHeight=.68f;
    [Range(40,90)] public float firstPersonFov=65f;
    [Range(.1f,8)] public float lookSensitivity=2.5f;
    [Tooltip("第一人称走路时镜头上下起伏的幅度（米）。设为 0 同时关闭左右摆动。")]
    [Range(0,.06f)] public float headBob=.026f;
    [Tooltip("第一人称走动时增加的视野角度。设为 0 固定视野。")]
    [Range(0,6)] public float walkFovBoost=2.5f;

    ParkFirstPerson eyes;
    readonly List<Renderer> hiddenBody=new();
    float eyeYaw,eyePitch,walkBlend;
    bool cursorFree,lookCaptured,skipLookDelta;
    bool InFirstPerson => eyes && eyes.enabled;
    float ViewYaw => InFirstPerson ? eyeYaw : cameraTarget.eulerAngles.y;

    void PrepareFirstPerson()
    {
        foreach(var cam in FindObjectsByType<CinemachineCamera>(FindObjectsSortMode.None))
        {
            if(cam.Follow!=cameraTarget)continue;
            if(!cam.TryGetComponent(out eyes))eyes=cam.gameObject.AddComponent<ParkFirstPerson>();
            eyes.enabled=false;
            return;
        }
        Debug.LogWarning("未找到绑定 Camera Target 的 Cinemachine Camera，第一人称不可用。",this);
    }

    void TogglePerspective()
    {
        if(mode!=Mode.Walk || !eyes || poseActive)return;
        firstPerson=!firstPerson;
        SetEyeView(firstPerson);
        if(firstPerson)Note("鼠标环视，A/D 横移，Tab 切换鼠标");
    }

    void SetEyeView(bool active)
    {
        if(!eyes || eyes.enabled==active)return;
        inputHeld=false;
        idleTime=0;
        walkBlend=0;
        cursorFree=false;
        eyes.enabled=active;
        if(active)
        {
            // An idle player can be facing the lens. Start looking into the park.
            eyeYaw=walking[0] ? player.eulerAngles.y : cameraTarget.eulerAngles.y;
            eyePitch=6f;
            foreach(var r in player.GetComponentsInChildren<Renderer>(true))
            {
                if(r.forceRenderingOff)continue;
                hiddenBody.Add(r);
                r.forceRenderingOff=true;
            }
            foreach(var r in tall)if(r)r.forceRenderingOff=false;
            UpdateEyes();
        }
        else
        {
            foreach(var r in hiddenBody)if(r)r.forceRenderingOff=false;
            hiddenBody.Clear();
            cameraTarget.rotation=followBehind ? Quaternion.Euler(0,eyeYaw,0) : Quaternion.identity;
        }
    }

    void CaptureLook(bool capture)
    {
        if(lookCaptured==capture || !Application.isPlaying)return;
        lookCaptured=capture;
        Cursor.lockState=capture ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible=!capture;
        skipLookDelta=true;
    }

    void OnApplicationFocus(bool focused)
    {
        // 启动摄像头或切换窗口可能短暂失焦。小游戏已关闭麦克风，保留这一轮的规则音频。
        if(!focused){if(!Playing)StopVoice();entrance?.Hide();}
        if(!focused && poseCamera!=null)StopPoseCapture(false);
        if(focused || !lookCaptured)return;
        cursorFree=true;
        CaptureLook(false);
    }

    void LookAround()
    {
        // Escape can release the pointer directly inside the Unity editor.
        if(lookCaptured && Cursor.lockState!=CursorLockMode.Locked)cursorFree=true;
        if(Input.GetKeyDown(KeyCode.Tab))cursorFree=!cursorFree;
        if(Input.GetKeyDown(KeyCode.Escape))cursorFree=true;
        if(Input.GetMouseButtonDown(1))cursorFree=false;
        CaptureLook(!cursorFree && Application.isFocused);
        var mouse=lookCaptured && !skipLookDelta
            ? new Vector2(Input.GetAxisRaw("Mouse X"),Input.GetAxisRaw("Mouse Y")) : Vector2.zero;
        skipLookDelta=false;
        TurnEyes(mouse);
    }

    void TurnEyes(Vector2 mouse)
    {
        // Mouse axes already represent displacement during this frame.
        eyeYaw=Mathf.Repeat(eyeYaw+mouse.x*lookSensitivity,360f);
        eyePitch=Mathf.Clamp(eyePitch-mouse.y*lookSensitivity,-65f,75f);
    }

    void UpdateWalkBlend(float distance,float dt)
    {
        // Distance actually covered controls the gait, even when sliding along a wall.
        float pace=dt>0 ? Mathf.Clamp01(distance/(speed*dt)) : 0;
        walkBlend=Mathf.MoveTowards(walkBlend,pace,dt*(pace>walkBlend?7f:5f));
    }

    void UpdateEyes()
    {
        player.rotation=Quaternion.Euler(0,eyeYaw,0);
        float weight=Mathf.SmoothStep(0,1,walkBlend);
        float lift=-Mathf.Cos(stride)*headBob*weight;
        float sway=Mathf.Sin(stride*.5f)*headBob*.65f*weight;
        eyes.eye=player.position+Vector3.up*(eyeHeight+lift)+player.right*sway;
        eyes.look=Quaternion.Euler(eyePitch,eyeYaw,0);
        eyes.fieldOfView=firstPersonFov+walkFovBoost*weight;
    }

    Quaternion inputBasis;
    bool inputHeld;
    float idleTime;
    const float StopTolerance=.0001f; // 0.1 mm, above world/local conversion noise in this park.
    readonly bool[] walking=new bool[3];

    void MoveTeam()
    {
        float dt=Mathf.Min(Time.deltaTime,.08f);
        if(poseActive){MoveByPose(dt);return;}
        int ad=(Input.GetKey(KeyCode.D)?1:0)-(Input.GetKey(KeyCode.A)?1:0);
        int arrows=(Input.GetKey(KeyCode.RightArrow)?1:0)-(Input.GetKey(KeyCode.LeftArrow)?1:0);
        int forward=(Input.GetKey(KeyCode.W)||Input.GetKey(KeyCode.UpArrow)?1:0)
            -(Input.GetKey(KeyCode.S)||Input.GetKey(KeyCode.DownArrow)?1:0);
        int side=Mathf.Clamp(ad+arrows,-1,1);
        if(InFirstPerson)LookAround();
        MoveInDirection(new Vector2(side,forward),dt);
    }

    // Keep the input basis stable through a continuous key press. Recomputing it
    // as the camera turns would send a held left/right key around in circles.
    void MoveInDirection(Vector2 axis,float dt)
    {
        if(InFirstPerson)inputBasis=Quaternion.Euler(0,eyeYaw,0);
        else if(!followBehind)
        {
            cameraTarget.rotation=Quaternion.identity;
            inputBasis=Quaternion.identity;
        }
        else if(!inputHeld)inputBasis=cameraRelativeMovement ? cameraTarget.rotation : Quaternion.identity;
        inputHeld=axis.sqrMagnitude>0;
        var travel=inputBasis*new Vector3(axis.x,0,axis.y).normalized;
        var from=Pos;
        var p=from;
        var step=new Vector2(travel.x,travel.z)*(speed*dt);
        if(poseActive)step*=poseSettings.speedScale;
        if(inputHeld && dt>0)
        {
            Vector2 want=from+step;
            if(!equipped)want=entrance.Clamp(want);
            if(want.x!=from.x && Free(new Vector2(want.x,p.y)))p.x=want.x;
            if(want.y!=from.y && Free(new Vector2(p.x,want.y)))p.y=want.y;
        }
        if(!equipped && thought==null && entrance.Approach(p,step,Time.unscaledTimeAsDouble,entranceDistance,entranceSeconds))Thought(LimitThought);
        // Players has a rotated, scaled parent. Writing the same world position back
        // every frame drifts in local space. Use the resolved planar step for facing.
        movement=World(p-from,0);
        walking[0]=movement.sqrMagnitude>StopTolerance*StopTolerance;
        if(walking[0])player.position=World(p);
        else movement=Vector3.zero;
        stride+=movement.magnitude*4.8f;
        if(InFirstPerson)UpdateWalkBlend(movement.magnitude,dt);
        if(walking[0])
        {
            idleTime=0;
            var heading=Quaternion.LookRotation(movement);
            if(!InFirstPerson && followBehind)
            {
                cameraTarget.rotation=Quaternion.RotateTowards(cameraTarget.rotation,heading,cameraTurnSpeed*dt);
                player.rotation=cameraTarget.rotation;
            }
            else if(!InFirstPerson)player.rotation=Quaternion.RotateTowards(player.rotation,heading,idleTurnSpeed*dt);
        }

        for(int i=1;i<3;i++)
        {
            var a=party[i].root;
            Vector3 offset=cameraTarget.rotation*new Vector3(i==1?.76f:-.76f,0,.54f);
            var goal=player.position+offset;
            goal.x=Mathf.Clamp(goal.x,-31.8f,19.5f);
            goal.z=Mathf.Clamp(goal.z,-9.65f,32f);
            var current=a.position;
            walking[i]=false;
            if((goal-current).sqrMagnitude<=StopTolerance*StopTolerance)continue;
            var next=Vector3.MoveTowards(current,goal,speed*1.75f*dt);
            var delta=next-current;
            if(delta.sqrMagnitude<=StopTolerance*StopTolerance)continue;
            a.position=next;
            walking[i]=true;
            a.rotation=Quaternion.RotateTowards(a.rotation,Quaternion.LookRotation(delta),idleTurnSpeed*dt);
        }
    }

    void LateUpdate()
    {
        if(party==null || MenuOpen)return;
        bool finale=mode==Mode.Reveal || mode==Mode.Win;
        if(poseCamera!=null && mode!=Mode.Walk && !CanWalkAway)StopPoseCapture(false);
        SetEyeView((poseActive || firstPerson) && !finale);
        CaptureLook(!poseActive && InFirstPerson && mode==Mode.Walk && !cursorFree && Application.isFocused);
        if(mode!=Mode.Walk || Calibrating || listening)
        {
            walkBlend=0;
            inputHeld=false;
            System.Array.Clear(walking,0,walking.Length);
        }
        if(InFirstPerson)UpdateEyes();
        if(!walking[0])idleTime+=Time.deltaTime;
        // The anchor is independent of all three character transforms, so idle
        // turns never spin the follow camera back around the squad.
        cameraTarget.position=finale ? World(treasure,.85f) : player.position+Vector3.up*cameraTargetHeight;
        if(finale)cameraTarget.rotation=Quaternion.identity;
        for(int i=0;i<party.Length;i++)
        {
            bool walk=mode==Mode.Walk && walking[i];
            party[i].Pose(walk?Mathf.Sin(stride+i*.65f):0,i==2 && Crying,finale);
        }
    }

    void OnEnable()=>CinemachineCore.CameraUpdatedEvent.AddListener(AfterCameraUpdate);
    void OnDisable()
    {
        entrance?.Hide();
        StopVoice();
        hands.Dispose();
        if(posePanel)posePanel.gameObject.SetActive(false);
        StopPoseCapture(false);
        CloseCheatMenu();
        CaptureLook(false);
        CinemachineCore.CameraUpdatedEvent.RemoveListener(AfterCameraUpdate);
        SetEyeView(false);
        foreach(var r in tall)if(r)r.forceRenderingOff=false;
    }

    void AfterCameraUpdate(CinemachineBrain brain)
    {
        if(party==null || brain.OutputCamera!=view)return;
        if(equipped || MenuOpen || mode!=Mode.Walk || listening || Calibrating)entrance?.Hide();
        else entrance?.Draw(Pos,view.transform,InFirstPerson);
        if(MenuOpen || InFirstPerson)return;
        if(!walking[0] && idleTime>=idleTurnDelay)
        {
            for(int i=0;i<party.Length;i++)
            {
                if(walking[i])continue;
                var a=party[i].root;
                var toView=view.transform.position-a.position;
                toView.y=0;
                if(toView.sqrMagnitude>.0001f && Vector3.Angle(a.forward,toView)>.1f)
                    a.rotation=Quaternion.RotateTowards(a.rotation,Quaternion.LookRotation(toView),idleTurnSpeed*Time.deltaTime);
            }
        }
        foreach(var r in tall)
        {
            if(!r)continue;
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

using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using System.Reflection;

[CustomEditor(typeof(ParkQuest)), CanEditMultipleObjects]//这一步直接将这个脚本指向ParkQuest实例了，说明这个脚本是用来编辑ParkQuest的Inspector面板的
public sealed class ParkRangeEditor : Editor
{
    static Vector3 Center(ParkQuest q) => new(q.treasure.x,.12f,q.treasure.y);
    static readonly Color Signal=new(.12f,.9f,1f);
    static readonly Color Fault=new(1f,.72f,.1f);
    static readonly Color Hit=new(.35f,1f,.35f);
    static readonly Color Stone=new(1f,.29f,.28f);

    [MenuItem("Park Quest/定位宝箱范围")]
    static void FindTreasure()
    {
        var q=FindFirstObjectByType<ParkQuest>();
        if(q)FocusTreasure(q);
    }

    /// <summary>
    /// 控制Sence摄像头位置
    /// </summary>
    /// <param name="q"></param>
    static void FocusTreasure(ParkQuest q)
    {
        Selection.activeGameObject=q.gameObject;
        var view=SceneView.lastActiveSceneView ?? EditorWindow.GetWindow<SceneView>();
        view.Focus();
        view.in2DMode=false;
        view.drawGizmos=true;
        float extent=Mathf.Max(q.signalRadius,Mathf.Max(q.faultRadius,q.hitRadius));
        float size=extent*1.42f/Mathf.Min(1f,view.camera.aspect);
        view.LookAt(Center(q),Quaternion.Euler(90,0,0),size,true);
    }

    /// <summary>
    /// 这个是在inspector出现一个按键和提示的
    /// </summary>
    public override void OnInspectorGUI()
    {
        var q=(ParkQuest)target;
        serializedObject.Update();
        using(new EditorGUI.DisabledScope(true))
            EditorGUILayout.PropertyField(serializedObject.FindProperty("m_Script"));
        DrawPoseSettings(q);
        if(targets.Length==1)
        {
            if(GUILayout.Button("定位宝箱范围（Scene 俯视）"))FocusTreasure(q);
            if(!q.showTreasureGizmos)
                EditorGUILayout.HelpBox("勾选 Show Treasure Gizmos 可显示宝箱范围。",MessageType.Info);
            else
                EditorGUILayout.HelpBox("拖动圆点调整半径（米）  ·  蓝色探测，橙色故障，绿色找到，红色阻挡。",MessageType.Info);
            if(q.signalRadius<=q.faultRadius || q.faultRadius<=q.hitRadius)
                EditorGUILayout.HelpBox("建议依次缩小探测、故障、找到范围，给每个阶段留出距离。",MessageType.Warning);
            if(q.stoneRadius>q.StoneClearance)
                EditorGUILayout.HelpBox($"为留出触发空间，石头实际阻挡半径已限制为 {q.StoneClearance:0.##} 米。",MessageType.Info);
        }
        // 保留默认字段顺序，在语音设置中插入本次编辑器会话的开关，不写入场景。
        var property=serializedObject.GetIterator();
        bool enterChildren=true;
        while(property.NextVisible(enterChildren))
        {
            enterChildren=false;
            if(property.name is "m_Script" or nameof(q.poseMovement) or nameof(q.poseSettings) or nameof(q.showPoseValues))
                continue;
            EditorGUILayout.PropertyField(property,true);
            if(property.name!=nameof(q.voiceOnStart))continue;

            EditorGUI.BeginChangeCheck();
            bool showJson=EditorGUILayout.Toggle(new GUIContent("豆包 JSON 日志",
                "控制 LogRawJson。与 Park Quest 菜单同步，仅本次编辑器会话有效。对话文字会写入 Editor.log，不含音频分块。"),
                DoubaoRealtime.ShowRawJson);
            if(EditorGUI.EndChangeCheck())DoubaoRealtime.ShowRawJson=showJson;
        }
        if(serializedObject.ApplyModifiedProperties())SceneView.RepaintAll();//Inspector面板发生变化时，刷新Scene视图
    }

    static readonly FieldInfo[] poseFields=typeof(ParkPoseSettings).GetFields(BindingFlags.Public|BindingFlags.Instance);

    void DrawPoseSettings(ParkQuest q)
    {
        var enabled=serializedObject.FindProperty(nameof(q.poseMovement));
        EditorGUILayout.PropertyField(enabled,new GUIContent("启用体感（仅第一人称）",enabled.tooltip));
        var group=serializedObject.FindProperty(nameof(q.poseSettings));
        group.isExpanded=EditorGUILayout.Foldout(group.isExpanded,"体感检测参数",true);
        if(group.isExpanded)
        {
            using(new EditorGUI.IndentLevelScope())
            {
                foreach(var field in poseFields)
                {
                    var p=group.FindPropertyRelative(field.Name);
                    var label=field.GetCustomAttribute<InspectorNameAttribute>()?.displayName ?? p.displayName;
                    EditorGUILayout.PropertyField(p,new GUIContent(label,p.tooltip));
                }
                if(q.poseSettings.fullTurn<=q.poseSettings.deadZone)
                    EditorGUILayout.HelpBox("满速转肩角度应大于转向死区。",MessageType.Warning);
                EditorGUILayout.PropertyField(serializedObject.FindProperty(nameof(q.showPoseValues)),new GUIContent("游戏内显示体感读数"));
            }
        }
        if(targets.Length==1 && Application.isPlaying && q.poseMovement)
        {
            EditorGUILayout.LabelField(q.PoseStatus,EditorStyles.boldLabel);
            EditorGUILayout.LabelField(q.PoseReadings);
            if(GUILayout.Button("重新校准站姿（R）"))q.CalibratePose();
        }
        EditorGUILayout.Space();
    }

    public override bool RequiresConstantRepaint()=>Application.isPlaying && target is ParkQuest q && q.poseMovement;

    [DrawGizmo(GizmoType.Selected | GizmoType.NonSelected)]
    static void DrawRanges(ParkQuest q,GizmoType _)
    {
        if(Camera.current && Camera.current.cameraType!=CameraType.SceneView)return;
        if(!q.isActiveAndEnabled)return;
        Vector3 center=Center(q);
        // Draw through the tree canopy, in the same XZ plane used by Free and Sense.
        var previous=Handles.zTest;
        Handles.zTest=CompareFunction.Always;
        try
        {
            if(q.showMerchantZones)
            {
                DrawMerchant(q.ShopPoint,q.shopMerchant.radius,new Color(1f,.79f,.15f));
                DrawMerchant(q.TraderPoint,q.traderMerchant.radius,new Color(.9f,.4f,1f));
            }
            if(q.showCompanionZones)
            {
                DrawZone(q.LeMapZone,new Color(.12f,.65f,1f));
                DrawZone(q.MeiCryZone,new Color(1f,.28f,.48f));
            }
            if(!q.showTreasureGizmos)return;
            void Ring(float radius,Color color)
            {
                using(new Handles.DrawingScope(color))
                    Handles.DrawWireDisc(center,Vector3.up,radius,2f);
            }
            Ring(q.signalRadius,Signal);
            Ring(q.faultRadius,Fault);
            Ring(q.hitRadius,Hit);
            Ring(q.StoneClearance,Stone);
        }
        finally { Handles.zTest=previous; }
    }

    static void DrawMerchant(Vector2 position,float radius,Color color)
    {
        using(new Handles.DrawingScope(color))
            Handles.DrawWireDisc(new Vector3(position.x,.12f,position.y),Vector3.up,radius,2f);
    }

    static void DrawZone(Rect area,Color color)
    {
        if(area.width<=0 || area.height<=0)return;
        Vector3[] corners={
            new(area.xMin,.12f,area.yMin),new(area.xMin,.12f,area.yMax),
            new(area.xMax,.12f,area.yMax),new(area.xMax,.12f,area.yMin)
        };
        var fill=color;
        fill.a=.15f;
        Handles.DrawSolidRectangleWithOutline(corners,fill,color);
    }

    static void DrawTag(Vector3 point,Vector3 axis,string text,Color color)
    {
        if(Event.current.type!=EventType.Repaint)return;
        var pos=HandleUtility.WorldToGUIPoint(point);
        var dir=(HandleUtility.WorldToGUIPoint(point+axis)-pos).normalized;
        var content=new GUIContent(text);
        var style=EditorStyles.whiteBoldLabel;
        var size=style.CalcSize(content)+new Vector2(16,6);
        var rect=new Rect(pos-size*.5f+Vector2.Scale(dir,size*.5f+Vector2.one*12),size);
        Handles.BeginGUI();
        EditorGUI.DrawRect(rect,new Color(.04f,.08f,.12f,.9f));
        EditorGUI.DrawRect(new Rect(rect.x,rect.y,3,rect.height),color);
        GUI.Label(new Rect(rect.x+8,rect.y+3,size.x,size.y-6),content,style);
        Handles.EndGUI();
    }

    //void OnSceneGUI()
    //{
    //    var q=(ParkQuest)target;
    //    if(targets.Length!=1 || !q.showTreasureGizmos || !q.isActiveAndEnabled ||
    //        !SceneView.currentDrawingSceneView.drawGizmos)return;
    //    serializedObject.Update();
    //    Vector3 center=Center(q);
    //    void Adjust(string field,string label,float radius,Vector3 axis,Color color,float min)
    //    {
    //        Vector3 point=center+axis*radius;
    //        float size=HandleUtility.GetHandleSize(point);
    //        using(new Handles.DrawingScope(color))
    //        {
    //            EditorGUI.BeginChangeCheck();
    //            var moved=Handles.Slider(point,axis,size*.085f,Handles.DotHandleCap,.05f);
    //            if(EditorGUI.EndChangeCheck())
    //            {
    //                float value=Mathf.Max(min,Vector3.Dot(moved-center,axis));
    //                if(field==nameof(q.stoneRadius))
    //                    value=Mathf.Min(value,Mathf.Min(q.hitRadius,q.faultRadius)-.1f);
    //                serializedObject.FindProperty(field).floatValue=value;
    //            }
    //        }
    //        DrawTag(point,axis,$"{label}  {radius:0.##} m",color);
    //    }
    //    Adjust(nameof(q.signalRadius),"探测",q.signalRadius,Vector3.forward,Signal,.5f);
    //    Adjust(nameof(q.faultRadius),"故障",q.faultRadius,Vector3.right,Fault,.5f);
    //    Adjust(nameof(q.hitRadius),"找到",q.hitRadius,Vector3.back,Hit,.5f);
    //    Adjust(nameof(q.stoneRadius),"阻挡",q.StoneClearance,Vector3.left,Stone,0);
    //    serializedObject.ApplyModifiedProperties();
    //}
}

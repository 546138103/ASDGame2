using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
using System.Linq;
using System.Collections.Generic;

// Assets/Music/TTS is outside Resources. Bake the matching clips into the player
// without touching the saved scene or requiring manual Inspector assignments.
sealed class ParkThoughtAudioBuild : UnityEditor.Build.IProcessSceneWithReport
{
    public int callbackOrder=>0;
    public void OnProcessScene(Scene scene,UnityEditor.Build.Reporting.BuildReport report)
    {
        if(report==null)return;
        foreach(var root in scene.GetRootGameObjects())
            foreach(var quest in root.GetComponentsInChildren<ParkQuest>(true))quest.CollectThoughtAudio();
    }
}

static class ParkSetup
{
    [MenuItem("Park Quest/绑定商人与标签挂点")]
    static void BindMerchants()
    {
        var scene=SceneManager.GetActiveScene();
        if(Application.isPlaying || scene.path!=ParkAtlas.ScenePath)return;
        var objects=scene.GetRootGameObjects().SelectMany(root=>root.GetComponentsInChildren<Transform>(true)).ToArray();
        var q=objects.Select(t=>t.GetComponent<ParkQuest>()).FirstOrDefault(p=>p);
        if(!q)return;
        Transform Resolve(Transform current,string id)=>current ? current : objects.FirstOrDefault(t=>t.name==id);
        var shop=Resolve(q.shopMerchant.npc,"Character_73");
        var trader=Resolve(q.traderMerchant.npc,"Character_79");
        var gazebo=Resolve(q.merchantGazebo,"SM_Env_Gazebo_01");
        if(!shop || !trader || !gazebo)
        {
            Debug.LogWarning("请先在 Park Quest 中指定探险家哥哥、蟋蟀商人和凉亭。",q);
            return;
        }

        const string action="绑定商人与标签挂点";
        Undo.IncrementCurrentGroup();
        int group=Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName(action);
        void Bind(ParkQuest.Merchant merchant,Transform npc)
        {
            merchant.npc=npc;
            if(merchant.labelAnchor && merchant.labelAnchor.IsChildOf(npc))return;
            var anchor=npc.Find("LabelAnchor");
            if(!anchor)
            {
                var top=npc.GetComponentsInChildren<Renderer>().Where(r=>r.enabled)
                    .Select(r=>r.bounds.max.y).DefaultIfEmpty(npc.position.y+1f).Max();
                anchor=new GameObject("LabelAnchor").transform;
                Undo.RegisterCreatedObjectUndo(anchor.gameObject,action);
                Undo.SetTransformParent(anchor,npc,action);
                Undo.RecordObject(anchor,action);
                anchor.localRotation=Quaternion.identity;
                anchor.localScale=Vector3.one;
                anchor.position=new Vector3(npc.position.x,top+.28f,npc.position.z);
            }
            merchant.labelAnchor=anchor;
        }
        Undo.RegisterCompleteObjectUndo(q,action);
        Bind(q.shopMerchant,shop);
        Bind(q.traderMerchant,trader);
        q.merchantGazebo=gazebo;
        if(PrefabUtility.IsPartOfPrefabInstance(q))PrefabUtility.RecordPrefabInstancePropertyModifications(q);
        Undo.CollapseUndoOperations(group);
        EditorSceneManager.MarkSceneDirty(scene);
        SceneView.RepaintAll();
    }

    [MenuItem("Park Quest/配置 Main 场景")]
    static void Install()
    {
        var scene=SceneManager.GetActiveScene();
        if(Application.isPlaying || scene.path!=ParkAtlas.ScenePath)return;
        var p=GameObject.Find("player");var l=GameObject.Find("Character_92");var m=GameObject.Find("Character_44");
        if(!p || !l || !m || !Camera.main){Debug.LogError("[Park] Check active Main and cast");return;}
        var q=Object.FindFirstObjectByType<ParkQuest>();
        if(!q)
        {
            var root=new GameObject("公园寻宝大冒险  |  Park Quest");
            Undo.RegisterCreatedObjectUndo(root,"Park Quest");
            q=Undo.AddComponent<ParkQuest>(root);
        }
        Undo.RecordObject(q,"Bind cast");
        q.view=Camera.main;q.player=p.transform;q.le=l.transform;q.mei=m.transform;
        var actors=new[]{q.player,q.le,q.mei};
        for(int i=0;i<3;i++)
        {
            Undo.RecordObject(actors[i],"Set start");
            actors[i].SetPositionAndRotation(new Vector3(q.start.x+(i==0?0:i==1?1.16f:-1.16f),.04f,q.start.y-(i==0?0:.54f)),Quaternion.Euler(0,180,0));
            PrefabUtility.RecordPrefabInstancePropertyModifications(actors[i]);
        }
        ParkCameraSetup.Configure(q);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        var list=new List<EditorBuildSettingsScene>{new(scene.path,true)};
        list.AddRange(EditorBuildSettings.scenes.Where(s=>s.path!=scene.path));
        EditorBuildSettings.scenes=list.ToArray();
        AssetDatabase.SaveAssets();
        Selection.activeGameObject=q.gameObject;
        Debug.Log("[Park] Bound Main with three actors. "+GraphicsSettingsName());
    }
    static string GraphicsSettingsName()=>UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline?.name;
}

using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
using System.Linq;
using System.Collections.Generic;

static class ParkSetup
{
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
        Undo.RecordObjects(new Object[]{q.view.transform,q.view},"Frame park");
        q.view.transform.SetPositionAndRotation(q.player.position+new Vector3(0,4.78f,-6.1f),Quaternion.Euler(33,0,0));
        q.view.fieldOfView=43;q.view.orthographic=false;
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

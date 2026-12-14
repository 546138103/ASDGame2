using Unity.Cinemachine;
using Unity.Cinemachine.TargetTracking;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

internal static class ParkCameraSetup
{
    [MenuItem("Park Quest/绑定 Cinemachine 跟随相机")]
    static void Bind()
    {
        var scene=SceneManager.GetActiveScene();
        if(scene.path!=ParkAtlas.ScenePath || EditorApplication.isPlayingOrWillChangePlaymode)return;
        var q=Object.FindFirstObjectByType<ParkQuest>();
        if(!q || !q.view || !q.player)return;
        Configure(q);
        EditorSceneManager.MarkSceneDirty(scene);
    }

    public static void Configure(ParkQuest q)
    {
        if(!q.view.TryGetComponent<CinemachineBrain>(out var brain))
        {
            brain=Undo.AddComponent<CinemachineBrain>(q.view.gameObject);
            brain.UpdateMethod=CinemachineBrain.UpdateMethods.LateUpdate;
            brain.BlendUpdateMethod=CinemachineBrain.BrainUpdateMethods.LateUpdate;
        }
        if(!q.cameraTarget)
        {
            Undo.RecordObject(q,"Bind camera anchor");
            var anchor=new GameObject("Camera Target · 行进方向");
            Undo.RegisterCreatedObjectUndo(anchor,"Camera target");
            q.cameraTarget=anchor.transform;
            anchor.transform.position=q.player.position+Vector3.up*q.cameraTargetHeight;
            EditorUtility.SetDirty(q);
        }

        var existing=GameObject.Find("CM · 小队跟随");
        var cam=existing ? existing.GetComponent<CinemachineCamera>() : null;
        if(!cam)
        {
            var go=new GameObject("CM · 小队跟随");
            go.SetActive(false);
            Undo.RegisterCreatedObjectUndo(go,"Cinemachine follow");
            cam=Undo.AddComponent<CinemachineCamera>(go);
            cam.Lens.FieldOfView=43;
            cam.Lens.NearClipPlane=.08f;
            cam.Lens.FarClipPlane=95;
            go.transform.SetPositionAndRotation(q.cameraTarget.position+Vector3.back*3.1f,Quaternion.identity);
            var follow=Undo.AddComponent<CinemachineFollow>(go);
            follow.FollowOffset=new Vector3(0,0,-3.1f);
            follow.TrackerSettings.BindingMode=BindingMode.LockToTargetWithWorldUp;
            follow.TrackerSettings.PositionDamping=Vector3.zero;
            follow.TrackerSettings.RotationDamping=Vector3.zero;
            Undo.AddComponent<CinemachineHardLookAt>(go);
            cam.Follow=q.cameraTarget;
            go.SetActive(true);
        }
        else if(cam.Follow!=q.cameraTarget)
        {
            Undo.RecordObject(cam,"Bind Cinemachine target");
            cam.Follow=q.cameraTarget;
        }
        Selection.activeGameObject=cam.gameObject;
    }
}

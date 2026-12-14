using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using System.Linq;
using System;

[InitializeOnLoad]
static class ParkChecks
{
    const string Flag="ParkQuest.Checks";
    static ParkChecks()
    {
        EditorApplication.playModeStateChanged+=OnPlay;
        EditorApplication.delayCall+=RunOnce;
    }
    static void RunOnce()
    {
        if(!EditorApplication.isPlayingOrWillChangePlaymode && SceneManager.GetActiveScene().path==ParkAtlas.ScenePath && !SessionState.GetBool("ParkQuest.FirstCheck",false))
        {
            SessionState.SetBool("ParkQuest.FirstCheck",true);
            var scene=SceneManager.GetActiveScene();
            var q=UnityEngine.Object.FindFirstObjectByType<ParkQuest>();
            if(!q || scene.isDirty){ Debug.LogWarning("[Park] scene dirty or not bound");return; }
            EditorUtility.SetDirty(q);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            var list=EditorBuildSettings.scenes.Where(x=>x.path!=scene.path).ToList();
            list.Insert(0,new EditorBuildSettingsScene(scene.path,true));
            EditorBuildSettings.scenes=list.ToArray();
            AssetDatabase.SaveAssets();
            Check();
        }
    }
    [MenuItem("Park Quest/运行流程自检")]
    static void Check()
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode || SceneManager.GetActiveScene().path!=ParkAtlas.ScenePath)return;
        SessionState.SetBool(Flag,true);
        EditorApplication.isPlaying=true;
    }
    static void OnPlay(PlayModeStateChange state)
    {
        if(state==PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Flag,false))
            EditorApplication.update+=Run;
    }
    static void Run()
    {
        if(!EditorApplication.isPlaying || Time.timeSinceLevelLoad<.8f)return;
        EditorApplication.update-=Run;
        SessionState.EraseBool(Flag);
        try
        {
            var q=UnityEngine.Object.FindFirstObjectByType<ParkQuest>();
            q.VerifyRoute();
            using var task=ParkHands.CreateTask();
            var tex=new Texture2D(128,128,TextureFormat.RGBA32,false);
            try
            {
                using var frame=new Mediapipe.Image(Mediapipe.ImageFormat.Types.Format.Srgba,tex);
                var result=Mediapipe.Tasks.Vision.HandLandmarker.HandLandmarkerResult.Alloc(1);
                task.TryDetectForVideo(frame,1,null,ref result);
                Debug.Log("[Park] PASS MediaPipe 0.15 CPU frame");
            }
            finally { UnityEngine.Object.Destroy(tex); }
        }
        catch(Exception e){Debug.LogException(e);}
        EditorApplication.isPlaying=false;
    }
}

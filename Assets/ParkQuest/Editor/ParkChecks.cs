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
    [MenuItem("Park Quest/体感移动自检（无需摄像头）")]
    static void CheckPose()
    {
        var settings=new ParkPoseSettings();
        var motion=new ParkPoseMotion();
        int frame=0;
        void Feed(int count,float angle,float lift,float confidence=.95f)
        {
            for(int i=0;i<count;i++)motion.Sample(settings,frame++*.05f,5+angle,.01f+lift,confidence);
        }
        void Check(bool ok,string step)
        {
            if(!ok)throw new InvalidOperationException("[Park] 体感自检失败 · "+step);
        }
        var panel=Resources.Load<ParkPosePanel>("Park/PoseCalibration");
        Check(panel && panel.start && panel.cancel && panel.finish && panel.preview && panel.modal &&
            panel.largeSlot && panel.miniSlot && panel.progress && panel.skeleton &&
            panel.skeleton.kind==ParkShape.Kind.Pose && panel.status && panel.percent && panel.empty,"校准面板绑定");
        var body=new ParkPoseFrame{visible=true};
        for(int i=0;i<body.points.Length;i++)body.points[i]=new Vector3(.5f,.5f,.95f);
        Check(body.Missing(settings.confidence)==null,"全身入镜");
        body.points[27]=default;
        Check(body.Missing(settings.confidence)!=null,"脚踝缺失");
        body.Clear();
        Check(!body.visible && body.Missing(settings.confidence)!=null,"清除骨架");
        Feed(12,0,0);
        Check(!motion.Calibrated && motion.CalibrationProgress>0 && motion.CalibrationProgress<1,"站稳进度");
        motion.Stop();
        Check(motion.CalibrationProgress==0,"中断后重新计时");
        Feed(30,0,0);
        Check(motion.CalibrationProgress==1,"校准就绪");
        Feed(8,6,.04f);
        Check(motion.Calibrated && !motion.Walking && motion.TurnRate==0,"站立与死区");
        Feed(16,0,.23f);
        Check(!motion.Walking,"单腿停留");
        Feed(5,0,0);
        Feed(5,0,-.22f);
        Check(motion.Walking,"交替踏步");
        Feed(4,0,0);
        Feed(6,40,.23f);
        Check(motion.Walking && motion.TurnRate>85,"边走边右转");
        Feed(16,-40,.23f);
        Check(!motion.Walking && motion.TurnRate< -85,"停步并左转");
        settings.invertTurn=true;
        Feed(1,-40,.23f);
        Check(motion.TurnRate>85,"反转方向");
        Feed(1,-40,.23f,.2f);
        Check(!motion.Tracking && !motion.Walking && motion.TurnRate==0,"关键点丢失");
        Feed(5,40,.23f);
        Feed(5,40,-.23f);
        Check(motion.Walking,"恢复追踪");
        motion.Tick(settings,frame*.05f+settings.timeout);
        Check(!motion.Walking && motion.TurnRate==0,"画面超时");
        motion.ResetCalibration();
        Check(!motion.Calibrated,"重新校准");
        Debug.Log("[Park] PASS 体感移动自检");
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

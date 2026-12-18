using System;
using UnityEngine;

public sealed partial class ParkQuest
{
    [Header("体感移动 · 探索时 F3 切换，R 重新校准")]
    [Tooltip("使用任务输入中的 Camera Index。正对镜头站好，画面需包含肩、髋和膝盖。退出后恢复原来的视角选择。")]
    public bool poseMovement;
    public ParkPoseSettings poseSettings=new();
    public bool showPoseValues;

    readonly ParkWebcam webcam=new();
    readonly ParkPoseMotion poseMotion=new();
    ParkPoseCamera poseCamera;
    bool poseActive;
    int poseDevice;
    float previousPitch;
    bool previousCursorFree;

    public string PoseStatus
    {
        get
        {
            if(!poseActive)return "体感未开启";
            if(mode!=Mode.Walk || MenuOpen || !Application.isFocused)return "体感暂停";
            if(poseCamera==null)return "体感相机启动中";
            if(!poseMotion.Tracking)return "请让肩膀、髋部和膝盖入镜";
            if(!poseMotion.Calibrated)return "请正对镜头，站稳校准";
            return poseMotion.Walking ? "踏步前进中    R 校准" : "交替踏步前进，转肩转向    R 校准";
        }
    }
    string PoseHint => showPoseValues && poseMotion.Tracking && poseMotion.Calibrated ? PoseReadings : PoseStatus;
    public string PoseReadings => $"肩 {poseMotion.ShoulderAngle:F1}°   膝 {poseMotion.KneeLift:F2}   置信 {poseMotion.Confidence:F2}";
    public void CalibratePose()=>poseMotion.ResetCalibration();

    void SyncPoseMode()
    {
        if(poseMovement && !eyes)
        {
            poseMovement=false;
            Note("第一人称相机不可用，请使用键鼠");
        }
        if(poseMovement==poseActive)return;
        poseActive=poseMovement;
        poseMotion.ResetCalibration();
        if(poseActive)
        {
            previousPitch=eyePitch;
            previousCursorFree=cursorFree;
            CaptureLook(false);
            SetEyeView(true);
            eyePitch=6f;
        }
        else
        {
            StopPoseCapture(false);
            SetEyeView(firstPerson);
            if(firstPerson)eyePitch=previousPitch;
            cursorFree=previousCursorFree;
            skipLookDelta=true;
        }
    }

    void StopPoseCapture(bool keepCamera)
    {
        poseMotion.Stop();
        var session=poseCamera;
        poseCamera=null;
        try { session?.Dispose(); }
        catch(Exception e) { Debug.LogWarning("关闭体感识别时出错。"+e.Message,this); }
        finally { if(!keepCamera)webcam.Dispose(); }
    }

    void MoveByPose(float dt)
    {
        if(!Application.isFocused || !InFirstPerson)
        {
            StopPoseCapture(false);
            return;
        }
        if(Input.GetKeyDown(KeyCode.R))CalibratePose();
        if(poseCamera!=null && poseDevice!=cameraIndex)
        {
            StopPoseCapture(false);
            CalibratePose();
        }
        try
        {
            if(poseCamera==null)
            {
                poseDevice=cameraIndex;
                webcam.Open(cameraIndex);
                poseCamera=new ParkPoseCamera(Time.realtimeSinceStartup);
            }
            poseCamera.Poll(webcam,poseMotion,poseSettings,Time.realtimeSinceStartup);
        }
        catch(Exception e)
        {
            Debug.LogWarning("体感移动已暂停，已恢复键鼠。"+e.Message,this);
            poseMovement=false;
            SyncPoseMode();
            Note("体感相机不可用，已恢复键鼠。按 F3 重试");
            return;
        }
        ApplyPoseMotion(dt);
    }

    void ApplyPoseMotion(float dt)
    {
        eyeYaw=Mathf.Repeat(eyeYaw+poseMotion.TurnRate*dt,360f);
        MoveInDirection(poseMotion.Walking?Vector2.up:Vector2.zero,dt);
    }
}

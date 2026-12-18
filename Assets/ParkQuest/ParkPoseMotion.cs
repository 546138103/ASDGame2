using System;
using UnityEngine;

[Serializable]
public sealed class ParkPoseSettings
{
    [Header("识别与校准")]
    [InspectorName("每秒检测次数"),Range(8,30)] public int sampleRate=18;
    [InspectorName("关键点最低置信度"),Range(.1f,.95f)] public float confidence=.55f;
    [InspectorName("丢帧停步时间（秒）"),Range(.15f,.8f)] public float timeout=.32f;
    [InspectorName("站立校准时间（秒）"),Range(.4f,4)] public float calibration=1.2f;
    [InspectorName("动作平滑时间（秒）"),Range(0,.25f)] public float smoothing=.065f;
    [Header("原地踏步")]
    [Tooltip("左右大腿垂直高度差除以肩到髋的高度。数值越小越容易触发。")]
    [InspectorName("抬膝阈值"),Range(.025f,.45f)] public float lift=.105f;
    [InspectorName("最短换腿间隔（秒）"),Range(.08f,.5f)] public float minInterval=.17f;
    [InspectorName("最长换腿间隔（秒）"),Range(.5f,2)] public float maxInterval=1.1f;
    [InspectorName("末步后保持前进（秒）"),Range(.15f,1.3f)] public float strideHold=.58f;
    [InspectorName("前进速度倍率"),Range(.2f,2)] public float speedScale=1f;
    [Header("肩膀转向")]
    [InspectorName("转向死区（度）"),Range(0,25)] public float deadZone=10;
    [InspectorName("满速转肩角度（度）"),Range(15,65)] public float fullTurn=35;
    [InspectorName("最大转速（度/秒）"),Range(10,180)] public float turnSpeed=90;
    [InspectorName("反转左右方向")] public bool invertTurn;
}

// Detector samples arrive more slowly than Update. All timing uses seconds, not frame counts.
public sealed class ParkPoseMotion
{
    public bool Calibrated { get; private set; }
    public float CalibrationProgress { get; private set; }
    public bool Tracking { get; private set; }
    public bool Walking { get; private set; }
    public float ShoulderAngle { get; private set; }
    public float KneeLift { get; private set; }
    public float TurnRate { get; private set; }
    public float Confidence { get; private set; }

    float neutralAngle,neutralLift,calibrationStart,lastSample,lastStep;
    int calibrationCount,lastLeg,raisedLeg;

    public void ResetCalibration()
    {
        Calibrated=false;
        Stop();
    }

    public void Stop()
    {
        Tracking=Walking=false;
        CalibrationProgress=Calibrated?1:0;
        ShoulderAngle=KneeLift=TurnRate=Confidence=0;
        lastLeg=raisedLeg=calibrationCount=0;
    }

    public void Tick(ParkPoseSettings settings,float now)
    {
        if(Tracking && now-lastSample>settings.timeout)Stop();
        if(now-lastStep>settings.strideHold)Walking=false;
    }

    public void Sample(ParkPoseSettings s,float time,float angle,float lift,float confidence)
    {
        Tick(s,time);
        if(!(confidence>=s.confidence) || !(Mathf.Abs(angle)<85) || !(Mathf.Abs(lift)<2))
        {
            Stop();
            Confidence=confidence;
            return;
        }
        float dt=time-lastSample;
        bool first=!Tracking;
        lastSample=time;
        Tracking=true;
        Confidence=confidence;
        if(!Calibrated)
        {
            // Require a continuous standing interval. Restart the average if the player moves.
            if(calibrationCount==0 || Mathf.Abs(angle-neutralAngle)>8 || Mathf.Abs(lift-neutralLift)>s.lift)
            {
                calibrationStart=time;
                calibrationCount=0;
            }
            ++calibrationCount;
            neutralAngle+=(angle-neutralAngle)/calibrationCount;
            neutralLift+=(lift-neutralLift)/calibrationCount;
            Calibrated=calibrationCount>=4 && time-calibrationStart>=s.calibration;
            CalibrationProgress=Calibrated ? 1 : Mathf.Clamp((time-calibrationStart)/s.calibration,0,.99f);
            return;
        }

        float blend=first || s.smoothing<=0 ? 1 : 1-Mathf.Exp(-dt/s.smoothing);
        ShoulderAngle=Mathf.Lerp(ShoulderAngle,angle-neutralAngle,blend);
        KneeLift=Mathf.Lerp(KneeLift,lift-neutralLift,blend);
        float amount=Mathf.InverseLerp(s.deadZone,Mathf.Max(s.deadZone+1,s.fullTurn),Mathf.Abs(ShoulderAngle));
        TurnRate=Mathf.Sign(ShoulderAngle)*amount*s.turnSpeed*(s.invertTurn?-1:1);

        // Hysteresis prevents a held knee from generating new steps.
        if(Mathf.Abs(KneeLift)<s.lift*.5f)raisedLeg=0;
        if(Mathf.Abs(KneeLift)<s.lift)return;
        int leg=KneeLift>0?1:-1;
        if(leg==raisedLeg)return;
        raisedLeg=leg;
        float interval=time-lastStep;
        if(lastLeg!=0 && interval<s.minInterval)return;
        Walking=lastLeg==-leg && interval<=s.maxInterval;
        lastLeg=leg;
        lastStep=time;
    }
}

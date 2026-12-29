using System;
using System.IO;
using Mediapipe.Tasks.Core;
using Mediapipe.Tasks.Vision.Core;
using Mediapipe.Tasks.Vision.PoseLandmarker;
using UnityEngine;

// x/y are normalized camera coordinates. z stores confidence, not depth.
public sealed class ParkPoseFrame
{
    public readonly Vector3[] points=new Vector3[33];
    public float aspect=4f/3;
    public bool visible;
    public int revision;
    public void Clear()
    {
        if(!visible)return;
        visible=false;
        revision++;
    }

    public string Missing(float threshold)
    {
        if(!visible)return "请站到镜头前";
        // The face and extremities can be less certain than the six movement landmarks.
        float edge=threshold*.65f;
        if(points[0].z<edge)return "请让头部进入画面";
        if(points[11].z<threshold || points[12].z<threshold)return "请面向镜头，露出双肩";
        if(points[23].z<threshold || points[24].z<threshold)return "请让腰部进入画面";
        if(points[25].z<threshold || points[26].z<threshold)return "请让双膝进入画面";
        if(points[27].z<edge || points[28].z<edge)return "往后站一点，露出双脚";
        if(points[13].z<edge || points[14].z<edge || points[15].z<edge || points[16].z<edge)
            return "双臂自然放在身体两侧";
        return null;
    }
}

// Each capture session owns its callback. No Unity objects are touched on the native thread.
sealed class ParkPoseCamera : IDisposable
{
    readonly object sync=new();
    readonly PoseLandmarker detector;
    readonly float opened;
    float sent,next,lastReply;
    long stamp;
    bool pending,ready;
    float angle,lift,confidence;
    readonly Vector3[] incoming=new Vector3[33];
    bool hasPoints;
    float aspect;

    public ParkPoseCamera(float now)
    {
        opened=now;
        byte[] model=File.ReadAllBytes(Path.Combine(Application.streamingAssetsPath,"pose_landmarker_lite.bytes"));
        detector=PoseLandmarker.CreateFromOptions(new PoseLandmarkerOptions(
            new BaseOptions(modelAssetBuffer:model),RunningMode.LIVE_STREAM,
            numPoses:1,outputSegmentationMasks:false,resultCallback:OnResult));
    }

    void OnResult(PoseLandmarkerResult result,Mediapipe.Image image,long timestamp)
    {
        lock(sync)
        {
            if(!pending || timestamp!=stamp)return;
            pending=false;
            ready=true;
            angle=lift=confidence=0;
            hasPoints=false;
            if(result.poseLandmarks==null || result.poseLandmarks.Count==0)return;
            var points=result.poseLandmarks[0].landmarks;
            if(points==null || points.Count<incoming.Length)return;
            for(int i=0;i<incoming.Length;i++)
            {
                var p=points[i];
                float quality=Math.Min(p.visibility??1f,p.presence??1f);
                incoming[i]=p.x>=0 && p.x<=1 && p.y>=0 && p.y<=1 && quality>0
                    ? new Vector3(p.x,p.y,quality) : default;
            }
            hasPoints=true;
            if(result.poseWorldLandmarks==null || result.poseWorldLandmarks.Count==0)return;
            var world=result.poseWorldLandmarks[0].landmarks;
            if(world==null || world.Count<13)return;
            float torso=(points[23].y+points[24].y-points[11].y-points[12].y)*.5f;
            var left=world[11];
            var right=world[12];
            if(torso<.06f || Math.Abs(left.x-right.x)<.04f)return;
            // Unmirrored camera: right shoulder farther from the lens means turn right.
            angle=(float)(Math.Atan2(right.z-left.z,Math.Abs(left.x-right.x))*180/Math.PI);
            lift=((points[23].y-points[25].y)-(points[24].y-points[26].y))/torso;
            confidence=Math.Min(Math.Min(incoming[11].z,incoming[12].z),
                Math.Min(Math.Min(incoming[23].z,incoming[24].z),Math.Min(incoming[25].z,incoming[26].z)));
        }
    }

    public void Poll(ParkWebcam camera,ParkPoseMotion motion,ParkPoseSettings settings,ParkPoseFrame skeleton,float now)
    {
        // Image uses the texture's memory. Don't overwrite it before the result arrives.
        lock(sync)
        {
            if(ready)
            {
                ready=false;
                camera.ReportPose(hasPoints,incoming);
                lastReply=sent;
                if(now-sent<=settings.timeout)
                {
                    skeleton.visible=hasPoints;
                    skeleton.aspect=aspect;
                    skeleton.revision++;
                    if(hasPoints)Array.Copy(incoming,skeleton.points,incoming.Length);
                    if(!motion.Calibrated && skeleton.Missing(settings.confidence)!=null)motion.Stop();
                    else motion.Sample(settings,sent,angle,lift,confidence);
                }
                else skeleton.Clear();
            }
            if(now-lastReply>settings.timeout)skeleton.Clear();
            motion.Tick(settings,now);
            if(now-Math.Max(opened,lastReply)>6f)throw new TimeoutException("摄像头或姿态识别无响应");
            if(pending || now<next || !camera.Ready)return;
            sent=now;
            next=now+1f/settings.sampleRate;
            stamp=Math.Max(stamp+1,(long)(Time.realtimeSinceStartupAsDouble*1000));
            pending=true;
        }
        var texture=camera.Read(false);
        aspect=(float)texture.width/texture.height;
        using var frame=new Mediapipe.Image(Mediapipe.ImageFormat.Types.Format.Srgba,texture);
        detector.DetectAsync(frame,stamp);
    }

    public void Dispose()=>((IDisposable)detector).Dispose();
}

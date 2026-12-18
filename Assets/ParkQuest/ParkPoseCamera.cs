using System;
using System.IO;
using Mediapipe.Tasks.Core;
using Mediapipe.Tasks.Vision.Core;
using Mediapipe.Tasks.Vision.PoseLandmarker;
using UnityEngine;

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
            if(result.poseLandmarks==null || result.poseLandmarks.Count==0 ||
                result.poseWorldLandmarks==null || result.poseWorldLandmarks.Count==0)return;
            var points=result.poseLandmarks[0].landmarks;
            var world=result.poseWorldLandmarks[0].landmarks;
            if(points==null || world==null || points.Count<27 || world.Count<13)return;
            float Quality(int i)
            {
                var p=points[i];
                if(p.x<0 || p.x>1 || p.y<0 || p.y>1)return 0;
                return Math.Min(p.visibility??1f,p.presence??1f);
            }
            float torso=(points[23].y+points[24].y-points[11].y-points[12].y)*.5f;
            var left=world[11];
            var right=world[12];
            if(torso<.06f || Math.Abs(left.x-right.x)<.04f)return;
            // Unmirrored camera: right shoulder farther from the lens means turn right.
            angle=(float)(Math.Atan2(right.z-left.z,Math.Abs(left.x-right.x))*180/Math.PI);
            lift=((points[23].y-points[25].y)-(points[24].y-points[26].y))/torso;
            confidence=Math.Min(Math.Min(Quality(11),Quality(12)),
                Math.Min(Math.Min(Quality(23),Quality(24)),Math.Min(Quality(25),Quality(26))));
        }
    }

    public void Poll(ParkWebcam camera,ParkPoseMotion motion,ParkPoseSettings settings,float now)
    {
        // Image uses the texture's memory. Don't overwrite it before the result arrives.
        lock(sync)
        {
            if(ready)
            {
                ready=false;
                lastReply=now;
                if(now-sent<=settings.timeout)motion.Sample(settings,sent,angle,lift,confidence);
            }
            motion.Tick(settings,now);
            if(now-Math.Max(opened,lastReply)>6f)throw new TimeoutException("摄像头或姿态识别无响应");
            if(pending || now<next || !camera.Ready)return;
            sent=now;
            next=now+1f/settings.sampleRate;
            stamp=Math.Max(stamp+1,(long)(Time.realtimeSinceStartupAsDouble*1000));
            pending=true;
        }
        using var frame=new Mediapipe.Image(Mediapipe.ImageFormat.Types.Format.Srgba,camera.Read(false));
        detector.DetectAsync(frame,stamp);
    }

    public void Dispose()=>((IDisposable)detector).Dispose();
}

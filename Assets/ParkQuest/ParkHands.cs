using System;
using System.IO;
using UnityEngine;
using Mediapipe.Tasks.Core;
using Mediapipe.Tasks.Vision.Core;
using Mediapipe.Tasks.Vision.HandLandmarker;

// Uses the same HandLandmarker task and 21 landmarks as the 0.15 sample.
// Input stays in memory. No camera frames are displayed or saved.
public sealed class ParkHands : IDisposable
{
    public readonly Vector2[] joints = new Vector2[21];
    public Vector2 cursor { get; private set; }
    public bool closed { get; private set; }
    public bool visible { get; private set; }
    public string status { get; private set; } = "鼠标";
    WebCamTexture camera;
    Texture2D buffer;
    Color32[] pixels;
    HandLandmarker task;
    HandLandmarkerResult result;
    float lastSeen, next, started;
    long stamp;

    public static HandLandmarker CreateTask()
    {
        var model = File.ReadAllBytes(Path.Combine(Application.streamingAssetsPath,"hand_landmarker.bytes"));
        return HandLandmarker.CreateFromOptions(new HandLandmarkerOptions(
            new BaseOptions(modelAssetBuffer:model), RunningMode.VIDEO, numHands:1));
    }

    public void Open(int index)
    {
        Dispose();
        try
        {
            var devices = WebCamTexture.devices;
            if (devices.Length == 0) { status="无相机 · 鼠标"; return; }
            camera = new WebCamTexture(devices[Mathf.Clamp(index,0,devices.Length-1)].name,640,480,30);
            camera.Play();
            status="相机启动中";
            started=Time.realtimeSinceStartup;
            next=lastSeen=0;
        }
        catch(Exception e) { Fail(e); }
    }

    public void Poll()
    {
        if (!camera) return;
        float now=Time.realtimeSinceStartup;
        if(now-lastSeen>.32f) visible=closed=false;
        if(!visible && now-started>5) status="未见手 · 可用鼠标";
        if(now<next || !camera.didUpdateThisFrame || camera.width<=16) return;
        next=now+.033f;
        try
        {
            int w=camera.width,h=camera.height;
            if(task==null)
            {
                task=CreateTask();
                result=HandLandmarkerResult.Alloc(1);
            }
            if(!buffer || buffer.width!=w || buffer.height!=h)
            {
                if(buffer) UnityEngine.Object.Destroy(buffer);
                buffer=new Texture2D(w,h,TextureFormat.RGBA32,false);
                pixels=new Color32[w*h];
            }
            camera.GetPixels32(pixels);
            // Unity starts at the bottom left. Mirror X for a self-facing cursor.
            if(camera.videoVerticallyMirrored)
                for(int i=0;i<h;i++) Array.Reverse(pixels,i*w,w);
            else Array.Reverse(pixels);
            buffer.SetPixels32(pixels);
            using var image=new Mediapipe.Image(Mediapipe.ImageFormat.Types.Format.Srgba,buffer);
            stamp=Math.Max(stamp+1,(long)(Time.realtimeSinceStartupAsDouble*1000));
            if(!task.TryDetectForVideo(image,stamp,null,ref result) || result.handLandmarks.Count==0) return;
            var lm=result.handLandmarks[0].landmarks;
            if(lm.Count!=21) return;
            Vector2 P(int i)=>new(lm[i].x*w,lm[i].y*h);
            float span=Mathf.Max(1,Vector2.Distance(P(5),P(17)));
            float pinch=Vector2.Distance(P(4),P(8))/span;
            int folded=0;
            for(int i=8;i<=20;i+=4)
                if(Vector2.Distance(P(i),P(0))<Vector2.Distance(P(i-2),P(0))*(closed?1.15f:1f)) folded++;
            closed=pinch<(closed?.52f:.31f) || folded>=3;
            for(int i=0;i<21;i++)
            {
                Vector2 q=new((lm[i].x-.5f)*1.44f+.5f,(lm[i].y-.5f)*1.44f+.5f);
                joints[i]=visible?Vector2.Lerp(joints[i],q,.65f):q;
            }
            cursor=(joints[5]+joints[17]+joints[9]+joints[0])*.25f;
            visible=true;
            lastSeen=now;
            status=closed?"已握住":"手掌已识别";
        }
        catch(Exception e) { Fail(e); }
    }

    void Fail(Exception e)
    {
        Debug.LogWarning("手势识别已暂停，可用鼠标。"+e.Message);
        Dispose();
        status="相机不可用 · 鼠标";
    }

    public void Dispose()
    {
        if(camera) { camera.Stop(); UnityEngine.Object.Destroy(camera); camera=null; }
        if(buffer) { UnityEngine.Object.Destroy(buffer); buffer=null; }
        (task as IDisposable)?.Dispose(); task=null;
        pixels=null;
        visible=closed=false;
        status="鼠标";
    }
}


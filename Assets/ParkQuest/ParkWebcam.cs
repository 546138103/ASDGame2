using System;
using UnityEngine;

// One capture device for exploration and minigames. Only one detector reads it at a time.
public sealed class ParkWebcam : IDisposable
{
    WebCamTexture camera;
    Color32[] pixels;
    Texture2D buffer;
    int index;
#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
    readonly ParkCameraShare shared=new();
    bool usingShare;
#endif
    public bool Ready
    {
        get
        {
#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
            bool updated=shared.Poll();
            if(shared.Active)
            {
                if(!usingShare)
                {
                    ReleaseDevice();
                    usingShare=true;
                    Debug.Log("摄像头切换到 EyeTrack10Hz 共享画面");
                }
                return updated;
            }
            if(usingShare)
            {
                usingShare=false;
                try { OpenDevice(); }
                catch(Exception e) { Debug.LogWarning("恢复本机摄像头失败。"+e.Message); }
            }
#endif
            return camera && camera.didUpdateThisFrame && camera.width>16 && camera.height>16;
        }
    }

    public void Open(int device)
    {
#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
        if(usingShare && index==device)return;
#endif
        if(camera && index==device)return;
        Dispose();
        index=device;
#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
        shared.Poll();
        if(shared.Active){usingShare=true;return;}
#endif
        OpenDevice();
    }

    void OpenDevice()
    {
        var devices=WebCamTexture.devices;
        if(devices.Length==0)throw new InvalidOperationException("未找到摄像头");
        camera=new WebCamTexture(devices[Mathf.Clamp(index,0,devices.Length-1)].name,640,480,30);
        camera.Play();
    }

    void EnsureBuffer(int w,int h)
    {
        if(!buffer || buffer.width!=w || buffer.height!=h)
        {
            if(buffer)UnityEngine.Object.Destroy(buffer);
            buffer=new Texture2D(w,h,TextureFormat.RGBA32,false);
            pixels=null;
        }
    }

    public Texture2D Read(bool mirror)
    {
#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
        if(usingShare)
        {
            EnsureBuffer(shared.Width,shared.Height);
            // OpenCV already supplies top-down rows. Only the hand cursor is mirrored.
            if(mirror)shared.MirrorRows();
            buffer.LoadRawTextureData(shared.Rgba);
            return buffer;
        }
#endif
        int w=camera.width,h=camera.height;
        EnsureBuffer(w,h);
        pixels??=new Color32[w*h];
        camera.GetPixels32(pixels);
        // Convert Unity's bottom-up rows to MediaPipe. Mirror only the hand cursor.
        if(!camera.videoVerticallyMirrored)Array.Reverse(pixels);
        if(mirror==camera.videoVerticallyMirrored)
            for(int y=0;y<h;y++)Array.Reverse(pixels,y*w,w);
        buffer.SetPixels32(pixels);
        return buffer;
    }

    internal void ReportPose(bool visible,Vector3[] points)
    {
#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
        if(usingShare)shared.ReportPose(visible,points);
#endif
    }

    void ReleaseDevice()
    {
        if(camera){camera.Stop();UnityEngine.Object.Destroy(camera);camera=null;}
    }

    public void Dispose()
    {
#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
        usingShare=false;
        shared.Dispose();
#endif
        ReleaseDevice();
        if(buffer){UnityEngine.Object.Destroy(buffer);buffer=null;}
        pixels=null;
    }
}

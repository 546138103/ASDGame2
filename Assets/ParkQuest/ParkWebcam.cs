using System;
using UnityEngine;

// One capture device for exploration and minigames. Only one detector reads it at a time.
public sealed class ParkWebcam : IDisposable
{
    WebCamTexture camera;
    Color32[] pixels;
    Texture2D buffer;
    int index;
    public bool Ready => camera && camera.didUpdateThisFrame && camera.width>16 && camera.height>16;

    public void Open(int device)
    {
        if(camera && index==device)return;
        Dispose();
        var devices=WebCamTexture.devices;
        if(devices.Length==0)throw new InvalidOperationException("未找到摄像头");
        index=device;
        camera=new WebCamTexture(devices[Mathf.Clamp(index,0,devices.Length-1)].name,640,480,30);
        camera.Play();
    }

    public Texture2D Read(bool mirror)
    {
        int w=camera.width,h=camera.height;
        if(!buffer || buffer.width!=w || buffer.height!=h)
        {
            if(buffer)UnityEngine.Object.Destroy(buffer);
            buffer=new Texture2D(w,h,TextureFormat.RGBA32,false);
            pixels=new Color32[w*h];
        }
        camera.GetPixels32(pixels);
        // Convert Unity's bottom-up rows to MediaPipe. Mirror only the hand cursor.
        if(!camera.videoVerticallyMirrored)Array.Reverse(pixels);
        if(mirror==camera.videoVerticallyMirrored)
            for(int y=0;y<h;y++)Array.Reverse(pixels,y*w,w);
        buffer.SetPixels32(pixels);
        return buffer;
    }

    public void Dispose()
    {
        if(camera){camera.Stop();UnityEngine.Object.Destroy(camera);camera=null;}
        if(buffer){UnityEngine.Object.Destroy(buffer);buffer=null;}
        pixels=null;
    }
}

#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
using System;
using System.Runtime.InteropServices;

// Same-session Windows mapping owned by EyeTrack10Hz/camera_share.py.
// Only the main thread polls/copies frames. Never wait for the producer in Unity.
internal sealed class ParkCameraShare : IDisposable
{
    const string Name=@"Local\ASDGame2.Camera.v1";
    const int Magic=0x314D4143, PixelOffset=8192, Capacity=PixelOffset+640*480*4;
    IntPtr map,view,gate;
    long retryAt,lastFrame,token;
    public long SourceFrame {get;private set;}
    public long TimestampNs {get;private set;}
    public int Width {get;private set;}
    public int Height {get;private set;}
    public byte[] Rgba {get;private set;}
    public bool Active {get;private set;}
    readonly float[] poseData=new float[33*3];

    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern IntPtr OpenFileMappingW(uint access,bool inherit,string name);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern IntPtr OpenMutexW(uint access,bool inherit,string name);
    [DllImport("kernel32.dll")] static extern IntPtr MapViewOfFile(IntPtr map,uint access,uint high,uint low,UIntPtr size);
    [DllImport("kernel32.dll")] static extern bool UnmapViewOfFile(IntPtr view);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr handle,uint timeout);
    [DllImport("kernel32.dll")] static extern bool ReleaseMutex(IntPtr handle);
    [DllImport("kernel32.dll")] static extern long GetTickCount64();

    bool Attach(long now)
    {
        if(view!=IntPtr.Zero)return true;
        if(now<retryAt)return false;
        retryAt=now+120;
        map=OpenFileMappingW(6,false,Name);
        if(map==IntPtr.Zero)return false;
        gate=OpenMutexW(0x100001,false,Name+".lock");
        if(gate!=IntPtr.Zero)view=MapViewOfFile(map,6,0,0,(UIntPtr)Capacity);
        if(view!=IntPtr.Zero)return true;
        Dispose();
        return false;
    }

    bool Lock()
    {
        if(gate==IntPtr.Zero)return false;
        uint result=WaitForSingleObject(gate,0);
        return result==0 || result==128;
    }

    public bool Poll()
    {
        long now=GetTickCount64();
        if(!Attach(now) || !Lock())return false;
        try
        {
            Active=Marshal.ReadInt32(view)==Magic && now-Marshal.ReadInt64(view,16)<2000;
            if(!Active || Marshal.ReadInt32(view,4)!=2)return false;
            long session=Marshal.ReadInt64(view,40);
            long seq=Marshal.ReadInt64(view,24);
            if(seq<=0 || (session==token && seq==lastFrame))return false;
            int w=Marshal.ReadInt32(view,8),h=Marshal.ReadInt32(view,12);
            if(w<=0 || w>640 || h<=0 || h>480)return false;
            int length=w*h*4;
            if(Rgba==null || Rgba.Length!=length)Rgba=new byte[length];
            Marshal.Copy(IntPtr.Add(view,PixelOffset),Rgba,0,length);
            Width=w; Height=h;
            token=session; SourceFrame=lastFrame=seq;
            TimestampNs=Marshal.ReadInt64(view,32);
            return true;
        }
        finally
        {
            ReleaseMutex(gate);
            if(!Active)Dispose();
        }
    }

    // Return only completed pose results, linked to the actual input frame.
    public void ReportPose(bool visible,UnityEngine.Vector3[] points)
    {
        if(!Active || SourceFrame==0 || !Lock())return;
        try
        {
            if(Marshal.ReadInt32(view)!=Magic || Marshal.ReadInt64(view,40)!=token)return;
            int count=Marshal.ReadInt32(view,48);
            int offset=64+(count&15)*448;
            Marshal.WriteInt64(view,offset,SourceFrame);
            Marshal.WriteInt64(view,offset+8,TimestampNs);
            Marshal.WriteInt32(view,offset+16,visible?1:0);
            if(visible)
            {
                for(int i=0;i<33;i++)
                {
                    poseData[i*3]=points[i].x;
                    poseData[i*3+1]=points[i].y;
                    poseData[i*3+2]=points[i].z;
                }
                Marshal.Copy(poseData,0,IntPtr.Add(view,offset+20),poseData.Length);
            }
            Marshal.WriteInt32(view,48,count+1);
        }
        finally {ReleaseMutex(gate);}
    }

    public void MirrorRows()
    {
        for(int y=0;y<Height;y++)
        {
            int left=y*Width*4,right=left+(Width-1)*4;
            for(;left<right;left+=4,right-=4)
                for(int c=0;c<4;c++)
                {
                    byte v=Rgba[left+c];
                    Rgba[left+c]=Rgba[right+c];
                    Rgba[right+c]=v;
                }
        }
    }

    public void Dispose()
    {
        if(view!=IntPtr.Zero)UnmapViewOfFile(view);
        if(map!=IntPtr.Zero)CloseHandle(map);
        if(gate!=IntPtr.Zero)CloseHandle(gate);
        view=map=gate=IntPtr.Zero;
        Active=false;
        SourceFrame=lastFrame=token=TimestampNs=0;
        Rgba=null;
    }
}
#endif

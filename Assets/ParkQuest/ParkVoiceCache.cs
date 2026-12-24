using System;
using System.Collections.Concurrent;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using UnityEngine;

// 仅接收代码中有固定用途的台词。目录标识用途，文件名保留台词，索引记录上一次成功写入的版本。
internal class ParkVoiceCache
{
    const int Rate=DoubaoSpeech.Rate;
    readonly string root;
    static readonly ConcurrentDictionary<string,SemaphoreSlim> Locks=new();

    internal ParkVoiceCache()
    {
#if UNITY_EDITOR
        root=Path.GetFullPath(Path.Combine(Application.dataPath,"../UserSettings/ParkVoiceCache"));
#else
        root=Path.Combine(Application.persistentDataPath,"ParkVoiceCache");
#endif
    }

    internal static AudioClip Clip(string name,float[] data)
    {
        var clip=AudioClip.Create(name,data.Length,1,Rate,false);
        if(clip.SetData(data,0))return clip;
        UnityEngine.Object.Destroy(clip);
        throw new InvalidOperationException("无法播放语音");
    }

    static string FileName(string text)
    {
        foreach(char c in Path.GetInvalidFileNameChars())text=text.Replace(c,'_');
        return text+".wav";
    }

    // 切场景或跳过台词只停止播放，已经发送的固定语音请求仍可落盘。相同槽位排队后重新检查磁盘。
    internal Task<float[]> Load(string slot,string text,string speaker,IParkSpeech source)
    {
        string folder=Path.Combine(root,slot);
        var task=Task.Run(async ()=>{
            var gate=Locks.GetOrAdd(folder,_=>new SemaphoreSlim(1,1));
            await gate.WaitAsync().ConfigureAwait(false);
            try
            {
                string index=Path.Combine(folder,"current.json");
                string path=Path.Combine(folder,FileName(text));
                string[] previous=null;
                try
                {
                    var info=Read(index);
                    if(info!=null)previous=JsonConvert.DeserializeObject<string[]>(Encoding.UTF8.GetString(info));
                    if(previous?.Length==2 && previous[0]==text && previous[1]==speaker && Read(path) is byte[] bytes)
                    {
                        var pcm=Decode(bytes);
                        Debug.Log($"[固定语音] 本地缓存 {slot}  {text}");
                        return pcm;
                    }
                }
                catch(Exception e) when(e is IOException || e is UnauthorizedAccessException || e is JsonException || e is InvalidDataException)
                {
                    Debug.LogWarning($"[固定语音] 缓存不可用 {slot}  {e.GetType().Name}");
                }
                if(source==null)return null;
                Debug.Log($"[固定语音] → TTS {slot}  {text}");
                var data=await source.Synthesize(text,speaker,CancellationToken.None).ConfigureAwait(false);
                if(data==null || data.Length==0)throw new InvalidDataException("固定语音为空");
                try
                {
                    Write(path,Encode(data));
                    Write(index,Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(new[]{text,speaker})));
                    // 不扫描删除其他 WAV，也不触碰 Assets/Music/TTS 的手工录音。
                    if(previous?.Length==2 && !string.IsNullOrEmpty(previous[0]))
                    {
                        string old=Path.Combine(folder,FileName(previous[0]));
                        if(!string.Equals(old,path,StringComparison.OrdinalIgnoreCase))Remove(old);
                    }
                }
                catch(Exception e) when(e is IOException || e is UnauthorizedAccessException || e is NotSupportedException || e is ArgumentException)
                {
                    Debug.LogWarning($"[固定语音] 更新缓存失败，仍播放本次语音 {slot}  {e.GetType().Name}");
                }
                return data;
            }
            finally{gate.Release();}
        });
        // 被跳过的心声或已超时的讲解没有播放者再读取异常。
        task.ContinueWith(t=>{_ = t.Exception;},CancellationToken.None,TaskContinuationOptions.OnlyOnFaulted,TaskScheduler.Default);
        return task;
    }

    protected virtual byte[] Read(string path)=>File.Exists(path)?File.ReadAllBytes(path):null;
    protected virtual void Remove(string path)=>File.Delete(path);
    protected virtual void Write(string path,byte[] bytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string temp=Path.Combine(Path.GetDirectoryName(path),"codex_temp_voice.part");
        File.WriteAllBytes(temp,bytes);
        if(File.Exists(path))File.Replace(temp,path,null);
        else File.Move(temp,path);
    }

    // 豆包返回 16 kHz、单声道、16 位小端 PCM。只读写本游戏生成的标准 44 字节头。
    static byte[] Header(int bytes)
    {
        using var buffer=new MemoryStream(44);
        using var writer=new BinaryWriter(buffer);
        writer.Write(0x46464952);writer.Write(36+bytes);writer.Write(0x45564157); // RIFF WAVE
        writer.Write(0x20746D66);writer.Write(16);writer.Write((short)1);writer.Write((short)1);
        writer.Write(Rate);writer.Write(Rate*2);writer.Write((short)2);writer.Write((short)16);
        writer.Write(0x61746164);writer.Write(bytes);
        return buffer.ToArray();
    }

    internal static byte[] Encode(float[] data)
    {
        var bytes=new byte[44+data.Length*2];
        Header(data.Length*2).CopyTo(bytes,0);
        for(int i=0;i<data.Length;i++)
        {
            int value=(int)Math.Max(-32768,Math.Min(32767,data[i]*32768f));
            bytes[44+i*2]=(byte)value;
            bytes[45+i*2]=(byte)(value>>8);
        }
        return bytes;
    }

    internal static float[] Decode(byte[] bytes)
    {
        if(bytes.Length<46 || bytes.Length%2!=0 || !bytes.AsSpan(0,44).SequenceEqual(Header(bytes.Length-44)))
            throw new InvalidDataException("WAV 头或长度错误");
        var data=new float[(bytes.Length-44)/2];
        for(int i=0;i<data.Length;i++)data[i]=(short)(bytes[44+i*2]|bytes[45+i*2]<<8)/32768f;
        return data;
    }
}

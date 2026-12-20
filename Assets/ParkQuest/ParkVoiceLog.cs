using System;
using Newtonsoft.Json.Linq;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

// Session-only, editor-only debugging. All calls run on the Unity main thread.
// Never print websocket headers, raw events, microphone samples or audio deltas.
internal sealed class ParkVoiceLog
{
#if UNITY_EDITOR
    const string Menu="Park Quest/豆包收发日志（本次会话）";
    const string Flag="ParkQuest.TraceDoubao";
    static bool? enabled;
    internal static bool Enabled=>enabled??=SessionState.GetBool(Flag,false);

    [MenuItem(Menu)]
    static void Toggle()
    {
        enabled=!Enabled;
        SessionState.SetBool(Flag,Enabled);
        Debug.Log(Enabled?"[豆包] 已开启本次编辑器会话的收发日志。转写及回复将进入 Console 和 Editor.log，正式采集前请关闭。":"[豆包] 已关闭收发日志。");
    }

    [MenuItem(Menu,true)]
    static bool Check(){UnityEditor.Menu.SetChecked(Menu,Enabled);return true;}
#else
    internal static bool Enabled=>false;
#endif

    static int sequence;
    readonly int session=++sequence;
    int turn;
    float waitingSince=-1;
    bool? muted;
    bool wasConnected;
    float inputAt=-3;
    bool transcribing;
    int audioChunks;
    readonly System.Text.StringBuilder output=new();
    public Func<string> Context;

    [System.Diagnostics.Conditional("UNITY_EDITOR")]
    public void Write(string stage,string detail)
    {
        if(!Enabled)return;
        Debug.LogFormat(LogType.Log,LogOption.NoStacktrace,null,"[豆包][连接{0} 句{1} {2:F2}s] {3}  {4}",
            session,turn,Time.realtimeSinceStartup,stage,detail);
    }

    [System.Diagnostics.Conditional("UNITY_EDITOR")]
    public void StartTranscript()
    {
        if(!Enabled)return;
        EndWait("下一句已到");
        turn++;
        transcribing=true;
        Write("← 豆包开始转写","input_audio_transcription.started");
    }

    [System.Diagnostics.Conditional("UNITY_EDITOR")]
    public void Transcribed(string id,string text,bool standby,bool finishing)
    {
        if(!Enabled)return;
        if(!transcribing)StartTranscript();
        transcribing=false;
        string state=finishing?"动作收尾，忽略本句":string.IsNullOrWhiteSpace(text)?"空转写，忽略":standby?"待机":"对话中";
        Write("← 豆包转写",$"「{text}」 {state}  {Context?.Invoke()}  item_id={id}");
        if(!finishing && standby && !string.IsNullOrWhiteSpace(text))waitingSince=Time.realtimeSinceStartup;
    }

    void EndWait(string reason)
    {
        if(waitingSince<0)return;
        Write("Unity 待机",reason+"，截至此时未收到 start_dialogue。");
        waitingSince=-1;
    }

    [System.Diagnostics.Conditional("UNITY_EDITOR")]
    public void CheckTimeout()
    {
        if(Enabled && waitingSince>=0 && Time.realtimeSinceStartup-waitingSince>=3)
            EndWait("转写完成 3 秒");
    }

    [System.Diagnostics.Conditional("UNITY_EDITOR")]
    public void Tools(JArray calls)
    {
        if(!Enabled)return;
        if(calls==null || calls.Count==0){Write("← 豆包函数","未收到有效 items");return;}
        foreach(var item in calls)
        {
            var name=(string)item["name"];
            if(name=="start_dialogue")waitingSince=-1;
            Write("← 豆包函数",$"{name}  参数={item["arguments"]}  call_id={item["call_id"]}");
        }
    }

    [System.Diagnostics.Conditional("UNITY_EDITOR")]
    public void Reply(string type,JObject msg,string blocked)
    {
        if(!Enabled)return;
        if(type=="response.output_audio.delta"){audioChunks++;return;}
        if(type=="response.output_text.delta")
        {
            if(output.Length<4096)output.Append((string)msg["delta"]);
            return;
        }
        string state=blocked??"接收";
        if(type=="response.output_text.done")
        {
            string line=(string)msg["text"];
            Write("← 豆包回复",$"「{(string.IsNullOrEmpty(line)?output.ToString():line)}」 {state}");
            output.Clear();
        }
        if(type=="response.output_audio.done")
        {
            Write("← 豆包音频",$"{audioChunks} 个音频块  {state}");
            audioChunks=0;
        }
    }

    [System.Diagnostics.Conditional("UNITY_EDITOR")]
    public void Input(bool silence,bool finishing,bool connected)
    {
        if(!Enabled || (muted==silence && wasConnected==connected))return;
        muted=silence;wasConnected=connected;
        Write("→ 豆包输入",silence?(finishing?"动作收尾，发送静音":"防止外放回声，发送静音"):
            connected?"麦克风开启，发送 16 kHz 单声道 PCM，每包 20 ms":"正在连接，麦克风输入暂存于内存");
    }

    [System.Diagnostics.Conditional("UNITY_EDITOR")]
    public void Signal(float[] samples)
    {
        if(!Enabled || Time.realtimeSinceStartup-inputAt<3)return;
        float peak=0;
        foreach(var v in samples)peak=Mathf.Max(peak,Mathf.Abs(v));
        if(peak<.025f)return;
        inputAt=Time.realtimeSinceStartup;
        Write("麦克风",$"检测到音量，峰值 {peak:P0}（仅作输入检查，每 3 秒最多一次）");
    }

    [System.Diagnostics.Conditional("UNITY_EDITOR")]
    public void Close(string failure)
    {
        EndWait("连接已结束");
        Write("Unity 关闭连接",failure??"正常关闭");
    }
}

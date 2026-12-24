using System;
using Newtonsoft.Json.Linq;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

// Session-only, editor-only debugging. All calls run on the Unity main thread.
// Never print websocket headers, microphone samples or audio deltas.
public sealed class ParkVoiceLog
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
    [System.Diagnostics.Conditional("UNITY_EDITOR")]
    public void Write(string stage,string detail)
    {
        if(!Enabled)return;
        Debug.LogFormat(LogType.Log,LogOption.NoStacktrace,null,"[豆包][连接{0} 句{1} {2:F2}s] {3}  {4}",
            session,turn,Time.realtimeSinceStartup,stage,detail);
    }

    [System.Diagnostics.Conditional("UNITY_EDITOR")]
    public void Decision(string content)
    {
#if UNITY_EDITOR
        if(ShowRawJson)LogRawJson("← 解析后的角色和判断字段",JObject.Parse(content));
        else Write("← 结构化判断",content);
#endif
    }

    public void Begin()=>turn++;
#if UNITY_EDITOR
    // 独立于原有摘要日志。只记录可读的请求和响应，跳过 Base64 音频分块，仅在本次编辑器会话中按需开启。
    const string JsonMenu="Park Quest/豆包原始 JSON（本次会话）";
    const string JsonFlag="ParkQuest.DoubaoRawJson";
    public static bool ShowRawJson
    {
        get=>UnityEditor.SessionState.GetBool(JsonFlag,false);
        set
        {
            if(value==ShowRawJson)return;
            UnityEditor.SessionState.SetBool(JsonFlag,value);
            Debug.Log(value?"已开启豆包原始 JSON，对话文字会写入 Editor.log，已过滤音频分块，正式采集前请关闭。":"已关闭豆包原始 JSON。");
        }
    }

    [UnityEditor.MenuItem(JsonMenu)]
    static void ToggleRawJson()=>ShowRawJson=!ShowRawJson;

    [UnityEditor.MenuItem(JsonMenu,true)]
    static bool CheckRawJson(){UnityEditor.Menu.SetChecked(JsonMenu,ShowRawJson);return true;}

#endif
    [System.Diagnostics.Conditional("UNITY_EDITOR")]
    public void LogRawJson(string stage,JObject msg)
    {
#if UNITY_EDITOR
        if(!ShowRawJson)return;
        Debug.LogFormat(LogType.Log,LogOption.NoStacktrace,null,"[豆包][会话{0} 句{1}] {2}\n{3}",session,turn,stage,msg.ToString());
#endif
    }
}

using System;
using Newtonsoft.Json.Linq;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

// 打包版只写可读摘要；编辑器的原始 JSON 开关不进入 Player。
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
    internal static bool Enabled=>true;
#endif

    internal static event Action<string> Record;
    static int sequence;
    readonly int session=++sequence;
    int turn;
    public void Write(string stage,string detail)
    {
        if(!Enabled && Record==null)return;
        string line=$"[豆包][连接{session} 句{turn} {Time.realtimeSinceStartup:F2}s] {stage}  {detail}";
        Record?.Invoke(line);
        if(Enabled)Debug.LogFormat(LogType.Log,LogOption.NoStacktrace,null,"{0}",line);
    }

    public void Decision(ParkReply r)
    {
        Write("← 结构化判断",$"{r.speaker}：{r.reply}  购装备={r.wantBuyEquipment} 确认购买={r.confirmPurchase} 钱不足={r.expressMoneyShortage} 捉蟋蟀={r.wantCatchCricket} 地图={r.wantOpenMap} 修理={r.wantRepair} 安慰={r.isComfort} 搬石头={r.wantMoveStone} 告别={r.endConversation}");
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

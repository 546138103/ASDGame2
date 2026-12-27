using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent,DefaultExecutionOrder(150)]
public sealed class ParkCanvas : MonoBehaviour
{
    [Serializable]
    public sealed class Slot
    {
        public string key;
        public RectTransform rect;
        public TextMeshProUGUI text;
        public UnityEngine.UI.Button button;
        public ParkShape shape;
    }
    public Action refresh;
    void LateUpdate()=>refresh?.Invoke();
    public RectTransform stage;
    public List<Slot> bindings=new();
    readonly Dictionary<string,Slot> cache=new();
    public Slot this[string id]
    {
        get
        {
            if(cache.Count==0)foreach(var b in bindings)cache.Add(b.key,b);
            return cache[id];
        }
    }
    public void Show(string id,bool on)
    {
        var obj=this[id].rect.gameObject;
        if(obj.activeSelf!=on)obj.SetActive(on);
    }
    public void Label(string id,string message)
    {
        var label=this[id].text;
        if(label.text!=message)label.text=message;
    }
    public void Bind(string id,UnityEngine.Events.UnityAction action)=>this[id].button.onClick.AddListener(action);

    // Older Main scenes have no view button. Reuse the existing uGUI styling
    // before listeners are bound, and respect any already edited button.
    public RectTransform EnsureViewButton()
    {
        var existing=bindings.Find(slot=>slot.key=="perspective");
        if(existing!=null)return existing.rect;
        var rect=Instantiate(this["mic"].rect,this["hud"].rect);
        rect.name="切换视角";
        rect.anchoredPosition=new Vector2(817,-45);
        var slot=new Slot{key="perspective",rect=rect,shape=rect.GetComponent<ParkShape>(),
            button=rect.GetComponent<UnityEngine.UI.Button>(),text=rect.GetComponentInChildren<TextMeshProUGUI>(true)};
        slot.text.text="第一人称  C";
        bindings.Add(slot);
        cache.Add(slot.key,slot);
        return rect;
    }

    // Design coordinates have their origin at the top left of the editable stage.
    public Vector2 ToStage(Vector3 world)
    {
        var v=stage.InverseTransformPoint(world);
        return new Vector2(v.x-stage.rect.xMin,stage.rect.yMax-v.y);
    }
    public Vector3 FromStage(Vector2 p)=>stage.TransformPoint(new Vector3(stage.rect.xMin+p.x,stage.rect.yMax-p.y,0));
    public Vector2 FromScreen(Vector2 p)
    {
        RectTransformUtility.ScreenPointToWorldPointInRectangle(stage,p,null,out var world);
        return ToStage(world);
    }
    public void Move(string id,Vector2 p)=>this[id].rect.position=FromStage(p);
    public Rect Area(string id)
    {
        var t=this[id].rect;
        Vector2 a=ToStage(t.TransformPoint(t.rect.min)),b=ToStage(t.TransformPoint(t.rect.max));
        return Rect.MinMaxRect(Mathf.Min(a.x,b.x),Mathf.Min(a.y,b.y),Mathf.Max(a.x,b.x),Mathf.Max(a.y,b.y));
    }
    public bool Contains(string id,Vector2 point)
    {
        var t=this[id].rect;
        return t.rect.Contains(t.InverseTransformPoint(FromStage(point)));
    }
    // 让 Main 现有布局和编辑器「修理」预览使用同一套绘制，保留各格的 RectTransform。
    bool repairStyled;
    void StyleRepair()
    {
        var tray=this["tray"].rect;
        if(!tray.TryGetComponent<ParkShape>(out var backing))backing=tray.gameObject.AddComponent<ParkShape>();
        backing.raycastTarget=false;
        backing.kind=ParkShape.Kind.ToolTray;
        backing.SetVerticesDirty();
        for(int i=0;i<16;i++)
        {
            var cell=this["cell"+i].shape;
            cell.kind=ParkShape.Kind.ToolCell;
            cell.SetVerticesDirty();
        }
        var dock=this["hole"].shape;
        dock.kind=ParkShape.Kind.SocketBase;
        dock.SetVerticesDirty();
        repairStyled=true;
    }

    public void Screen(string state,bool intro=false)
    {
        if(state=="fix" && (!repairStyled || !Application.isPlaying))StyleRepair();
        bool task=state=="hunt" || state=="fix" || state=="map";
        Show("talk",state=="talk");Show("title",intro);
        Show("hud",state=="walk");Show("mic",state=="walk" || state=="talk");
        Show("hunt",state=="hunt");Show("fix",state=="fix");Show("map",state=="map");
        Show("tools",task);Show("win",state=="win");
        Show("field",state=="hunt");Show("dark",state=="fix" || state=="map");
    }
}

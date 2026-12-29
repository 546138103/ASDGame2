using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public sealed partial class ParkQuest
{
    ParkResearch study;
    bool registering;
    GameObject registration,recordingAlert;
    TMP_InputField participantName,participantAge;
    TextMeshProUGUI registrationHint;
    string participantGender;
    const string RegistrationNotice="本场将保存游戏行为与语音转写，请确认已获授权。";
    static readonly Color registerInk=new Color32(21,62,65,255);

    void ShowRegistration()
    {
        registering=true;
        UI.Screen("");
        posePanel.gameObject.SetActive(false);
        Cursor.lockState=CursorLockMode.None;
        Cursor.visible=true;
        var shade=Badge(UI.stage,"被试登记",new Color32(6,42,47,148),new Vector2(5000,3000),0);
        registration=shade.gameObject;
        shade.raycastTarget=true;
        var paper=new Color32(255,249,231,255);
        var border=new Color32(179,206,197,255);
        ParkShape Box(Transform parent,string key,float x,float y,float w,float h,float radius,Color color)
        {
            var shape=Badge(parent,key,color,new Vector2(w,h),radius);
            shape.rectTransform.anchoredPosition=new Vector2(x,y);
            return shape;
        }
        TextMeshProUGUI Label(Transform parent,string text,float x,float y,float w,int size,Color color,bool bold=false)
        {
            var go=new GameObject("文字",typeof(RectTransform),typeof(TextMeshProUGUI));
            var label=go.GetComponent<TextMeshProUGUI>();
            var rect=label.rectTransform;
            rect.SetParent(parent,false);
            rect.anchoredPosition=new Vector2(x,y);
            rect.sizeDelta=new Vector2(w,Mathf.Max(32,size+14));
            label.font=UI["body"].text.font;
            label.fontSize=size;
            label.fontStyle=bold?FontStyles.Bold:FontStyles.Normal;
            label.alignment=TextAlignmentOptions.Center;
            label.color=color;
            label.raycastTarget=false;
            label.textWrappingMode=TextWrappingModes.NoWrap;
            label.richText=false;
            label.text=text;
            return label;
        }
        Box(shade.transform,"投影",0,-7,546,532,34,new Color32(8,45,44,125));
        var card=Box(shade.transform,"寻宝登记卡",0,0,546,532,34,paper).transform;
        Box(card,"顶部",0,211,546,110,33,green);
        Box(card,"标题底",0,175,546,45,0,green);
        Box(card,"寻宝图",-192,208,80,80,40,registerInk).kind=ParkShape.Kind.TreasureMap;
        Label(card,"公园寻宝大冒险",-23,209,242,31,Color.white,true);
        var badge=Box(card,"登记",176,208,112,38,19,new Color32(204,246,223,255));
        Label(badge.transform,"被试登记",0,0,102,18,registerInk,true);
        TMP_InputField Field(string key,float y,string hint,bool age)
        {
            var frame=Box(card,key,55,y,344,58,16,border);
            frame.gameObject.SetActive(false);
            frame.raycastTarget=true;
            var fill=Box(frame.transform,"输入底",0,0,340,54,14,Color.white);
            var viewport=Box(fill.transform,"可见区",0,0,304,44,0,Color.clear);
            viewport.gameObject.AddComponent<RectMask2D>();
            var input=frame.gameObject.AddComponent<TMP_InputField>();
            input.targetGraphic=frame;
            input.textViewport=viewport.rectTransform;
            var text=Label(viewport.transform,"",0,0,304,23,registerInk);
            var placeholder=Label(viewport.transform,hint,0,0,304,19,new Color32(98,126,123,255));
            text.alignment=placeholder.alignment=TextAlignmentOptions.MidlineLeft;
            input.textComponent=text;
            input.placeholder=placeholder;
            input.richText=false;
            input.lineType=TMP_InputField.LineType.SingleLine;
            input.characterLimit=age?3:40;
            if(age)input.contentType=TMP_InputField.ContentType.IntegerNumber;
            input.customCaretColor=true;
            input.caretColor=green;
            input.caretWidth=2;
            input.onValueChanged.AddListener(_=>ResetRegistrationHint());
            input.onSelect.AddListener(_=>frame.color=green);
            input.onDeselect.AddListener(_=>frame.color=border);
            frame.gameObject.SetActive(true);
            return input;
        }
        Label(card,"被试姓名",-174,94,110,22,registerInk,true);
        participantName=Field("被试姓名",94,"请输入姓名",false);
        Label(card,"性别",-196,14,72,22,registerInk,true);
        var options=new[]{"男","女","其他"};
        var plates=new ParkShape[options.Length];
        var labels=new TextMeshProUGUI[options.Length];
        for(int i=0;i<options.Length;i++)
        {
            var plate=plates[i]=Box(card,options[i],55+(i-1)*119,14,106,54,15,Color.white);
            var label=labels[i]=Label(plate.transform,options[i],0,0,100,21,registerInk,true);
            plate.raycastTarget=true;
            var button=plate.gameObject.AddComponent<Button>();
            button.targetGraphic=plate;
            int index=i;
            button.onClick.AddListener(()=>
            {
                participantGender=options[index];
                ResetRegistrationHint();
                for(int j=0;j<plates.Length;j++)
                {
                    plates[j].color=j==index?green:Color.white;
                    labels[j].color=j==index?Color.white:registerInk;
                }
            });
        }
        Label(card,"年龄",-196,-66,72,22,registerInk,true);
        participantAge=Field("年龄",-66,"请输入周岁",true);
        registrationHint=Label(card,RegistrationNotice,0,-130,520,17,green);
        Box(card,"按钮阴影",0,-199,458,62,20,new Color32(225,156,46,255));
        var startButton=Box(card,"开始寻宝",0,-194,458,62,20,yellow);
        startButton.raycastTarget=true;
        Label(startButton.transform,"开始寻宝",0,0,420,26,registerInk,true);
        var startAction=startButton.gameObject.AddComponent<Button>();
        startAction.targetGraphic=startButton;
        startAction.onClick.AddListener(SubmitRegistration);
        var warning=Box(UI.stage,"采集异常",0,266,470,42,15,new Color32(164,43,48,255));
        Label(warning.transform,"数据写入失败，请暂停实验并检查磁盘权限",0,0,456,19,Color.white,true);
        recordingAlert=warning.gameObject;
        recordingAlert.SetActive(false);
    }

    void ResetRegistrationHint()
    {
        if(!registrationHint)return;
        registrationHint.color=green;
        registrationHint.text=RegistrationNotice;
    }

    void RegistrationKeys()
    {
        if(Input.GetKeyDown(KeyCode.Tab))
        {
            var field=participantName.isFocused?participantAge:participantName;
            field.Select();
            field.ActivateInputField();
        }
        if(participantAge.isFocused && Input.GetKeyDown(KeyCode.Return) && Input.compositionString.Length==0)
            SubmitRegistration();
    }

    void SubmitRegistration()
    {
        if(!registering)return;
        string subject=participantName.text.Trim();
        registrationHint.color=new Color32(172,56,42,255);
        if(string.IsNullOrWhiteSpace(subject) || Array.Exists(subject.ToCharArray(),char.IsControl))
        {registrationHint.text="请输入被试姓名。";return;}
        if(string.IsNullOrEmpty(participantGender)){registrationHint.text="请选择性别。";return;}
        if(!int.TryParse(participantAge.text,out int age) || age<1 || age>120)
        {registrationHint.text="请填写 1 到 120 之间的整数年龄。";return;}
        try { study=new ParkResearch(subject,participantGender,age); }
        catch(Exception e)
        {
            registrationHint.text="无法建立采集文件，请检查磁盘空间和写入权限。";
            Debug.LogError("[采集] 登记失败 "+e.GetType().Name);
            return;
        }
        StartAdventure();
    }

    void StartAdventure()
    {
        registering=false;
        if(EventSystem.current)EventSystem.current.SetSelectedGameObject(null);
        registration.SetActive(false);
        Destroy(registration);
        armed=voiceOnStart;
        Intro();
    }
}

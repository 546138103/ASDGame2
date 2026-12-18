using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class ParkPosePanel : MonoBehaviour
{
    public Button start,finish,cancel,preview;
    public GameObject modal;
    public RectTransform largeSlot,miniSlot,progress;
    public ParkShape skeleton;
    public TextMeshProUGUI status,percent,empty;
    [Min(.01f)] public float shrinkSeconds=.32f;
    float shrink;

    public void Render(bool exploring,bool active,bool confirmed,ParkPoseMotion motion,ParkPoseFrame frame,float confidence)
    {
        bool show=exploring && active;
        start.gameObject.SetActive(exploring && !active);
        modal.SetActive(show && !confirmed);
        preview.gameObject.SetActive(show);
        if(!confirmed)shrink=0;
        if(!show)return;

        // Both slots use the same stage coordinates, so designers can move them independently.
        if(confirmed)shrink=Mathf.MoveTowards(shrink,1,Time.unscaledDeltaTime/Mathf.Max(.01f,shrinkSeconds));
        float t=Mathf.SmoothStep(0,1,shrink);
        var board=(RectTransform)preview.transform;
        board.position=Vector3.Lerp(largeSlot.position,miniSlot.position,t);
        board.sizeDelta=Vector2.Lerp(largeSlot.rect.size,miniSlot.rect.size,t);
        preview.targetGraphic.raycastTarget=confirmed;
        skeleton.TrackPose(frame,confidence*.65f);
        empty.gameObject.SetActive(!frame.visible);
        empty.text=confirmed?"等待入镜":"等待全身入镜";
        if(confirmed)return;

        finish.interactable=motion.Calibrated;
        status.text=motion.Calibrated?"站姿已记录，可以完成校准":
            frame.Missing(confidence)??(motion.Tracking?"请保持站姿不动":"请正对镜头站稳");
        progress.anchorMax=new Vector2(motion.CalibrationProgress,1);
        progress.gameObject.SetActive(motion.CalibrationProgress>0);
        percent.SetText("{0}%",Mathf.RoundToInt(100*motion.CalibrationProgress));
    }
}

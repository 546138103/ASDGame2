using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class ParkCheatMenu : MonoBehaviour
{
    public TextMeshProUGUI balance;
    public Button addCoin,close,comfortMei;
}

public sealed partial class ParkQuest
{
    [Header("调试 · F2 开关作弊菜单")]
    public bool enableCheatMenu=true;

    ParkCheatMenu cheatMenu;
    bool MenuOpen => cheatMenu && cheatMenu.gameObject.activeSelf;

    void OpenCheatMenu()
    {
        if(!enableCheatMenu || !UI)return;
        if(!cheatMenu)
        {
            cheatMenu=Instantiate(Resources.Load<ParkCheatMenu>("Park/CheatMenu"),UI.stage,false);
            cheatMenu.addCoin.onClick.AddListener(AddDebugCoin);
            cheatMenu.close.onClick.AddListener(CloseCheatMenu);
            cheatMenu.comfortMei.onClick.AddListener(TriggerDebugComfort);
        }
        cheatMenu.comfortMei.interactable=!InsideSignal && mode!=Mode.Win && mode!=Mode.Reveal;
        cheatMenu.transform.SetAsLastSibling();
        cheatMenu.balance.text=coins.ToString();
        cheatMenu.gameObject.SetActive(true);
        CaptureLook(false);
    }

    void AddDebugCoin()
    {
        if(!MenuOpen || !enableCheatMenu)return;
        coins++;
        cheatMenu.balance.text=coins.ToString();
        if(mode==Mode.Talk)refreshCoinDialog?.Invoke();
    }

    void TriggerDebugComfort()
    {
        if(!MenuOpen || !enableCheatMenu || InsideSignal || mode==Mode.Win || mode==Mode.Reveal)return;
        CloseCheatMenu();
        if(mode==Mode.Hunt)LeaveTask();
        if(!started)started=true;
        Comfort(true);
    }

    void CloseCheatMenu()
    {
        if(cheatMenu)cheatMenu.gameObject.SetActive(false);
    }

    bool HandleCheatMenu()
    {
        if(MenuOpen)
        {
            if(!enableCheatMenu || Input.GetKeyDown(KeyCode.F2) || Input.GetKeyDown(KeyCode.Escape))
                CloseCheatMenu();
            return true;
        }
        if(!enableCheatMenu || !Input.GetKeyDown(KeyCode.F2))return false;
        OpenCheatMenu();
        return true;
    }
}

using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

public sealed class BatteryDropPanel : MonoBehaviour
{
    private static readonly Color Navy = new Color32(19, 39, 59, 255);
    private static readonly Color Frost = new Color32(201, 219, 230, 255);
    private static readonly Color Orange = new Color32(255, 164, 68, 255);

    private BatteryRain rain;
    private Font font;
    private RectTransform strip;
    private Text progress, timer;
    private Image remaining;
    private InputField quantity;
    private int previousCount = -1;
    private int previousSeconds = -1;
    private int previousTarget = -1;
    private int shownQuantity = -1;

    public void Initialize(BatteryRain controller)
    {
        rain = controller;
        font = Font.CreateDynamicFontFromOSFont(new[] { "Microsoft YaHei UI", "Microsoft YaHei", "SimHei" }, 28);
        var canvas = new GameObject("Drop controls", typeof(RectTransform), typeof(Canvas),
            typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvas.transform.SetParent(transform, false);
        canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
        var scaler = canvas.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1366, 768);
        scaler.matchWidthOrHeight = 0.58f;
        if (EventSystem.current == null)
        {
            var events = new GameObject("UI input", typeof(EventSystem), typeof(InputSystemUIInputModule));
            events.transform.SetParent(transform, false);
        }

        strip = new GameObject("Controls", typeof(RectTransform)).GetComponent<RectTransform>();
        strip.SetParent(canvas.transform, false);
        strip.anchorMin = strip.anchorMax = strip.pivot = new Vector2(0.5f, 1f);
        strip.anchoredPosition = new Vector2(0f, -20f);
        strip.sizeDelta = new Vector2(920, 70);
        strip.gameObject.AddComponent<Image>().color = Navy;

        Label("已生成", 22, 78, 16, Frost);
        progress = Label("", 100, 136, 24, Color.white);
        timer = Label("", 237, 92, 21, Orange);
        var track = Box("Time left", 329, 148, 5, new Color32(57, 80, 99, 255));
        remaining = Box("Remaining", 329, 148, 5, Orange);
        remaining.rectTransform.pivot = new Vector2(0, 0.5f);
        remaining.rectTransform.anchoredPosition = track.rectTransform.anchoredPosition;

        Label("每轮数量", 510, 88, 16, Frost);
        ButtonAt("−", 599, 38, () => Change(-1));
        var field = Box("Quantity", 640, 66, 40, new Color32(11, 28, 46, 255));
        quantity = field.gameObject.AddComponent<InputField>();
        var number = Label("", 645, 56, 19, Color.white);
        number.transform.SetParent(field.transform, false);
        number.rectTransform.anchoredPosition = new Vector2(5, 0);
        number.alignment = TextAnchor.MiddleCenter;
        quantity.textComponent = number;
        quantity.targetGraphic = field;
        quantity.contentType = InputField.ContentType.IntegerNumber;
        quantity.characterLimit = 3;
        quantity.customCaretColor = true;
        quantity.caretColor = Orange;
        quantity.onValueChanged.AddListener(value =>
        {
            if (int.TryParse(value, out int count)) rain.NextCount = count;
        });
        quantity.onEndEdit.AddListener(_ => ShowQuantity());
        ShowQuantity();
        ButtonAt("+", 709, 38, () => Change(1));
        ButtonAt("重新开始  R", 767, 132, rain.Restart, true);
    }

    private void Change(int amount)
    {
        rain.NextCount += amount;
        ShowQuantity();
    }

    private void ShowQuantity()
    {
        shownQuantity = rain.NextCount;
        quantity.SetTextWithoutNotify(shownQuantity.ToString());
    }

    public void Display(int spawned, int target, float seconds)
    {
        int wholeSeconds = Mathf.CeilToInt(seconds);
        if (wholeSeconds != previousSeconds)
        {
            timer.text = wholeSeconds > 0 ? $"00:{wholeSeconds:00}" : "已结束";
            previousSeconds = wholeSeconds;
        }
        if (previousCount != spawned || previousTarget != target)
        {
            progress.text = $"{spawned} / {target}";
            previousCount = spawned;
            previousTarget = target;
        }
        remaining.rectTransform.localScale = new Vector3(seconds / BatteryRain.Duration, 1, 1);
        if (!quantity.isFocused && shownQuantity != rain.NextCount) ShowQuantity();
        float scale = Mathf.Min(1f, (((RectTransform)strip.parent).rect.width - 30f) / strip.rect.width);
        strip.localScale = Vector3.one * Mathf.Max(0.1f, scale);
    }

    private RectTransform Place(string label, float left, float width, float height)
    {
        var rect = new GameObject(label, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(strip, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 0.5f);
        rect.anchoredPosition = new Vector2(left, 0);
        rect.sizeDelta = new Vector2(width, height);
        return rect;
    }

    private Text Label(string value, float left, float width, int size, Color color)
    {
        var text = Place("Label", left, width, 40).gameObject.AddComponent<Text>();
        text.font = font;
        text.text = value;
        text.fontSize = size;
        text.color = color;
        text.alignment = TextAnchor.MiddleLeft;
        text.raycastTarget = false;
        return text;
    }

    private Image Box(string label, float left, float width, float height, Color color)
    {
        var image = Place(label, left, width, height).gameObject.AddComponent<Image>();
        image.color = color;
        return image;
    }

    private void ButtonAt(string title, float left, float width, UnityEngine.Events.UnityAction action, bool primary = false)
    {
        var face = Box(title, left, width, 40, primary ? Orange : new Color32(51, 76, 99, 255));
        var button = face.gameObject.AddComponent<Button>();
        button.targetGraphic = face;
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        button.onClick.AddListener(action);
        var caption = Label(title, left, width, primary ? 17 : 21, primary ? Navy : Color.white);
        caption.alignment = TextAnchor.MiddleCenter;
    }

    private void OnDestroy()
    {
        if (font != null) Destroy(font);
    }
}

using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// ワールド画面の左上に「レベル」と次のレベルまでのゲージを出す。シーンは触らず、実行時に既存の Canvas の子として作る。
/// 前に見たレベル（Settings[se.LastLevel]）より上がっていたら、画面の真ん中に「レベルアップ！」を数秒出す。
/// ・Settings[se.LastLevel] が 0（はじめて）のときは、お知らせを出さずに今のレベルを入れるだけ。
/// ・ゲストモードでは、お知らせも保存もしない。
/// ・保存は、ふだんの saveGameData() に任せる（ここでは呼ばない）。
/// </summary>
public class LevelHud : MonoBehaviour
{
    private const float RefreshInterval = 0.5f;     // 星・アイテムの数を数え直す間隔（秒）
    private const float PopupSeconds = 3f;          // お知らせを出す長さ（秒）

    private GameManager gm;
    private ShopData shop;
    private RectTransform canvasRect;
    private RectTransform panel;
    private RectTransform gaugeFill;
    private TMP_Text levelText;
    private RectTransform popup;
    private TMP_Text popupTitle;
    private TMP_Text popupBody;
    private CanvasGroup popupGroup;
    private Vector2 lastCanvasSize;
    private float nextRefresh;
    private float popupTimer;
    private int shownPoints = -1;

    /// <summary>fontSource と同じ Canvas の子に作る。作れなければ null。</summary>
    public static LevelHud Create(GameManager gm, Canvas canvas, TMP_Text fontSource)
    {
        if (gm == null || fontSource == null) return null;
        if (canvas == null) canvas = fontSource.canvas;
        if (canvas == null) return null;
        canvas = canvas.rootCanvas;

        var go = new GameObject("LevelHud", typeof(RectTransform));
        go.transform.SetParent(canvas.transform, false);
        go.transform.SetAsFirstSibling();       // ほかの画面（ステータスなど）より後ろに置く
        var hud = go.AddComponent<LevelHud>();
        hud.gm = gm;
        hud.canvasRect = canvas.GetComponent<RectTransform>();
        hud.shop = FindShopData();
        hud.Build(go.GetComponent<RectTransform>(), fontSource);
        hud.Refresh(true);
        return hud;
    }

    /// <summary>図鑑（CollectionItem）が持っている ShopData を、読み込み済みのものから探す。</summary>
    private static ShopData FindShopData()
    {
        var all = Resources.FindObjectsOfTypeAll<ShopData>();
        return all.Length > 0 ? all[0] : null;
    }

    private void Build(RectTransform root, TMP_Text fontSource)
    {
        root.anchorMin = Vector2.zero;
        root.anchorMax = Vector2.one;
        root.offsetMin = Vector2.zero;
        root.offsetMax = Vector2.zero;

        // 左上のレベル表示
        var panelGo = new GameObject("Panel", typeof(RectTransform), typeof(Image));
        panelGo.transform.SetParent(root, false);
        panel = panelGo.GetComponent<RectTransform>();
        var panelImage = panelGo.GetComponent<Image>();
        panelImage.color = new Color(0f, 0f, 0f, 0.4f);
        panelImage.raycastTarget = false;

        levelText = MakeText("LevelText", panel, fontSource, FontStyles.Bold, TextAlignmentOptions.Left);

        var gaugeBg = new GameObject("GaugeBack", typeof(RectTransform), typeof(Image));
        gaugeBg.transform.SetParent(panel, false);
        gaugeBg.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.25f);
        gaugeBg.GetComponent<Image>().raycastTarget = false;

        var fill = new GameObject("GaugeFill", typeof(RectTransform), typeof(Image));
        fill.transform.SetParent(gaugeBg.transform, false);
        fill.GetComponent<Image>().color = new Color(1f, 0.85f, 0.2f, 1f);
        fill.GetComponent<Image>().raycastTarget = false;
        gaugeFill = fill.GetComponent<RectTransform>();
        gaugeFill.anchorMin = new Vector2(0f, 0f);
        gaugeFill.anchorMax = new Vector2(0f, 1f);
        gaugeFill.pivot = new Vector2(0f, 0.5f);
        gaugeFill.offsetMin = Vector2.zero;
        gaugeFill.offsetMax = Vector2.zero;

        // レベルアップのお知らせ
        var popupGo = new GameObject("LevelUpPopup", typeof(RectTransform), typeof(Image), typeof(CanvasGroup));
        popupGo.transform.SetParent(root, false);
        popup = popupGo.GetComponent<RectTransform>();
        popupGo.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.6f);
        popupGo.GetComponent<Image>().raycastTarget = false;
        popupGroup = popupGo.GetComponent<CanvasGroup>();
        popupGroup.blocksRaycasts = false;
        popupGroup.interactable = false;
        popupTitle = MakeText("Title", popup, fontSource, FontStyles.Bold, TextAlignmentOptions.Center);
        popupTitle.color = new Color(1f, 0.9f, 0.3f, 1f);
        popupBody = MakeText("Body", popup, fontSource, FontStyles.Bold, TextAlignmentOptions.Center);
        popupGo.SetActive(false);

        Layout();
    }

    private static TMP_Text MakeText(string name, RectTransform parent, TMP_Text fontSource, FontStyles style, TextAlignmentOptions align)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
        go.transform.SetParent(parent, false);
        var t = go.GetComponent<TextMeshProUGUI>();
        t.font = fontSource.font;
        t.fontSharedMaterial = fontSource.fontSharedMaterial;
        t.fontStyle = style;
        t.color = Color.white;
        t.alignment = align;
        t.enableWordWrapping = false;
        t.overflowMode = TextOverflowModes.Overflow;
        t.raycastTarget = false;
        return t;
    }

    void Update()
    {
        if (canvasRect != null && canvasRect.rect.size != lastCanvasSize) Layout();

        if (Time.unscaledTime >= nextRefresh)
        {
            nextRefresh = Time.unscaledTime + RefreshInterval;
            Refresh(false);
        }

        if (popup != null && popup.gameObject.activeSelf)
        {
            popupTimer -= Time.unscaledDeltaTime;
            popupGroup.alpha = Mathf.Clamp01(popupTimer / 0.5f);    // 最後の 0.5 秒でフェードアウト
            if (popupTimer <= 0f) popup.gameObject.SetActive(false);
        }
    }

    /// <summary>ポイントを数え直し、変わっていれば表示を更新する。force のときは必ず更新する。</summary>
    private void Refresh(bool force)
    {
        if (gm == null || gm.savedata == null) return;
        int points = LevelSystem.Points(gm.savedata, shop);
        if (!force && points == shownPoints) return;
        shownPoints = points;

        int level = LevelSystem.LevelOf(points);
        levelText.text = "レベル " + level;
        float progress = LevelSystem.Progress(points);
        gaugeFill.anchorMax = new Vector2(progress, 1f);

        CheckLevelUp(level);
    }

    private void CheckLevelUp(int level)
    {
        if (GameManager.guestMode) return;      // ゲストは保存されないので、お知らせも保存もしない
        int[] settings = gm.savedata.Settings;
        if (settings == null || settings.Length <= se.LastLevel) return;

        int last = settings[se.LastLevel];
        if (last <= 0)
        {
            settings[se.LastLevel] = level;     // はじめて：お知らせは出さず、今のレベルを入れるだけ
            return;
        }
        if (level > last)
        {
            settings[se.LastLevel] = level;
            ShowPopup(level);
        }
    }

    private void ShowPopup(int level)
    {
        popupTitle.text = "レベルアップ！";
        popupBody.text = "レベル " + level + " に なったよ";
        popupTimer = PopupSeconds;
        popupGroup.alpha = 1f;
        popup.gameObject.SetActive(true);
        Layout();
    }

    private void Layout()
    {
        if (canvasRect == null) return;
        Vector2 size = canvasRect.rect.size;
        lastCanvasSize = size;
        float h = size.y;

        // 左上：文字 ＋ 細いゲージ
        float textSize = h * 0.04f;
        float margin = h * 0.015f;
        float pad = h * 0.01f;
        float width = textSize * 6f;
        float gaugeHeight = Mathf.Max(4f, h * 0.008f);
        float height = textSize * 1.3f + gaugeHeight + pad * 3f;
        SetRect(panel, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(margin, -margin), new Vector2(width, height));
        levelText.fontSize = textSize;
        SetRect(levelText.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -pad), new Vector2(-pad * 2f, textSize * 1.3f));
        var gaugeBack = (RectTransform)gaugeFill.parent;
        SetRect(gaugeBack, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, pad), new Vector2(-pad * 2f, gaugeHeight));

        // 真ん中：お知らせ
        float titleSize = h * 0.09f;
        float bodySize = h * 0.05f;
        float popupWidth = Mathf.Min(size.x * 0.9f, h * 1.1f);
        float popupHeight = titleSize * 1.4f + bodySize * 1.6f;
        SetRect(popup, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(popupWidth, popupHeight));
        popupTitle.fontSize = titleSize;
        popupBody.fontSize = bodySize;
        SetRect(popupTitle.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -titleSize * 0.1f), new Vector2(0f, titleSize * 1.3f));
        SetRect(popupBody.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, bodySize * 0.2f), new Vector2(0f, bodySize * 1.4f));
    }

    private static void SetRect(RectTransform rt, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 pos, Vector2 sizeDelta)
    {
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.pivot = pivot;
        rt.anchoredPosition = pos;
        rt.sizeDelta = sizeDelta;
    }
}

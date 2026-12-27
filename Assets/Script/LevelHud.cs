using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// ワールド画面の左上に「レベル」と次のレベルまでのゲージを出す。
/// UI はシーンに置いたもの（このスクリプトの欄につないだもの）をそのまま使うので、位置・大きさ・色はシーンで自由に変えてよい。
/// ・はじめて置くときは、このコンポーネントの ⋮ メニュー →「UI を作る」で、ひととおりの UI が子に作られる。
/// ・前に見たレベル（Settings[se.LastLevel]）より上がっていたら、「レベルアップ！」のお知らせ（popup）を数秒出す。
/// ・Settings[se.LastLevel] が 0（はじめて）のときは、お知らせを出さずに今のレベルを入れるだけ。
/// ・お店のアイテムがふえたとき（ShopList.ShopTier が上がったとき）は、同じお知らせの枠で Shop Text だけを出す（Title・Body は隠す）。
///   レベルアップと同時なら、レベルアップのお知らせが消えたあとに続けて出す。
///   前に見た段階は Settings[se.LastShopTier]（段階＋1。0 ははじめて＝お知らせを出さず今の段階を入れるだけ）。
/// ・ゲストモードでは、お知らせも保存もしない。保存は、ふだんの saveGameData() に任せる。
/// </summary>
public class LevelHud : MonoBehaviour
{
    [Header("表示（シーンに置いた UI をつなぐ）")]
    [SerializeField] private TMP_Text levelText;            // 「レベル 12」
    [SerializeField] private string levelFormat = "レベル {0}";
    [SerializeField] private RectTransform gaugeFill;       // ゲージの中身（親＝ゲージの枠いっぱいを 100% とする）

    [Header("レベルアップのお知らせ")]
    [SerializeField] private GameObject popup;              // お知らせ全体（ふだんは非表示）
    [SerializeField] private TMP_Text popupTitle;           // 「レベルアップ！」（お店のお知らせのときは隠す）
    [SerializeField] private TMP_Text popupBody;            // 「レベル 12 に なったよ」
    [SerializeField] private string popupFormat = "レベル {0} に なったよ";

    [Header("お店のアイテムがふえたときのお知らせ")]
    [SerializeField] private TMP_Text shopText;             // お店のお知らせの文字（LevelUpPopup の子）
    [SerializeField] private string shopLine = "おみせのアイテムが ふえたよ";
    [SerializeField] private float popupSeconds = 3f;       // 出す長さ（秒）。最後の 0.5 秒でうすくなって消える

    [Header("「UI を作る」で使うフォント（TMP の文字をどれか 1 つ）")]
    [SerializeField] private TMP_Text fontSource;

    private const float RefreshInterval = 0.5f;     // 星・アイテムの数を数え直す間隔（秒）

    private GameManager gm;
    private ShopData shop;
    private CanvasGroup popupGroup;
    private float nextRefresh;
    private float popupTimer;
    private int shownPoints = -1;
    private bool shopPending;           // レベルアップのお知らせのあとに、お店のお知らせを出す
    private bool ready;

    /// <summary>GameManager から呼ぶ。ワールド画面に入ったとき・戻ったとき。</summary>
    public void Init(GameManager manager)
    {
        gm = manager;
        if (shop == null) shop = FindShopData();
        if (popup != null)
        {
            popupGroup = popup.GetComponent<CanvasGroup>();
            if (popupGroup == null) popupGroup = popup.AddComponent<CanvasGroup>();
            popupGroup.blocksRaycasts = false;
            popupGroup.interactable = false;
            popup.SetActive(false);
        }
        gameObject.SetActive(true);
        ready = true;
        shownPoints = -1;
        Refresh(true);
    }

    /// <summary>図鑑（CollectionItem）が持っている ShopData を、読み込み済みのものから探す。</summary>
    private static ShopData FindShopData()
    {
        var all = Resources.FindObjectsOfTypeAll<ShopData>();
        return all.Length > 0 ? all[0] : null;
    }

    void Update()
    {
        if (!ready) return;

        if (Time.unscaledTime >= nextRefresh)
        {
            nextRefresh = Time.unscaledTime + RefreshInterval;
            Refresh(false);
        }

        if (popup != null && popup.activeSelf)
        {
            popupTimer -= Time.unscaledDeltaTime;
            if (popupGroup != null) popupGroup.alpha = Mathf.Clamp01(popupTimer / 0.5f);
            if (popupTimer <= 0f)
            {
                popup.SetActive(false);
                if (shopPending)
                {
                    shopPending = false;
                    ShowShop();
                }
            }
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
        if (levelText != null) levelText.text = string.Format(levelFormat, level);
        if (gaugeFill != null)
        {
            float progress = LevelSystem.Progress(points);
            gaugeFill.anchorMin = new Vector2(0f, gaugeFill.anchorMin.y);
            gaugeFill.anchorMax = new Vector2(progress, gaugeFill.anchorMax.y);
        }

        CheckNews(level);
    }

    /// <summary>レベルアップ・お店のアイテムがふえたかを調べ、あればお知らせを出す。</summary>
    private void CheckNews(int level)
    {
        if (GameManager.guestMode) return;      // ゲストは保存されないので、お知らせも保存もしない
        int[] settings = gm.savedata.Settings;
        if (settings == null || settings.Length <= se.LastShopTier) return;

        bool levelUp = false;
        int last = settings[se.LastLevel];
        if (last <= 0) settings[se.LastLevel] = level;      // はじめて：お知らせは出さず、今のレベルを入れるだけ
        else if (level > last)
        {
            settings[se.LastLevel] = level;
            levelUp = true;
        }

        bool shopUp = false;
        int tier1 = ShopList.ShopTier(gm.savedata) + 1;     // 0 と区別するため ＋1 で持つ
        int lastTier1 = settings[se.LastShopTier];
        if (lastTier1 <= 0) settings[se.LastShopTier] = tier1;  // はじめて：お知らせは出さない
        else if (tier1 > lastTier1)
        {
            settings[se.LastShopTier] = tier1;
            shopUp = true;
        }

        if (levelUp || shopUp) ShowNews(level, levelUp, shopUp);
    }

    /// <summary>レベルアップを先に出し、お店のお知らせはそのあと。お店だけならすぐ出す。</summary>
    private void ShowNews(int level, bool levelUp, bool shopUp)
    {
        if (levelUp)
        {
            ShowLevelUp(level);
            if (shopUp) shopPending = true;
        }
        else if (shopUp)
        {
            if (popup != null && popup.activeSelf) shopPending = true;   // 出している途中なら、終わってから
            else ShowShop();
        }
    }

    private void ShowLevelUp(int level)
    {
        if (popup == null) return;
        SetVisible(popupTitle, true);
        SetVisible(popupBody, true);
        SetVisible(shopText, false);
        if (popupBody != null) popupBody.text = string.Format(popupFormat, level);
        Open();
    }

    private void ShowShop()
    {
        if (popup == null || shopText == null) return;
        SetVisible(popupTitle, false);
        SetVisible(popupBody, false);
        SetVisible(shopText, true);
        shopText.text = shopLine;
        Open();
    }

    private void Open()
    {
        popupTimer = popupSeconds;
        if (popupGroup != null) popupGroup.alpha = 1f;
        popup.SetActive(true);
    }

    private static void SetVisible(TMP_Text t, bool on)
    {
        if (t != null) t.gameObject.SetActive(on);
    }

    /// <summary>エディタで試すとき用（⋮ メニュー、再生中のみ）。</summary>
    [ContextMenu("お知らせを試しに出す：レベルアップ（再生中）")]
    private void TestPopupLevel() { TestPopup(true, false); }
    [ContextMenu("お知らせを試しに出す：お店だけ（再生中）")]
    private void TestPopupShop() { TestPopup(false, true); }
    [ContextMenu("お知らせを試しに出す：両方（再生中）")]
    private void TestPopupBoth() { TestPopup(true, true); }

    private void TestPopup(bool levelUp, bool shopUp)
    {
        if (!Application.isPlaying || gm == null) return;
        ShowNews(LevelSystem.LevelOf(LevelSystem.Points(gm.savedata, shop)), levelUp, shopUp);
    }

#if UNITY_EDITOR
    /// <summary>
    /// ひととおりの UI（左上のパネル・文字・ゲージ、真ん中のお知らせ）を子に作り、欄につなぐ。
    /// 作ったあとは、シーンで位置・大きさ・色を自由に変えてよい（再生しても上書きしない）。
    /// </summary>
    [ContextMenu("UI を作る")]
    private void BuildUI()
    {
        if (fontSource == null)
        {
            Debug.LogWarning("LevelHud：「Font Source」に TMP の文字をどれか 1 つ入れてから「UI を作る」をしてください。");
            return;
        }
        if (levelText != null || popup != null)
        {
            Debug.LogWarning("LevelHud：もう UI があります。作り直すときは、子のオブジェクトを消し、欄を空にしてからにしてください。");
            return;
        }

        var root = (RectTransform)transform;
        UnityEditor.Undo.RecordObject(this, "LevelHud UI を作る");

        // 左上のパネル
        var panel = MakeImage("Panel", root, new Color(0f, 0f, 0f, 0.4f));
        SetRect(panel, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(20f, -20f), new Vector2(260f, 70f));
        levelText = MakeText("LevelText", panel, 36f, TextAlignmentOptions.Left);
        levelText.text = string.Format(levelFormat, 1);
        SetRect(levelText.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -6f), new Vector2(-24f, 44f));
        var gaugeBack = MakeImage("GaugeBack", panel, new Color(1f, 1f, 1f, 0.25f));
        SetRect(gaugeBack, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 10f), new Vector2(-24f, 8f));
        gaugeFill = MakeImage("GaugeFill", gaugeBack, new Color(1f, 0.85f, 0.2f, 1f));
        gaugeFill.anchorMin = new Vector2(0f, 0f);
        gaugeFill.anchorMax = new Vector2(0.5f, 1f);
        gaugeFill.pivot = new Vector2(0f, 0.5f);
        gaugeFill.offsetMin = Vector2.zero;
        gaugeFill.offsetMax = Vector2.zero;

        // 真ん中のお知らせ
        var pop = MakeImage("LevelUpPopup", root, new Color(0f, 0f, 0f, 0.6f));
        SetRect(pop, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(700f, 220f));
        pop.gameObject.AddComponent<CanvasGroup>();
        var title = MakeText("Title", pop, 80f, TextAlignmentOptions.Center);
        popupTitle = title;
        title.text = "レベルアップ！";
        title.color = new Color(1f, 0.9f, 0.3f, 1f);
        SetRect(title.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -10f), new Vector2(0f, 110f));
        popupBody = MakeText("Body", pop, 44f, TextAlignmentOptions.Center);
        popupBody.text = string.Format(popupFormat, 2);
        SetRect(popupBody.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 20f), new Vector2(0f, 64f));
        popup = pop.gameObject;
        popup.SetActive(false);

        UnityEditor.EditorUtility.SetDirty(this);
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(gameObject.scene);
    }

    /// <summary>
    /// すでに「UI を作る」をしたあとに、お店のお知らせ用の文字（Shop Text）と Popup Title の欄を足す。
    /// Shop Text は Body の下に作るので、LevelUpPopup の高さや位置はシーンで合わせること。
    /// </summary>
    [ContextMenu("お店のお知らせの文字を足す")]
    private void BuildShopText()
    {
        if (popup == null)
        {
            Debug.LogWarning("LevelHud：先に「UI を作る」をしてください。");
            return;
        }
        UnityEditor.Undo.RecordObject(this, "LevelHud お店の文字を足す");
        if (popupTitle == null)
        {
            var t = popup.transform.Find("Title");
            if (t != null) popupTitle = t.GetComponent<TMP_Text>();
        }
        if (shopText == null)
        {
            if (fontSource == null)
            {
                Debug.LogWarning("LevelHud：「Font Source」に TMP の文字をどれか 1 つ入れてください。");
                return;
            }
            var pop = (RectTransform)popup.transform;
            shopText = MakeText("ShopText", pop, 40f, TextAlignmentOptions.Center);
            shopText.text = shopLine;
            shopText.color = new Color(0.6f, 1f, 0.6f, 1f);
            SetRect(shopText.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 1f), new Vector2(0f, -10f), new Vector2(0f, 56f));
        }
        UnityEditor.EditorUtility.SetDirty(this);
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(gameObject.scene);
    }

    private static RectTransform MakeImage(string name, RectTransform parent, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        UnityEditor.Undo.RegisterCreatedObjectUndo(go, "LevelHud UI を作る");
        go.transform.SetParent(parent, false);
        var img = go.GetComponent<Image>();
        img.color = color;
        img.raycastTarget = false;
        return (RectTransform)go.transform;
    }

    private TMP_Text MakeText(string name, RectTransform parent, float size, TextAlignmentOptions align)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
        UnityEditor.Undo.RegisterCreatedObjectUndo(go, "LevelHud UI を作る");
        go.transform.SetParent(parent, false);
        var t = go.GetComponent<TextMeshProUGUI>();
        t.font = fontSource.font;
        t.fontSharedMaterial = fontSource.fontSharedMaterial;
        t.fontStyle = FontStyles.Bold;
        t.fontSize = size;
        t.color = Color.white;
        t.alignment = align;
        t.enableWordWrapping = false;
        t.overflowMode = TextOverflowModes.Overflow;
        t.raycastTarget = false;
        return t;
    }

    private static void SetRect(RectTransform rt, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 pos, Vector2 sizeDelta)
    {
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.pivot = pivot;
        rt.anchoredPosition = pos;
        rt.sizeDelta = sizeDelta;
    }
#endif
}

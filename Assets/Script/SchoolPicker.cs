using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// 所属（学校）を選ぶ部品。ブースの端末と、GIGA 端末の参加の両方で使えるよう、EventResult から切り離してある。
/// 学校の一覧は Resources/EventSchools.json。読みをローマ字で打つと、かなにして、読みの前から一致する学校を候補に出す。
/// いちばん下には、いつも「その他（県外など）」（code = OtherCode）を出す。
/// 選び方：上下の矢印キー＋Enter、またはクリック（タッチ）。Backspace で 1 字けす。
/// シーンは触らず、CodeBanner と同じく、実行時に既存の Canvas の子として作る。フォントは渡された既存の文字と同じもの。
/// キーは呼び出し側から HandleKey で渡す（1 文字、"Enter"、"Backspace"、"ArrowUp"、"ArrowDown"）。
/// </summary>
public class SchoolPicker : MonoBehaviour
{
    public const string OtherCode = "OTHER";

    [Serializable] private class SchoolData { public string code; public string name; public string city; public string yomi; }
    [Serializable] private class SchoolList { public SchoolData[] schools; }

    private const int MaxCandidates = 6;
    private const int MaxInputLength = 20;
    private const string OtherLabel = "その他（県外など）";

    private static SchoolData[] allSchools;

    private TMP_Text fontSource;
    private RectTransform canvasRect;
    private RectTransform root;
    private TMP_Text promptText;
    private TMP_Text inputText;
    private TMP_Text moreText;
    private TMP_Text hintText;
    private readonly List<Row> rows = new List<Row>();
    private Row otherRow;
    private Vector2 lastCanvasSize;

    private RomajiKanaInput kana;
    private readonly List<SchoolData> candidates = new List<SchoolData>();
    private int moreCount;
    private int selected = -1;      // 0..candidates.Count-1 が学校、candidates.Count が「その他」、-1 は選んでいない
    private Action<string> onChosen;
    private bool finished;

    private class Row
    {
        public RectTransform rect;
        public Image background;
        public TMP_Text label;
        public int index;
    }

    /// <summary>選ぶ画面を開いている間 true。</summary>
    public bool IsOpen => root != null && root.gameObject.activeSelf;

    /// <summary>fontSource と同じ Canvas の子に作る。作れなければ null。</summary>
    public static SchoolPicker Create(TMP_Text fontSource)
    {
        if (fontSource == null) return null;
        Canvas canvas = fontSource.canvas;
        if (canvas == null) return null;
        canvas = canvas.rootCanvas;

        var go = new GameObject("SchoolPicker", typeof(RectTransform), typeof(Image));
        go.transform.SetParent(canvas.transform, false);
        go.transform.SetAsLastSibling();
        var picker = go.AddComponent<SchoolPicker>();
        picker.fontSource = fontSource;
        picker.canvasRect = canvas.GetComponent<RectTransform>();
        picker.root = go.GetComponent<RectTransform>();
        var bg = go.GetComponent<Image>();
        bg.color = new Color(0f, 0f, 0f, 0.88f);
        bg.raycastTarget = true;        // うしろの画面を触れないようにする
        picker.Build();
        go.SetActive(false);
        return picker;
    }

    private void Build()
    {
        SetRect(root, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        promptText = MakeText("Prompt", FontStyles.Normal, TextAlignmentOptions.Center);
        inputText = MakeText("Input", FontStyles.Bold, TextAlignmentOptions.Center);
        moreText = MakeText("More", FontStyles.Normal, TextAlignmentOptions.Center);
        hintText = MakeText("Hint", FontStyles.Normal, TextAlignmentOptions.Center);
        for (int i = 0; i < MaxCandidates; i++) rows.Add(MakeRow(i));
        otherRow = MakeRow(-1);
        otherRow.label.text = OtherLabel;
    }

    private TMP_Text MakeText(string name, FontStyles style, TextAlignmentOptions align)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
        go.transform.SetParent(root, false);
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

    private Row MakeRow(int index)
    {
        var go = new GameObject(index >= 0 ? "Row" + index : "RowOther", typeof(RectTransform), typeof(Image), typeof(RowClick));
        go.transform.SetParent(root, false);
        var row = new Row { rect = go.GetComponent<RectTransform>(), background = go.GetComponent<Image>(), index = index };
        row.background.raycastTarget = true;
        row.label = MakeText("Label", FontStyles.Normal, TextAlignmentOptions.Left);
        row.label.transform.SetParent(go.transform, false);
        var rc = go.GetComponent<RowClick>();
        rc.owner = this;
        rc.row = row;
        return row;
    }

    // クリック（タッチ）を受ける
    private class RowClick : MonoBehaviour, IPointerClickHandler
    {
        public SchoolPicker owner;
        public Row row;
        public void OnPointerClick(PointerEventData eventData)
        {
            if (owner != null) owner.ClickRow(row);
        }
    }

    /// <summary>開く。prompt は上に出す文言、onChosen には選んだ学校の code（「その他」は OTHER）を渡す。</summary>
    public void Open(string prompt, Action<string> onChosen)
    {
        LoadSchools();
        this.onChosen = onChosen;
        finished = false;
        kana = new RomajiKanaInput(MaxInputLength);
        selected = -1;
        promptText.text = prompt ?? "";
        root.SetAsLastSibling();
        root.gameObject.SetActive(true);
        Refresh();
        Layout();
    }

    /// <summary>選ばずに閉じる（時間切れなど）。onChosen は呼ばない。</summary>
    public void Close()
    {
        finished = true;
        onChosen = null;
        if (root != null) root.gameObject.SetActive(false);
    }

    private static void LoadSchools()
    {
        if (allSchools != null) return;
        allSchools = new SchoolData[0];
        var asset = Resources.Load<TextAsset>("EventSchools");
        if (asset == null)
        {
            Debug.LogWarning("SchoolPicker：EventSchools.json が見つかりません");
            return;
        }
        try
        {
            var list = JsonUtility.FromJson<SchoolList>(asset.text);
            if (list != null && list.schools != null) allSchools = list.schools;
        }
        catch (Exception e)
        {
            Debug.LogWarning("SchoolPicker：EventSchools.json を読めません：" + e.Message);
        }
    }

    /// <summary>キーを受ける。1 文字、"Enter"、"Backspace"、"ArrowUp"、"ArrowDown"。</summary>
    public void HandleKey(string key)
    {
        if (!IsOpen || finished) return;
        int count = candidates.Count + 1;       // 学校＋「その他」
        switch (key)
        {
            case "ArrowDown":
                selected = selected < 0 ? 0 : (selected + 1) % count;
                Redraw();
                return;
            case "ArrowUp":
                selected = selected < 0 ? count - 1 : (selected + count - 1) % count;
                Redraw();
                return;
            case "Enter":
                if (selected >= 0) Choose(selected);        // 何も選んでいないときの Enter は無視（まちがえて「その他」にしない）
                return;
            case "Backspace":
                kana.Backspace();
                break;
            default:
                if (key.Length != 1) return;
                kana.Add(key[0]);
                break;
        }
        Refresh();
    }

    private void ClickRow(Row row)
    {
        if (!IsOpen || finished) return;
        Choose(row.index >= 0 ? row.index : candidates.Count);
    }

    private void Choose(int index)
    {
        string code = index >= 0 && index < candidates.Count ? candidates[index].code : OtherCode;
        finished = true;
        var cb = onChosen;
        onChosen = null;
        root.gameObject.SetActive(false);
        cb?.Invoke(code);
    }

    // 入力が変わったとき：候補を作り直す
    private void Refresh()
    {
        candidates.Clear();
        moreCount = 0;
        string yomi = kana.Kana;
        if (yomi.Length > 0)
        {
            foreach (var s in allSchools)
            {
                if (s == null || s.code == OtherCode || string.IsNullOrEmpty(s.yomi) || !s.yomi.StartsWith(yomi, StringComparison.Ordinal)) continue;
                if (candidates.Count < MaxCandidates) candidates.Add(s);
                else moreCount++;
            }
        }
        selected = candidates.Count > 0 ? 0 : -1;
        Redraw();
    }

    // 表示を更新する（選んでいる行の色など）
    private void Redraw()
    {
        string shown = kana.Display;
        inputText.text = shown.Length > 0 ? shown : "＿";
        for (int i = 0; i < rows.Count; i++)
        {
            bool on = i < candidates.Count;
            rows[i].rect.gameObject.SetActive(on);
            if (on) rows[i].label.text = candidates[i].name + "（" + candidates[i].city + "）";
            if (on) ApplyRowColor(rows[i], i);
        }
        ApplyRowColor(otherRow, candidates.Count);
        if (moreCount > 0) moreText.text = "もっと うってね（あと " + moreCount + " こう）";
        else if (kana.Kana.Length > 0 && candidates.Count == 0) moreText.text = "みつからないよ。うちなおしてね";
        else moreText.text = "";
        hintText.text = "↑↓ で えらんで Enter。クリックでも えらべるよ";
        if (canvasRect != null) Layout();
    }

    // 選んでいる行は黄色の地に黒い字、ほかはうすい地に白い字
    private void ApplyRowColor(Row row, int index)
    {
        bool on = index == selected;
        row.background.color = on ? new Color(1f, 0.85f, 0.25f, 1f) : new Color(1f, 1f, 1f, 0.15f);
        row.label.color = on ? Color.black : Color.white;
    }

    void Update()
    {
        if (IsOpen && canvasRect != null && canvasRect.rect.size != lastCanvasSize) Layout();
    }

    // 画面の高さに合わせて並べる（小学生が読める大きさ。画面の大きさが変わっても、はみ出さない）
    private void Layout()
    {
        Vector2 size = canvasRect.rect.size;
        lastCanvasSize = size;
        float h = size.y;
        float rowH = h * 0.068f;
        float font = h * 0.042f;
        float width = Mathf.Min(size.x * 0.9f, h * 1.3f);
        float gap = h * 0.01f;
        float y = -h * 0.04f;       // 上から下へ並べる

        y = PlaceText(promptText, font * 0.9f, font * 1.4f, width, y);
        y = PlaceText(inputText, font * 1.3f, font * 1.9f, width, y);
        for (int i = 0; i < rows.Count; i++)
        {
            if (!rows[i].rect.gameObject.activeSelf) continue;
            y = PlaceRow(rows[i], font, rowH, width, y, gap);
        }
        y = PlaceText(moreText, font * 0.8f, font * 1.2f, width, y);
        y = PlaceRow(otherRow, font, rowH, width, y - gap * 2f, gap);
        PlaceText(hintText, font * 0.7f, font * 1.2f, width, y - gap);
    }

    private float PlaceText(TMP_Text t, float fontSize, float height, float width, float y)
    {
        t.fontSize = fontSize;
        SetRect(t.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, y), new Vector2(width, height));
        return y - height;
    }

    private float PlaceRow(Row row, float font, float rowH, float width, float y, float gap)
    {
        SetRect(row.rect, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, y), new Vector2(width, rowH));
        row.label.fontSize = font;
        SetRect(row.label.rectTransform, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        row.label.margin = new Vector4(font * 0.6f, 0f, font * 0.3f, 0f);
        return y - rowH - gap;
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

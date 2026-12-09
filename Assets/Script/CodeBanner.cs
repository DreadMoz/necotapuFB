using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 主催者の画面に、あいことばを大きく出す表示。シーンは触らず、実行時に既存の Canvas の子として作る。
/// - Center：画面の真ん中に特大の数字。上に小さく「あいことば」を添える（高さの 1/4 ほどの大きさ）。
/// - Corner：右上に数字だけ（「あいことば」の文字は付けない）。
/// - Hidden：消す。
/// フォントは、渡された既存の文字（headerText・waitText）と同じものを使う。3D の景色の上でも読めるよう、数字は太字で、うすい背景を付ける。
/// 画面の大きさが変わったら、Canvas の大きさに合わせて作り直す（はみ出さない）。
/// </summary>
public class CodeBanner : MonoBehaviour
{
    public enum Mode { Hidden, Center, Corner }

    private TMP_Text codeText;
    private TMP_Text labelText;
    private Image background;
    private RectTransform root;
    private RectTransform canvasRect;
    private Mode mode = Mode.Hidden;
    private string code = "";
    private Vector2 lastCanvasSize;

    /// <summary>fontSource と同じ Canvas の子に作る。作れなければ null。</summary>
    public static CodeBanner Create(TMP_Text fontSource)
    {
        if (fontSource == null) return null;
        Canvas canvas = fontSource.canvas;
        if (canvas == null) return null;
        canvas = canvas.rootCanvas;

        var go = new GameObject("CodeBanner", typeof(RectTransform), typeof(Image));
        go.transform.SetParent(canvas.transform, false);
        go.transform.SetAsLastSibling();
        var banner = go.AddComponent<CodeBanner>();
        banner.canvasRect = canvas.GetComponent<RectTransform>();
        banner.root = go.GetComponent<RectTransform>();
        banner.background = go.GetComponent<Image>();
        banner.background.color = new Color(0f, 0f, 0f, 0.45f);
        banner.background.raycastTarget = false;
        banner.labelText = banner.MakeText("Label", fontSource, FontStyles.Normal);
        banner.codeText = banner.MakeText("Code", fontSource, FontStyles.Bold);
        go.SetActive(false);
        return banner;
    }

    private TMP_Text MakeText(string name, TMP_Text fontSource, FontStyles style)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
        go.transform.SetParent(root, false);
        var t = go.GetComponent<TextMeshProUGUI>();
        t.font = fontSource.font;
        t.fontSharedMaterial = fontSource.fontSharedMaterial;
        t.fontStyle = style;
        t.color = Color.white;
        t.alignment = TextAlignmentOptions.Center;
        t.enableWordWrapping = false;
        t.overflowMode = TextOverflowModes.Overflow;
        t.raycastTarget = false;
        return t;
    }

    public void Set(Mode newMode, string newCode, string label)
    {
        bool changed = newMode != mode || newCode != code;
        mode = newMode;
        code = newCode ?? "";
        if (labelText != null) labelText.text = label ?? "";
        bool show = mode != Mode.Hidden && code.Length > 0;
        if (root != null && root.gameObject.activeSelf != show) root.gameObject.SetActive(show);
        if (show && (changed || CanvasSizeChanged())) Layout();
    }

    void Update()
    {
        if (root != null && root.gameObject.activeSelf && CanvasSizeChanged()) Layout();
    }

    private bool CanvasSizeChanged()
    {
        return canvasRect != null && canvasRect.rect.size != lastCanvasSize;
    }

    private void Layout()
    {
        if (canvasRect == null) return;
        Vector2 size = canvasRect.rect.size;
        lastCanvasSize = size;
        float h = size.y;
        codeText.text = code;

        if (mode == Mode.Center)
        {
            float codeSize = h * 0.25f;
            float labelSize = h * 0.05f;
            float width = Mathf.Min(size.x * 0.9f, h * 1.0f);
            float height = codeSize * 1.35f + labelSize * 1.6f;
            SetRect(root, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(width, height));
            labelText.gameObject.SetActive(!string.IsNullOrEmpty(labelText.text));
            labelText.fontSize = labelSize;
            codeText.fontSize = codeSize;
            SetRect(labelText.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -labelSize * 0.2f), new Vector2(0f, labelSize * 1.4f));
            SetRect(codeText.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), Vector2.zero, new Vector2(0f, codeSize * 1.3f));
        }
        else
        {
            float codeSize = h * 0.07f;
            float width = Mathf.Min(size.x * 0.4f, codeSize * 3.6f);
            float height = codeSize * 1.4f;
            float margin = h * 0.015f;
            SetRect(root, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-margin, -margin), new Vector2(width, height));
            labelText.gameObject.SetActive(false);
            codeText.fontSize = codeSize;
            SetRect(codeText.rectTransform, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        }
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

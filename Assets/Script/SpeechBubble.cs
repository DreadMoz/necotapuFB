using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 話している相手（3D の Transform）の頭の上に、画面上でついていく吹き出し（UI）。
/// Show(相手, 文) で出し、Hide() で消すだけで使える。受付のひつじのセリフ、頭の上の目印、
/// あとで NPC のねこにヒントをしゃべらせるときなどに使い回す。
/// - Canvas の下の UI（Image に吹き出しの画像を Sliced で設定）に付け、子に TMP_Text を 1 つ置く。
/// - 大きさは文の長さに合わせてこのスクリプトが決める（はばに上限があり、長い文は折り返す）。
/// - 位置は毎フレーム、相手の立っている位置の真上（高さは Renderer の上の端）＋ headMargin をカメラから見た位置に合わせる。
/// </summary>
[RequireComponent(typeof(RectTransform))]
public class SpeechBubble : MonoBehaviour
{
    [SerializeField] private TMP_Text label;                        // 文を出す TMP（子に置く）
    [SerializeField] private Camera worldCamera;                    // 相手を映しているカメラ（空なら Camera.main）
    [SerializeField] private float headMargin = 0.3f;               // 頭の上からさらに上へずらす量（ワールドの長さ）
    [SerializeField] private Vector2 screenOffset = Vector2.zero;   // 画面上でのずれ（UI の単位）
    [SerializeField] private float minWidth = 240f;                 // 吹き出しのはばの下限（9 スライスの左右の枠より広く）
    [SerializeField] private float maxWidth = 520f;                 // 吹き出しのはばの上限（これより長い文は折り返す）
    [SerializeField] private Vector2 padding = new Vector2(48f, 28f);   // 文のまわりの余白（左右の合計、上下の合計）
    [SerializeField] private float tailHeight = 32f;                // 下のしっぽの高さ（文がしっぽに重ならないよう、下に足す余白）
    [SerializeField, Range(0f, 1f)] private float tailTipRatio = 0.5f; // しっぽの先の位置（吹き出しのはばに対する割合。0＝左はし、0.5＝まん中、1＝右はし）。この点を頭に合わせる
    [SerializeField] private float bobAmplitude = 0f;               // 上下にゆれる大きさ（UI の単位。0 でゆれない）
    [SerializeField] private float bobSpeed = 2f;                   // 上下にゆれる速さ
    [SerializeField, Range(0f, 1f)] private float backgroundAlpha = 1f; // 背景（吹き出しの画像）の濃さ。1＝そのまま、小さいほど半透明。文字には効かない

    private RectTransform rect;
    private RectTransform parentRect;
    private Canvas canvas;
    private Transform target;
    private Renderer[] targetRenderers;
    private Graphic[] graphics;
    private Image background;           // 吹き出しの背景（このオブジェクト自身の Image）
    private float backgroundBaseAlpha = 1f;
    private bool onScreen = true;

    /// <summary>出しているか。</summary>
    public bool IsShown => target != null && gameObject.activeSelf;

    void Awake()
    {
        Init();
        if (target == null) gameObject.SetActive(false);
    }

    private void Init()
    {
        if (rect != null) return;
        rect = (RectTransform)transform;
        rect.pivot = new Vector2(Mathf.Clamp01(tailTipRatio), 0f);     // 下の端（しっぽの先）を相手の頭に合わせる
        parentRect = rect.parent as RectTransform;
        canvas = GetComponentInParent<Canvas>();
        if (label == null) label = GetComponentInChildren<TMP_Text>(true);
        graphics = GetComponentsInChildren<Graphic>(true);
        // 吹き出しはクリックを受けない（奥の地形やボタンをクリックできるように）
        foreach (Graphic g in graphics) g.raycastTarget = false;
        background = GetComponent<Image>();
        if (background != null) backgroundBaseAlpha = background.color.a;
        if (label != null)
        {
            // 文は吹き出しいっぱいに広げ、余白としっぽのぶんだけ内側に置く
            RectTransform lr = label.rectTransform;
            lr.anchorMin = Vector2.zero;
            lr.anchorMax = Vector2.one;
            lr.offsetMin = new Vector2(padding.x / 2f, padding.y / 2f + tailHeight);
            lr.offsetMax = new Vector2(-padding.x / 2f, -padding.y / 2f);
            label.enableWordWrapping = true;
        }
    }

    /// <summary>相手の頭の上に文を出す。同じ相手のまま文だけ変えるときも呼んでよい。</summary>
    public void Show(Transform speaker, string text)
    {
        Init();
        if (speaker == null || string.IsNullOrEmpty(text))
        {
            Hide();
            return;
        }
        if (speaker != target)
        {
            target = speaker;
            targetRenderers = speaker.GetComponentsInChildren<Renderer>();
        }
        gameObject.SetActive(true);
        if (label != null)
        {
            label.text = text;
            Resize(text);
        }
        Follow();
    }

    /// <summary>吹き出しを消す。</summary>
    public void Hide()
    {
        target = null;
        targetRenderers = null;
        gameObject.SetActive(false);
    }

    // 文の長さに合わせて大きさを決める
    private void Resize(string text)
    {
        float innerMax = Mathf.Max(1f, maxWidth - padding.x);
        Vector2 pref = label.GetPreferredValues(text, innerMax, 0f);
        float width = Mathf.Clamp(pref.x + padding.x, minWidth, maxWidth);
        float height = label.GetPreferredValues(text, width - padding.x, 0f).y + padding.y + tailHeight;
        rect.sizeDelta = new Vector2(width, height);
        rect.pivot = new Vector2(Mathf.Clamp01(tailTipRatio), 0f);
    }

    void LateUpdate()
    {
        if (target == null)
        {
            if (gameObject.activeSelf) gameObject.SetActive(false);     // 相手が消えた
            return;
        }
        Follow();
    }

    // 相手の頭の上（画面上の位置）に合わせる
    private void Follow()
    {
        Camera cam = (worldCamera != null) ? worldCamera : Camera.main;
        if (cam == null || parentRect == null) return;

        ApplyBackgroundAlpha();
        Vector3 head = HeadPosition() + Vector3.up * headMargin;
        Vector3 screen = cam.WorldToScreenPoint(head);
        SetOnScreen(screen.z > 0f);     // カメラのうしろにいるときは出さない
        if (screen.z <= 0f) return;

        Camera uiCam = (canvas == null || canvas.renderMode == RenderMode.ScreenSpaceOverlay) ? null : canvas.worldCamera;
        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(parentRect, screen, uiCam, out Vector2 local))
        {
            float bob = (bobAmplitude > 0f) ? Mathf.Sin(Time.time * bobSpeed) * bobAmplitude : 0f;
            rect.pivot = new Vector2(Mathf.Clamp01(tailTipRatio), 0f);     // しっぽの先を頭に合わせる（Play 中に値を変えてもすぐ効くよう、毎フレーム）
            rect.anchoredPosition = Vector2.zero;   // 親の基準点に合わせてから、位置を決める
            rect.localPosition = new Vector3(local.x + screenOffset.x, local.y + screenOffset.y + bob, 0f);
        }
    }

    // 背景の Image にだけ濃さを反映する（Play 中に値を変えてもすぐ効くよう、毎フレーム）
    private void ApplyBackgroundAlpha()
    {
        if (background == null) return;
        Color c = background.color;
        float a = backgroundBaseAlpha * backgroundAlpha;
        if (!Mathf.Approximately(c.a, a))
        {
            c.a = a;
            background.color = c;
        }
    }

    // 相手の Renderer を合わせた箱の上の端。Renderer がなければ相手の位置
    private Vector3 HeadPosition()
    {
        bool found = false;
        Bounds bounds = new Bounds(target.position, Vector3.zero);
        if (targetRenderers != null)
        {
            foreach (var r in targetRenderers)
            {
                if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                if (r is ParticleSystemRenderer) continue;
                if (!found) { bounds = r.bounds; found = true; }
                else bounds.Encapsulate(r.bounds);
            }
        }
        if (!found) return target.position;
        // 横の位置は相手の立っている位置（足もとの中心）を使い、高さだけ Renderer の上の端から取る。
        // 素材によっては Renderer の箱が体からずれていて、向きによって吹き出しが横にずれるため。
        return new Vector3(target.position.x, bounds.max.y, target.position.z);
    }

    private void SetOnScreen(bool on)
    {
        if (onScreen == on) return;
        onScreen = on;
        foreach (var g in graphics)
        {
            if (g != null) g.enabled = on;
        }
    }
}

using System.Runtime.InteropServices;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// なら共育フェスの受付ウィンドウ（WorldScene）。作りは RaceReception にならう。
/// イベントねこ（EventGigaNeko）にぶつかると Player.cs から Open() が呼ばれる。
/// 時期ごとにセリフとボタンが変わる（文言は EventGigaMessages、時期は EventGigaConfig）。
/// 今回動くのは「くわしく みる」だけ。「さんか」「カード」は後の指令で作るため、いまは表示しない。
/// </summary>
public class EventGigaReception : MonoBehaviour
{
    [SerializeField] private GameObject window;             // 受付ウィンドウ全体（ふだんは非表示）
    [SerializeField] private Button infoButton;             // 「くわしく みる」
    [SerializeField] private Button joinButton;             // 「さんか」（後の指令で動かす。いまは出さない）
    [SerializeField] private Button cardButton;             // 「カード」（後の指令で動かす。いまは出さない）
    [SerializeField] private Button backButton;             // もどる
    [SerializeField] private TMP_Text messageText;          // セリフの表示（使わないなら空でよい）
    [SerializeField] private SpeechBubble bubble;           // セリフを出す吹き出し
    [SerializeField] private Transform speaker;             // 吹き出しを出す相手（イベントねこ）

    [Header("エディタ用：時期を固定する（ビルドでは無視される）")]
    [Tooltip("-1 = 端末の時計どおり / 0 = 予告 / 1 = 当日 / 2 = あと / 3 = おわり")]
    [SerializeField] private int fixedPhase = -1;

    // 後の指令で「さんか」「カード」を動かすときの呼び出し口（いまは誰も設定しない）
    public System.Action JoinRequested;
    public System.Action CardRequested;
    // 「さんか」を出してよいか（後の指令で、サーバーの受付が ON のときだけ true にする）
    public bool JoinAvailable { get; set; } = false;

    public bool IsOpen { get; private set; }

    /// <summary>いまの時期（Inspector の固定を含む）。</summary>
    public EventGigaConfig.Phase CurrentPhase => EventGigaConfig.Resolve(fixedPhase);

#if UNITY_WEBGL && !UNITY_EDITOR
    [DllImport("__Internal")] private static extern void OpenUrlJslib(string url);
#endif

    void Awake()
    {
        if (window != null) window.SetActive(false);
        if (infoButton != null) infoButton.onClick.AddListener(OpenOfficialSite);
        if (joinButton != null) joinButton.onClick.AddListener(() => { if (JoinRequested != null) JoinRequested(); });
        if (cardButton != null) cardButton.onClick.AddListener(() => { if (CardRequested != null) CardRequested(); });
        if (backButton != null) backButton.onClick.AddListener(Close);
    }

    public void Open()
    {
        if (IsOpen) return;
        EventGigaConfig.Phase phase = CurrentPhase;
        if (phase == EventGigaConfig.Phase.Over) return;   // おわりの時期は開かない

        IsOpen = true;
        if (window != null) window.SetActive(true);
        ApplyButtons(phase);
        SetMessage(EventGigaMessages.Get(phase));
    }

    public void Close()
    {
        IsOpen = false;
        if (window != null) window.SetActive(false);
        if (bubble != null) bubble.Hide();
    }

    // 時期ごとのボタン。「さんか」「カード」は今回は必ず非表示（後の指令で出す）
    private void ApplyButtons(EventGigaConfig.Phase phase)
    {
        SetActive(infoButton, phase == EventGigaConfig.Phase.Preview || phase == EventGigaConfig.Phase.Day);
        SetActive(joinButton, false);   // 当日かつ JoinAvailable のときに出す予定（後の指令）
        SetActive(cardButton, false);   // 当日・あとで出す予定（後の指令）
        SetActive(backButton, true);
    }

    private static void SetActive(Button b, bool on)
    {
        if (b != null) b.gameObject.SetActive(on);
    }

    private void OpenOfficialSite()
    {
        SetMessage(EventGigaMessages.AfterInfo);
#if UNITY_WEBGL && !UNITY_EDITOR
        OpenUrlJslib(EventGigaConfig.OfficialUrl);
#else
        Application.OpenURL(EventGigaConfig.OfficialUrl);
#endif
    }

    private void SetMessage(string text)
    {
        if (messageText != null) messageText.text = text;
        if (bubble != null)
        {
            if (IsOpen && speaker != null) bubble.Show(speaker, text);
            else bubble.Hide();
        }
    }
}

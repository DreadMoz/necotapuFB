using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// イベント用のタイトル画面（TitleScene のパネル）。TitleSky が、イベントの端末のときに Begin を呼んで出す。
/// 部門を選び、ねこを（2 回まで）かえて、スタートでタイピング（ことわざ）へ進む。
/// タイトルに来るたびに evInfo を 1 回呼び、受付の状態を確かめる。
/// Button の OnClick に SelectSmall / SelectBig / SelectAdult / SelectSenior / ChangeCat / StartChallenge / Retry をつなぐ。
/// </summary>
public class EventTitle : MonoBehaviour
{
    [SerializeField] private GameManager gm;
    [SerializeField] private EventLoadout loadout;

    [SerializeField] private TextMeshProUGUI eventNameText;        // イベント名
    [SerializeField] private TextMeshProUGUI labelText;            // 端末の名札（「1ばん」）
    [SerializeField] private TextMeshProUGUI messageText;          // メッセージ
    [SerializeField] private Button smallButton;        // しょうがくせい
    [SerializeField] private Button bigButton;          // ちゅう・こうこうせい
    [SerializeField] private Button adultButton;        // おとな
    [SerializeField] private Button seniorButton;       // シニア
    [SerializeField] private TextMeshProUGUI totalText;  // みんなの たぷたぷ（なくても動く）
    [SerializeField] private Button changeCatButton;    // ねこを かえる
    [SerializeField] private TextMeshProUGUI changeCatText;
    [SerializeField] private Button startButton;
    [SerializeField] private Button retryButton;        // もういちど しらべる

    [SerializeField] private int changeCatMax = 2;                  // 1 人が、ねこをかえられる回数
    [SerializeField] private float infoRetrySeconds = 10f;          // つながらないとき、問い合わせ直す間隔
    [SerializeField] private Color selectedColor = new Color(1f, 0.85f, 0.3f);
    [SerializeField] private Color normalColor = Color.white;

    public const string TypingPath = "TextCustom/kotowaza";

    private enum Phase { Checking, Open, Closed, Pass, Net }

    private ChibiCat cat;
    private Phase phase = Phase.Checking;
    private string div = "";            // "s"・"h"・"a"・"o"。まだ選んでいなければ空
    private int changesLeft;
    private bool started = false;
    private EventManager em;

    /// <summary>TitleSky から呼ぶ。cat はタイトルのねこ、label は端末の名札。</summary>
    public void Begin(ChibiCat titleCat, string label)
    {
        cat = titleCat;
        em = EventManager.Instance;
        gameObject.SetActive(true);

        if (labelText != null) labelText.text = label;
        if (eventNameText != null) eventNameText.text = "";

        loadout.PrepareSaveData(gm.savedata);
        changesLeft = changeCatMax;
        Roll();

        div = "";
        em.CurrentDiv = "s";
        PaintDiv();

        em.InfoReceived += OnInfo;
        SetPhase(Phase.Checking);
        em.RequestInfo();
        StartCoroutine(RetryLoop());
    }

    void OnDestroy()
    {
        if (em != null) em.InfoReceived -= OnInfo;
    }

    private IEnumerator RetryLoop()
    {
        while (true)
        {
            yield return new WaitForSecondsRealtime(infoRetrySeconds);
            if (phase == Phase.Net) em.RequestInfo();       // つながらないときは自動で問い合わせ直す
        }
    }

    private void OnInfo(EventManager.InfoMsg msg)
    {
        if (started || phase == Phase.Pass) return;
        if (!msg.ok)
        {
            if (msg.code == "pass" || msg.code == "noevent")
            {
                // 通行証が無効：通行証を消して、イベントモードをやめる（次に開いたときはふつうのタイトル）
                em.ForgetPass();
                GameManager.eventMode = false;
                SetPhase(Phase.Pass);
            }
            else
            {
                SetPhase(Phase.Net);
            }
            return;
        }
        if (eventNameText != null) eventNameText.text = msg.name ?? "";
        if (labelText != null && !string.IsNullOrEmpty(msg.label)) labelText.text = msg.label;
        UpdateTotal(msg);
        SetPhase(msg.state == "open" ? Phase.Open : Phase.Closed);
    }

    private void UpdateTotal(EventManager.InfoMsg msg)
    {
        if (totalText == null) return;
        if (msg.tot <= 0) { totalText.text = ""; return; }
        string text = $"みんなの たぷたぷ\n{msg.tot:N0}";
        if (msg.goals != null)
        {
            foreach (int g in msg.goals)
            {
                if (msg.tot < g)
                {
                    if (msg.tot * 100 >= (long)g * 95) text += $"\nもうすぐ {g:N0}！";
                    break;
                }
            }
        }
        totalText.text = text;
    }

    private void SetPhase(Phase p)
    {
        phase = p;
        Refresh();
    }

    private void Refresh()
    {
        bool open = phase == Phase.Open;
        bool usable = phase != Phase.Pass;
        SetActive(smallButton, usable);
        SetActive(bigButton, usable);
        SetActive(adultButton, usable);
        SetActive(seniorButton, usable);
        SetActive(changeCatButton, usable);
        if (smallButton != null) smallButton.interactable = open;
        if (bigButton != null) bigButton.interactable = open;
        if (adultButton != null) adultButton.interactable = open;
        if (seniorButton != null) seniorButton.interactable = open;
        SetActive(startButton, open && div != "");
        SetActive(retryButton, phase == Phase.Closed || phase == Phase.Net);
        UpdateChangeCatText();

        if (messageText == null) return;
        switch (phase)
        {
            case Phase.Checking: messageText.text = "しらべています…"; break;
            case Phase.Open: messageText.text = (div == "") ? "ぶもんを えらんでね" : "スタートを おしてね"; break;
            case Phase.Closed: messageText.text = "いまは うけつけて いません"; break;
            case Phase.Pass: messageText.text = "この たんまつは つかえません。かかりの人に つたえてね"; break;
            case Phase.Net: messageText.text = "つながりません"; break;
        }
    }

    private static void SetActive(Button b, bool on)
    {
        if (b != null) b.gameObject.SetActive(on);
    }

    // ---- ボタン ----

    public void SelectSmall() { SelectDiv("s"); }
    public void SelectBig() { SelectDiv("h"); }
    public void SelectAdult() { SelectDiv("a"); }
    public void SelectSenior() { SelectDiv("o"); }

    private void SelectDiv(string d)
    {
        if (phase != Phase.Open) return;
        div = d;
        em.CurrentDiv = d;
        PaintDiv();
        Refresh();
    }

    public void ChangeCat()
    {
        if (started || changesLeft <= 0) return;
        changesLeft--;
        Roll();
        UpdateChangeCatText();
    }

    public void Retry()
    {
        if (started) return;
        SetPhase(Phase.Checking);
        em.RequestInfo();
    }

    public void StartChallenge()
    {
        if (started || phase != Phase.Open || div == "") return;
        started = true;
        em.CurrentDiv = div;
        gm.savedata.Settings[se.Capital] = 0;
        GameManager.isOnlineRace = false;
        GameManager.isYubiMode = false;
        GameManager.TypingDataPath = TypingPath;
        GameManager.SceneNo = (int)scene.Typing;
        SceneManager.LoadScene("typingStage");
    }

    // ---- ねこ ----

    private void Roll()
    {
        loadout.Roll(gm.savedata);
        if (cat == null) return;
        int[] e = gm.savedata.Equipment;
        cat.setChara(e[eq.CatBody]);
        cat.changeEquipHands(e[eq.RightHand], e[eq.LeftHand], gm.checkBagItem());
        cat.changeEquipHead(e[eq.Head]);
        cat.changeEquipGlasses(e[eq.Glasses]);
    }

    private void UpdateChangeCatText()
    {
        if (changeCatText != null) changeCatText.text = $"ねこを かえる\n（あと {changesLeft} かい）";
        if (changeCatButton != null) changeCatButton.interactable = changesLeft > 0 && phase != Phase.Pass;
    }

    private void PaintDiv()
    {
        Paint(smallButton, div == "s");
        Paint(bigButton, div == "h");
        Paint(adultButton, div == "a");
        Paint(seniorButton, div == "o");
    }

    private void Paint(Button button, bool selected)
    {
        if (button == null) return;
        Image image = button.targetGraphic as Image;
        if (image != null) image.color = selected ? selectedColor : normalColor;
    }
}

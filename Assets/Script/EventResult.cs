using System;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// イベント用の結果画面（typingStage のパネル）。TypingSoft が、時間切れのときに Show を呼ぶ。
/// Kpm を出して記録を送り、10 位以内なら名前（ひらがな 6 文字まで）を入れてもらう。
/// 10 位に入らなければ「10位まで あと ○」。送れなければ「つながったら のります」（送り直しは JavaScript が行う）。
/// 正解率が低くて Kpm が 0 のときは、記録を送らず名前も出さない。
/// 小学生（s）・中高生（h）の部は、名前を決めたあと続けて学校を選ぶ（SchoolPicker）。大人・シニアの部は聞かない。
/// 一定時間たつか Enter で、イベントのタイトル（TitleScene）に戻る。
/// キーは TypingSoft から HandleKey で受け取る（結果を出している間だけ）。
/// </summary>
public class EventResult : MonoBehaviour
{
    [SerializeField] private GameManager gm;
    [SerializeField] private TextMeshProUGUI kpmText;          // Kpm
    [SerializeField] private TextMeshProUGUI rankText;         // 「3位！」「10位まで あと 25」
    [SerializeField] private TextMeshProUGUI messageText;      // メッセージ
    [SerializeField] private GameObject nameRoot;   // 名前入力の部分（入力中だけ出す）
    [SerializeField] private TextMeshProUGUI nameText;         // 入力中の名前（ひらがな）

    [SerializeField] private int nameMaxLength = 6;
    [SerializeField] private float sendTimeoutSeconds = 12f;        // これだけ待っても返事がなければ「つながったら のります」
    [SerializeField] private float returnSecondsNoName = 15f;       // 名前を入れないとき（または名前を決めたあと）、タイトルに戻るまで
    [SerializeField] private float returnSecondsNameIdle = 30f;     // 名前入力中、最後のキーからタイトルに戻るまで
    [SerializeField] private float inputGraceSeconds = 1.5f;        // 出てから、キーを受け付けるまで（打ち終わりの連打を拾わない）

    private const string NoNameText = "ななしのねこ";

    private const string SchoolPrompt = "がっこうの なまえを ローマじで うってね（れい：miyake）";

    private enum State { Hidden, Sending, NameInput, SchoolInput, Waiting }

    private State state = State.Hidden;
    private string rid;
    private string div;
    private bool resolved;              // 返事が来た、または待ちきれなかった（以後の返事は無視する）
    private bool nameDecided;
    private bool confirming;            // 名前の確認中（Enter：けってい／Backspace：なおす）
    private string confirmName = "";    // 確認中の名前
    private string inputMessage = "";   // 名前入力中のメッセージ（なおすときに戻す）
    private string decidedName = "";    // 決めた名前（学校を選び終えてから、一緒に送る）
    private SchoolPicker schoolPicker;
    private float returnAt = -1f;       // この時刻（Time.unscaledTime）にタイトルへ戻る
    private float acceptKeysAt;
    private RomajiKanaInput kana;
    private EventManager em;
    private bool leaving;

    /// <summary>結果を出している間 true。TypingSoft がキーをここに回す目印。</summary>
    public bool IsShown => state != State.Hidden;

    /// <summary>
    /// 結果を出す。kpm は今回の Kpm、tooManyMistakes は正解率が低くて記録にならないとき。
    /// </summary>
    public void Show(int kpm, bool tooManyMistakes)
    {
        gameObject.SetActive(true);
        acceptKeysAt = Time.unscaledTime + inputGraceSeconds;
        SetName(false);
        if (rankText != null) rankText.text = "";

        if (tooManyMistakes || kpm <= 0)
        {
            if (kpmText != null) kpmText.text = "---";
            SetMessage(tooManyMistakes ? "ミスが おおかったので きろくに ならなかったよ" : "うてた もじが なかったので きろくに ならなかったよ");
            Wait(returnSecondsNoName);
            return;
        }

        if (kpmText != null) kpmText.text = kpm.ToString();
        em = EventManager.Instance;
        if (em == null)
        {
            SetMessage("つながったら のります");
            Wait(returnSecondsNoName);
            return;
        }

        div = em.CurrentDiv;
        rid = Guid.NewGuid().ToString();
        resolved = false;
        state = State.Sending;
        SetMessage("きろくを おくっています…");
        em.SubmitReceived += OnSubmit;
        em.Submit(div, rid, kpm, MyEquip());
        StartCoroutine(SendTimeout());
    }

    void OnDestroy()
    {
        if (em != null) em.SubmitReceived -= OnSubmit;
    }

    private string MyEquip()
    {
        int[] e = gm.savedata.Equipment;
        string[] parts = new string[eq.BackpackType + 1];
        for (int i = 0; i < parts.Length; i++) parts[i] = (i < e.Length ? e[i] : 0).ToString();
        return string.Join(",", parts);
    }

    private IEnumerator SendTimeout()
    {
        yield return new WaitForSecondsRealtime(sendTimeoutSeconds);
        if (!resolved) ShowOffline();
    }

    private void OnSubmit(EventManager.SubmitMsg msg)
    {
        if (resolved || msg.rid != rid) return;     // 待ちきれたあとの返事は、もう知らせない
        if (!msg.ok)
        {
            switch (msg.code)
            {
                case "closed":
                case "ended":
                    resolved = true;
                    SetMessage("うけつけが おわっていたよ");
                    Wait(returnSecondsNoName);
                    break;
                case "pass":
                    resolved = true;
                    em.ForgetPass();
                    GameManager.eventMode = false;
                    SetMessage("この たんまつは つかえません。かかりの人に つたえてね");
                    Wait(returnSecondsNoName);
                    break;
                case "net":
                    ShowOffline();
                    break;
                default:
                    resolved = true;
                    SetMessage("きろくを おくれませんでした");
                    Wait(returnSecondsNoName);
                    break;
            }
            return;
        }

        resolved = true;
        if (msg.top10)
        {
            if (rankText != null) rankText.text = $"{msg.rank}位！";
            StartNameInput("なまえを いれてね（ひらがな 6 もじまで）");
        }
        else
        {
            if (rankText != null) rankText.text = msg.gap > 0 ? $"10位まで あと {msg.gap}" : "";
            SetMessage("ざんねん！ また ちょうせんしてね");
            Wait(returnSecondsNoName);
        }
    }

    // 送れなかった：JavaScript が送り直す。10 位に入っていれば名前もあとで一緒に届くので、名前入力は出す
    private void ShowOffline()
    {
        resolved = true;
        if (rankText != null) rankText.text = "";
        StartNameInput("つながったら のります。なまえを いれてね");
    }

    private void StartNameInput(string message)
    {
        state = State.NameInput;
        kana = new RomajiKanaInput(nameMaxLength);
        nameDecided = false;
        confirming = false;
        inputMessage = message;
        acceptKeysAt = Mathf.Max(acceptKeysAt, Time.unscaledTime + inputGraceSeconds);
        SetName(true);
        UpdateNameText();
        SetMessage(message);
        returnAt = Time.unscaledTime + returnSecondsNameIdle;
    }

    private void Wait(float seconds)
    {
        state = State.Waiting;
        returnAt = Time.unscaledTime + seconds;
    }

    /// <summary>TypingSoft から回ってくるキー。1 文字か、"Enter"、"Backspace"。</summary>
    public void HandleKey(string key)
    {
        if (state == State.Hidden || leaving) return;
        if (Time.unscaledTime < acceptKeysAt) return;

        if (state == State.SchoolInput)
        {
            if (schoolPicker != null) { schoolPicker.HandleKey(key); Touch(); }
            return;
        }

        if (state == State.NameInput && !nameDecided && confirming)
        {
            if (key == "Enter") DecideName(confirmName);
            else if (key == "Backspace") BackToInput();
            return;     // 確認中は文字を受け付けない
        }

        if (state == State.NameInput && !nameDecided)
        {
            if (key == "Enter") AskConfirm();
            else if (key == "Backspace") { kana.Backspace(); UpdateNameText(); Touch(); }
            else if (key.Length == 1) { kana.Add(key[0]); UpdateNameText(); Touch(); }
            return;
        }

        if (key == "Enter" && (state == State.Waiting || nameDecided))
        {
            ReturnToTitle();     // 結果を見終わった（名前を決めたあとの Enter を含む）
        }
    }

    private void Touch()
    {
        returnAt = Time.unscaledTime + returnSecondsNameIdle;
    }

    // 名前を決める前に確かめる（入れ直しができるように）
    private void AskConfirm()
    {
        confirmName = kana.Finish();
        confirming = true;
        string shown = confirmName.Length > 0 ? confirmName : NoNameText;
        if (nameText != null) nameText.text = shown;
        SetMessage($"「{shown}」で いいかな？\nEnter：けってい　Backspace：なおす");
        Touch();
    }

    // 確認から、名前入力に戻る
    private void BackToInput()
    {
        confirming = false;
        UpdateNameText();
        SetMessage(inputMessage);
        Touch();
    }

    private void DecideName(string name)
    {
        confirming = false;
        nameDecided = true;
        if (name.Length == 0)
        {
            if (nameText != null) nameText.text = NoNameText;      // 名前は送らない
            SetMessage("Enter で もどるよ");
        }
        else
        {
            if (nameText != null) nameText.text = name;
            if (AsksSchool() && StartSchoolInput(name)) return;
            em.SubmitName(div, rid, name);
            SetMessage("なまえを おくったよ！ Enter で もどるよ");
        }
        returnAt = Time.unscaledTime + returnSecondsNoName;
    }

    // 学校を聞くのは、小学生（s）と中高生（h）の部だけ
    private bool AsksSchool()
    {
        return div == "s" || div == "h";
    }

    // 学校を選ぶ画面を開く。作れなければ false（学校なしで名前だけ送る）
    private bool StartSchoolInput(string name)
    {
        if (schoolPicker == null) schoolPicker = SchoolPicker.Create(nameText);
        if (schoolPicker == null) return false;
        decidedName = name;
        state = State.SchoolInput;
        Touch();
        schoolPicker.Open(SchoolPrompt, OnSchoolChosen);
        return true;
    }

    private void OnSchoolChosen(string code)
    {
        if (state != State.SchoolInput) return;
        em.SubmitName(div, rid, decidedName, code);
        FinishAfterSchool();
    }

    private void FinishAfterSchool()
    {
        state = State.NameInput;        // 名前を決めたあとの状態に戻す（Enter でタイトルへ）
        nameDecided = true;
        SetMessage("なまえを おくったよ！ Enter で もどるよ");
        returnAt = Time.unscaledTime + returnSecondsNoName;
    }

    void Update()
    {
        if (state == State.Hidden || leaving || returnAt < 0f) return;
        if (Time.unscaledTime >= returnAt)
        {
            if (state == State.SchoolInput)
            {
                // 学校を選んでいる途中で時間切れ：学校なしのまま、名前だけ送る
                if (schoolPicker != null) schoolPicker.Close();
                em.SubmitName(div, rid, decidedName);
            }
            if (state == State.NameInput && !nameDecided)
            {
                // 名前を入れている途中（または確認中）で時間切れ：入れたところまでを名前として送る
                string name = confirming ? confirmName : kana.Finish();
                if (name.Length > 0) em.SubmitName(div, rid, name);
            }
            ReturnToTitle();
        }
    }

    private void ReturnToTitle()
    {
        if (leaving) return;
        leaving = true;
        GameManager.SceneNo = (int)scene.Title;
        SceneManager.LoadScene("TitleScene");
    }

    private void SetMessage(string text)
    {
        if (messageText != null) messageText.text = text;
    }

    private void SetName(bool on)
    {
        if (nameRoot != null) nameRoot.SetActive(on);
    }

    private void UpdateNameText()
    {
        if (nameText == null) return;
        // 入力を受け付けていることが分かるように、残りの文字数を「＿」で見せる（例：ねこk＿＿＿）
        var slots = new System.Collections.Generic.List<string>();
        foreach (char c in kana.Kana) slots.Add(c.ToString());
        if (!string.IsNullOrEmpty(kana.Pending)) slots.Add(kana.Pending);
        while (slots.Count < nameMaxLength) slots.Add("＿");
        nameText.text = string.Join("", slots);
    }
}

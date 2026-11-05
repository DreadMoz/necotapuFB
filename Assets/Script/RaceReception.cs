using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// ネット対戦（B）の受付ウィンドウ（WorldScene）。
/// 入口のひつじ（RaceSheep）にぶつかると Player.cs から Open() が呼ばれる。
/// 「へやを つくる／はいる」→ あいことば（数字 4 桁）とお題・へやの種類（つくるときだけ）→ けってい
/// → 接続・へや作成/入室がすんだら、お題を設定してタイピング画面（待合室）へ移る。
/// あいことばは画面の 0〜9・けす ボタンのほか、キーボードの数字キーでも入れられる。
/// 説明・エラーの文は、吹き出し（SpeechBubble）でひつじの頭の上にも出す。
/// </summary>
public class RaceReception : MonoBehaviour
{
    [SerializeField] private GameObject window;             // 受付ウィンドウ全体（ふだんは非表示）
    [SerializeField] private GameObject modePanel;          // 「つくる」「はいる」ボタンの入れ物
    [SerializeField] private Button createButton;
    [SerializeField] private Button joinButton;
    [SerializeField] private GameObject inputPanel;         // あいことばの入力の入れ物
    [SerializeField] private TMP_Text codeText;             // あいことばの表示（4 けた）
    [SerializeField] private Button[] digitButtons;         // 0〜9 の順に 10 個
    [SerializeField] private Button deleteButton;           // けす
    [SerializeField] private GameObject odaiPanel;          // お題の一覧（ScrollView。つくるときだけ表示）
    [SerializeField] private RectTransform odaiListParent;  // お題のボタンを並べる親（ScrollView の Content）
    [SerializeField] private Button odaiButtonPrefab;       // お題のボタンのひな形（子に Text か TMP_Text）
    [SerializeField] private Button okButton;               // けってい
    [SerializeField] private Button backButton;             // もどる
    [SerializeField] private TMP_Text messageText;          // 説明・エラーの表示（使わないなら空でよい）
    [SerializeField] private SpeechBubble bubble;           // 説明・エラーを出す吹き出し
    [SerializeField] private Transform speaker;             // 吹き出しを出す相手（ひつじ RaceSheep）
    [SerializeField] private GameObject kindPanel;          // へやの種類のボタンの入れ物（つくるときだけ表示。無ければ対戦だけ）
    [SerializeField] private Button battleKindButton;       // 「たいせん（3びきまで）」
    [SerializeField] private Button raceKindButton;         // 「レース（みんなで）」
    [SerializeField] private Color odaiNormalColor = Color.white;
    [SerializeField] private Color odaiSelectedColor = new Color(1f, 0.85f, 0.4f);

    private const int CodeLength = 4;

    private enum State { Closed, Mode, Input, Busy }
    private State state = State.Closed;
    private bool isCreate;
    private bool isRace;                        // つくるへやの種類（false＝たいせん）
    private string code = "";
    private string selectedOdai;                // 選んだお題のファイル名
    private readonly Dictionary<string, Button> odaiButtons = new Dictionary<string, Button>();
    private bool odaiListMade = false;
    private bool goNextScene = false;
    private bool leavingForClose = false;       // 閉じるときの切断中

    /// <summary>受付ウィンドウを開いているか（開いている間はプレイヤーを動かさない）。</summary>
    public bool IsOpen => state != State.Closed;

    void Awake()
    {
        if (window != null) window.SetActive(false);
        if (createButton != null) createButton.onClick.AddListener(() => ChooseMode(true));
        if (joinButton != null) joinButton.onClick.AddListener(() => ChooseMode(false));
        if (digitButtons != null)
        {
            for (int i = 0; i < digitButtons.Length; i++)
            {
                int n = i;
                if (digitButtons[i] != null) digitButtons[i].onClick.AddListener(() => PushDigit(n));
            }
        }
        if (deleteButton != null) deleteButton.onClick.AddListener(PushDelete);
        if (okButton != null) okButton.onClick.AddListener(Submit);
        if (backButton != null) backButton.onClick.AddListener(Back);
        if (battleKindButton != null) battleKindButton.onClick.AddListener(() => SelectKind(false));
        if (raceKindButton != null) raceKindButton.onClick.AddListener(() => SelectKind(true));
    }

    void OnDestroy()
    {
        Unsubscribe();
    }

    // ============================================================
    // 開く・閉じる
    // ============================================================

    public void Open()
    {
        if (IsOpen) return;
        if (GameManager.guestMode)
        {
            // ゲストは受付だけ開いて、文言を出す
            ShowWindow();
            SetState(State.Mode);
            if (createButton != null) createButton.interactable = false;
            if (joinButton != null) joinButton.interactable = false;
            SetMessage(RaceMessages.Get("guest"));
            return;
        }
        ShowWindow();
        if (createButton != null) createButton.interactable = true;
        if (joinButton != null) joinButton.interactable = true;
        SetState(State.Mode);
        SetMessage(RaceMessages.ChooseMode);
    }

    private void ShowWindow()
    {
        if (window != null) window.SetActive(true);
        code = "";
        selectedOdai = null;
        UpdateCodeText();
        UpdateOdaiColors();
    }

    private void Close()
    {
        SetState(State.Closed);
        if (window != null) window.SetActive(false);
        if (bubble != null) bubble.Hide();
        // 受付だけで出るときは、つないでいたら切る（対戦モードを出たらすぐ切る）
        OnlineRace race = OnlineRace.Instance;
        if (race != null && race.IsConnected && !leavingForClose)
        {
            leavingForClose = true;
            race.Left += OnLeftForClose;
            race.Leave();
        }
    }

    private void OnLeftForClose()
    {
        leavingForClose = false;
        if (OnlineRace.Instance != null) OnlineRace.Instance.Left -= OnLeftForClose;
    }

    // ============================================================
    // ボタン
    // ============================================================

    private void ChooseMode(bool create)
    {
        if (state != State.Mode) return;
        isCreate = create;
        isRace = false;
        code = "";
        selectedOdai = null;
        UpdateCodeText();
        if (create) MakeOdaiList();
        UpdateOdaiColors();
        UpdateKindColors();
        SetState(State.Input);
        if (!create) SetMessage(RaceMessages.InputCodeJoin);
        else SetMessage(HasKindButtons() ? RaceMessages.InputCodeCreateKind : RaceMessages.InputCodeCreate);
    }

    private void PushDigit(int n)
    {
        if (state != State.Input || code.Length >= CodeLength) return;
        code += n.ToString();
        UpdateCodeText();
    }

    private void PushDelete()
    {
        if (state != State.Input || code.Length == 0) return;
        code = code.Substring(0, code.Length - 1);
        UpdateCodeText();
    }

    private void Back()
    {
        if (state == State.Input)
        {
            SetState(State.Mode);
            SetMessage(RaceMessages.ChooseMode);
        }
        else if (state == State.Mode)
        {
            Close();
        }
    }

    private void Submit()
    {
        if (state != State.Input) return;
        if (code.Length != CodeLength)
        {
            SetMessage(RaceMessages.Get("badcode"));
            return;
        }
        if (isCreate && string.IsNullOrEmpty(selectedOdai))
        {
            SetMessage(RaceMessages.Get("noodai"));
            return;
        }
        OnlineRace race = OnlineRace.Instance;
        if (race == null)
        {
            Debug.LogError("RaceReception: OnlineRace が見つかりません。WorldScene に OnlineRace を置いてください。");
            SetMessage(RaceMessages.Get("load"));
            return;
        }

        SetState(State.Busy);
        SetMessage(RaceMessages.Connecting);
        Subscribe();
        if (race.IsConnected) SendRequest();
        else race.Connect();     // つながったら OnReady で送る
    }

    private void SendRequest()
    {
        OnlineRace race = OnlineRace.Instance;
        if (race == null) return;
        if (isCreate) race.CreateRoom(code, selectedOdai, isRace);
        else race.JoinRoom(code);
    }

    // ============================================================
    // OnlineRace からの知らせ
    // ============================================================

    private bool subscribed = false;

    private void Subscribe()
    {
        if (subscribed || OnlineRace.Instance == null) return;
        OnlineRace.Instance.Ready += OnReady;
        OnlineRace.Instance.Error += OnError;
        OnlineRace.Instance.Entered += OnEntered;
        subscribed = true;
    }

    private void Unsubscribe()
    {
        if (!subscribed || OnlineRace.Instance == null) return;
        OnlineRace.Instance.Ready -= OnReady;
        OnlineRace.Instance.Error -= OnError;
        OnlineRace.Instance.Entered -= OnEntered;
        subscribed = false;
    }

    private void OnReady()
    {
        if (state != State.Busy) return;
        SendRequest();
    }

    private void OnError(string errorCode)
    {
        if (state != State.Busy) return;
        Unsubscribe();
        SetState(State.Input);
        SetMessage(RaceMessages.Get(errorCode));
    }

    private void OnEntered()
    {
        if (state != State.Busy) return;
        Unsubscribe();
        OnlineRace race = OnlineRace.Instance;

        // 受け取ったお題が、手元の一覧（0fileList）に入っているか確かめる
        string odaiName = OnlineRace.ValidOdaiName(race.Odai);
        if (odaiName == null)
        {
            Debug.LogWarning($"RaceReception: 使えないお題です（{race.Odai}）。");
            race.Leave();
            SetState(State.Input);
            SetMessage(RaceMessages.Get("badodai"));
            return;
        }
        // レースの主催者（作った・戻ってきた）は観戦画面へ。対戦はこれまでどおりタイピング画面へ
        if (race.IsRaceRoom && race.IsHost && Application.CanStreamedLevelBeLoaded(RaceView.SceneName))
        {
            GoToRaceView();
            return;
        }
        if (race.IsRaceRoom && race.IsHost)
        {
            Debug.LogWarning($"RaceReception: {RaceView.SceneName} が Build Settings にないため、タイピング画面（仮の主催者の画面）へ移ります。");
        }
        GoToTypingStage(odaiName);
    }

    private void GoToRaceView()
    {
        if (goNextScene) return;
        goNextScene = true;
        GameManager.isOnlineRace = false;   // 主催者は走らない（タイピング画面の対戦の処理は使わない）
        GameManager.TypingDataPath = null;
        SceneManager.LoadScene(RaceView.SceneName);
    }

    private void GoToTypingStage(string odaiName)
    {
        if (goNextScene) return;
        goNextScene = true;
        GameManager.isOnlineRace = true;
        GameManager.TypingDataPath = OnlineRace.OdaiFolder + odaiName;
        GameManager.TypingTab = 1;          // カスタム扱い（練習のメダルは付けない）
        GameManager.isYubiMode = false;
        GameManager.SceneNo = (int)scene.Typing;
        SceneManager.LoadScene("typingStage");
    }

    // ============================================================
    // 表示
    // ============================================================

    void Update()
    {
        if (state != State.Input) return;
        // キーボードでも入れられるようにする。押したキー（KeyCode）で判定するので、
        // 日本語入力がオンでも数字キー・テンキーが効く（エディタの Mac でも同じ）。
        for (int n = 0; n <= 9; n++)
        {
            if (Input.GetKeyDown(KeyCode.Alpha0 + n) || Input.GetKeyDown(KeyCode.Keypad0 + n))
            {
                PushDigit(n);
            }
        }
        if (Input.GetKeyDown(KeyCode.Backspace) || Input.GetKeyDown(KeyCode.Delete)) PushDelete();
        if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) Submit();
    }

    private void SetState(State s)
    {
        state = s;
        bool busy = (s == State.Busy);
        if (modePanel != null) modePanel.SetActive(s == State.Mode);
        if (inputPanel != null) inputPanel.SetActive(s == State.Input || busy);
        if (odaiPanel != null) odaiPanel.SetActive((s == State.Input || busy) && isCreate);
        if (kindPanel != null) kindPanel.SetActive((s == State.Input || busy) && isCreate);
        if (okButton != null)
        {
            okButton.gameObject.SetActive(s == State.Input || busy);
            okButton.interactable = !busy;
        }
        if (backButton != null) backButton.interactable = !busy;
    }

    private void UpdateCodeText()
    {
        if (codeText == null) return;
        var chars = new string[CodeLength];
        for (int i = 0; i < CodeLength; i++)
        {
            chars[i] = (i < code.Length) ? code[i].ToString() : "_";
        }
        codeText.text = string.Join(" ", chars);
    }

    private void SetMessage(string text)
    {
        if (messageText != null) messageText.text = text;
        if (bubble != null)
        {
            if (state != State.Closed && speaker != null) bubble.Show(speaker, text);
            else bubble.Hide();
        }
    }

    // お題の一覧を作る（TextCustom/0fileList.json の順。最初に 1 回だけ）
    private void MakeOdaiList()
    {
        if (odaiListMade || odaiListParent == null || odaiButtonPrefab == null) return;
        odaiListMade = true;
        foreach (string name in OnlineRace.LoadOdaiNames())
        {
            TextAsset json = Resources.Load<TextAsset>(OnlineRace.OdaiFolder + name);
            if (json == null) continue;
            string title = name;
            try
            {
                ChallengeData data = JsonUtility.FromJson<ChallengeData>(json.text);
                if (data != null && !string.IsNullOrEmpty(data.title)) title = data.title;
            }
            catch (System.Exception e)
            {
                Debug.LogWarning($"RaceReception: お題のタイトルを読めませんでした（{name}）: {e.Message}");
            }

            Button button = Instantiate(odaiButtonPrefab, odaiListParent);
            button.gameObject.SetActive(true);
            button.name = name;
            var tmp = button.GetComponentInChildren<TMP_Text>(true);
            if (tmp != null) tmp.text = title;
            var text = button.GetComponentInChildren<Text>(true);
            if (text != null) text.text = title;
            string n = name;
            button.onClick.AddListener(() => SelectOdai(n));
            odaiButtons[name] = button;
        }
    }

    private void SelectOdai(string name)
    {
        if (state != State.Input) return;
        selectedOdai = name;
        UpdateOdaiColors();
    }

    private bool HasKindButtons()
    {
        return battleKindButton != null && raceKindButton != null;
    }

    private void SelectKind(bool race)
    {
        if (state != State.Input || !isCreate) return;
        isRace = race;
        UpdateKindColors();
    }

    // 選んでいる種類のボタンを、お題と同じ色で目立たせる
    private void UpdateKindColors()
    {
        if (battleKindButton != null && battleKindButton.targetGraphic != null)
            battleKindButton.targetGraphic.color = isRace ? odaiNormalColor : odaiSelectedColor;
        if (raceKindButton != null && raceKindButton.targetGraphic != null)
            raceKindButton.targetGraphic.color = isRace ? odaiSelectedColor : odaiNormalColor;
    }

    private void UpdateOdaiColors()
    {
        foreach (var pair in odaiButtons)
        {
            var image = pair.Value.targetGraphic;
            if (image != null) image.color = (pair.Key == selectedOdai) ? odaiSelectedColor : odaiNormalColor;
        }
    }
}

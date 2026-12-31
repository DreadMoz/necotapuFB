using UnityEngine;
using System.Collections;
using System.Collections.Generic;
using UnityEngine.UI;
using System;
using Newtonsoft.Json;
using Unity.VisualScripting;
using UnityEngine.XR;
using UnityEngine.SceneManagement;
using System.Globalization;
using static TypingSoft;
using System.IO;
using UnityEngine.Networking;
using TMPro;
using Shapes2D;
using System.Linq;
using System.Diagnostics.Tracing;
using UnityEngine.EventSystems;

public class TypingSoft : MonoBehaviour
{
    [SerializeField] private GameManager gm;
    [SerializeField] private TypingVoice typingVoice;
    [SerializeField] private GameObject dia1;
    [SerializeField] private GameObject dia2;
    [SerializeField] private GameObject dia3;
    [SerializeField] private GameObject dia4;
    [SerializeField] private GameObject dia5;
    [SerializeField] private GameObject dice;
    // Assist Keyboard JIS
    private static AssistKeyboardJIS AssistKeyboardObj;

    [SerializeField]
    private GameObject lPlayer;       // プレイヤーオブジェクト
    [SerializeField]
    private GameObject player;        // プレイヤーオブジェクト
    [SerializeField]
    private Coins coins;           // コイン操作
    [SerializeField]
    private GameObject door;
    [SerializeField]
    private GameObject suzakuBack;

    [SerializeField]
    private GameObject fireWork; // 花火のGameObject
    int[,] diceProbabilities = new int[5, 6] {
        {20, 50, 75, 95, 99,100}, 
        {10, 35, 60, 85, 95,100}, 
        { 5, 20, 45, 75, 95,100}, 
        { 0,  5, 15, 45, 75,100}, 
        { 0,  0,  5, 15, 50,100}
    };
    private Animator animator;
    private Animator lAnimator;
    private Animator diaAnim1;
    private Animator diaAnim2;
    private Animator diaAnim3;
    private Animator diaAnim4;
    private Animator diaAnim5;
    private Animator diceAnim;
    public GameObject targetCam;
    public GameObject testMode;
    private float necoSpeed = 0.4f;

    // 打った数で進むコース（タイマー開始時に作る）
    [Header("打った数で進むコース")]
    [SerializeField] private float courseGoalViewportX = 0.92f;   // ゴールの横位置（画面の左端 0 〜 右端 1）
    [SerializeField] private float courseExpectedRatio = 0.8f;    // 基準の打鍵数でコースのどこまで進むか
    [SerializeField] private int courseDefaultKpm = 60;           // 自分の Kpm がまだないときの仮の値
    [SerializeField] private float courseSmoothTime = 0.3f;       // 自分のねこが位置を追いかけるなめらかさ（秒）
    [SerializeField] private float courseStartSlowSeconds = 10f;  // 出だしをゆっくりにする長さ（ふつうに打ったときの秒数）
    [SerializeField] private float courseStartSlowSpeed = 0.3f;   // 出だしの最初の進み方（ふつうの何倍か）
    [SerializeField] private float courseSlowdownStart = 0.7f;    // ゴール手前で遅くしはじめる位置（コースの割合）
    private TypingCourse course;
    private float courseVelocity = 0f;

    private bool goNextScene = false;    // 次のシーンに遷移するためのフラグ
    

    private int seekerStart;
    private int seekerCombo;
    private int seekerKey;
    private int seekerTime;
    private int seekerBonus;
    private int seekerYubi;
    private int totalSeeker;
    private int maxCombo = 0;

    public float totalTime = 1.0f; // タイマーの総時間（秒）
    private float currentTime; // 現在の経過時間
    private bool isTimerRunning = false; // タイマーが実行中かどうかのフラグ

    private static bool spaceStart;
    private static bool spaceEnd;
    private static bool spaceThrow;
    private int diceNo;
    private int diceSeeker;
    private int diaRank;

    public Animator[] animators; // 各オブジェクトのアニメーターへの参照を格納する配列
    public string[] states; // 各オブジェクトのアニメーションの名前の配列
    public string[] diceStates; // 各オブジェクトのアニメーションの名前の配列
    // 入力受け付け
    private static bool isInputValid;
    // タイピングの正誤判定器
    private static List<List<string>> typingJudge;
    // index 類
    private static int index;
    private static List<List<int>> indexAdd = new List<List<int>>();
    private static List<List<int>> sentenceIndex = new List<List<int>>();
    private static List<List<int>> sentenceValid = new List<List<int>>();
    public static string CurrentTypingSentence { private set; get; } = "";

    // ミスタイプ記録
    private static bool isRecMistype;
    private static bool isSentenceMistyped;

    //　問題の日本語文
    private string[] qJ;
    //　問題のひらがな文
    private string[] qH;

    //　日本語表示テキスト
    private TMP_Text UIJ;
    //　次のお題表示テキスト
    private TMP_Text UINext;
    //　ひらがな表示テキスト
    private TMP_Text UIH;
    //　ローマ字表示テキスト
    private TMP_Text UIR;
    //　終了表示テキスト
    private Text END;
    //　カウントダウン表示テキスト
    private Text UICountDown;
    //　残り時間表示テキスト
    private Text UITimer;

    //　日本語問題
    private string nQJ;
    //　ひらがな問題
    private string nQH;
    //　ローマ字問題
    private string nQR;


    //　問題番号
    private int numberOfQuestion;
    //　問題の何文字目か
    private int indexOfString;

    //　入力した文字列テキスト
    private TMP_Text UII;
    //　正解キー数
    private int correctN;
    //　コンボ数
    private int comboN;
    //　失敗数
    private int mistakeN;

    //　正解数表示用テキストUI
    private Text UIcorrect;
    //　正解した文字列を入れておく
    private string correctString;

    //　失敗数表示用テキストUI
    private Text UImistake;

    //　1分間あたりの入力キー数表示用テキストUI
    private Text UIkpm;
    private float kpm;
    private Text UIseeker;

    //　コンボ表示用テキストUI
    private TMP_Text UIcombo;
    private Text UIkonbo;

    // 回答数
    private int answers;
    //　正解率
    private float correctAR;
    //　正解率表示用テキストUI
    private Text UIcorrectAR;
    private bool firstEnd = true;
    // お題が一巡した回数
    private int returnCount;

    private ThemeCollection theme;
    private List<Theme> shuffledThemes = new List<Theme>();
    private int currentThemeIndex = 0;

    private List<Message> messages = new List<Message>();
    private int nextMessageNo;
    private Message nextMessage;
    private bool isForceQuit = false;
    private bool isWaitingForReturnKey = false; // ゲストモードでリザルト表示後にキー入力を待つフラグ
    private int mailReplaceNo = -1;


    [SerializeField] private GameObject lHand;
    [SerializeField] private GameObject rHand;
    [SerializeField] private GameObject ObjKPM;
    [SerializeField] private GameObject Objkpm;
    [SerializeField] private GameObject ObjTimer;
    [SerializeField] private GameObject Objnokori;
    [SerializeField] private GameObject input;

    [SerializeField] private GameObject Fukidashi;
    [SerializeField] private Text messageText;
    [SerializeField] private GameObject CapitalSlider;
    [SerializeField] private GameObject GhostSlider;        // ゴースト表示スイッチ
    [SerializeField] private GhostRunner ghostRunner;       // ゴーストの表示係（未設定なら何もしない）

    // ---- イベント用ランキング。GameManager.eventMode のときだけ使う ----
    [SerializeField] private EventResult eventResult;           // イベント用の結果画面
    [SerializeField] private EventGhostSelect eventGhostSelect; // イベント用のゴースト切り替え（なし／1 い／10 い）

    // ---- ネット対戦（B）。GameManager.isOnlineRace のときだけ使う ----
    public event Action OnlineWaitingSpace;     // 待合室でスペースキーが押された（主催者ならスタート）
    public event Action OnlineCountdownStarted; // カウントダウンが始まった
    public event Action OnlineRunStarted;       // 走り始めた（コースができた）
    public event Action OnlineRunFinished;      // 時間切れ（結果を送る）
    private bool onlineWaiting = false;         // 待合室（スタート前）
    private float onlineStartAt = -1f;          // 全員がそろって走り始める時刻（Time.realtimeSinceStartup）
    private int onlineCourseKpm = 0;            // コースの基準（対戦は参加者の最大 Kpm。レースは 0 で、自分の Kpm を使う）
    private bool diceRolling = false;           // サイコロの演出中（ごほうびはまだ足していない）
    private bool onlineResultHold = false;      // レース：結果（順位）を出すまで、スペースで待合室へ戻らない
    private System.Random themeRng;             // お題の並びを決める乱数（シードから作る。null ならふだんの乱数）

    public TypingCourse Course => course;
    public Transform PlayerTransform => (player != null) ? player.transform : null;   // 自分のねこ（ネット対戦で 3 匹のときに下げる）
    public bool IsRunning => isTimerRunning;
    public int CorrectCount => correctN;
    public int MistakeCount => mistakeN;


    // 結果画面
    [SerializeField] private GameObject resultWindow;
    [SerializeField] private GameObject exitTyping;
    // 結果お題
    [SerializeField] private Text resultTitle;
    // 結果MaxCombo
    [SerializeField] private Text resultCombo;
    // 結果Kpm
    [SerializeField] private Text resultKpm;
    private GameObject panelMessage;

    [Serializable]
    public class Theme
    {
        public int id;
        public string kanji;
        public string hiragana;
    }
    [Serializable]
    public class Message
    {
        public int count;
        public string description;
    }

    [Serializable]
    public class ThemeCollection
    {
        public string title;
        public string description;
        public int timer;
        public int random;
        public int hide;
        public Message[] messages;
        public Theme[] themes;
    }


    void Start()
    {
        _isFingerPracticeMode = false; // インスペクター値を無視して初期化
        this.gameObject.name = "TypingSoft"; // JS連携用に名前を固定
        lPlayer.SetActive(false);
        Fukidashi.SetActive(false);
        if (fireWork != null)
        {
            fireWork.SetActive(false); // 起動時に花火を非表示にする
        }

        // スペースでスタート状態にする
        spaceStart = true;
        // スペースでエンド状態を解除する
        spaceEnd = false;

        spaceThrow = false;
        // 入力禁止状態にする
        isInputValid = false;

#if UNITY_WEBGL && !UNITY_EDITOR
        testMode.SetActive(false);
#endif

        if (GameManager.guestMode)
        {
            suzakuBack.SetActive(true);
            exitTyping.SetActive(false);

            resultWindow = transform.Find("EventPanel").gameObject;
            resultTitle = transform.Find("ResultPanel/TitleText").GetComponent<Text>();
            resultCombo = transform.Find("ResultPanel/maxComboText").GetComponent<Text>();
            resultKpm = transform.Find("EventPanel/totalKpmText").GetComponent<Text>();
            panelMessage = transform.Find("EventPanel/Message").gameObject;
        }
        else
        {
            suzakuBack.SetActive(false);

            resultWindow = transform.Find("ResultPanel").gameObject;
            resultTitle = transform.Find("ResultPanel/TitleText").GetComponent<Text>();
            resultCombo = transform.Find("ResultPanel/maxComboText").GetComponent<Text>();
            resultKpm = transform.Find("ResultPanel/totalKpmText").GetComponent<Text>();
        }
        
        // イベント用の部品は、ふだんは出さない（イベントのときだけ Show・Begin で出す）
        if (eventResult != null) eventResult.gameObject.SetActive(false);
        if (eventGhostSelect != null) eventGhostSelect.gameObject.SetActive(false);
        if (GameManager.eventMode)
        {
            // イベント：やめるボタンとふだんのゴーストスイッチは出さない（ゴーストは EventGhostSelect が出す）
            exitTyping.SetActive(false);
            if (GhostSlider != null) GhostSlider.SetActive(false);
        }

        animator = player.GetComponent<Animator>(); // Playerのアニメーターを取得
        lAnimator = lPlayer.GetComponent<Animator>(); // Playerのアニメーターを取得
        diaAnim1 = dia1.GetComponent<Animator>();
        diaAnim2 = dia2.GetComponent<Animator>();
        diaAnim3 = dia3.GetComponent<Animator>();
        diaAnim4 = dia4.GetComponent<Animator>();
        diaAnim5 = dia5.GetComponent<Animator>();
        diceAnim = dice.GetComponent<Animator>();
        lAnimator.SetTrigger("jump");
        player.transform.LookAt(targetCam.transform);   // カメラを向く
        
        animator.SetFloat("walkSpeed", 1.0f);
        animator.SetFloat("moveSpeed", 1.0f);
        animator.SetFloat("runSpeed", 1.0f);

        //　テキストUIを取得
        UIJ = transform.Find("InputPanel/QuestionJ").GetComponent<TMP_Text>();
        var nextObj = transform.Find("InputPanel/NextSentence");
        if (nextObj != null)
        {
            UINext = nextObj.GetComponent<TMP_Text>();
        }
        UIH = transform.Find("InputPanel/QuestionH").GetComponent<TMP_Text>();
        UIR = transform.Find("InputPanel/QuestionR").GetComponent<TMP_Text>();
        UII = transform.Find("InputPanel/Input").GetComponent<TMP_Text>();
        END = transform.Find("InputPanel/End").GetComponent<Text>();
        UICountDown = transform.Find("InputPanel/CountDown").GetComponent<Text>();
        UIcorrect = transform.Find("DataPanel/Correct").GetComponent<Text>();
        UIcorrectAR = transform.Find("DataPanel/CorrectAR").GetComponent<Text>();
        UIcombo = transform.Find("DataPanel/Combo").GetComponent<TMP_Text>();
        UIkonbo = transform.Find("DataPanel/konbo").GetComponent<Text>();
        UIkpm = transform.Find("DataPanel/Kpm").GetComponent<Text>();
        UIseeker = transform.Find("DataPanel/Seeker").GetComponent<Text>();
        UImistake = transform.Find("DataPanel/Mistake").GetComponent<Text>();
        UITimer = transform.Find("DataPanel/Timer").GetComponent<Text>();
        AssistKeyboardObj = GameObject.Find("AssistKeyboard").GetComponent<AssistKeyboardJIS>();
        AssistKeyboardObj.SetFingerPracticeMode(isFingerPracticeMode);
        AssistKeyboardObj.SetHandKpm(gm.savedata.Status[st.Kpm]);    // 手の動きの速さを Kpm に合わせる

        setDiaDisp(gm.savedata.Settings[se.GachaCnt]);
        
        //　データ初期化処理
        correctN = 0;
        comboN = 0;
        mistakeN = 0;
        answers = 0;

        // シーカーゲット用
        seekerCombo = 0;
        seekerKey = 0;
        seekerTime = 0;

        seekerStart = gm.savedata.Status[st.Gold];
        updateSeeker();

        AssistKeyboardObj.SetNextHighlight(" ");

        if (LoadThemes(GameManager.TypingDataPath))
        {
            setMessage();
            ShuffleThemes(theme.random);

            if (GameManager.isOnlineRace)   // ネット対戦（B）の待合室
            {
                // お題の timer に関係なく 60 秒。スペースではスタートせず、主催者のスタートを待つ
                // （お題の並びはスタート時に届くシードで決め直す：BeginOnlineRace）
                totalTime = OnlineRace.RaceTime;
                currentTime = totalTime;
                UpdateTimerText();
                spaceStart = false;
                onlineWaiting = true;
                UIH.text = "";
                // 自分用のゴースト（A）は出さない（相手のねこは RaceStage が出す）
                if (GhostSlider != null)
                {
                    GhostSlider.SetActive(false);
                }
            }
            else if (theme.timer == -1) // ゆびモード
            {
                isFingerPracticeMode = true;
                
                // タイマーを60秒に強制設定
                totalTime = 60;
                currentTime = totalTime;
                UpdateTimerText();
                
                // CapitalSliderを非表示にする
                if (CapitalSlider != null)
                {
                    CapitalSlider.SetActive(false);
                }
                // ゆびモードではゴーストを出さない
                if (GhostSlider != null)
                {
                    GhostSlider.SetActive(false);
                }
            }
            else if (theme.timer > 0)    // 時間設定ありなら
            {
                // タイマーを初期化
                totalTime = theme.timer;
                currentTime = totalTime;
                UpdateTimerText();

                // ゴースト対戦の準備（時間制限ありのときだけ）
                if (GameManager.eventMode && eventGhostSelect != null)
                {
                    eventGhostSelect.Begin(totalTime);      // イベント：選んだ部門の 1 位（または 10 位）のゴースト
                }
                else if (ghostRunner != null)
                {
                    ghostRunner.Setup(totalTime);
                }
            }
            else   // 時間設定なしモードなら
            {
                player.transform.position = new Vector3(-1 * player.transform.position.x, player.transform.position.y, player.transform.position.z);
                player.transform.LookAt(targetCam.transform);   // カメラを向く
                lPlayer.SetActive(true);
                // 時間制限なしではゴーストを出さない
                if (GhostSlider != null)
                {
                    GhostSlider.SetActive(false);
                }
                currentTime = 0;        // タイマーはゼロにしておく。
                ObjKPM.SetActive(false);
                Objkpm.SetActive(false);
                ObjTimer.SetActive(false);
                Objnokori.SetActive(false);
                input.SetActive(false);
                spaceStart = false;     // 時間制限なしならスペースでスタート状態を解除
                UIH.text = "";
                NoTimerStart();     // タイマーなしスタート
            }
        }
    }

    private void setMessage()
    {
        if (theme.messages == null)
        {
            return;
        }
        messages = new List<Message>(theme.messages);
        if (messages != null && messages.Count != 0)
        {
            nextMessageNo = 0;
            nextMessage = messages[nextMessageNo];
        }
    }

    private void setDescriptionByNo(int targetCount)
    {
        if (theme.messages == null || theme.messages.Count() == 0)
        {
            return;
        }
        if (nextMessage.count == targetCount)     // 回答数がメッセージ表示番号になったら
        {
            lAnimator.SetTrigger("jump");
            Fukidashi.SetActive(true);
            messageText.text = nextMessage.description;      // メッセージ表示
            nextMessageNo++;
            if (nextMessageNo < messages.Count)              // 次のメッセージがあればセット
            {
                nextMessage = messages[nextMessageNo];
            }
            string randAtk = "atk" + (new System.Random().Next(1, 3)).ToString();
            animator.SetTrigger(randAtk);
        }
    }

    private bool LoadThemes(string fileName)
    {
        TextAsset textAsset = Resources.Load<TextAsset>(fileName);

        try
        {
            if (textAsset != null)
            {
                theme = JsonUtility.FromJson<ThemeCollection>(textAsset.text);
                if (theme == null)
                {
                    Debug.Log("JSONファイルの取得に失敗しました。");
                    return false;
                }
                if (fileName.StartsWith("TextC"))
                {
                    // 前半と後半の組み合わせは、ボーナス文の設定やゲストかどうかに関係なく行う
                    // （以前はボーナス文がオンのときだけ行っており、オフやゲストでは前半・後半が別々に出て、ひらがな・ローマ字も表示されなかった）
                    combineCentence();
                    // ネット対戦では全員が同じお題の並びになるよう、ボーナス文（メールアドレス）に置き換えない
                    if ((gm.savedata.Settings[se.MailChar] != 0) && !GameManager.guestMode && !GameManager.isOnlineRace)
                    {
                        mailReplaceNo = new System.Random().Next(0, theme.themes.Length);
                        theme.themes[mailReplaceNo].hiragana = gm.savedata.Email;
                        theme.themes[mailReplaceNo].kanji = "ボーナス！";
                    }
                }
                return true;
            }
            else
            {
                Debug.Log("Cannot find file!");
                GameManager.TypingDataId = -1;
                if (GameManager.isOnlineRace)
                {
                    isForceQuit = true;     // ネット対戦ならへやを出て闘技場前に戻る（Update で処理）
                }
                else if (!goNextScene)
                {
                    if (GameManager.eventMode)
                    {
                        // イベント：お題が読めなければイベントのタイトルへ戻る（ワールドへは行かない）
                        GameManager.SceneNo = (int)scene.Title;
                        SceneManager.LoadScene("TitleScene");
                        goNextScene = true;
                        return false;
                    }
                    GameManager.SceneNo = (int)scene.House;   // ワールドシーンショップ
                    if (GameManager.eventHeijo)
                    {
                        GameManager.SceneNo = (int)scene.Heijo;   // ワールドシーン平城京
                        GameManager.eventHeijo = false;
                    }
                    SceneManager.LoadScene("WorldScene"); // ワールドシーンに遷移
                    goNextScene = true;
                }
                return false;
            }
        }
        catch(Exception ex)
        {
            Debug.Log("不正なJSONファイルです。");
            Debug.Log("Exception occurred: " + ex.Message);
            return false;
        }
    }

    private void combineCentence()
    {
        if (theme.hide < 10)
        {
            return;
        }
        int finalLength = theme.themes.Length - theme.hide;

        List<int> numbers = new List<int>();
        for (int i = 0; i < finalLength; i++)
        {
            numbers.Add(i);
        }
        // リストの要素をシャッフル
        for (int i = numbers.Count - 1; i > 0; i--)
        {
            int j = (themeRng ?? new System.Random()).Next(0, i + 1);   // ネット対戦ではシードの乱数で全員同じにする
            int temp = numbers[i];
            numbers[i] = numbers[j];
            numbers[j] = temp;
        }
        for (int i = 0; i < theme.hide; i++)
        {
            if (theme.themes[theme.hide + numbers[i]] != null)
            {
                theme.themes[i].hiragana += theme.themes[theme.hide + numbers[i]].hiragana;
                theme.themes[i].kanji += theme.themes[theme.hide + numbers[i]].kanji;
            }
        }
        Array.Resize(ref theme.themes, theme.hide);
        theme.hide = 0;
    }

    private void ShuffleThemes(int shuffle)
    {
        if (theme != null && theme.themes.Length > 0)
        {
            int firstData;
            if (theme.themes.Length < shuffle)
            {
                firstData = theme.themes.Length;      // 項目数を超えていたら項目数を上限に
            }
            else
            {
                firstData = shuffle;      // 前半のランダム部分の開始id1なら全て
            }

            shuffledThemes = new List<Theme>(theme.themes);
            if (shuffle == 0)
            {
                return;                     // theme.random = 0ならシャッフルしない
            }
            for (int i = 0; i < firstData; i++)             // 前半部分をシャッフル
            {
                Theme temp = shuffledThemes[i];
                // ネット対戦ではシードの乱数で全員同じ並びにする（範囲はふだんと同じ）
                int randomIndex = (themeRng != null) ? themeRng.Next(i, firstData-1) : UnityEngine.Random.Range(i, firstData-1);
                shuffledThemes[i] = shuffledThemes[randomIndex];
                shuffledThemes[randomIndex] = temp;
            }
            for (int i = firstData; i < shuffledThemes.Count; i++)  // 後半部分をシャッフル
            {
                Theme temp = shuffledThemes[i];
                int randomIndex = (themeRng != null) ? themeRng.Next(i, shuffledThemes.Count) : UnityEngine.Random.Range(i, shuffledThemes.Count);
                shuffledThemes[i] = shuffledThemes[randomIndex];
                shuffledThemes[randomIndex] = temp;
            }
        }
    }

    private void updateSeeker()
    {
        totalSeeker = seekerStart + seekerCombo + seekerKey + seekerTime + seekerBonus + seekerYubi;
        UIseeker.text = totalSeeker.ToString();
    }
    // ３コンボの倍数ごとにボーナスが出るようにcheckSeekerYubiを作成
    private void checkSeekerYubi()
    {
        // 正解率が70%以下の場合、シーカーを増やさない
        if (correctAR <= 0.7f)
        {
            return;
        }
        if (comboN == 0)
        {
            return;
        }
        if (comboN % 3 == 0)
        {
            // 花火エフェクトを再生
            if (fireWork != null)
            {
                fireWork.SetActive(true);
                ParticleSystem particleSystem = fireWork.GetComponentInChildren<ParticleSystem>();
                if (particleSystem != null)
                {
                    particleSystem.Play();
                }
                // 花火エフェクト開始から2.5秒後に効果音を再生
                StartCoroutine(PlayFireworkSound());
            }
            animator.SetInteger("yubi", new System.Random().Next(1, 3)); // 1または2をランダムに返す
            seekerYubi += 7;
            coins.SpawnCoins(7, 0); // コインアニメーション、任意で第2引数調整
            if (typingVoice != null)
            {
                typingVoice.sayCoin3();
            }
            updateSeeker();
        }
    }

    private void checkSeekerCombo()
    {
        // 正解率が70%以下の場合、シーカーを増やさない
        if (correctAR <= 0.7f)
        {
            return;
        }
        if (comboN == 0)
        {
            return;
        }
        if (comboN % 25 == 0)
        {
            if (comboN == 25)
            {
                return;     // 最初は50スタート
            }
            seekerCombo++;
            coins.SpawnCoins(1, 1);    // コインアニメーション
            typingVoice.sayCoin();
            updateSeeker();
            float comboScale = ((float)comboN / 50.0f + 4) / 5;
            UIcombo.rectTransform.localScale = new Vector3(comboScale, comboScale, comboScale);

            // UIcomboの位置に基づいて、UIkonboの新しい位置を計算
            float newXPosition = UIcombo.rectTransform.localPosition.x + UIcombo.rectTransform.rect.width * comboScale * 0.7f ;
            UIkonbo.rectTransform.localPosition = new Vector3(newXPosition, UIkonbo.rectTransform.localPosition.y, 0);
        }
    }

    private void checkSeekerMail()
    {
        // 正解率が70%以下の場合、シーカーを増やさない
        if (correctAR <= 0.7f)
        {
            return;
        }
        if ((currentThemeIndex > 0) && (mailReplaceNo != -1))
        {
            if (shuffledThemes[currentThemeIndex-1].id == mailReplaceNo + 1)
            {
                seekerBonus += 18;          // メールアドレスを打てたときのシーカー（2027-01-01 に 5 → 18）
                coins.SpawnCoins(22, 0);    // コインアニメーション
                typingVoice.sayCoin3();
                updateSeeker();
            }
        }
    }

    private void checkSeekerKey()
    {
        // 正解率が70%以下の場合、シーカーを増やさない
        if (correctAR <= 0.7f)
        {
            return;
        }
        switch (seekerKey)
        {
            case 0:
                if (correctN >= 10)
                {
                    seekerKey = 1;
                    coins.SpawnCoins(1, 2);    // コインアニメーション
                    typingVoice.sayCoin();
                    updateSeeker();
                }
                break;
            case 1:
                if (correctN >= 20)
                {
                    seekerKey = 2;
                    coins.SpawnCoins(1, 2);    // コインアニメーション
                    typingVoice.sayCoin();
                    updateSeeker();
                }
                break;
            case 2:
                if (correctN >= 40)
                {
                    seekerKey = 3;
                    coins.SpawnCoins(1, 2);    // コインアニメーション
                    typingVoice.sayCoin();
                    updateSeeker();
                }
                break;
            case 3:
                if (correctN >= 65)
                {
                    seekerKey = 4;
                    coins.SpawnCoins(1, 2);    // コインアニメーション
                    typingVoice.sayCoin();
                    updateSeeker();
                }
                break;
            case 4:
                if (correctN >= 110)
                {
                    seekerKey = 5;
                    coins.SpawnCoins(1, 2);    // コインアニメーション
                    typingVoice.sayCoin();
                    updateSeeker();
                }
                break;
            case 5:
                if (correctN >= 170)
                {
                    seekerKey = 6;
                    coins.SpawnCoins(1, 2);    // コインアニメーション
                    typingVoice.sayCoin();
                    updateSeeker();
                }
                break;
            case 6:
                if (correctN >= 240)
                {
                    seekerKey = 7;
                    coins.SpawnCoins(1, 2);    // コインアニメーション
                    typingVoice.sayCoin();
                    updateSeeker();
                }
                break;
            case 7:
                if (correctN >= 330)
                {
                    seekerKey = 8;
                    coins.SpawnCoins(1, 2);    // コインアニメーション
                    typingVoice.sayCoin();
                    updateSeeker();
                }
                break;
        }
    }

    private void checkSeekerTimer()
    {
        // 正解率が70%以下の場合、シーカーを増やさない
        if (correctAR <= 0.7f)
        {
            return;
        }
        if (theme.timer > 0)    // 時間設定ありなら
        {
            seekerTime = (int)(totalTime / 10);
        }
        else
        {
            seekerTime = 2;
        }
        coins.SpawnCoins(seekerTime, 0);    // コインアニメーション
        typingVoice.sayCoin();
        updateSeeker();
    }

    private IEnumerator ChangeSentence()
    {
        // コンボ数リセット、表示更新
        if (totalTime != currentTime)
        {
            // 正解率が70%以下の場合、KPMを"---"にする（イベントではミスが多くても記録にするので出す）
            if (correctAR <= 0.7f && !GameManager.eventMode)
            {
                UIkpm.text = "---";
            }
            else
            {
                kpm = correctN / (totalTime - currentTime) * 60.0f;
                UIkpm.text = string.Format("{0:0}", kpm);
            }
        }
        checkSeekerMail();
        checkSeekerKey();

        if (shuffledThemes.Count > 0)
        {
            Theme currentTheme = shuffledThemes[currentThemeIndex];

            // 選択した問題をテキストUIにセット
            nQJ = currentTheme.kanji;
            nQH = currentTheme.hiragana;

            setDescriptionByNo(currentThemeIndex);
            // 次のお題に移動
            currentThemeIndex++;
            if ((currentThemeIndex >= shuffledThemes.Count) && (theme.random > 0))
            {
                ShuffleThemes(theme.random);
                currentThemeIndex = 1; // リストの最初に戻る
                returnCount++;
            }
        }
        else
        {
            Debug.LogError("No themes to display!");
        }
        bool isGenerateSuccess;

        // Generate() 関数を呼び出す
        (isGenerateSuccess, nQR, typingJudge) = GenerateSentence.Generate(nQH);

        // 判定器などの初期化
        InitSentenceData();

        if (theme.hide < 1)
        {
            UIH.text = nQH;     // ひらがな表示
            if (gm.savedata.Settings[se.Capital] == 1)
            {
                UIR.text = nQR.ToUpper();     // ローマ字表示（大文字）
            }
            else
            {
                UIR.text = nQR;     // ローマ字表示（小文字）
            }
        }
        CurrentTypingSentence = nQR;
        UIJ.text = nQJ;     // 日本語表示
        
        // 次のお題表示
        if (UINext != null)
        {
            // Fukidashiが表示されている場合は非表示にする
            if (Fukidashi.activeSelf)
            {
                UINext.text = "";
            }
            else if (currentThemeIndex < shuffledThemes.Count)
            {
                UINext.text = "(次) " + shuffledThemes[currentThemeIndex].hiragana;
            }
            else
            {
                UINext.text = "";
            }
        }

        // 変数等の初期化
        isRecMistype = false;
        isSentenceMistyped = false;
        index = 0;

        // 指練習モードの場合はテキストを非表示にする
        if (isFingerPracticeMode)
        {
            UIH.text = "";
            UIR.text = "";
            UIJ.text = "";
            if (UINext != null) UINext.text = "";
            AssistKeyboardObj.SetFingerPracticeMode(true);
        }
        else
        {
            AssistKeyboardObj.SetFingerPracticeMode(false);
        }

        var nextHighlight = typingJudge[0][0][0].ToString();

        AssistKeyboardObj.SetNextHighlight(nextHighlight);

        yield return new WaitForSeconds(0.01f);  // なんかとりあえず
    }

    private void UpdateTimerText()
    {
        // 残り時間を表示
        UITimer.text = string.Format("{0:0}", currentTime);
    }

    /// <summary>
    /// 打った数で進むコースを作る。
    /// 基準の打鍵数は、ゴーストを表示しているときはゴーストの最終打鍵数、それ以外は自分の Kpm（過去数回の平均）から求める。
    /// </summary>
    private void CreateCourse()
    {
        course = null;
        courseVelocity = 0f;
        if (player == null || totalTime <= 0f) return;

        Camera cam = (targetCam != null) ? targetCam.GetComponent<Camera>() : null;
        if (cam == null) cam = Camera.main;
        if (cam == null) return;

        float startX = player.transform.position.x;
        float endX = TypingCourse.ViewportX(cam, player.transform.position, courseGoalViewportX);
        if (endX <= startX + 0.1f)
        {
            Debug.LogWarning("TypingSoft: コースのゴールがスタートより左にあるため、コースを作りません。");
            return;
        }

        float expectedKeys = (ghostRunner != null) ? ghostRunner.GetVisibleFinalCount() : -1f;
        if (GameManager.isOnlineRace && onlineCourseKpm > 0)
        {
            // ネット対戦：参加者の最大 Kpm を基準にして、全員同じコースにする
            expectedKeys = onlineCourseKpm * totalTime / 60f;
        }
        else if (GameManager.isOnlineRace || expectedKeys <= 0f)
        {
            // レース（基準が 0 で届く）は、へやに入ったときの自分の Kpm で決める（回の成績でコースが変わらないように）。
            // 対戦で全員の Kpm が 0 のときは、ふだんの Kpm か既定の Kpm になる（前と同じ）
            int kpm = gm.savedata.Status[st.Kpm];
            if (IsOnlineRaceChild() && OnlineRace.Instance.RaceCourseKpm > 0) kpm = OnlineRace.Instance.RaceCourseKpm;
            if (kpm <= 0) kpm = courseDefaultKpm;
            expectedKeys = kpm * totalTime / 60f;
        }
        // 出だしの区間：ふつうに打ったとき courseStartSlowSeconds 秒で進む割合
        float startZone = courseExpectedRatio * courseStartSlowSeconds / totalTime;
        course = new TypingCourse(startX, endX, expectedKeys, courseExpectedRatio,
            startZone, courseStartSlowSpeed, courseSlowdownStart);
        Debug.Log($"TypingSoft: コースを作成しました（基準の打鍵数={expectedKeys:0}、ゴールまで={course.KeysToGoal:0}）");
    }

    /// <summary>
    /// カウントダウン演出
    /// </summary>
    private IEnumerator CountDown()
    {
        PrepareCountDown();
        var count = 3;
        while (count > 0)
        {
            typingVoice.sayCountDown();
            UICountDown.text = count.ToString();
            yield return new WaitForSeconds(1f);
            count--;
        }
        UICountDown.text = "";
        BeginRun();
    }

    /// <summary>
    /// ネット対戦のスタート。主催者のスタートで届いたシードでお題を並べ直し、全員そろった時刻にカウントダウンする。
    /// startAt は走り始める時刻（Time.realtimeSinceStartup）。courseKpm はコースの基準（参加者の最大 Kpm）。
    /// </summary>
    public void BeginOnlineRace(int seed, int courseKpm, float startAt)
    {
        if (!GameManager.isOnlineRace || !onlineWaiting) return;
        onlineWaiting = false;
        onlineCourseKpm = courseKpm;
        // スタート後は「やめる」（途中退室の扉）を出さない。待合室ではひつじの前に戻れるよう出しておく
        if (exitTyping != null) exitTyping.SetActive(false);
        // お題を読み直し、前半・後半の組み合わせと並び順をシードの乱数で決める（全員が同じ順番で乱数を使うので同じ並びになる）
        themeRng = new System.Random(seed);
        if (!LoadThemes(GameManager.TypingDataPath)) return;
        setMessage();
        ShuffleThemes(theme.random);
        currentThemeIndex = 0;
        StartCoroutine(CountDownOnline(startAt));
    }

    // 走り始める時刻に合わせて 3・2・1 を出す（スタートの知らせが遅れて届いたときは、残りの数から出す）
    private IEnumerator CountDownOnline(float startAt)
    {
        while (Time.realtimeSinceStartup < startAt - 3f)
        {
            yield return null;
        }
        PrepareCountDown();
        OnlineCountdownStarted?.Invoke();
        int shown = 0;
        while (true)
        {
            float remain = startAt - Time.realtimeSinceStartup;
            if (remain <= 0f) break;
            int count = Mathf.CeilToInt(remain);
            if (count != shown)
            {
                shown = count;
                typingVoice.sayCountDown();
                UICountDown.text = count.ToString();
            }
            yield return null;
        }
        UICountDown.text = "";
        // 残り時間は走り始めた時刻から数える（遅れて始まっても、全員と同じ時刻に終わる）
        onlineStartAt = startAt;
        currentTime = Mathf.Clamp(totalTime - (Time.realtimeSinceStartup - onlineStartAt), 0f, totalTime);
        BeginRun();
        OnlineRunStarted?.Invoke();
    }

    // カウントダウンの始めの演出（構える）
    private void PrepareCountDown()
    {
        animator.SetTrigger("kamae");
        if (eventGhostSelect != null) eventGhostSelect.Lock();      // イベント：ゴーストの切り替えはここまで
        if (ghostRunner != null)
        {
            ghostRunner.OnCountdownStart();     // ゴーストは少し遅れて構える
        }
        // キーカラークリア
        AssistKeyboardObj.SetAllKeyColorWhite();
        player.transform.rotation *= Quaternion.Euler(0, -60, 0);
    }

    // カウントダウンが終わったら走り始める
    private void BeginRun()
    {
        // 次の文章
        StartCoroutine(ChangeSentence());
        isTimerRunning = true;
        isInputValid = true;
        CreateCourse();
        if (ghostRunner != null)
        {
            ghostRunner.SetCourse(course);
            ghostRunner.StartRace();
        }

        animator.SetBool("move", true);
    }

    /// <summary>
    /// 時間制限なしスタート演出
    /// </summary>
    private void NoTimerStart()
    {
        string randAtk = "atk" + (new System.Random().Next(1, 3)).ToString();

        UICountDown.text = "";

        // 次の文章
        StartCoroutine(ChangeSentence());
        isInputValid = true;
    }

    void Update()
    {
        if (isForceQuit)
        {
            if (GameManager.isOnlineRace)
            {
                ReturnToArena(false);   // ネット対戦：途中でやめたときは保存しない
            }
            if (!goNextScene)
            {
                GameManager.TypingDataPath = null;
                GameManager.SceneNo = (int)scene.House;   // ワールドシーンショップ
                if (GameManager.eventHeijo)
                {
                    GameManager.SceneNo = (int)scene.Heijo;   // ワールドシーン平城京
                    GameManager.eventHeijo = false;
                }
                SceneManager.LoadScene("WorldScene"); // ワールドシーンに遷移
                goNextScene = true;
            }
        }
        // タイマーが実行中の場合、時間を減少させる
        if (isTimerRunning)
        {
            // 進んでいく フレームに依存しないTime.deltaTime
            if (course != null)
            {
                // 正しく打ったキーの数でコース上の位置を決め、なめらかに追いかける
                Vector3 p = player.transform.position;
                p.x = Mathf.SmoothDamp(p.x, course.XAt(correctN), ref courseVelocity, courseSmoothTime);
                player.transform.position = p;
            }
            else
            {
                player.transform.position += new Vector3(necoSpeed * Time.deltaTime, 0, 0);
            }
            player.transform.LookAt(targetCam.transform);   // カメラを向く
            player.transform.rotation *= Quaternion.Euler(0, -60, 0);

            if (onlineStartAt >= 0f)
            {
                // ネット対戦：全員が同じ時刻に終わるよう、走り始めた時刻からの実時間で数える
                currentTime = totalTime - (Time.realtimeSinceStartup - onlineStartAt);
            }
            else
            {
                currentTime -= Time.deltaTime;
            }
            if (ghostRunner != null)
            {
                ghostRunner.UpdateRace(Mathf.Min(totalTime - currentTime, totalTime), correctN);
            }
            // タイマーが0以下になったら停止
            if (currentTime < 0)
            {
                currentTime = 0;
                isTimerRunning = false;
                isInputValid = false;
                if (ghostRunner != null)
                {
                    ghostRunner.FinishRace(correctN);
                }
                OnlineRunFinished?.Invoke();    // ネット対戦：結果を送る
                Fukidashi.SetActive(false);
                // Fukidashiが非表示になったら、次のお題があれば再表示する
                if (UINext != null && currentThemeIndex < shuffledThemes.Count)
                {
                    UINext.text = "(次) " + shuffledThemes[currentThemeIndex].hiragana;
                }

                checkSeekerTimer();
                dispResultTimerVer();

                door.SetActive(false);
            }
            UpdateTimerText();
        }

        // Fukidashiが表示されている間は、次のお題表示を非表示にする
        if (Fukidashi.activeSelf && UINext != null && !string.IsNullOrEmpty(UINext.text))
        {
            UINext.text = "";
        }

        if (spaceStart)
        {
            // スペースキーでスタートのメッセージを表示
            UIH.text = "スペースキーでスタート";
            // アニメーションを切り替える
            if (Time.time % 20 > 19.9)
            {
                animator.SetTrigger("reset");
                System.Threading.Thread.Sleep(100);     // 連続実行防止
            }
        }
        if (spaceThrow)
        {
            END.text = "";
            UIH.text = "スペースキーでボーナスゲット！";
        }
        if (spaceEnd)
        {
            // アニメーションを切り替える
            if (Time.time % 18 > 17.9)
            {
                if (firstEnd)
                {
                    firstEnd = false;
                    System.Threading.Thread.Sleep(100);     // 連続実行防止
                }
                else
                {
                    END.text = "";
                    UIH.text = "スペースキーでしゅうりょう";
                    animator.SetTrigger("make");
                    System.Threading.Thread.Sleep(100);     // 連続実行防止
                }
            }
        }
    }

    private void getKeyComboBonus()
    {
        // 正解率が70%以下の場合、シーカーを増やさない
        if (correctAR <= 0.7f)
        {
            return;
        }
        seekerBonus += seekerCombo/2 + seekerKey/2;
        coins.SpawnCoins(seekerCombo/2 + seekerKey/2, 0);    // コインアニメーション
        typingVoice.sayCoin3();
        updateSeeker();
    }

    private void dispResultNonTimerVer()
    {
        END.text = "よくできました！";
        UIJ.text = "";
        UIH.text = "";
        UIR.text = "";
        UII.text = "";
        if (UINext != null) UINext.text = "";

        getKeyComboBonus();

        GameManager.NewKpm = 0;                 // 今回のKPM
        GameManager.KeyParSecond = 2;           // 今回の１秒あたりのキー入力。常にOKとするため１より大を設定
        GameManager.AnswerRate = correctAR;     // 今回の正答率
        GameManager.TypingTitle = theme.title;  // 実施したテーマ
        GameManager.MaxCombo = maxCombo;        // 今回の最大コンボ数

        // キーカラークリア
        AssistKeyboardObj.SetAllKeyColorWhite();
        AssistKeyboardObj.SetNextHighlight(" ");

        // アニメーション
        animator.SetTrigger("end3");

        // 結果処理
        currentTime = 0;
        isTimerRunning = false;
        isInputValid = false;
        Fukidashi.SetActive(false);
        door.SetActive(false);
        spaceEnd = true;

        gm.setGemini();
        
        GameManager.isYubiMode = false; // 終了時にフラグを下ろす
    }

    private void dispResultTimerVer()
    {
        END.text = "おしまい！";
        UIJ.text = "";
        UIH.text = "";
        UIR.text = "";
        UII.text = "";
        if (UINext != null) UINext.text = "";

        getKeyComboBonus();

        kpm = correctN / totalTime * 60.0f;
        // 正解率が70%以下の場合、KPMを"---"にする（イベントではミスが多くても記録にする。2026-11-09 隊長の決定）
        if (correctAR <= 0.7f && !GameManager.eventMode)
        {
            UIkpm.text = "---";
            GameManager.NewKpm = 0;  // 記録としても0にする
        }
        else
        {
            UIkpm.text = string.Format("{0:0}", kpm);
            GameManager.NewKpm = (theme.timer > 0) ? (int)kpm : 0;  // 今回のKPM
        }
        GameManager.KeyParSecond = correctN / totalTime;        // 今回の１秒あたりのキー入力
        GameManager.AnswerRate = correctAR;     // 今回の正解率
        GameManager.TypingTitle = theme.title;  // 実施したテーマ
        GameManager.MaxCombo = maxCombo;        // 今回の最大コンボ数

        // キーカラークリア
        AssistKeyboardObj.SetAllKeyColorWhite();
        AssistKeyboardObj.SetNextHighlight(" ");

        // アニメーション
        string randEnd = "end" + (new System.Random().Next(1, 6)).ToString();
        animator.SetTrigger(randEnd);
        player.transform.LookAt(targetCam.transform);   // カメラを向く

        // イベント：結果はイベント用の画面で出す（記録を送る・名前を入れる）。ごほうびのダイヤ・サイコロはなし
        if (GameManager.eventMode)
        {
            gm.setGemini();
            GameManager.isYubiMode = false;
            lHand.SetActive(false);
            rHand.SetActive(false);
            if (eventResult != null)
            {
                eventResult.Show(GameManager.NewKpm, false);   // イベントでは正解率で記録をなしにしない
            }
            return;
        }

        // 結果ウィンドウ表示
        resultTitle.text = GameManager.TypingTitle;
        // 正解率が70%以下の場合、KPMを"---"にする
        if (correctAR <= 0.7f)
        {
            resultKpm.text = "---"; // KPMを"---"に
        }
        else
        {
            resultKpm.text = UIkpm.text;
        }
        resultCombo.text = maxCombo.ToString();
        resultWindow.SetActive(true);
        lHand.SetActive(false);
        rHand.SetActive(false);

        gm.setGemini();
        
        GameManager.isYubiMode = false; // 終了時にフラグを下ろす

        if (GameManager.guestMode)
        {
            int itemId = 241;
            int blankIndex = gm.savedata.getBlankInventoryIndex();
            gm.savedata.Inventory[blankIndex] = itemId;
            gm.savedata.Items[itemId] = true;

            if (GameManager.eventHeijo)
            {
                panelMessage.SetActive(true);
                gm.saveGameData();
            }
            else
            {
                panelMessage.SetActive(false);
            }
            
            // ゲストモードではキー入力を待つフラグを設定
            isWaitingForReturnKey = true;
        }

        gm.savedata.Settings[se.GachaCnt] ++;
        hopDiamond(gm.savedata.Settings[se.GachaCnt]);
    }

    private void setDiaDisp(int no)
    {
        dia1.SetActive(false);
        dia2.SetActive(false);
        dia3.SetActive(false);
        dia4.SetActive(false);
        dia5.SetActive(false);
        if (no >= 1) {
            dia1.SetActive(true);
        }
        if (no >= 2) {
            dia2.SetActive(true);
        }
        if (no >= 3) {
            dia3.SetActive(true);
        }
        if (no >= 4) {
            dia4.SetActive(true);
        }
    }
    private void hopDiamond(int no)
    {
        switch(no)
        {
            case 1:
                dia1.SetActive(true);
                diaAnim1.SetTrigger("Jump");
                spaceEnd = true;
                break;
            case 2:
                dia2.SetActive(true);
                diaAnim2.SetTrigger("Jump");
                spaceEnd = true;
                break;
            case 3:
                dia3.SetActive(true);
                diaAnim3.SetTrigger("Jump");
                spaceEnd = true;
                break;
            case 4:
                dia4.SetActive(true);
                diaAnim4.SetTrigger("Jump");
                spaceEnd = true;
                break;
            case 5:
                dia5.SetActive(true);
                diaAnim5.SetTrigger("Jump");
                spaceThrow = true;
                break;
        }
    }

    IEnumerator throwDise(int rank)
    {
        dice.SetActive(true);

        int rand = new System.Random().Next(1, 101);
        int diceNo = getDiceNo(rank, rand);
        
        switch(rank)
        {
            case 0:
                diceAnim.SetTrigger("rank1");
                break;
            case 1:
                diceAnim.SetTrigger("rank2");
                break;
            case 2:
                diceAnim.SetTrigger("rank3");
                break;
            case 3:
                diceAnim.SetTrigger("rank4");
                break;
            case 4:
                diceAnim.SetTrigger("rank5");
                break;
        }
        switch(diceNo)
        {
            case 1:
                diceAnim.SetTrigger("dice1");
                break;
            case 2:
                diceAnim.SetTrigger("dice2");
                break;
            case 3:
                diceAnim.SetTrigger("dice3");
                break;
            case 4:
                diceAnim.SetTrigger("dice4");
                break;
            case 5:
                diceAnim.SetTrigger("dice5");
                break;
            case 6:
                diceAnim.SetTrigger("dice6");
                break;
        }

        typingVoice.sayDice();
        yield return new WaitUntil(() => diceAnim.GetCurrentAnimatorStateInfo(0).IsName(diceStates[diceNo-1]) &&
                                            diceAnim.GetCurrentAnimatorStateInfo(0).normalizedTime >= 1.0f);

        ApplyDiceReward(diceNo, true);
    }

    /// <summary>
    /// サイコロの目のシーカーを足し、ダイヤの数を 1 に戻して終了状態にする。
    /// withEffects が false のとき（レースで次の回へ自動で進むとき）は、コインと声を出さない。
    /// </summary>
    private void ApplyDiceReward(int diceNo, bool withEffects)
    {
        // 正解率が70%以下の場合、シーカーを増やさない
        if (correctAR > 0.7f)
        {
            if (diceNo == 6) {
                seekerBonus += 36;
                if (withEffects)
                {
                    typingVoice.sayCoin3();
                    coins.SpawnCoins(20, 0);
                    coins.SpawnCoins(8, 1);
                    coins.SpawnCoins(8, 2);
                }
            } else if (diceNo == 5) {
                seekerBonus += 20;
                if (withEffects)
                {
                    typingVoice.sayCoin3();
                    coins.SpawnCoins(14, 0);
                    coins.SpawnCoins(3, 1);
                    coins.SpawnCoins(3, 2);
                }
            } else {
                seekerBonus += (int)(diceNo * 2)+6;
                if (withEffects) coins.SpawnCoins((int)(diceNo * 2)+6, 0);
            }
            if (withEffects) typingVoice.sayCoin3();
            updateSeeker();
        }
        gm.savedata.Settings[se.GachaCnt] = 1;
        diceRolling = false;
        spaceEnd = true;
    }

    private int getDiceNo(int rank, int rand)
    {
        if (rand <= diceProbabilities[rank, 0]) {
            return 1;
        }
        else if (rand <= diceProbabilities[rank, 1]) {
            return 2;
        }
        else if (rand <= diceProbabilities[rank, 2]) {
            return 3;
        }
        else if (rand <= diceProbabilities[rank, 3]) {
            return 4;
        }
        else if (rand <= diceProbabilities[rank, 4]) {
            return 5;
        }
        else if (rand <= diceProbabilities[rank, 5]) {
            return 6;
        }
        return 3;
    }

    //---------------------------------------------------------
    // 外部入力連携 (JS -> Unity)
    //---------------------------------------------------------
    public void HandleExternalInput(string inputChar)
    {
        // イベント：結果を出している間は、キーを結果画面（名前入力）に回す
        if (GameManager.eventMode && eventResult != null && eventResult.IsShown)
        {
            eventResult.HandleKey(inputChar);
            return;
        }

        // Enterキー
        if (inputChar == "Enter")
        {
            ProcessEnterKey();
            return;
        }

        // 文字入力（スペース含む）
        // JSからの入力は常に1文字（または特殊キー名）
        if (inputChar.Length == 1)
        {
            bool handled = false;
            if (inputChar == " ")
            {
                handled = ProcessSpaceKey();
            }

            if (!handled)
            {
                ProcessCharInput(inputChar);
            }
        }
    }

    /// <summary>
    /// スペースキーの特殊処理
    /// </summary>
    /// <returns>処理が行われたら true</returns>
    private bool ProcessSpaceKey()
    {
        if (onlineWaiting)  // ネット対戦の待合室（主催者ならスタート。RaceStage が受ける）
        {
            OnlineWaitingSpace?.Invoke();
            return true;
        }
        if (spaceStart)     // スペースでスタート状態のとき
        {
            AssistKeyboardObj.pushKeyAction(" ");
            // スペースでスタート状態を解除する
            spaceStart = false;
            UIH.text = "";
            StartCoroutine(CountDown());    // カウントダウンからのスタート
            return true;
        }
        else if (GameManager.eventMode && (spaceThrow || spaceEnd))
        {
            return true;     // イベント：終わったあとのスペースは何もしない（ワールドへ行かない）
        }
        else if (spaceThrow)
        {
            if (IsOnlineRaceChild() && onlineResultHold) return true;   // レース：結果を出すまでサイコロを投げない
            spaceThrow = false;
            if (GameManager.guestMode)
            {
                return true;     // イベント用に固まらせる
            }
            diaRank = new System.Random().Next(0, 5);

            StartCoroutine(PlayAnimationsInSequence());
            return true;
        }
        else if (spaceEnd)    // スペースで終了状態のとき
        {
            AssistKeyboardObj.pushKeyAction(" ");
            if (!goNextScene)
            {
                gm.savedata.Status[st.Gold] = totalSeeker;      // 所持シーカー
                if (GameManager.isOnlineRace)
                {
                    if (IsOnlineRaceChild())
                    {
                        if (!onlineResultHold) ReturnToOnlineWaiting();     // レース：同じへやの待合室へ（ここで保存する）
                    }
                    else ReturnToArena(true);   // ネット対戦：へやを出て闘技場前へ（ワールドで保存する）
                    return true;
                }
                GameManager.SceneNo = (int)scene.House;         // ワールドシーンショップ前
                if (GameManager.guestMode)
                {
                    return true;     // イベント用に固まらせる
                }
                SceneManager.LoadScene("WorldScene");           // ワールドシーンに遷移
                goNextScene = true;
            }
            return true;
        }
        return false;
    }

    /// <summary>
    /// Enterキーの処理
    /// </summary>
    private void ProcessEnterKey()
    {
        // ゲストモードでリザルト表示後にEnterキーでタイトル画面に戻る
        if (GameManager.guestMode && isWaitingForReturnKey)
        {
            Debug.Log("ゲストモード: Enterキーでタイトル画面に戻ります");
            GameManager.SceneNo = (int)scene.Title;
            SceneManager.LoadScene("TitleScene");
            return;
        }
    }

    /// <summary>
    /// 文字入力処理
    /// </summary>
    private void ProcessCharInput(string inputChar)
    {
        if (isInputValid && !string.IsNullOrEmpty(inputChar))
        {
            AssistKeyboardObj.pushKeyAction(inputChar);
            StartCoroutine(TypingCheck(inputChar));
        }
    }

    private void OnGUI()
    {
        // WebGL環境かつエディタでない場合は、Unity標準入力を無効化（JSからの入力を待つ）
#if UNITY_WEBGL && !UNITY_EDITOR
        return;
#endif

        Event e = Event.current;
        var isPushedShiftKey = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);

        // イベント：結果を出している間は、キーを結果画面（名前入力）に回す（エディタ用。WebGL は HandleExternalInput）
        if (GameManager.eventMode && eventResult != null && eventResult.IsShown)
        {
            if (e.type == EventType.KeyDown && e.keyCode != KeyCode.None)
            {
                string evKey;
                if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) evKey = "Enter";
                else if (e.keyCode == KeyCode.Backspace) evKey = "Backspace";
                else if (e.keyCode == KeyCode.UpArrow) evKey = "ArrowUp";
                else if (e.keyCode == KeyCode.DownArrow) evKey = "ArrowDown";
                else evKey = ConvertKeyCodeToStr(e.keyCode, isPushedShiftKey);
                if (!string.IsNullOrEmpty(evKey)) eventResult.HandleKey(evKey);
            }
            return;
        }

        // スペースキーの特別処理
        if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Space)
        {
            if (onlineWaiting)  // ネット対戦の待合室（主催者ならスタート。RaceStage が受ける）
            {
                OnlineWaitingSpace?.Invoke();
                return;
            }
            if (spaceStart)     // スペースでスタート状態のとき
            {
                AssistKeyboardObj.pushKeyAction(" ");
                // スペースでスタート状態を解除する
                spaceStart = false;
                UIH.text = "";
                StartCoroutine(CountDown());    // カウントダウンからのスタート
                return;
            }
            else if (GameManager.eventMode && (spaceThrow || spaceEnd))
            {
                return;     // イベント：終わったあとのスペースは何もしない（ワールドへ行かない）
            }
            else if (spaceThrow)
            {
                if (IsOnlineRaceChild() && onlineResultHold) return;    // レース：結果を出すまでサイコロを投げない
                spaceThrow = false;
                if (GameManager.guestMode)
                {
                    return;     // イベント用に固まらせる
                }
                diaRank = new System.Random().Next(0, 5);

                StartCoroutine(PlayAnimationsInSequence());
            }
            else if (spaceEnd)    // スペースで終了状態のとき
            {
                AssistKeyboardObj.pushKeyAction(" ");
                if (!goNextScene)
                {
                    gm.savedata.Status[st.Gold] = totalSeeker;      // 所持シーカー
                    if (GameManager.isOnlineRace)
                    {
                        if (IsOnlineRaceChild())
                        {
                            if (!onlineResultHold) ReturnToOnlineWaiting();     // レース：同じへやの待合室へ（ここで保存する）
                        }
                        else ReturnToArena(true);   // ネット対戦：へやを出て闘技場前へ（ワールドで保存する）
                        return;
                    }
                    GameManager.SceneNo = (int)scene.House;         // ワールドシーンショップ前
                    if (GameManager.guestMode)
                    {
                        return;     // イベント用に固まらせる

//                        GameManager.SceneNo = (int)scene.Heijo;   // ワールドシーン平城京
//                        GameManager.eventHeijo = false;
                    }
                    SceneManager.LoadScene("WorldScene");           // ワールドシーンに遷移
                    goNextScene = true;
                }
            }
        }

        // ゲストモードでリザルト表示後にEnterキーでタイトル画面に戻る
        if (GameManager.guestMode && isWaitingForReturnKey && e.type == EventType.KeyDown && e.keyCode == KeyCode.Return)
        {
            Debug.Log("ゲストモード: Enterキーでタイトル画面に戻ります");
            GameManager.SceneNo = (int)scene.Title;
            SceneManager.LoadScene("TitleScene");
            return;
        }

        if (isInputValid && e.type == EventType.KeyDown && e.keyCode != KeyCode.None
        && !Input.GetMouseButton(0) && !Input.GetMouseButton(1) && !Input.GetMouseButton(2))
        {
            // ConvertKeyCodeToStrを使用して文字を取得
            string inputChar = ConvertKeyCodeToStr(e.keyCode, isPushedShiftKey);
            
            // 文字が出力される場合のみ処理
            if (!string.IsNullOrEmpty(inputChar))
            {
                AssistKeyboardObj.pushKeyAction(inputChar);
                StartCoroutine(TypingCheck(inputChar));
            }
        }
    }
    // アニメーション完了を待つコルーチン
    IEnumerator PlayAnimationsInSequence()
    {
        diceRolling = true;
        for (int i = 0; i < animators.Length; i++)
        {
            Animator animator = animators[i];

            // アニメーションステートを設定
            animator.SetTrigger("Next");

            typingVoice.sayDia(i);

            // アニメーションの完了を待つ
            yield return new WaitUntil(() => animator.GetCurrentAnimatorStateInfo(0).IsName("Jump") &&
                                             animator.GetCurrentAnimatorStateInfo(0).normalizedTime >= 1.0f);
        }

        for (int i = 0; i <= diaRank; i++)
        {
            Animator animator = animators[i];
            string state = states[i];

            typingVoice.sayDia(i+5);

            // アニメーションステートを設定
            animator.SetTrigger("Jump");

            // アニメーションの完了を待つ
            yield return new WaitUntil(() => animator.GetCurrentAnimatorStateInfo(0).IsName(state) &&
                                             animator.GetCurrentAnimatorStateInfo(0).normalizedTime >= 1.0f);
        }
        
        StartCoroutine(throwDise(diaRank));
    }

    /// <summary>
    /// 花火エフェクト開始から2.5秒後に効果音を再生するコルーチン
    /// </summary>
    private IEnumerator PlayFireworkSound()
    {
        // 2.5秒待機
        yield return new WaitForSeconds(0.8f);
        
        // 効果音再生
        if (typingVoice != null)
        {
            typingVoice.sayDon();
        }
    }

    public void testThrow()
    {
        dia1.SetActive(true);
        dia2.SetActive(true);
        dia3.SetActive(true);
        dia4.SetActive(true);
        dia5.SetActive(true);
        diaRank = new System.Random().Next(0, 5);
        StartCoroutine(PlayAnimationsInSequence());
    }
    public void testThrowOnly()
    {
        StartCoroutine(throwDise(3));
    }
    /// <summary>
    /// キーコードから string (Editorテスト用簡易実装)
    /// </summary>
    private string ConvertKeyCodeToStr(KeyCode key, bool isShiftkeyPushed)
    {
        // WebGL環境(本番)ではJSからの入力を使用するため、この関数は使われない。
        // Editorでのデバッグ用に、一般的なキーボード配置での変換を行う。

        switch (key)
        {
            // 数字キー
            case KeyCode.Alpha0: return isShiftkeyPushed ? ")" : "0";
            case KeyCode.Alpha1: return isShiftkeyPushed ? "!" : "1";
            case KeyCode.Alpha2: return isShiftkeyPushed ? "\"" : "2";
            case KeyCode.Alpha3: return isShiftkeyPushed ? "#" : "3";
            case KeyCode.Alpha4: return isShiftkeyPushed ? "$" : "4";
            case KeyCode.Alpha5: return isShiftkeyPushed ? "%" : "5";
            case KeyCode.Alpha6: return isShiftkeyPushed ? "&" : "6";
            case KeyCode.Alpha7: return isShiftkeyPushed ? "'" : "7";
            case KeyCode.Alpha8: return isShiftkeyPushed ? "(" : "8";
            case KeyCode.Alpha9: return isShiftkeyPushed ? ")" : "9";
            
            case KeyCode.At: return isShiftkeyPushed ? "`" : "@";
            case KeyCode.Colon: return isShiftkeyPushed ? "*" : ":";
            case KeyCode.Caret: return isShiftkeyPushed ? "~" : "^";

            // アルファベット
            case KeyCode.A: return isShiftkeyPushed ? "A" : "a";
            case KeyCode.B: return isShiftkeyPushed ? "B" : "b";
            case KeyCode.C: return isShiftkeyPushed ? "C" : "c";
            case KeyCode.D: return isShiftkeyPushed ? "D" : "d";
            case KeyCode.E: return isShiftkeyPushed ? "E" : "e";
            case KeyCode.F: return isShiftkeyPushed ? "F" : "f";
            case KeyCode.G: return isShiftkeyPushed ? "G" : "g";
            case KeyCode.H: return isShiftkeyPushed ? "H" : "h";
            case KeyCode.I: return isShiftkeyPushed ? "I" : "i";
            case KeyCode.J: return isShiftkeyPushed ? "J" : "j";
            case KeyCode.K: return isShiftkeyPushed ? "K" : "k";
            case KeyCode.L: return isShiftkeyPushed ? "L" : "l";
            case KeyCode.M: return isShiftkeyPushed ? "M" : "m";
            case KeyCode.N: return isShiftkeyPushed ? "N" : "n";
            case KeyCode.O: return isShiftkeyPushed ? "O" : "o";
            case KeyCode.P: return isShiftkeyPushed ? "P" : "p";
            case KeyCode.Q: return isShiftkeyPushed ? "Q" : "q";
            case KeyCode.R: return isShiftkeyPushed ? "R" : "r";
            case KeyCode.S: return isShiftkeyPushed ? "S" : "s";
            case KeyCode.T: return isShiftkeyPushed ? "T" : "t";
            case KeyCode.U: return isShiftkeyPushed ? "U" : "u";
            case KeyCode.V: return isShiftkeyPushed ? "V" : "v";
            case KeyCode.W: return isShiftkeyPushed ? "W" : "w";
            case KeyCode.X: return isShiftkeyPushed ? "X" : "x";
            case KeyCode.Y: return isShiftkeyPushed ? "Y" : "y";
            case KeyCode.Z: return isShiftkeyPushed ? "Z" : "z";

            // 記号 (一般的なUS/JIS配置を考慮した簡易実装)
            case KeyCode.Minus: return isShiftkeyPushed ? "=" : "-";
            case KeyCode.Equals: return isShiftkeyPushed ? "+" : "=";
            case KeyCode.LeftBracket: return isShiftkeyPushed ? "{" : "[";
            case KeyCode.RightBracket: return isShiftkeyPushed ? "}" : "]";
            case KeyCode.Backslash: return isShiftkeyPushed ? "|" : "\\";
            case KeyCode.Semicolon: return isShiftkeyPushed ? ":" : ";";
            case KeyCode.Quote: return isShiftkeyPushed ? "\"" : "'";
            case KeyCode.Comma: return isShiftkeyPushed ? "<" : ",";
            case KeyCode.Period: return isShiftkeyPushed ? ">" : ".";
            case KeyCode.Slash: return isShiftkeyPushed ? "?" : "/";
            case KeyCode.BackQuote: return isShiftkeyPushed ? "~" : "`";
            case KeyCode.Underscore: return "_";
            case KeyCode.Space: return " ";
            default: return "";
        }
    }

    /// <summary>
    /// タイピングの正誤判定部分
    /// </summary>
    private IEnumerator TypingCheck(string nextString)
    {
        // まだ可能性のあるセンテンス全てに対してミスタイプかチェックする
        bool isMistype = JudgeTyping(nextString);
        if (!isMistype)
        {
            Correct(nextString);
        }
        else
        {
            necoSpeed = 0.0f;
            Mistype();
        }
        correctAR = (float)correctN / ((float)correctN + (float)mistakeN);
        if (((float)correctN + (float)mistakeN) != 0)
        {
            UIcorrectAR.text = string.Format("{0:0.0} %", correctAR*100);
            // 正解率が70%以下の場合、正解率の文字と数値を赤色にする
            if (correctAR <= 0.7f)
            {
                UIcorrectAR.color = Color.red;
            }
            else
            {
                UIcorrectAR.color = new Color(0.196f, 0.196f, 0.196f, 1f); // デフォルトの色（#323232）に戻す
            }
        }

        if (comboN == 0)   // コンボ依存のアニメーション
        {
            UIcombo.rectTransform.localScale = new Vector3(0.8f, 0.8f, 0.8f);

            // UIcomboの位置に基づいて、UIkonboの新しい位置を計算
            float newXPosition = UIcombo.rectTransform.localPosition.x + UIcombo.rectTransform.rect.width * 0.8f * 0.7f;
            UIkonbo.rectTransform.localPosition = new Vector3(newXPosition, UIkonbo.rectTransform.localPosition.y, 0);
            
            animator.SetBool("run", false);
            animator.SetBool("move", false);
            animator.SetBool("walk", true);

            float run = animator.GetFloat("runSpeed");
            if (run > 2)
            {
                animator.SetTrigger("die2");
            }
            else if (run > 1)
            {
                animator.SetTrigger("die1");
            }
            else
            {
                animator.SetTrigger("damage");
            }
        }
        else if (comboN > 20)    // コンボ依存のアニメーション(run)
        {
            necoSpeed = 1.2f;
            animator.SetBool("run", true);
            animator.SetBool("move", false);
            animator.SetBool("walk", false);
            if (comboN > 30)
            {
                necoSpeed = 1.4f;
                animator.SetFloat("runSpeed", 1 + (float)((comboN - 30) / 35));
            }
        }
        else if (comboN > 8)    // コンボ依存のアニメーション（move)
        {
            necoSpeed = 0.6f;
            animator.SetBool("run", false);
            animator.SetBool("move", true);
            animator.SetBool("walk", false);
            animator.SetFloat("walkSpeed", 1.0f);

            if (comboN > 10)
            {
                necoSpeed = 0.9f;
                animator.SetFloat("moveSpeed", 1 + (float)((comboN - 10) / 6));
            }
            animator.ResetTrigger("die1");
            animator.ResetTrigger("die2");
        }
        else if (comboN > 5)    // トリガー解除
        {
            animator.ResetTrigger("damage");
            if (comboN > 3)
            {
                necoSpeed = 0.4f;
                animator.SetFloat("walkSpeed", 1 + (float)((comboN - 3) / 3));
            }
            else
            {
                necoSpeed = 0.2f;
                animator.SetFloat("walkSpeed", 1.0f);
            }
            animator.SetFloat("runSpeed", 1.0f);
            animator.SetFloat("moveSpeed", 1.0f);
        }
        yield return null;
    }

    /// <summary>
    /// ミスタイプ判定と次打つべき文字のインデックス更新
    /// </summary>
    /// <param name="currentStr">打った文字</param>
    /// <returns>ミスタイプなら true</returns>
    private bool JudgeTyping(string currentStr)
    {
        bool isMistype = true;
        // Debug.Log($"JudgeTyping Input: '{currentStr}'");
        for (int i = 0; i < typingJudge[index].Count; ++i)
        {
            // すでに打った文字から判定候補でないとわかるときはパス
            if (sentenceValid[index][i] == 0) { continue; }
            int j = sentenceIndex[index][i];
            string judgeString = typingJudge[index][i][j].ToString();
            
            // Debug.Log($"Comparing with: '{judgeString}' (Index: {index}, Pattern: {i}, CharIndex: {j})");

            if (currentStr.Equals(judgeString))
            {
                isMistype = false;
                indexAdd[index][i] = 1;
            }
            else { indexAdd[index][i] = 0; }
        }
        
        if (isMistype)
        {
             Debug.Log($"Mistype detected. Input: '{currentStr}'");
        }

        return isMistype;
    }

    /// <summary>
    /// タイピング正解時の処理
    /// <param name="typeChar">打った文字</param>
    /// </summary>
    private void Correct(string typeChar)
    {
        correctN++;
        comboN++;

        isRecMistype = false;

        typingVoice.sayNya();
        if (maxCombo < comboN)
        {
            maxCombo = comboN;
        }
        UIcorrect.text = string.Format("{0:0}", correctN);
        UIcombo.text = string.Format("{0:0}", comboN);

        checkSeekerCombo();
        if (isFingerPracticeMode)
        {
            checkSeekerYubi();
        }

        // 可能な入力パターンのチェック
        bool isIndexCountUp = IsJudgeIndexCountUp(typeChar);
        // ローマ字入力表示を更新
        UpdateSentence(typeChar);
        if (isIndexCountUp) { index++; }

        // 文章入力完了処理
        if (index >= typingJudge.Count) { CompleteTask(); }
    }

    /// <summary>
    /// 有効パターンをチェックし、インデックスを増やすかどうか判定する
    /// index はオートマトン上での index
    /// <param names="typeChar">打った文字</param>
    /// <returns>インデックス増やすなら true、さもなくば false</returns>
    /// </summary>
    private bool IsJudgeIndexCountUp(string typeChar)
    {
        bool ret = false;
        // 可能な入力パターンを残す
        for (int i = 0; i < typingJudge[index].Count; ++i)
        {
            // typeChar と一致しないものを無効化処理
            if (!typeChar.Equals(typingJudge[index][i][sentenceIndex[index][i]].ToString()))
            {
                sentenceValid[index][i] = 0;
            }
            // 次のキーへ
            sentenceIndex[index][i] += indexAdd[index][i];
            // 次の文字へ
            if (sentenceIndex[index][i] >= typingJudge[index][i].Length) { ret = true; }
        }
        return ret;
    }
    /// <summary>
    /// 1文打ち終わった後の処理
    /// </summary>
    private void CompleteTask()
    {
        // タイプした文字を緑色に
//        UIR.text = $"<color=#20A01D>{UIR.text}</color>";
        answers++;

        if ((currentThemeIndex >= shuffledThemes.Count) && (theme.random == 0))     // 時間制じゃない時の終わり
        {
            dispResultNonTimerVer();            // 終了処理
        }
        else
        {
            StartCoroutine(ChangeSentence());   // 次の文章
        }
    }

    /// <summary>
    /// 画面上に表示する打つ文字の表示を更新する
    /// <param name="typeChar">打った文字</param>
    /// </summary>
    private void UpdateSentence(string typeChar)
    {
        // 打った文字を消去するオプションの場合
        // 複数入力パターンが考えられるときは最初にマッチしたものを表示しなおす
        var nextTypingSentence = "";
        for (int i = 0; i < typingJudge.Count; ++i)
        {
            if (i < index) { continue; }
            for (int j = 0; j < typingJudge[i].Count; ++j)
            {
                if (index == i && sentenceValid[index][j] == 0) { continue; }
                else if (index == i && sentenceValid[index][j] == 1)
                {
                    for (int k = 0; k < typingJudge[index][j].Length; ++k)
                    {
                        if (k >= sentenceIndex[index][j])
                        {
                            nextTypingSentence += typingJudge[index][j][k].ToString();
                        }
                    }
                    break;
                }
                else if (index != i && sentenceValid[i][j] == 1)
                {
                    nextTypingSentence += typingJudge[i][j];
                    break;
                }
            }
        }
        correctString += typeChar;
        // Space は打ったか打ってないかわかりにくいので表示上はアンダーバーに変更
        var UIStr = "";
        if (ConfigScript.IsBeginnerMode || ConfigScript.IsShowTypeSentence)
        {
            UIStr = nextTypingSentence;
        }
        else
        {
            UIStr = correctString + (isSentenceMistyped ? ("<color=#ff8888ff>" + nextTypingSentence + "</color>") : "");
        }

        // 指練習モードの場合はテキスト更新を行わない（非表示維持）
        if (!isFingerPracticeMode)
        {
            SetUITypeText(UIStr);
        }
        
        CurrentTypingSentence = nextTypingSentence;


        if (CurrentTypingSentence == "" || !isInputValid)
        {
            if (isFingerPracticeMode)
            {
                AssistKeyboardObj.SetAllKeyColorDefault();
            }
            else
            {
                AssistKeyboardObj.SetAllKeyColorWhite();
            }
        }
        else if (isInputValid)
        {
            var nextHighlight = CurrentTypingSentence[0].ToString();
//            handAnimation(nextHighlight);
            AssistKeyboardObj.SetNextHighlight(nextHighlight);
        }
    }

    /// <summary>
    /// タイピング文の半角スペースをアンダーバーに置換して表示
    /// 打ったか打ってないかわかりにくいため、アンダーバーを表示することで改善
    /// </summary>
    private void SetUITypeText(string sentence)
    {
        if (theme.hide < 1)
        {
            if (gm.savedata.Settings[se.Capital] == 1)
            {
                UIR.text = sentence.ToUpper().Replace(' ', '_');
            }
            else
            {
                UIR.text = sentence.Replace(' ', '_');
            }
        }
    }

    /// <summary>
    /// タイピング正誤判定まわりの初期化
    /// </summary>
    private void InitSentenceData()
    {
        var sLength = typingJudge.Count;
        sentenceIndex.Clear();
        sentenceValid.Clear();
        indexAdd.Clear();
        sentenceIndex = new List<List<int>>();
        sentenceValid = new List<List<int>>();
        indexAdd = new List<List<int>>();
        for (int i = 0; i < sLength; ++i)
        {
            var typeNum = typingJudge[i].Count;
            sentenceIndex.Add(new List<int>());
            sentenceValid.Add(new List<int>());
            indexAdd.Add(new List<int>());
            for (int j = 0; j < typeNum; ++j)
            {
                sentenceIndex[i].Add(0);
                sentenceValid[i].Add(1);
                indexAdd[i].Add(0);
            }
        }
    }

    /// <summary>
    /// ミスタイプ時の処理
    /// </summary>
    private void Mistype()
    {
        if (0 < comboN)
        {
            mistakeN++;
        }
        // コンボ数リセット、表示更新
        comboN = 0;
        UIcombo.text = string.Format("{0:0}", comboN);
        UImistake.text = string.Format("{0:0}", mistakeN);

        // 打つべき文字を赤く表示
        if (!isRecMistype)
        {
            string UIStr = "";
            if (ConfigScript.IsBeginnerMode || ConfigScript.IsShowTypeSentence)
            {
                UIStr = "<color=#ff8888ff>" + CurrentTypingSentence.ToString() + "</color>";
            }
            else
            {
                UIStr = correctString + "<color=#ff0000ff>" + CurrentTypingSentence.ToString() + "</color>";
            }

            // 指練習モードの場合はテキスト更新を行わない（非表示維持）
            if (!isFingerPracticeMode)
            {
                SetUITypeText(UIStr);
            }
        }
        // color タグを多重で入れないようにする
        isRecMistype = true;
        // 最初のミスタイプ時にのみ保存
        if (!isSentenceMistyped)
        {
            GameManager.MistypedSentences.Add(nQH.ToString());
            isSentenceMistyped = true;
        }
    }
    public void onForceQuit()
    {
        GameManager.isYubiMode = false; // 強制終了時にもフラグを下ろす
        isForceQuit = true;
    }

    /// <summary>
    /// ネット対戦：へやを出て（接続も切る）、闘技場前に戻る。
    /// keepResult が false（途中でやめた）ときは TypingDataPath を消し、ワールドで保存しない。
    /// </summary>
    private void ReturnToArena(bool keepResult)
    {
        if (goNextScene) return;
        if (OnlineRace.Instance != null)
        {
            OnlineRace.Instance.Leave();
        }
        GameManager.isOnlineRace = false;
        if (!keepResult)
        {
            GameManager.TypingDataPath = null;
        }
        GameManager.SceneNo = (int)scene.Arena;
        SceneManager.LoadScene("WorldScene");
        goNextScene = true;
    }

    /// <summary>レースのへやに子どもとして入っているか（主催者・対戦・へやが消えたあとは false）。</summary>
    private static bool IsOnlineRaceChild()
    {
        OnlineRace race = OnlineRace.Instance;
        return GameManager.isOnlineRace && race != null && race.InRoom && race.IsRaceRoom && !race.IsHost;
    }

    /// <summary>
    /// レース：結果のあと、同じへやの待合室へ戻る（タイピング画面を読み直す。接続と OnlineRace は残る）。
    /// ごほうびは回ごとに、ふだんと同じ saveGameData で保存する（Firestore は今の時間制限の範囲だけ）。
    /// </summary>
    private void ReturnToOnlineWaiting()
    {
        if (goNextScene) return;
        gm.savedata.Status[st.Gold] = totalSeeker;      // 所持シーカー（スペースで終えたときと同じ）
        gm.saveGameData();
        Debug.Log("TypingSoft: レースの結果を保存し、待合室へ戻ります。");
        goNextScene = true;
        SceneManager.LoadScene("typingStage");
    }

    /// <summary>
    /// レース：結果画面のまま次の回のスタートが届いたとき（RaceStage が呼ぶ）。
    /// サイコロがまだなら、演出なしでごほうびを足してから待合室へ戻る（ごほうびと保存は飛ばさない）。
    /// </summary>
    public void GoToNextOnlineRound()
    {
        if (goNextScene || !IsOnlineRaceChild()) return;
        if (spaceThrow || diceRolling)
        {
            StopAllCoroutines();    // サイコロの演出を止める（画面を読み直すので演出は要らない）
            if (spaceThrow) diaRank = new System.Random().Next(0, 5);
            spaceThrow = false;
            ApplyDiceReward(getDiceNo(diaRank, new System.Random().Next(1, 101)), false);
            Debug.Log("TypingSoft: 次の回が始まるため、サイコロのごほうびを演出なしで足しました。");
        }
        ReturnToOnlineWaiting();
    }

    /// <summary>レース：結果（順位）を出すまでスペースで待合室へ戻らないようにする（RaceStage が呼ぶ。最長 15 秒）。</summary>
    public void HoldOnlineResult(bool hold)
    {
        onlineResultHold = hold;
    }

    /// <summary>ネット対戦：「やめる」（途中退室の扉）を出す・隠す（レースの主催者が走っている間に隠す）。</summary>
    public void SetOnlineExitVisible(bool visible)
    {
        if (exitTyping != null && GameManager.isOnlineRace && !GameManager.guestMode) exitTyping.SetActive(visible);
    }

    // 指練習モードかどうか
    [SerializeField]
    private bool _isFingerPracticeMode = false;
    public bool isFingerPracticeMode
    {
        get { return _isFingerPracticeMode; }
        set
        {
            _isFingerPracticeMode = value;
            if (AssistKeyboardObj != null)
            {
                AssistKeyboardObj.SetFingerPracticeMode(_isFingerPracticeMode);
            }
            
            // モード切り替え時のテキスト表示更新
            if (_isFingerPracticeMode)
            {
                UIH.text = "";
                UIR.text = "";
                UIJ.text = "";
                if (UINext != null) UINext.text = "";
            }
            else
            {
                // ノーマルモードに戻った時は、現在のお題を再表示する必要がある
                // ここでは簡易的に、次のUpdateSentenceなどで更新されるのを待つか、
                // あるいは強制的にテキストを復帰させるロジックが必要になるが、
                // 一旦「非表示解除」としての動作とする。
                // 完全に復帰させるには現在のお題データを保持している変数を参照して再セットする。
                if (theme.hide < 1)
                {
                    UIH.text = nQH;
                    if (gm.savedata.Settings[se.Capital] == 1)
                    {
                        UIR.text = nQR.ToUpper();
                    }
                    else
                    {
                        UIR.text = nQR;
                    }
                    // すでに入力済みの部分の色変えなどを反映させる
                    string UIStr = "";
                    if (ConfigScript.IsBeginnerMode || ConfigScript.IsShowTypeSentence)
                    {
                        UIStr = CurrentTypingSentence;
                    }
                    else
                    {
                        UIStr = correctString + (isSentenceMistyped ? ("<color=#ff8888ff>" + CurrentTypingSentence + "</color>") : "");
                    }
                    SetUITypeText(UIStr);
                }
                UIJ.text = nQJ;
                if (UINext != null)
                {
                    if (currentThemeIndex < shuffledThemes.Count)
                    {
                        UINext.text = "Next: " + shuffledThemes[currentThemeIndex].kanji;
                    }
                    else
                    {
                        UINext.text = "";
                    }
                }
            }
        }
    }

}
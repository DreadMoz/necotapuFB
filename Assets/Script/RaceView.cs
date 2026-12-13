using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// レース（②）の観戦画面（RaceViewScene）。先生の PC とプロジェクター用で、レースのへやの主催者だけが使う（主催者は走らない）。
/// - 上：あいことば・さんか ○ひき・○かいめ・ゴール ○ / ○ひき・のこり時間。中：3D のねこが走る。下：スタート／もういちど／おわる。
/// - コースの長さは OnRaceStart の k（走る子の Kpm の最大）で全員共通。位置は 5 秒ごとの数を RaceLiveTrack で補完する。
/// - 3D で出すねこの数は欄（Show Count・スライダー）で変えられる。参加者のほうが多いときは、今の上位 N 匹を出す。
///   外れたねこは後ろへ下がって消え、入ったねこは後ろから現れる（対戦と同じ）。
/// - 待合室の間は、入ってきたねこを装備で並べる。名前は出さない。
/// - 回が終わったら（OnRaceRoundDone）、上位 5 匹までのねこと打った数を大きめに出す。名前は出さない。
/// - 「おわる」は、走っている間と OnRaceRoundDone が届くまでは押せない。押すとへやを消して闘技場前に戻る。
/// - 主催者が戻ったとき：過ぎた回の OnRaceStart が届いても走らせず、結果を待つ。参加者は OnlineRace の状態から読み直す。
/// - FPS を小さく出す。エディタの「にせの子ども」は OnlineRace の Editor Race Entrants で数を変える（通信しない）。
/// </summary>
public class RaceView : MonoBehaviour
{
    public const string SceneName = "RaceViewScene";

    [Header("画面の文字とボタン")]
    [SerializeField] private TMP_Text headerText;           // 上の行（あいことば・さんか・回・ゴール・のこり時間）
    [SerializeField] private TMP_Text messageText;          // 次にやること・カウントダウン・お知らせ
    [SerializeField] private Button startButton;            // スタート（1 回目）
    [SerializeField] private Button againButton;            // もういちど（2 回目から。空ならスタートボタンを使い続ける）
    [SerializeField] private Button endButton;              // おわる
    [SerializeField] private TMP_Text fpsText;              // FPS（1 秒あたりのこま数）
    [SerializeField] private Slider countSlider;            // 3D のねこの数（空でもよい）
    [SerializeField] private TMP_Text countText;            // 「3Dの ねこ 20ひき」（空でもよい）

    [Header("結果（上位 5 匹まで。Podium Points の数だけ出す）")]
    [SerializeField] private float podiumTopScale = 0.15f;  // 1〜3 位のねこの大きさ（プレハブの大きさに掛ける）
    [SerializeField] private float podiumLowScale = 0.1f;   // 4・5 位のねこの大きさ
    [SerializeField] private GameObject resultPanel;        // 発表の入れ物（空でもよい）
    [SerializeField] private TMP_Text[] podiumTexts = new TMP_Text[3];     // 1・2・3 位の文字（「1位 / 152たぷたぷ」）
    [SerializeField] private Transform[] podiumPoints = new Transform[3];  // 1・2・3 位のねこを立たせる場所（向きも使う）

    [Header("コースとねこ")]
    [SerializeField] private GameObject catPrefab;          // ねこ（typeNeco のプレハブ）
    [SerializeField] private Transform courseStart;         // スタート（いちばん手前の列）。ねこの向きもこれに合わせる
    [SerializeField] private Transform courseGoal;          // ゴール（X だけ使う）
    [SerializeField] private Vector3 laneStep = new Vector3(0.3f, 0.3f, 1.2f);   // 1 列ごとのずれ（奥へ・少し上へ）
    [SerializeField] private float catScale = 0.05f;        // ねこの大きさ（プレハブの大きさに掛ける。プレハブは 60 と大きい）
    [SerializeField] private bool catShadows = false;       // ねこの影を出す（重いときは外す）
    [Range(1, MaxShow)] [SerializeField] private int showCount = 20;    // 3D で出すねこの数

    [Header("扇形のコース（外から中心へ走る。Fan Center が空なら横向きのコース）")]
    [SerializeField] private Transform fanCenter;           // 扇の中心（平城京のひつじの位置）。この Transform の後ろ側に扇が開く
    [SerializeField] private float fanStartRadius = 30f;    // スタートの中心からの距離
    [SerializeField] private float fanGoalRadius = 12f;     // ゴールの中心からの距離（全員が重ならないよう、中心のだいぶ手前）
    [SerializeField] private float fanAngle = 70f;          // 扇の広がり（全体の角度）
    [SerializeField] private int fanRows = 3;               // 距離をずらす列の数
    [SerializeField] private float fanRowStep = 1.5f;       // 1 列ごとの距離のずれ
    [SerializeField] private float fanFacing = 0f;
    [SerializeField] private float fanAlignProgress = 0.15f;    // コースのこの割合まで進むと、列のずれがなくなり、打った数が多いほど右に並ぶ          // ねこの向きの補正（度）

    [Header("コースの進み方（TypingSoft と同じ考え方）")]
    [SerializeField] private float courseExpectedRatio = 0.8f;      // 基準の打鍵数でコースのどこまで進むか
    [SerializeField] private float courseStartSlowSeconds = 10f;    // 出だしをゆっくりにする長さ（ふつうに打ったときの秒数）
    [SerializeField] private float courseStartSlowSpeed = 0.3f;     // 出だしの最初の進み方（ふつうの何倍か）
    [SerializeField] private float courseSlowdownStart = 0.7f;      // ゴール手前で遅くしはじめる位置（コースの割合）
    [SerializeField] private int courseDefaultKpm = 60;             // 基準の Kpm が届かないときの仮の値

    [Header("動き")]
    [SerializeField] private float lateStartLimit = 2f;     // スタートの時刻をこの秒数より過ぎて届いたら、走らせずに結果を待つ（主催者が戻ったとき）
    [SerializeField] private float finishWait = 5f;         // 時間切れのあと、結果を待って走らせておく秒数
    [SerializeField] private float endDelayMax = 1.2f;      // ゴールのあと、こちらを向いてアクションするまでの遅れ（0〜この秒数でばらす）
    [SerializeField] private float endTurnSpeed = 240f;     // こちらを向く速さ（度／秒）
    [SerializeField] private float resultDelay = 8f;        // 時間切れのあと、発表を出すまでの秒数（ゴールした様子を見せる）
    [SerializeField] private float reorderInterval = 0.5f;  // 上位 N 匹を選び直す間隔（秒）
    [SerializeField] private float retreatSpeed = 4f;       // 外れたねこが後ろへ下がる速さ（1 秒あたり）
    [SerializeField] private float retreatTime = 1.2f;      // 後ろへ下がってから消えるまでの秒数
    [SerializeField] private float appearDistance = 4f;     // 入ったねこが現れる位置（どれだけ後ろか）
    [SerializeField] private float appearSpeed = 3f;        // 後ろから追いつく速さ（1 秒あたり）
    [SerializeField] private float alertBefore = 3f;        // スタートの何秒前に構えるか
    [SerializeField] private float kamaeDelayMax = 0.5f;    // 構えるまでの遅れ（0〜この秒数でばらす）
    [SerializeField] private float noticeTime = 3f;         // お知らせを出す秒数
    [SerializeField] private float closedReturnDelay = 3f;  // へやが消えてから闘技場前に戻るまでの秒数

    [Header("アニメ（今の速さ ÷ その子のふだんの速さ。歩くのはこけたあとと、下がるときだけ）")]
    [SerializeField] private float runAboveRatio = 1.15f;   // （使っていない。段階は Run Stage Ratios で決める）
    // 走り方の段階（2026-12-13 隊長の指示：基本は全力。歩く・ゆっくりはまれに）
    // 速さの比が 1 つ目より小さい：走る（Move）、2 つ目まで：全力×1.5、3 つ目まで：全力×2、それより上：全力×3
    [SerializeField] private float[] runStageRatios = { 0.5f, 0.85f, 1.1f };
    [SerializeField] private float[] runStageSpeeds = { 1.5f, 1.5f, 2f, 3f };
    [SerializeField] private float getUpWalkSeconds = 1.5f; // こけたあと歩く秒数   // これより大きいと「全力で走る（Run）」
    [SerializeField] private float animSpeedMin = 0.6f;
    [SerializeField] private float animSpeedMax = 2.0f;
    [SerializeField] private float startDelayMax = 0.8f;    // スタートのあと、走り出すまでの遅れ（0〜この秒数でばらす）
    [SerializeField] private float animRateMin = 0.85f;     // ねこごとのアニメの速さの倍率（最小）
    [SerializeField] private float animRateMax = 1.15f;     // 同じく最大
    [SerializeField] private float animHoldTime = 1.0f;     // アニメを切り替えたあと、次に切り替えるまでの最短の秒数

    [Header("こける（5 秒ごとに届く数で、ペースが急に落ちたとき。GhostRunner と同じ）")]
    [SerializeField] private float stumbleDrop = 0.3f;
    [SerializeField] private float fallDrop = 0.5f;
    [SerializeField] private float hardFallDrop = 0.8f;
    [SerializeField] private float fallInterval = 10f;
    [SerializeField] private float fallDelayMax = 3.5f;     // こけるまでの遅れ（0〜この秒数でばらす。数は 5 秒ごとに全員同時に届くため）
    [SerializeField] private float getUpWalkTime = 1.5f;
    [SerializeField] private float afterFallSpeed = 0.4f;
    [SerializeField] private string[] fallStateNames = { "Damage", "DieA", "DieB" };
    [SerializeField] private float[] fallDurations = { 1f, 2f, 2.5f };

    private const int MaxShow = 40;
    private const int MaxPodium = 5;
    private const int MaxSlots = 48;        // 下がっている途中のねこの分も入れた列の数
    private const int AnimWalk = 0, AnimMove = 1, AnimRun = 2, AnimAlert = 3, AnimFall = 4;
    private static readonly string[] AnimStateNames = { "Walk", "Move", "Run", "Alert" };
    private static readonly string[] AnimSpeedParams = { "walkSpeed", "moveSpeed", "runSpeed" };

    private enum Phase { Waiting, Running, LateWait, Result }

    private class CatView
    {
        public int id;
        public OnlineRace.EntrantInfo info;
        public string appliedEquip;
        public GameObject obj;
        public Animator animator;
        public int slot = -1;
        public bool shown;
        public bool onPodium;
        public bool retreating;
        public float retreatUntil;
        public float retreatOffset;
        public float appearOffset;
        public RaceLiveTrack track;
        public bool finished;
        public float animRate = 1f; // ねこごとのアニメの速さの倍率
        public float runAt = -1f;   // この時刻に走り出す（-1 なし）
        public float endAt = -1f;   // この時刻にこちらを向いてアクションする（-1 なし）
        public int animState = -1;
        public int runStage = -1;   // 今の走り方の段階
        public float animChangedAt = -999f;
        public float alertAt = -1f;
        public float fallUntil = -1f;
        public float walkUntil = -1f;
        public float lastFallAt = -999f;
        public float fallAt = -1f;      // この時刻にこける（-1 なし）
        public int fallKind;
    }

    private OnlineRace race;
    private readonly Dictionary<int, CatView> cats = new Dictionary<int, CatView>();
    private readonly List<int> runners = new List<int>();       // この回を走る参加者（スタートのとき切れていなかった子）
    private readonly bool[] slotUsed = new bool[MaxSlots];
    private Phase phase = Phase.Waiting;
    private int viewRound = 0;              // この画面で扱っている回
    private TypingCourse course;
    private bool alerted = false;           // カウントダウンで構えた
    private bool runStarted = false;        // 走り始めた
    private bool runFinished = false;       // 時間切れのあと、ねこが走り終えた
    private bool noResult = false;          // 結果がひとつも届かなかった
    private float nextReorderAt;
    private bool startRequested = false;
    private bool closing = false;
    private string closingText;
    private string notice;
    private float noticeUntil = -1f;
    private int lastShowCount;
    private float nextTextAt;
    private int fpsFrames;
    private float fpsSince;
    private CodeBanner codeBanner;          // あいことばの大きな表示（実行時に作る）

    void Start()
    {
        fpsSince = Time.unscaledTime;
        SetActive(resultPanel, false);
        ClearPodiumTexts();
        lastShowCount = showCount = Mathf.Clamp(showCount, 1, MaxShow);
        if (countSlider != null)
        {
            countSlider.minValue = 1;
            countSlider.maxValue = MaxShow;
            countSlider.wholeNumbers = true;
            countSlider.SetValueWithoutNotify(showCount);
            countSlider.onValueChanged.AddListener(v => SetShowCount(Mathf.RoundToInt(v)));
        }
        if (startButton != null) startButton.onClick.AddListener(PressStart);
        if (againButton != null) againButton.onClick.AddListener(PressStart);
        if (endButton != null) endButton.onClick.AddListener(PressEnd);

        codeBanner = CodeBanner.Create(headerText != null ? headerText : messageText);
        race = OnlineRace.Instance;
        if (race == null)
        {
            Debug.LogError("RaceView: OnlineRace が見つかりません。WorldScene から再生し、レースのへやを作ってください。");
            SetText(messageText, RaceMessages.Get("load"));
            UpdateButtons();
            return;
        }
        if (!race.IsRaceRoom || !race.IsHost) Debug.LogWarning("RaceView: レースのへやの主催者ではありません。");

        race.EntrantChanged += OnEntrantChanged;
        race.EntrantGone += OnEntrantGoneOrBack;
        race.EntrantBack += OnEntrantGoneOrBack;
        race.EntrantProgress += OnEntrantProgress;
        race.EntrantFinal += OnEntrantFinal;
        race.EntrantRank += OnEntrantRank;
        race.RaceStarted += OnRaceStarted;
        race.Error += OnError;
        race.Closed += OnClosed;

        if (!race.InRoom && race.ClosedReason != null)
        {
            OnClosed(race.ClosedReason);
            return;
        }
        // シーン移動のあいだに届いた参加者を読み直す
        foreach (var info in race.Entrants) GetCat(info);

        if (race.Started && race.Round > 0)
        {
            BeginRound();       // 主催者が戻ったとき・シーン移動中にスタートしていたとき
        }
        else if (race.Round > 0 && race.RoundDoneRound >= race.Round)
        {
            viewRound = race.Round;
            ShowResult();       // その回は終わっている（エディタでシーンを読み直したとき）
        }
        else
        {
            RefreshDisplay(false);
        }
        UpdateTexts();
        UpdateButtons();
    }

    void OnDestroy()
    {
        if (race == null) return;
        race.EntrantChanged -= OnEntrantChanged;
        race.EntrantGone -= OnEntrantGoneOrBack;
        race.EntrantBack -= OnEntrantGoneOrBack;
        race.EntrantProgress -= OnEntrantProgress;
        race.EntrantFinal -= OnEntrantFinal;
        race.EntrantRank -= OnEntrantRank;
        race.RaceStarted -= OnRaceStarted;
        race.Error -= OnError;
        race.Closed -= OnClosed;
    }

    void Update()
    {
        UpdateFps();
        if (race == null) return;

        if (Input.GetKeyDown(KeyCode.Space)) PressStart();
        if (noticeUntil > 0f && Time.time >= noticeUntil)
        {
            noticeUntil = -1f;
            notice = null;
        }
        if (showCount != lastShowCount) SetShowCount(showCount);     // Inspector で変えたとき

        if (phase == Phase.Running) UpdateRunning();
        if ((phase == Phase.Running || phase == Phase.LateWait) && viewRound > 0 && race.RoundDoneRound >= viewRound
            && (phase == Phase.LateWait || (runFinished && Elapsed >= OnlineRace.RaceTime + resultDelay)))
        {
            ShowResult();
        }
        UpdateMoves();

        if (Time.unscaledTime >= nextTextAt)
        {
            nextTextAt = Time.unscaledTime + 0.2f;
            UpdateTexts();
            UpdateButtons();
        }
    }

    void LateUpdate()
    {
        PlaceCats();
    }

    // ============================================================
    // ボタン
    // ============================================================

    // 走っている間と、その回の順位を書き終えるまで（OnRaceRoundDone まで）
    private bool Busy => race == null || startRequested || race.Round > race.RoundDoneRound || phase == Phase.Running;

    private bool CanStart => !Busy && !closing && race.ActiveEntrantCount >= 1 && race.Round < OnlineRace.RaceMaxRounds;

    private void PressStart()
    {
        if (race == null || closing || Busy || race.Round >= OnlineRace.RaceMaxRounds) return;
        if (race.ActiveEntrantCount < 1)
        {
            ShowNotice(RaceMessages.RaceNotEnough);
            return;
        }
        startRequested = true;
        race.StartRace();
        UpdateTexts();
        UpdateButtons();
    }

    private void PressEnd()
    {
        if (closing || Busy) return;
        closing = true;
        ReturnToArena();
    }

    // へやを消して（主催者が出るとへやは消える）、闘技場前に戻る。主催者は走っていないので保存しない
    private void ReturnToArena()
    {
        Debug.Log("RaceView: へやを出て、闘技場前に戻ります。");
        if (race != null) race.Leave();
        GameManager.isOnlineRace = false;
        GameManager.TypingDataPath = null;
        GameManager.SceneNo = (int)scene.Arena;
        SceneManager.LoadScene("WorldScene");
    }

    private void UpdateButtons()
    {
        bool hasRun = race != null && race.Round > 0;
        bool useAgain = hasRun && againButton != null;
        if (startButton != null)
        {
            startButton.gameObject.SetActive(!useAgain);
            startButton.interactable = race != null && CanStart;
        }
        if (againButton != null)
        {
            againButton.gameObject.SetActive(useAgain);
            againButton.interactable = race != null && CanStart;
        }
        if (endButton != null) endButton.interactable = race != null && !Busy && !closing;
    }

    private void SetShowCount(int n)
    {
        showCount = lastShowCount = Mathf.Clamp(n, 1, MaxShow);
        if (countSlider != null) countSlider.SetValueWithoutNotify(showCount);
        SetText(countText, RaceMessages.ViewShowCount(showCount));
        if (phase != Phase.Result) RefreshDisplay(phase == Phase.Running && runStarted);
    }

    // ============================================================
    // OnlineRace からの知らせ
    // ============================================================

    private void OnRaceStarted()
    {
        startRequested = false;
        // 同じ回のスタートがもう一度届いた（主催者が戻ったとき）ときは、今の表示のまま
        if (viewRound > 0 && race.Round == viewRound && phase != Phase.Waiting) return;
        BeginRound();
    }

    private void OnError(string code)
    {
        if (closing) return;
        startRequested = false;
        ShowNotice(code == "notenough" ? RaceMessages.RaceNotEnough : RaceMessages.Get(code));
    }

    private void OnClosed(string reason)
    {
        if (closing) return;
        closing = true;
        Debug.Log($"RaceView: へやが消えました（{reason}）。");
        closingText = RaceMessages.Get("closed");
        UpdateTexts();
        UpdateButtons();
        Invoke(nameof(ReturnToArena), closedReturnDelay);
    }

    private void OnEntrantChanged(OnlineRace.EntrantInfo info)
    {
        CatView c = GetCat(info);
        if (c.obj != null && c.appliedEquip != info.equip) ApplyLook(c);
        if (phase == Phase.Waiting || phase == Phase.LateWait) RefreshDisplay(false);
    }

    private void OnEntrantGoneOrBack(OnlineRace.EntrantInfo info)
    {
        GetCat(info);
        if (phase == Phase.Running) RefreshDisplay(runStarted);
        else if (phase != Phase.Result) RefreshDisplay(false);
    }

    private void OnEntrantProgress(OnlineRace.EntrantInfo info)
    {
        if (phase != Phase.Running || !cats.TryGetValue(info.id, out CatView c) || c.track == null) return;
        float elapsed = Time.realtimeSinceStartup - race.StartAt;
        bool hadSample = c.track.SampleCount > 0;     // 最初の数（出だしの 5 秒）は比べない
        float before = c.track.SampleRatio;
        c.track.AddSample(elapsed, info.count);
        if (hadSample) TryFall(c, before, c.track.SampleRatio);
    }

    private void OnEntrantFinal(OnlineRace.EntrantInfo info)
    {
        if (cats.TryGetValue(info.id, out CatView c) && c.track != null) c.track.SetFinal(info.finalCount);
    }

    private void OnEntrantRank(OnlineRace.EntrantInfo info)
    {
        if (phase == Phase.Result) ShowResult();       // 発表のあとに届いた順位も入れる
    }

    // ============================================================
    // 回の始まり・走っている間
    // ============================================================

    private void BeginRound()
    {
        viewRound = race.Round;
        startRequested = false;
        HideResult();
        noResult = false;
        alerted = false;
        runStarted = false;
        runFinished = false;
        course = null;
        runners.Clear();
        foreach (var c in cats.Values)
        {
            c.track = null;
            c.finished = false;
            c.runAt = -1f;
            c.endAt = -1f;
            c.alertAt = -1f;
            c.fallUntil = -1f;
            c.walkUntil = -1f;
            c.lastFallAt = -999f;
            c.fallAt = -1f;
            if (c.info != null && !c.info.gone) runners.Add(c.id);
        }
        runners.Sort();

        float late = Time.realtimeSinceStartup - race.StartAt;
        if (late > lateStartLimit || race.RoundDoneRound >= race.Round)
        {
            // 過ぎた回のスタート（主催者が戻ったとき）：走らせずに結果を待つ
            Debug.Log($"RaceView: {viewRound} 回目はスタートから {late:0} 秒たっているので、走らせずに結果を待ちます。");
            phase = Phase.LateWait;
            RefreshDisplay(false);
            return;
        }

        phase = Phase.Running;
        int k = race.StartKpm;
        if (k <= 0) foreach (var id in runners) k = Mathf.Max(k, cats[id].info.kpm);
        if (k <= 0) k = courseDefaultKpm;
        course = MakeCourse(k);
        foreach (var id in runners) cats[id].track = new RaceLiveTrack(cats[id].info.kpm, OnlineRace.RaceTime);
        RefreshDisplay(false);
        nextReorderAt = Time.time + reorderInterval;
        Debug.Log($"RaceView: {viewRound} 回目のスタート（走る子 {runners.Count} 匹、コースの基準Kpm={k}）");
    }

    private TypingCourse MakeCourse(int kpm)
    {
        if (fanCenter == null && (courseStart == null || courseGoal == null)) return null;
        // 扇形のコースでは 0〜1 の進み具合として使う
        float startX = (fanCenter != null) ? 0f : courseStart.position.x;
        float endX = (fanCenter != null) ? 1f : courseGoal.position.x;
        if (endX <= startX + 0.1f)
        {
            Debug.LogWarning("RaceView: ゴールがスタートより左にあるため、コースを作りません。");
            return null;
        }
        float expectedKeys = kpm * OnlineRace.RaceTime / 60f;
        float startZone = courseExpectedRatio * courseStartSlowSeconds / OnlineRace.RaceTime;
        return new TypingCourse(startX, endX, expectedKeys, courseExpectedRatio, startZone, courseStartSlowSpeed, courseSlowdownStart);
    }

    private float Elapsed => Time.realtimeSinceStartup - race.StartAt;

    private void UpdateRunning()
    {
        float elapsed = Elapsed;
        if (elapsed < 0f)
        {
            // カウントダウン：少しずつ遅れて構える
            if (!alerted && -elapsed <= alertBefore)
            {
                alerted = true;
                foreach (var c in cats.Values) if (c.shown && !c.onPodium) c.alertAt = Time.time + Random.Range(0f, kamaeDelayMax);
            }
            foreach (var c in cats.Values)
            {
                if (c.alertAt > 0f && Time.time >= c.alertAt)
                {
                    c.alertAt = -1f;
                    if (c.shown && !c.retreating) PlayAnim(c, AnimAlert, 0.25f);
                }
            }
            return;
        }
        if (!runStarted)
        {
            runStarted = true;
            // 少しずつ遅れて走り出す
            foreach (var c in cats.Values) if (c.shown && !c.retreating) c.runAt = Time.time + Random.Range(0f, startDelayMax);
        }

        float dt = Time.deltaTime;
        foreach (var id in runners) cats[id].track?.Update(elapsed, dt);

        if (Time.time >= nextReorderAt)
        {
            nextReorderAt = Time.time + reorderInterval;
            RefreshDisplay(true);
        }

        bool allDone = true;
        foreach (var c in cats.Values)
        {
            if (!c.shown || c.retreating || c.track == null || c.finished) continue;
            if (elapsed >= OnlineRace.RaceTime && (c.track.Finished || elapsed >= OnlineRace.RaceTime + finishWait))
            {
                FinishCat(c);
                continue;
            }
            allDone = false;
            UpdateFall(c);
            if (c.runAt > 0f)
            {
                if (Time.time < c.runAt) continue;
                c.runAt = -1f;
                StartRun(c);
            }
            UpdateRunAnim(c);
        }
        if (!runFinished && elapsed >= OnlineRace.RaceTime && (allDone || elapsed >= OnlineRace.RaceTime + finishWait))
        {
            runFinished = true;
            foreach (var c in cats.Values) if (c.shown && !c.finished && !c.retreating) FinishCat(c);
        }
    }

    // ============================================================
    // 3D で出すねこを選ぶ（上位 N 匹）
    // ============================================================

    private void RefreshDisplay(bool animate)
    {
        if (phase == Phase.Result) return;
        List<int> wanted = ChooseShown();
        var wantedSet = new HashSet<int>(wanted);
        foreach (var c in cats.Values.ToList())
        {
            if (!c.shown || c.retreating || wantedSet.Contains(c.id)) continue;
            if (animate) Retreat(c);
            else HideCat(c);
        }
        foreach (int id in wanted)
        {
            CatView c = cats[id];
            if (c.retreating) CancelRetreat(c);
            else if (!c.shown) ShowCat(c, animate);
        }
    }

    private List<int> ChooseShown()
    {
        if (phase == Phase.Running)
        {
            // 走る子のうち、切れていない子（切れても結果が届いた子は残す）を、打った数の多い順に
            return runners.Select(id => cats[id])
                .Where(c => c.info != null && (!c.info.gone || c.info.hasFinal))
                .OrderByDescending(Score)
                .ThenByDescending(c => (c.shown && !c.retreating) ? 1 : 0)     // 同じ数なら今出ているねこを残す
                .ThenBy(c => c.id)
                .Take(showCount)
                .Select(c => c.id)
                .ToList();
        }
        // 待合室・結果待ち：入ってきた順に
        return cats.Values
            .Where(c => c.info != null && !c.info.gone)
            .OrderBy(c => c.id)
            .Take(showCount)
            .Select(c => c.id)
            .ToList();
    }

    private static float Score(CatView c)
    {
        if (c.info.hasFinal) return c.info.finalCount;
        return Mathf.Max(c.info.count, (c.track != null) ? c.track.Count : 0f);
    }

    private CatView GetCat(OnlineRace.EntrantInfo info)
    {
        if (!cats.TryGetValue(info.id, out CatView c))
        {
            c = new CatView { id = info.id, animRate = Random.Range(animRateMin, animRateMax) };
            cats[info.id] = c;
        }
        c.info = info;
        return c;
    }

    private void ShowCat(CatView c, bool fromBehind)
    {
        if (c.obj == null && !CreateCatObject(c)) return;
        c.slot = TakeSlot();
        c.obj.transform.localScale = catPrefab.transform.localScale * catScale;     // 発表で大きくしたねこを戻す
        c.shown = true;
        c.onPodium = false;
        c.retreating = false;
        c.retreatOffset = 0f;
        c.appearOffset = fromBehind ? -appearDistance : 0f;
        c.animState = -1;
        c.obj.SetActive(true);
        if (phase == Phase.Running && runStarted)
        {
            if (c.finished) SetEnd(c);
            else StartRun(c);
            if (fromBehind && !c.finished) PlayAnim(c, AnimRun, 0.25f);     // 後ろから全力で追いつく
        }
        else if (phase == Phase.Running && alerted)
        {
            PlayAnim(c, AnimAlert, 0f);
        }
    }

    private void HideCat(CatView c)
    {
        if (c.obj != null) c.obj.SetActive(false);
        if (c.slot >= 0 && c.slot < MaxSlots) slotUsed[c.slot] = false;
        c.slot = -1;
        c.shown = false;
        c.onPodium = false;
        c.retreating = false;
        c.retreatOffset = 0f;
        c.appearOffset = 0f;
    }

    // 上位から外れた：歩きながら後ろへ下がって消える
    private void Retreat(CatView c)
    {
        c.retreating = true;
        c.retreatUntil = Time.time + retreatTime;
        PlayAnim(c, AnimRun, 0.25f);
        if (c.animator != null) c.animator.SetFloat(AnimSpeedParams[AnimRun], 2f * c.animRate);
    }

    // 下がっている途中で上位に戻った：下がった分を、後ろから追いつく分に置き換える
    private void CancelRetreat(CatView c)
    {
        c.retreating = false;
        c.appearOffset = c.retreatOffset;
        c.retreatOffset = 0f;
        if (c.finished) SetEnd(c);
        else PlayAnim(c, AnimRun, 0.25f);
    }

    private void UpdateMoves()
    {
        float dt = Time.deltaTime;
        foreach (var c in cats.Values.ToList())
        {
            if (!c.shown) continue;
            if (c.endAt > 0f && Time.time >= c.endAt)
            {
                c.endAt = -1f;
                SetEnd(c);
            }
            if (c.retreating)
            {
                c.retreatOffset -= retreatSpeed * dt;
                if (Time.time >= c.retreatUntil) HideCat(c);
            }
            else if (c.appearOffset < 0f)
            {
                c.appearOffset = Mathf.Min(0f, c.appearOffset + appearSpeed * dt);
            }
        }
    }

    private int TakeSlot()
    {
        for (int i = 0; i < MaxSlots; i++)
        {
            if (!slotUsed[i])
            {
                slotUsed[i] = true;
                return i;
            }
        }
        return 0;
    }

    // スタートから列ごとにずらした位置に、打った数で進めて置く
    private void PlaceCats()
    {
        if (courseStart == null && fanCenter == null) return;
        bool moving = phase == Phase.Running && course != null && race != null && Elapsed >= 0f;
        foreach (var c in cats.Values)
        {
            if (!c.shown || c.onPodium || c.obj == null) continue;
            if (fanCenter != null)
            {
                PlaceOnFan(c, (moving && c.track != null) ? Mathf.Clamp01(course.XAt(c.track.Count)) : 0f);
                continue;
            }
            Vector3 pos = courseStart.position + laneStep * c.slot;
            float x = (moving && c.track != null) ? course.XAt(c.track.Count) : courseStart.position.x;
            pos.x = x + laneStep.x * c.slot + c.retreatOffset + c.appearOffset;
            c.obj.transform.position = pos;
            c.obj.transform.rotation = courseStart.rotation;
        }
    }

    // 扇の上に置く。列（slot）ごとに角度を散らし、中心を向いて走る
    private void PlaceOnFan(CatView c, float progress)
    {
        float spread = Mathf.Repeat(c.slot * 0.618034f, 1f) - 0.5f;     // 匹数に関係なく、均等に散らす
        int row = c.slot % Mathf.Max(1, fanRows);
        Vector3 dir = Quaternion.AngleAxis(spread * fanAngle, Vector3.up) * -fanCenter.forward;
        // スタートは列ごとにばらけ、少し進むと列のずれがなくなる。
        // そのあとは中心から横方向の距離で並べるので、打った数が多いねこほど必ず右（中心寄り）にいる
        float align = Mathf.Clamp01(progress / Mathf.Max(0.01f, fanAlignProgress));
        float distance = Mathf.Lerp(fanStartRadius, fanGoalRadius, progress) + row * fanRowStep * (1f - align);
        float cos = Mathf.Cos(spread * fanAngle * Mathf.Deg2Rad);
        float radius = distance / Mathf.Lerp(1f, cos, align)
            - c.retreatOffset - c.appearOffset;     // 下がる・追いつくは外へ
        Transform t = c.obj.transform;
        t.position = fanCenter.position + dir * radius;
        Camera cam = Camera.main;
        if (c.finished && c.endAt < 0f && cam != null)
        {
            // ゴールしたら、こちらを向く
            Vector3 toCamera = cam.transform.position - t.position;
            toCamera.y = 0f;
            if (toCamera.sqrMagnitude > 0.01f)
            {
                t.rotation = Quaternion.RotateTowards(t.rotation, Quaternion.LookRotation(toCamera, Vector3.up), endTurnSpeed * Time.deltaTime);
            }
            return;
        }
        t.rotation = Quaternion.LookRotation(-dir, Vector3.up) * Quaternion.Euler(0f, fanFacing, 0f);
    }

    // ============================================================
    // 結果（上位 3 匹）
    // ============================================================

    private void ShowResult()
    {
        phase = Phase.Result;
        foreach (var c in cats.Values.ToList()) HideCat(c);
        ClearPodiumTexts();

        var top = race.Entrants
            .Where(e => e.rank > 0)
            .OrderBy(e => e.rank)
            .ThenByDescending(e => e.finalCount)
            .ThenBy(e => e.id)
            .Take(Mathf.Min(MaxPodium, (podiumPoints != null) ? podiumPoints.Length : MaxPodium))
            .ToList();
        noResult = top.Count == 0;
        SetActive(resultPanel, !noResult);
        for (int i = 0; i < top.Count; i++)
        {
            CatView c = GetCat(top[i]);
            if (c.obj == null && !CreateCatObject(c)) continue;
            c.shown = true;
            c.onPodium = true;
            c.obj.transform.localScale = catPrefab.transform.localScale * ((i < 3) ? podiumTopScale : podiumLowScale);
            c.obj.SetActive(true);
            Transform point = (podiumPoints != null && i < podiumPoints.Length) ? podiumPoints[i] : null;
            if (point != null)
            {
                c.obj.transform.position = point.position;
                c.obj.transform.rotation = point.rotation;
            }
            else if (courseStart != null && courseGoal != null)
            {
                c.obj.transform.position = new Vector3(courseGoal.position.x - i * 1.5f, courseStart.position.y, courseStart.position.z);
                c.obj.transform.rotation = courseStart.rotation;
            }
            c.animState = -1;
            SetEnd(c);
            if (podiumTexts != null && i < podiumTexts.Length) SetText(podiumTexts[i], RaceMessages.Podium(top[i].rank, top[i].finalCount));
        }
        Debug.Log($"RaceView: {viewRound} 回目の結果（上位 {top.Count} 匹：{string.Join("、", top.Select(e => $"{e.rank}位 {e.finalCount}"))}）");
    }

    private void HideResult()
    {
        SetActive(resultPanel, false);
        ClearPodiumTexts();
        foreach (var c in cats.Values.ToList()) if (c.onPodium) HideCat(c);
    }

    private void ClearPodiumTexts()
    {
        if (podiumTexts == null) return;
        foreach (var t in podiumTexts) SetText(t, null);
    }

    // ============================================================
    // ねこの見た目とアニメ
    // ============================================================

    private bool CreateCatObject(CatView c)
    {
        if (catPrefab == null)
        {
            Debug.LogWarning("RaceView: ねこのプレハブ（Cat Prefab）が設定されていません。");
            return false;
        }
        c.obj = Instantiate(catPrefab);
        c.obj.name = $"RaceViewCat{c.id}";
        c.obj.transform.localScale = catPrefab.transform.localScale * catScale;
        c.obj.SetActive(true);      // ChibiCat の Awake を先に実行させる
        c.animator = c.obj.GetComponentInChildren<Animator>(true);
        ApplyLook(c);
        c.obj.SetActive(false);
        return true;
    }

    // 装備を反映する。名前は出さない
    private void ApplyLook(CatView c)
    {
        string equip = (c.info != null) ? c.info.equip : "";
        c.appliedEquip = equip;
        ExRank look = OnlineRace.EquipToRank(equip, 0);
        var chibiCat = c.obj.GetComponentInChildren<ChibiCat>(true);
        if (chibiCat != null)
        {
            chibiCat.setChara(look.CatBody);
            int bagItem = (look.BackpackType == 25) ? 0x10 : 0;
            chibiCat.changeEquipHands(look.RightHand, look.LeftHand, bagItem);
            chibiCat.changeEquipHead(look.Head);
            chibiCat.changeEquipGlasses(look.Glasses);
        }
        foreach (var text in c.obj.GetComponentsInChildren<TMP_Text>(true)) text.text = "";
        if (catShadows) return;
        foreach (var rend in c.obj.GetComponentsInChildren<Renderer>(true))
        {
            if (!(rend is MeshRenderer || rend is SkinnedMeshRenderer)) continue;
            rend.shadowCastingMode = ShadowCastingMode.Off;
            rend.receiveShadows = false;
        }
    }

    private void StartRun(CatView c)
    {
        c.alertAt = -1f;
        c.runAt = -1f;
        float ratio = (c.track != null) ? c.track.PaceRatio : 1f;
        int stage = Mathf.Max(1, RunStage(ratio, -1));     // 走り出しは全力から
        PlayAnim(c, (stage == 0) ? AnimMove : AnimRun, 0.25f, Random.Range(0f, 0.6f));    // 足の動きがそろわないように、途中から始める
        SetRunStage(c, stage);
    }

    private void UpdateRunAnim(CatView c)
    {
        if (c.animator == null || !c.animator.isActiveAndEnabled) return;
        // こけている間はこけるアニメのまま。起き上がったら、少しだけ歩いてから走り出す
        if (Time.time < c.fallUntil) return;
        if (c.appearOffset < 0f) return;    // 後ろから追いつく間は全力のまま
        if (c.animState == AnimFall)
        {
            PlayAnim(c, AnimWalk, 0.2f);
            c.runStage = -1;
        }
        if (Time.time < c.walkUntil)
        {
            c.animator.SetFloat(AnimSpeedParams[AnimWalk], 1.5f * c.animRate);
            return;
        }
        int wanted = RunStage(c.track.PaceRatio, c.runStage);
        if (c.runStage < 0 || (wanted != c.runStage && Time.time - c.animChangedAt >= animHoldTime))
        {
            // 1 段ずつ上がり下がりする
            int next = (c.runStage < 0) ? wanted : c.runStage + (wanted > c.runStage ? 1 : -1);
            SetRunStage(c, next);
        }
    }

    // 速さの比から走り方の段階を決める（今の段階の境目には少し余裕を持たせる）
    private int RunStage(float ratio, int current)
    {
        const float margin = 0.05f;
        int stage = 0;
        while (stage < runStageRatios.Length)
        {
            float line = runStageRatios[stage] + ((current == stage) ? margin : 0f) - ((current == stage + 1) ? margin : 0f);
            if (ratio < line) break;
            stage++;
        }
        return stage;
    }

    private void SetRunStage(CatView c, int stage)
    {
        stage = Mathf.Clamp(stage, 0, runStageSpeeds.Length - 1);
        int anim = (stage == 0) ? AnimMove : AnimRun;
        if (anim != c.animState) PlayAnim(c, anim, 0.25f);
        else c.animChangedAt = Time.time;
        c.runStage = stage;
        c.animator.SetFloat(AnimSpeedParams[anim], runStageSpeeds[stage] * c.animRate);
    }

    // ペースが急に落ちていたら、少しあとにこけるよう予約する（出しているねこだけ）。
    // 数は 5 秒ごとに全員同時に届くので、こける時刻を 0〜fallDelayMax 秒ばらす
    private void TryFall(CatView c, float before, float after)
    {
        if (!c.shown || c.retreating || c.finished || c.fallAt > 0f) return;
        if (Time.time - c.lastFallAt < fallInterval || fallStateNames.Length == 0) return;
        if (before - after < stumbleDrop) return;
        // こけるときは思いっきり（つまずく Damage は使わない）。
        // 全力×2 以上で走っていたら DieB（die2）、それより遅ければ DieA（die1）。主人公のこけ方と同じ考え方
        c.fallKind = Mathf.Clamp((c.runStage >= 2) ? 2 : 1, 0, fallStateNames.Length - 1);
        c.lastFallAt = Time.time;
        c.fallAt = Time.time + Random.Range(0f, fallDelayMax);
    }

    // 予約した時刻になったらこける
    private void UpdateFall(CatView c)
    {
        if (c.fallAt < 0f || Time.time < c.fallAt) return;
        c.fallAt = -1f;
        if (!c.shown || c.retreating || c.finished || c.track == null || c.animator == null || !c.animator.isActiveAndEnabled) return;
        int kind = c.fallKind;
        float stopTime = (kind < fallDurations.Length) ? fallDurations[kind] : 1f;
        c.fallUntil = Time.time + stopTime;
        c.walkUntil = c.fallUntil + getUpWalkSeconds;
        c.track.Hold(Elapsed, stopTime, getUpWalkTime, afterFallSpeed);
        ResetBools(c.animator);
        c.animator.CrossFadeInFixedTime(fallStateNames[kind], 0.1f, 0);
        c.animState = AnimFall;
        c.animChangedAt = Time.time;
    }

    private void FinishCat(CatView c)
    {
        c.finished = true;
        c.endAt = Time.time + Random.Range(0f, endDelayMax);
    }

    // 終わりのしぐさ（タイピングの結果と同じ end1〜5 からランダム）
    private void SetEnd(CatView c)
    {
        if (c.animator == null || !c.animator.isActiveAndEnabled) return;
        ResetBools(c.animator);
        c.animState = -1;
        c.animator.SetTrigger("end" + Random.Range(1, 6));
    }

    // Animator の遷移を通らず、直接そのアニメへ切り替える（GhostRunner と同じ）
    private void PlayAnim(CatView c, int state, float fade, float startOffset = 0f)
    {
        if (c.animator == null || !c.animator.isActiveAndEnabled) return;
        ResetBools(c.animator);
        c.animator.CrossFadeInFixedTime(AnimStateNames[state], fade, 0, startOffset);
        c.animState = state;
        c.animChangedAt = Time.time;
    }

    private static void ResetBools(Animator animator)
    {
        animator.SetBool("walk", false);
        animator.SetBool("move", false);
        animator.SetBool("run", false);
    }

    // ============================================================
    // 文字
    // ============================================================

    private void ShowNotice(string text)
    {
        notice = text;
        noticeUntil = Time.time + noticeTime;
        UpdateTexts();
    }

    private void UpdateTexts()
    {
        if (race == null) return;
        int goals = 0;
        foreach (var e in race.Entrants) if (e.hasFinal) goals++;
        int runnerCount = (phase == Phase.Waiting) ? 0 : Mathf.Max(runners.Count, goals);
        int rest = -1;
        if (phase == Phase.Running && Elapsed >= 0f) rest = Mathf.Max(0, Mathf.CeilToInt(OnlineRace.RaceTime - Elapsed));
        SetText(headerText, RaceMessages.ViewHeader(race.ActiveEntrantCount, viewRound > 0 ? viewRound : race.Round, goals, runnerCount, rest));
        SetText(countText, RaceMessages.ViewShowCount(showCount));
        UpdateCodeBanner();

        string line;
        if (closing && !string.IsNullOrEmpty(closingText)) line = closingText;
        else if (!string.IsNullOrEmpty(notice)) line = notice;
        else if (startRequested) line = RaceMessages.Starting;
        else if (phase == Phase.Running && Elapsed < 0f) line = RaceMessages.ViewCountdown(Mathf.CeilToInt(-Elapsed));
        else if (phase == Phase.Running) line = runFinished ? RaceMessages.ResultWaiting : "";
        else if (phase == Phase.LateWait || (phase == Phase.Waiting && race.Round > race.RoundDoneRound)) line = RaceMessages.ViewWaitResult;
        else line = (phase == Phase.Result && noResult) ? RaceMessages.NoOpponentResult + "\n" + NextLine() : NextLine();
        SetText(messageText, line);
    }

    // あいことば：待っている間（スタート前）は真ん中に特大、走っている間・発表中は右上に小さめ
    private void UpdateCodeBanner()
    {
        if (codeBanner == null) return;
        bool waiting = phase == Phase.Waiting && !startRequested && race.Round <= race.RoundDoneRound;
        if (closing) codeBanner.Set(CodeBanner.Mode.Hidden, race.Code, null);
        else if (waiting) codeBanner.Set(CodeBanner.Mode.Center, race.Code, RaceMessages.CodeLabel);
        else codeBanner.Set(CodeBanner.Mode.Corner, race.Code, null);
    }

    // 待合室・結果のあとに出す、次にやること
    private string NextLine()
    {
        if (race.Round >= OnlineRace.RaceMaxRounds) return RaceMessages.RaceHostMax;
        if (race.ActiveEntrantCount < 1) return RaceMessages.RaceWaitEntrant;
        return (race.Round > 0) ? RaceMessages.ViewPressAgain : RaceMessages.ViewPressStart;
    }

    private void UpdateFps()
    {
        fpsFrames++;
        float t = Time.unscaledTime;
        if (t - fpsSince < 0.5f) return;
        SetText(fpsText, $"FPS {fpsFrames / (t - fpsSince):0}");
        fpsFrames = 0;
        fpsSince = t;
    }

    private static void SetText(TMP_Text text, string value)
    {
        if (text == null) return;
        text.gameObject.SetActive(!string.IsNullOrEmpty(value));
        text.text = value ?? "";
    }

    private static void SetActive(GameObject obj, bool active)
    {
        if (obj != null) obj.SetActive(active);
    }

#if UNITY_EDITOR
    [ContextMenu("シーンを読み直す（主催者が戻ったときの確認）")]
    private void EditorReloadScene()
    {
        SceneManager.LoadScene(SceneName);
    }
#endif
}

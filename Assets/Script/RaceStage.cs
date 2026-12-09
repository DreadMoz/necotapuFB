using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// タイピング画面（typingStage）のネット対戦（B）用の表示係。
/// - 待合室：「まってね」の表示、相手のねこを奥に立たせる、切れた相手を消す、へやが消えたら闘技場前に戻る。
/// - スタート：主催者だけがスタートボタン（またはスペースキー）で始める。2 匹以上で押せる。
/// - 走る：届いたシード・基準の Kpm・開始時刻を TypingSoft に渡し、相手のねこを RaceLiveTrack で補完して走らせる。
/// - 送信：走り始めてから 5, 10, … 55 秒で進み具合、時間切れで結果を送る。
/// - 順位：時間切れのあと、全員分の結果がそろうか 5 秒たったら結果画面に「○位 / ○匹」を出す。あとから届いたら出し直す。
///   結果が届いた子は、切れていても順位に入れる。結果のない子は外す。
/// - スタート後にへやが消えた（主催者が先に戻った）ときは最後まで走り、届いている結果で順位を出す。
/// - 相手のペースが急に落ちたら、その相手をこけさせる（GhostRunner が決め、RaceLiveTrack で位置を止める）。
/// - 3 匹のときは、自分のねこ（と相手）を下げる（いちばん奥のねこの頭が画面の上で切れないように）。
///   スタート前は「切れていない相手が 2 匹いるか」で下げる・戻すを決め、スタート後はそのまま。
/// - レース（②）の子ども：相手のねこは出さない。待合室は「まってね」（主催者が切れている間は「せんせいを まってね」、
///   2 回目からは「つぎの レースを まってね」）。結果の欄は 10 位までの順位と、2 回目からの前回との差だけ
///   （打てた数は結果画面のたぷたぷに出る）。順位は時間切れから 15 秒待ち、来なければ順位なしで出す（あとから届いたら足す）。
///   結果画面のまま次の回のスタートが届いたら、ごほうびを足して保存してから待合室へ戻る（TypingSoft.GoToNextOnlineRound）。
/// - レースの主催者：②-4 の観戦画面ができるまでの仮の画面。走らずに、参加者の数・回・ゴールの数を出し、スタートだけ押せる。
/// ふだんのタイピング（GameManager.isOnlineRace が false）では何もしない。
/// </summary>
public class RaceStage : MonoBehaviour
{
    [SerializeField] private TypingSoft typingSoft;
    [SerializeField] private GhostRunner[] opponentRunners;     // 相手のねこの表示係（3 匹対戦の相手 2 匹分）
    [SerializeField] private TMP_Text waitText;                 // 「まってね」の表示
    [SerializeField] private Button startButton;                // 主催者のスタートボタン
    [SerializeField] private float closedReturnDelay = 3f;      // へやが消えてから闘技場前に戻るまでの秒数
    [SerializeField] private float noticeTime = 3f;             // 「へやを つくった ひとが スタートするよ」などを出す秒数
    [SerializeField] private float progressInterval = 5f;       // 進み具合を送る間隔（秒）
    [SerializeField] private float opponentFinishWait = 5f;     // 時間切れのあと、相手の結果を待って走らせておく秒数
    [SerializeField] private TMP_Text rankText;                 // 結果画面の順位（「2位 / 3匹」）
    [SerializeField] private float rankWait = 5f;               // 自分の終了から、相手の結果を待つ最長の秒数
    [SerializeField] private float threeCatsLowerY = 2f;        // 3 匹のときに自分のねこを下げる量（相手は自分のねこからの位置なので一緒に下がる）
    [SerializeField] private float raceLowerY = 2f;             // レース：子どもの自分のねこを下げる量（奥を走るダミーのねこが画面の上で切れないように）
    [SerializeField] private float raceRankWait = 15f;          // レース：時間切れから順位を待つ最長の秒数
    [SerializeField] private int raceRankShowMax = 10;          // レース：順位を出すのは この位まで

    private readonly Dictionary<int, GhostRunner> runnerBySeat = new Dictionary<int, GhostRunner>();
    private readonly Dictionary<int, RaceLiveTrack> tracks = new Dictionary<int, RaceLiveTrack>();
    private OnlineRace race;
    private bool closing = false;
    private bool startRequested = false;    // 主催者がスタートを押して、返事を待っている
    private bool pendingBegin = false;      // スタートの知らせが届いた（次の Update で始める）
    private bool raceBegun = false;         // スタートした（待合室は終わり）
    private bool running = false;           // 相手のねこを走らせている
    private float nextProgressAt;           // 次に進み具合を送る時刻（走り始めてからの秒数）
    private string notice;                  // 一時的に出す文言
    private float noticeUntil = -1f;
    private bool myFinished = false;        // 自分が時間切れになった（順位を待っている・出した）
    private float myFinishedAt;             // 自分が時間切れになった時刻（Time.realtimeSinceStartup）
    private bool rankShown = false;         // 順位を出した（あとから届いた結果では出し直す）
    private bool roomClosed = false;        // スタート後にへやが消えた（もう結果は届かない）
    private float loweredBy = 0f;           // 3 匹のために自分のねこを下げている量
    private int racePrevCount = -1;         // レース：前の回に打てた数（-1 ならまだ）
    private CodeBanner codeBanner;          // 主催者の待合室に出す、あいことばの大きな表示（実行時に作る）
    private bool hostRunning = false;       // レースの主催者：回が始まってから順位を書き終えるまで

    private bool IsRace => race != null && race.IsRaceRoom;
    private bool IsRaceHost => IsRace && race.IsHost;

    void Start()
    {
        if (startButton != null) startButton.gameObject.SetActive(false);
        SetRankText(null);
        if (!GameManager.isOnlineRace)
        {
            SetWaitText(null);
            return;
        }
        race = OnlineRace.Instance;
        if (race != null && race.IsHost && !race.IsRaceRoom) codeBanner = CodeBanner.Create(waitText);
        if (race == null)
        {
            Debug.LogError("RaceStage: OnlineRace が見つかりません。");
            SetWaitText(null);
            return;
        }

        race.SeatChanged += OnSeatChanged;
        race.SeatGone += OnSeatGone;
        race.SeatBack += OnSeatBack;
        race.Closed += OnClosed;
        race.Error += OnError;
        race.RaceStarted += OnRaceStarted;
        race.Progress += OnProgress;
        race.Final += OnFinal;
        race.RaceAdmitted += UpdateWaitText;
        race.HostAwayChanged += OnHostAwayChanged;
        race.RankArrived += OnRankArrived;
        race.RoundDone += OnRoundDone;
        race.EntrantChanged += OnEntrantChanged;
        race.EntrantGone += OnEntrantChanged;
        race.EntrantBack += OnEntrantChanged;
        race.EntrantFinal += OnEntrantChanged;
        if (typingSoft != null)
        {
            typingSoft.OnlineWaitingSpace += OnWaitingSpace;
            typingSoft.OnlineCountdownStarted += OnCountdownStarted;
            typingSoft.OnlineRunStarted += OnRunStarted;
            typingSoft.OnlineRunFinished += OnRunFinished;
        }
        if (startButton != null) startButton.onClick.AddListener(PressStart);

        // シーン移動中に届いていた相手を出す
        foreach (var info in race.Seats)
        {
            OnSeatChanged(info);
            if (info.gone) OnSeatGone(info);
        }
        if (!race.InRoom && race.ClosedReason != null)
        {
            OnClosed(race.ClosedReason);
            return;
        }
        // シーン移動中に「いっぱい」「ほかの画面で入った」が届いていたら、闘技場前に戻る
        if (IsRace && !string.IsNullOrEmpty(race.RaceExitError))
        {
            OnError(race.RaceExitError);
            return;
        }
        if (IsRaceHost)
        {
            // 主催者が戻ってきたとき：回の途中なら、順位を書き終えるまでは走っている扱い
            hostRunning = race.Started && race.RoundDoneRound < race.Round;
        }
        else if (race.ShouldBeginRound)
        {
            // シーン移動中にスタートしていた（TypingSoft の Start が終わってから始めるため、Update で処理する）
            // レースで前の回を走ったあとに待合室へ戻ったときは、新しい回が届くまで待つ
            pendingBegin = true;
        }
        UpdateWaitText();
    }

    void OnDestroy()
    {
        if (race != null)
        {
            race.SeatChanged -= OnSeatChanged;
            race.SeatGone -= OnSeatGone;
            race.SeatBack -= OnSeatBack;
            race.Closed -= OnClosed;
            race.Error -= OnError;
            race.RaceStarted -= OnRaceStarted;
            race.Progress -= OnProgress;
            race.Final -= OnFinal;
            race.RaceAdmitted -= UpdateWaitText;
            race.HostAwayChanged -= OnHostAwayChanged;
            race.RankArrived -= OnRankArrived;
            race.RoundDone -= OnRoundDone;
            race.EntrantChanged -= OnEntrantChanged;
            race.EntrantGone -= OnEntrantChanged;
            race.EntrantBack -= OnEntrantChanged;
            race.EntrantFinal -= OnEntrantChanged;
        }
        if (typingSoft != null)
        {
            typingSoft.OnlineWaitingSpace -= OnWaitingSpace;
            typingSoft.OnlineCountdownStarted -= OnCountdownStarted;
            typingSoft.OnlineRunStarted -= OnRunStarted;
            typingSoft.OnlineRunFinished -= OnRunFinished;
        }
    }

    void Update()
    {
        if (race == null) return;

        if (pendingBegin)
        {
            pendingBegin = false;
            BeginRace();
        }

        if (noticeUntil > 0f && Time.time >= noticeUntil)
        {
            noticeUntil = -1f;
            notice = null;
            UpdateWaitText();
        }

        if (running) UpdateRunning();

        if (myFinished && !rankShown)
        {
            if (IsRace)
            {
                if (roomClosed || race.RankRound == race.RanRound || Time.realtimeSinceStartup - myFinishedAt >= raceRankWait)
                {
                    ShowRaceResult();
                }
            }
            else if (roomClosed || AllResultsIn() || Time.realtimeSinceStartup - myFinishedAt >= rankWait)
            {
                ShowRank();
            }
        }
    }

    // ============================================================
    // 待合室・スタート
    // ============================================================

    // スタートボタン（主催者だけ表示）
    private void PressStart()
    {
        if (race == null || !race.IsHost || startRequested || raceBegun || closing) return;
        if (IsRaceHost)
        {
            if (hostRunning) return;
            if (race.ActiveEntrantCount < 1)
            {
                ShowNotice(RaceMessages.RaceNotEnough);
                return;
            }
            startRequested = true;
            UpdateWaitText();
            race.StartRace();
            return;
        }
        if (ActiveOpponentCount() < 1)
        {
            ShowNotice(RaceMessages.Get("notenough"));
            return;
        }
        startRequested = true;
        UpdateWaitText();
        race.StartRace();
    }

    // 待合室でスペースキー：主催者ならスタート、参加者には「へやを つくった ひとが スタートするよ」
    private void OnWaitingSpace()
    {
        if (race == null || raceBegun || closing) return;
        if (race.IsHost)
        {
            PressStart();
        }
        else
        {
            ShowNotice(RaceMessages.Get("nothost"));
        }
    }

    private void OnError(string code)
    {
        if (closing) return;
        if (IsRace && (code == "full" || code == "other"))
        {
            // レース：へやが いっぱい・ほかの画面で同じ子が入った → 闘技場前に戻る
            closing = true;
            if (startButton != null) startButton.gameObject.SetActive(false);
            SetWaitText(RaceMessages.Get(code));
            StartCoroutine(ReturnAfterDelay());
            return;
        }
        // スタートを押したあとのエラー（あいてが いない・つながらない など）。もう一度押せるようにする
        if (raceBegun) return;
        startRequested = false;
        ShowNotice((IsRaceHost && code == "notenough") ? RaceMessages.RaceNotEnough : RaceMessages.Get(code));
    }

    private void OnRaceStarted()
    {
        if (IsRaceHost)
        {
            // 主催者は走らない（②-4 の観戦画面まで、数だけ出す）
            hostRunning = true;
            startRequested = false;
            UpdateWaitText();
            return;
        }
        if (IsRace && raceBegun)
        {
            // 結果画面のまま次の回が始まった：ごほうびを足して保存し、待合室を読み直す（新しい画面で始める）
            if (myFinished && typingSoft != null) typingSoft.GoToNextOnlineRound();
            return;
        }
        pendingBegin = true;
    }

    // ---- レース ----

    private void OnHostAwayChanged(bool away)
    {
        UpdateWaitText();
    }

    private void OnRankArrived()
    {
        if (myFinished && rankShown) ShowRaceResult();     // 順位なしで出したあとに届いたら足す
    }

    private void OnRoundDone(int round)
    {
        if (!IsRaceHost || round < race.Round) return;
        hostRunning = false;
        UpdateWaitText();
    }

    private void OnEntrantChanged(OnlineRace.EntrantInfo info)
    {
        if (IsRaceHost) UpdateWaitText();
    }

    // レースの結果：10 位までは順位、2 回目から前回との差（2 行まで）
    private void ShowRaceResult()
    {
        rankShown = true;
        int count = (typingSoft != null) ? typingSoft.CorrectCount : 0;
        var lines = new List<string>();
        bool hasRank = race.RanRound > 0 && race.RankRound == race.RanRound;
        if (hasRank && race.MyRank >= 1 && race.MyRank <= raceRankShowMax)
        {
            lines.Add(RaceMessages.Rank(race.MyRank, race.RankTotal));
        }
        if (racePrevCount >= 0) lines.Add(RaceMessages.CountDiff(count - racePrevCount));
        SetRankText(string.Join("\n", lines));
        if (typingSoft != null) typingSoft.HoldOnlineResult(false);
        Debug.Log($"RaceStage: レースの結果 {count}文字（順位 {(hasRank ? race.MyRank + "/" + race.RankTotal : "なし")}、前回 {racePrevCount}）");
    }

    private void BeginRace()
    {
        if (raceBegun || closing) return;
        raceBegun = true;
        startRequested = false;
        notice = null;
        noticeUntil = -1f;
        UpdateWaitText();

        race.MarkRoundBegun();      // レース：この回を走った（この回の順位だけを受ける）

        // 相手ごとに補完係を作る
        tracks.Clear();
        foreach (var info in race.Seats)
        {
            if (runnerBySeat.ContainsKey(info.seat))
            {
                tracks[info.seat] = new RaceLiveTrack(info.kpm, OnlineRace.RaceTime);
            }
        }
        Debug.Log($"RaceStage: スタート（シード={race.StartSeed}、コースの基準Kpm={race.StartKpm}、相手={tracks.Count}匹）");
        if (typingSoft != null) typingSoft.BeginOnlineRace(race.StartSeed, race.StartKpm, race.StartAt);
    }

    private void OnCountdownStarted()
    {
        foreach (var r in runnerBySeat.Values) r.OnCountdownStart();     // 相手も少し遅れて構える
    }

    private void OnRunStarted()
    {
        TypingCourse course = (typingSoft != null) ? typingSoft.Course : null;
        foreach (var r in runnerBySeat.Values)
        {
            r.SetCourse(course);
            r.StartRace();
        }
        running = true;
        // 遅れて走り始めたときは、もう過ぎた回は送らない
        nextProgressAt = (Mathf.Floor(Mathf.Max(0f, Elapsed()) / progressInterval) + 1f) * progressInterval;
    }

    private void OnRunFinished()
    {
        if (race == null || typingSoft == null) return;
        Debug.Log($"RaceStage: 結果を送ります（{typingSoft.CorrectCount}文字、ミス{typingSoft.MistakeCount}）");
        race.SendFinal(typingSoft.CorrectCount, typingSoft.MistakeCount);
        if (IsRace)
        {
            racePrevCount = race.RecordRaceCount(typingSoft.CorrectCount);
            typingSoft.HoldOnlineResult(true);     // 結果を出すまで、スペースで待合室へ戻らない
        }
        myFinished = true;
        myFinishedAt = Time.realtimeSinceStartup;
        SetRankText(RaceMessages.ResultWaiting);
    }

    // ============================================================
    // 順位
    // ============================================================

    // 切れていない相手の結果が、全員分届いた
    private bool AllResultsIn()
    {
        foreach (var info in race.Seats)
        {
            if (!info.gone && !info.hasFinal) return false;
        }
        return true;
    }

    // 結果の届いた子（自分を含む）で順位を決めて出す。
    // 正しく打った数が多い順 → 同じならミスが少ない順 → それも同じなら同じ順位。
    private void ShowRank()
    {
        rankShown = true;
        int myCount = typingSoft != null ? typingSoft.CorrectCount : 0;
        int myMiss = typingSoft != null ? typingSoft.MistakeCount : 0;
        int total = 1;
        int better = 0;
        foreach (var info in race.Seats)
        {
            if (!info.hasFinal) continue;
            total++;
            if (info.finalCount > myCount || (info.finalCount == myCount && info.finalMiss < myMiss)) better++;
        }
        if (total <= 1)
        {
            SetRankText(RaceMessages.NoOpponentResult);
            Debug.Log("RaceStage: 相手の結果が届かなかったため、順位は出しません。");
            return;
        }
        int rank = better + 1;
        SetRankText(RaceMessages.Rank(rank, total));
        Debug.Log($"RaceStage: 順位 {rank}/{total}（{myCount}文字、ミス{myMiss}）");
    }

    // ============================================================
    // 走っている間
    // ============================================================

    // 走り始めてからの秒数（全員そろった開始時刻から数える）
    private float Elapsed()
    {
        return Time.realtimeSinceStartup - race.StartAt;
    }

    private void UpdateRunning()
    {
        float elapsed = Elapsed();

        // 進み具合を送る（5, 10, … 55 秒）
        if (typingSoft != null && typingSoft.IsRunning
            && nextProgressAt < OnlineRace.RaceTime && elapsed >= nextProgressAt)
        {
            race.SendProgress(typingSoft.CorrectCount);
            nextProgressAt += progressInterval;
        }

        // 相手のねこを走らせる
        bool allDone = true;
        foreach (var pair in runnerBySeat)
        {
            if (!tracks.TryGetValue(pair.Key, out RaceLiveTrack track)) continue;
            track.Update(elapsed, Time.deltaTime);
            pair.Value.UpdateOnline(track.Count, track.PaceRatio);
            if (track.Finished || elapsed >= OnlineRace.RaceTime + opponentFinishWait)
            {
                pair.Value.FinishOnline();
            }
            else
            {
                allDone = false;
            }
        }
        if (allDone && elapsed >= OnlineRace.RaceTime) running = false;
    }

    private void OnProgress(OnlineRace.SeatInfo info)
    {
        if (!raceBegun) return;
        if (!tracks.TryGetValue(info.seat, out RaceLiveTrack track)) return;
        float elapsed = Elapsed();
        bool hadSample = track.SampleCount > 0;     // 最初の数（出だしの 5 秒）は比べない
        float before = track.SampleRatio;
        track.AddSample(elapsed, info.count);
        if (hadSample && runnerBySeat.TryGetValue(info.seat, out GhostRunner runner)
            && runner.TryOnlineFall(before, track.SampleRatio, out float stopTime, out float slowTime, out float slowRatio))
        {
            track.Hold(elapsed, stopTime, slowTime, slowRatio);
        }
    }

    private void OnFinal(OnlineRace.SeatInfo info)
    {
        if (!raceBegun) return;
        if (tracks.TryGetValue(info.seat, out RaceLiveTrack track)) track.SetFinal(info.finalCount);
        if (rankShown) ShowRank();     // 順位を出したあとに届いたら出し直す
    }

    // ============================================================
    // 相手の出入り
    // ============================================================

    private void OnSeatChanged(OnlineRace.SeatInfo info)
    {
        GhostRunner runner = GetRunner(info.seat);
        if (runner == null)
        {
            Debug.LogWarning($"RaceStage: 席 {info.seat} の相手を出す場所がありません。");
            return;
        }
        runner.SetupOnline(OnlineRace.RaceTime, info.equip, info.kpm);
        if (info.gone) runner.HideOnline();
        UpdateWaitText();
    }

    private void OnSeatGone(OnlineRace.SeatInfo info)
    {
        // 走っている間は後ろへ下がって消える（GhostRunner が行う）
        if (runnerBySeat.TryGetValue(info.seat, out GhostRunner runner)) runner.HideOnline();
        UpdateWaitText();
    }

    private void OnSeatBack(OnlineRace.SeatInfo info)
    {
        if (runnerBySeat.TryGetValue(info.seat, out GhostRunner runner)) runner.ShowOnline();
        UpdateWaitText();
    }

    private void OnClosed(string reason)
    {
        if (raceBegun)
        {
            // スタートのあとは、へやが消えても（主催者が先に戻った など）そのまま最後まで走り、結果画面も出す。
            // もう数は届かないので、結果の届いていない相手は後ろへ下がって消える。順位は届いている結果で出す
            Debug.Log($"RaceStage: スタート後にへやが消えました（{reason}）。そのまま続けます。");
            roomClosed = true;
            foreach (var info in race.Seats)
            {
                if (!info.hasFinal && runnerBySeat.TryGetValue(info.seat, out GhostRunner runner)) runner.HideOnline();
            }
            return;
        }
        if (closing) return;
        closing = true;
        if (startButton != null) startButton.gameObject.SetActive(false);
        SetWaitText(RaceMessages.Get("closed"));
        StartCoroutine(ReturnAfterDelay());
    }

    private IEnumerator ReturnAfterDelay()
    {
        yield return new WaitForSeconds(closedReturnDelay);
        if (typingSoft != null) typingSoft.onForceQuit();     // 対戦のときは闘技場前に戻る
    }

    // 席ごとに表示係を割り当てる（入ってきた順に、手前の表示係から）
    private GhostRunner GetRunner(int seat)
    {
        if (runnerBySeat.TryGetValue(seat, out GhostRunner runner)) return runner;
        if (opponentRunners == null) return null;
        foreach (var r in opponentRunners)
        {
            if (r != null && !runnerBySeat.ContainsValue(r))
            {
                runnerBySeat[seat] = r;
                return r;
            }
        }
        return null;
    }

    // 切れていない相手の数
    private int ActiveOpponentCount()
    {
        int n = 0;
        foreach (var info in race.Seats)
        {
            if (!info.gone && runnerBySeat.ContainsKey(info.seat)) n++;
        }
        return n;
    }

    // ============================================================
    // 表示
    // ============================================================

    private void ShowNotice(string text)
    {
        notice = text;
        noticeUntil = Time.time + noticeTime;
        UpdateWaitText();
    }

    // スタート前だけ、切れていない相手が 2 匹いれば自分のねこを下げ、そうでなければ戻す
    private void UpdateThreeCatsHeight()
    {
        if (raceBegun || typingSoft == null) return;
        SetLowered((ActiveOpponentCount() >= 2) ? threeCatsLowerY : 0f);
    }

    private void SetLowered(float wanted)
    {
        Transform me = (typingSoft != null) ? typingSoft.PlayerTransform : null;
        if (me == null || Mathf.Approximately(wanted, loweredBy)) return;
        Vector3 p = me.localPosition;
        p.y += loweredBy - wanted;
        me.localPosition = p;
        loweredBy = wanted;
        Debug.Log($"RaceStage: 自分のねこの高さを {p.y:0.0} にしました（下げた量 {loweredBy}）。");
    }

    private void UpdateWaitText()
    {
        if (closing && race != null) ShowCode(false);
        if (closing || race == null) return;
        if (IsRace)
        {
            UpdateRaceWaitText();
            return;
        }
        UpdateThreeCatsHeight();
        if (raceBegun)
        {
            SetWaitText(null);
            ShowCode(false);
            if (startButton != null) startButton.gameObject.SetActive(false);
            return;
        }

        bool canStart = ActiveOpponentCount() >= 1;
        string line;
        if (!string.IsNullOrEmpty(notice)) line = notice;
        else if (startRequested) line = RaceMessages.Starting;
        else if (race.IsHost) line = canStart ? RaceMessages.PressStart : RaceMessages.WaitFriend;
        else line = RaceMessages.Waiting;
        // 主催者は大きな表示に あいことば を出すので、ここには入れない（子どもの待合室はそのまま）
        SetWaitText(race.IsHost ? line : $"あいことば {race.Code}\n{line}");
        ShowCode(race.IsHost && !closing);

        if (startButton != null)
        {
            startButton.gameObject.SetActive(race.IsHost);
            startButton.interactable = canStart && !startRequested;
        }
    }

    // レースの待合室の表示（子ども）と、主催者の仮の画面
    private void UpdateRaceWaitText()
    {
        if (IsRaceHost)
        {
            int active = race.ActiveEntrantCount;
            int finals = 0;
            foreach (var e in race.Entrants) if (e.hasFinal) finals++;
            bool canStart = !hostRunning && !startRequested && active >= 1 && race.Round < OnlineRace.RaceMaxRounds;
            string line;
            if (!string.IsNullOrEmpty(notice)) line = notice;
            else if (startRequested) line = RaceMessages.Starting;
            else if (hostRunning) line = "";
            else if (race.Round >= OnlineRace.RaceMaxRounds) line = RaceMessages.RaceHostMax;
            else if (active < 1) line = RaceMessages.RaceWaitEntrant;
            else line = (race.Round > 0) ? RaceMessages.RaceHostNext : RaceMessages.RaceHostPressStart;
            SetWaitText($"あいことば {race.Code}（レース）\n{RaceMessages.RaceHostStatus(active, race.Round, hostRunning, finals)}"
                + (string.IsNullOrEmpty(line) ? "" : "\n" + line));
            if (startButton != null)
            {
                startButton.gameObject.SetActive(true);
                startButton.interactable = canStart;
            }
            // 「やめる」（＝おわる）は、走っている間と順位を書き終えるまで押せない
            if (typingSoft != null) typingSoft.SetOnlineExitVisible(!hostRunning && !startRequested);
            return;
        }

        if (startButton != null) startButton.gameObject.SetActive(false);
        if (raceBegun)
        {
            SetWaitText(null);
            return;
        }
        SetLowered(raceLowerY);     // 待合室のうちに下げる（画面を読み直すと元の高さに戻るので、毎回ここで決める）
        string wait;
        if (!string.IsNullOrEmpty(notice)) wait = notice;
        else if (race.HostAway) wait = RaceMessages.WaitTeacher;
        else if (race.LastRaceCount >= 0) wait = RaceMessages.WaitNextRace;
        else wait = RaceMessages.Waiting;
        SetWaitText($"あいことば {race.Code}\n{wait}");
    }

    private void ShowCode(bool show)
    {
        if (codeBanner == null) return;
        codeBanner.Set(show ? CodeBanner.Mode.Center : CodeBanner.Mode.Hidden, race.Code, RaceMessages.CodeLabel);
    }

    private void SetRankText(string text)
    {
        if (rankText == null) return;
        rankText.gameObject.SetActive(!string.IsNullOrEmpty(text));
        rankText.text = text ?? "";
    }

    private void SetWaitText(string text)
    {
        if (waitText == null) return;
        waitText.gameObject.SetActive(!string.IsNullOrEmpty(text));
        waitText.text = text ?? "";
    }
}

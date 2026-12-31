using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;

/// <summary>
/// ネット対戦（B）の Unity 側の窓口。
/// - netrace.js からの SendMessage('OnlineRace', ...) を受け取る（GameObject 名は "OnlineRace" 固定）。
/// - jslib（RaceBridge.jslib）を呼び出す。
/// - へやの状態（あいことば・自分の席・相手の装備など）を持ち、シーンをまたいで残る（DontDestroyOnLoad）。
///   シーン移動中に届いた知らせも状態にためておき、画面側は event を受けるか状態を読む。
/// - エディタでは jslib を呼ばず、「にせの相手」で動きを確かめられる。
/// - レース（②。へやの種類 "r"）では席番号を使わない。子どもは自分の許可・順位とへやの状態だけを受け取り、
///   主催者は参加者（許可の番号 id ごと）の進み具合・結果・順位を受け取る（調査_レース.md の 10-0）。
/// </summary>
public class OnlineRace : MonoBehaviour
{
    public static OnlineRace Instance { get; private set; }

#if UNITY_WEBGL && !UNITY_EDITOR
    [DllImport("__Internal")] private static extern void RaceConnectJslib();
    [DllImport("__Internal")] private static extern void RaceCreateRoomJslib(string code, string odai, string equip, int kpm, string kind);
    [DllImport("__Internal")] private static extern void RaceJoinRoomJslib(string code, string equip, int kpm);
    [DllImport("__Internal")] private static extern void RaceStartJslib();
    [DllImport("__Internal")] private static extern void RaceSendProgressJslib(int count);
    [DllImport("__Internal")] private static extern void RaceSendFinalJslib(int count, int miss);
    [DllImport("__Internal")] private static extern void RaceLeaveJslib();
#endif

    public const string OdaiPrefix = "c";               // お題の番号は "c" + TextCustom のファイル名
    public const string OdaiFolder = "TextCustom/";
    public const float RaceTime = 60f;                  // 対戦の時間（お題の timer に関係なく 60 秒）
    public const string RaceKind = "r";                 // レースのへやの種類（netrace.js の RACE_KIND）
    public const int RaceMaxRounds = 10;                // 1 つのへやで走れる回数（netrace.js・ルールと合わせる）

    [Header("エディタ用（WebGL ビルドでは使わない）")]
    [SerializeField] private bool editorFakeOpponent = true;    // にせの相手を出す
    [SerializeField] private float editorFakeDelay = 2f;        // にせの相手が入ってくるまでの秒数
    [SerializeField] private string editorFakeEquip = "3,5,0,0,203,0,0,0";  // にせの相手の装備（Equipment の 0〜7）
    [SerializeField] private int editorFakeKpm = 120;
    [SerializeField] private EditorFakeResult editorFakeResult = EditorFakeResult.Random;  // にせの相手の結果（順位の確認用）
    [SerializeField] private bool editorFakeFalls = false;      // にせの相手のペースを 20・35・50 秒で急に落とす（こける確認用）
    [Header("エディタ用：レース")]
    [SerializeField] private bool editorJoinRace = false;       // 「はいる」でレースのへやに子どもとして入ったことにする
    [SerializeField] private int editorRaceRank = 3;            // にせの順位（0 なら 1〜15 からランダム）
    [SerializeField] private int editorRaceTotal = 38;          // にせの人数
    [SerializeField] private float editorRaceRankDelay = 3f;    // 時間切れから順位が届くまでの秒数（15 より大きくすると「順位なし」の確認）
    [SerializeField] private int editorRaceKpm = 150;           // エディタで走るときのコースの基準の Kpm（0 なら SaveData の値）
    [Range(0, 40)] [SerializeField] private int editorRaceEntrants = 20;   // 主催者のとき、入ってくるにせの子どもの数（再生中に変えてよい。回の間に増減する）
    [SerializeField] private float editorRaceEntrantInterval = 0.15f;   // にせの子どもが 1 匹ずつ入ってくる間隔（秒）

    /// <summary>エディタのにせの相手の結果の決め方。</summary>
    public enum EditorFakeResult { Random, Win, Lose, Same }

    /// <summary>相手 1 匹の情報。</summary>
    public class SeatInfo
    {
        public int seat;
        public string equip = "";
        public int kpm;
        public bool gone;           // 切れた
        public int count;           // 最新の進み具合（正しく打った数）
        public bool hasFinal;       // 結果が届いた
        public int finalCount;
        public int finalMiss;
    }

    /// <summary>レースの参加者 1 匹の情報（主催者だけが受け取る。id は許可の番号）。</summary>
    public class EntrantInfo
    {
        public int id;
        public string equip = "";
        public int kpm;
        public bool gone;           // 切れた
        public int count;           // 今の回の進み具合
        public bool hasFinal;       // 今の回の結果が届いた
        public int finalCount;
        public int finalMiss;
        public int rank;            // 今の回の順位（0 ならまだ）
        public int total;
    }

    // ---- 状態 ----
    public bool IsConnected { get; private set; }
    public bool InRoom { get; private set; }
    public string Code { get; private set; }
    public int MySeat { get; private set; }
    public bool IsHost { get; private set; }
    public string Odai { get; private set; }
    public bool Started { get; private set; }
    public int StartSeed { get; private set; }
    public int StartKpm { get; private set; }
    public float StartAt { get; private set; }          // 開始する時刻（Time.realtimeSinceStartup）
    public string ClosedReason { get; private set; }    // へやが消えた理由（なければ null）
    private readonly Dictionary<int, SeatInfo> seats = new Dictionary<int, SeatInfo>();

    // ---- レースの状態 ----
    public bool IsRaceRoom { get; private set; }
    public int Round { get; private set; }              // へやの今の回の番号（最後に届いたスタート）
    public int RanRound { get; private set; }           // この端末が走り始めた回の番号（MarkRoundBegun）
    public bool Admitted { get; private set; }          // 子ども：主催者の許可が出た
    public bool HostAway { get; private set; }          // 子ども：主催者が切れている
    public int RankRound { get; private set; }          // 子ども：順位が届いた回（0 ならまだ）
    public int MyRank { get; private set; }
    public int RankTotal { get; private set; }
    public int LastRaceCount { get; private set; } = -1;    // 子ども：前の回に打てた数（前回との差に使う。-1 ならまだ）
    public int RoundDoneRound { get; private set; }     // 主催者：順位を書き終えた回
    public int RaceCourseKpm { get; private set; }      // 子ども：へやに入ったときの Kpm（同じへやの間はコースの基準を変えない）
    public string RaceExitError { get; private set; }   // 子ども：へやを出る理由（満員 full・ほかの画面 other）。シーン移動中に届いても残す
    private readonly Dictionary<int, EntrantInfo> entrants = new Dictionary<int, EntrantInfo>();

    /// <summary>相手の席（自分は入らない）。</summary>
    public IEnumerable<SeatInfo> Seats => seats.Values;

    /// <summary>レースの参加者（主催者だけ）。</summary>
    public IEnumerable<EntrantInfo> Entrants => entrants.Values;

    /// <summary>レースの切れていない参加者の数（主催者だけ）。</summary>
    public int ActiveEntrantCount
    {
        get
        {
            int n = 0;
            foreach (var e in entrants.Values) if (!e.gone) n++;
            return n;
        }
    }

    /// <summary>スタートが届いていて、まだこの端末で始めていない（対戦は Started と同じ）。</summary>
    public bool ShouldBeginRound => Started && (!IsRaceRoom || Round > RanRound);

    // ---- 知らせ ----
    public event Action Ready;                  // 接続できた
    public event Action<string> Error;          // エラー（コード）
    public event Action Entered;                // へやを作った・へやに入った
    public event Action<SeatInfo> SeatChanged;  // 相手が入った・装備が変わった
    public event Action<SeatInfo> SeatGone;     // 相手が切れた
    public event Action<SeatInfo> SeatBack;     // 相手が戻った
    public event Action RaceStarted;            // スタート
    public event Action<SeatInfo> Progress;     // 相手の進み具合
    public event Action<SeatInfo> Final;        // 相手の結果
    public event Action<string> Closed;         // へやが消えた
    public event Action Left;                   // 出る処理が終わった
    // レース
    public event Action RaceAdmitted;                   // 子ども：許可が出た
    public event Action<bool> HostAwayChanged;          // 子ども：主催者が切れた（true）・戻った（false）
    public event Action RankArrived;                    // 子ども：今の回の順位が届いた
    public event Action<EntrantInfo> EntrantChanged;    // 主催者：参加者が入った・装備が変わった
    public event Action<EntrantInfo> EntrantGone;       // 主催者：参加者が切れた
    public event Action<EntrantInfo> EntrantBack;       // 主催者：参加者が戻った
    public event Action<EntrantInfo> EntrantProgress;   // 主催者：参加者の進み具合
    public event Action<EntrantInfo> EntrantFinal;      // 主催者：参加者の結果
    public event Action<EntrantInfo> EntrantRank;       // 主催者：参加者の順位
    public event Action<int> RoundDone;                 // 主催者：その回の順位を書き終えた（「おわる」を押せる）

    // ---- SendMessage で届く JSON の形 ----
    [Serializable] private class RoomMsg { public string code; public int seat; public string odai; public bool host; public bool rejoin; public string kind; public int round; }
    [Serializable] private class SeatMsg { public int seat; public string e; public int k; }
    [Serializable] private class StartMsg { public int seed; public int k; public int startInMs; public int round; }
    [Serializable] private class ProgressMsg { public int seat; public int c; }
    [Serializable] private class FinalMsg { public int seat; public int c; public int x; }
    [Serializable] private class SeatOnlyMsg { public int seat; }
    [Serializable] private class AdmittedMsg { public int no; }
    [Serializable] private class HostAwayMsg { public bool away; }
    [Serializable] private class RankMsg { public int round; public int rank; public int total; }
    [Serializable] private class EntrantMsg { public int id; public string e; public int k; public bool gone; }
    [Serializable] private class EntrantIdMsg { public int id; }
    [Serializable] private class EntrantProgressMsg { public int id; public int c; }
    [Serializable] private class EntrantFinalMsg { public int id; public int c; public int x; }
    [Serializable] private class EntrantRankMsg { public int id; public int rank; public int total; }
    [Serializable] private class RoundDoneMsg { public int round; public int total; }

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);    // WorldScene に戻ったときの 2 つめは消す
            return;
        }
        Instance = this;
        gameObject.name = "OnlineRace";     // JS からの送り先なので名前を固定
        DontDestroyOnLoad(gameObject);
    }

    // ============================================================
    // Unity から呼ぶ
    // ============================================================

    /// <summary>接続する。結果は Ready か Error で届く。</summary>
    public void Connect()
    {
        Debug.Log("OnlineRace: 接続します。");
#if UNITY_WEBGL && !UNITY_EDITOR
        RaceConnectJslib();
#else
        StartCoroutine(EditorInvoke(0.3f, () => OnRaceReady("")));
#endif
    }

    /// <summary>へやを作る。odaiName は TextCustom のファイル名（例 "country"）。race が true ならレースのへや。</summary>
    public void CreateRoom(string code, string odaiName, bool race = false)
    {
        string odai = OdaiPrefix + odaiName;
        Debug.Log($"OnlineRace: へやを作ります（あいことば={code}、お題={odai}、{(race ? "レース" : "対戦")}）。");
        ResetRoom();
#if UNITY_WEBGL && !UNITY_EDITOR
        RaceCreateRoomJslib(code, odai, MyEquip(), MyKpm(), race ? RaceKind : "");
#else
        StartCoroutine(EditorCreate(code, odai, race));
#endif
    }

    /// <summary>へやに入る。</summary>
    public void JoinRoom(string code)
    {
        Debug.Log($"OnlineRace: へやに入ります（あいことば={code}）。");
        ResetRoom();    // 席の知らせは入室の知らせより先に届くことがあるので、ここで前のへやの情報を消す
        RaceCourseKpm = MyKpm();
#if UNITY_EDITOR
        if (editorRaceKpm > 0) RaceCourseKpm = editorRaceKpm;
#endif
#if UNITY_WEBGL && !UNITY_EDITOR
        RaceJoinRoomJslib(code, MyEquip(), MyKpm());
#else
        StartCoroutine(EditorJoin(code));
#endif
    }

    /// <summary>スタートする（主催者だけ）。結果は RaceStarted か Error で届く。</summary>
    public void StartRace()
    {
        Debug.Log("OnlineRace: スタートします。");
#if UNITY_WEBGL && !UNITY_EDITOR
        RaceStartJslib();
#else
        StartCoroutine(EditorStart());
#endif
    }

    /// <summary>進み具合を送る。</summary>
    public void SendProgress(int count)
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        RaceSendProgressJslib(count);
#endif
    }

    /// <summary>結果を送る。</summary>
    public void SendFinal(int count, int miss)
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        RaceSendFinalJslib(count, miss);
#endif
    }

    /// <summary>へやを出て、接続も切る。結果は Left で届く。</summary>
    public void Leave()
    {
        Debug.Log("OnlineRace: へやを出ます。");
        ResetRoom();
        IsConnected = false;
#if UNITY_WEBGL && !UNITY_EDITOR
        RaceLeaveJslib();
#else
        StopAllCoroutines();
        editorRaceRunning = false;
        StartCoroutine(EditorInvoke(0.1f, () => OnRaceLeft("")));
#endif
    }

    /// <summary>レース：この端末でその回を走り始めた（RaceStage が呼ぶ）。</summary>
    public void MarkRoundBegun()
    {
        RanRound = Round;
    }

    /// <summary>レース：この回に打てた数を覚え、前の回の数を返す（前の回がなければ -1）。</summary>
    public int RecordRaceCount(int count)
    {
        int prev = LastRaceCount;
        LastRaceCount = count;
        return prev;
    }

    /// <summary>お題の番号（"c" + ファイル名）が 0fileList に入っているか確かめ、ファイル名を返す。使えなければ null。</summary>
    public static string ValidOdaiName(string odai)
    {
        if (string.IsNullOrEmpty(odai) || !odai.StartsWith(OdaiPrefix)) return null;
        string name = odai.Substring(OdaiPrefix.Length);
        foreach (string n in LoadOdaiNames())
        {
            if (n == name) return name;
        }
        return null;
    }

    /// <summary>対戦に出せるお題（TextCustom/0fileList.json）のファイル名の一覧。</summary>
    public static List<string> LoadOdaiNames()
    {
        TextAsset fileList = Resources.Load<TextAsset>(OdaiFolder + "0fileList");
        if (fileList == null) return new List<string>();
        FileListData data = JsonUtility.FromJson<FileListData>(fileList.text);
        return (data != null && data.fileNames != null) ? data.fileNames : new List<string>();
    }

    /// <summary>装備の文字列を ExRank の形にする（相手のねこの見た目に使う）。</summary>
    public static ExRank EquipToRank(string equip, int kpm)
    {
        int[] v = new int[8];
        string[] parts = (equip ?? "").Split(',');
        for (int i = 0; i < v.Length && i < parts.Length; i++)
        {
            int.TryParse(parts[i], out v[i]);
        }
        return new ExRank
        {
            RightHand = v[eq.RightHand],
            Head = v[eq.Head],
            Glasses = v[eq.Glasses],
            LeftHand = v[eq.LeftHand],
            CatBody = v[eq.CatBody],
            CatFace = v[eq.CatFace],
            NicknameNo = v[eq.NicknameNo],
            BackpackType = v[eq.BackpackType],
            Kpm = kpm,
        };
    }

    // 自分の装備（Equipment の 0〜7 をカンマ区切り）
    private static string MyEquip()
    {
        int[] e = CurrentSaveData()?.Equipment;
        if (e == null) return "0";
        var list = new List<string>();
        for (int i = 0; i <= eq.BackpackType && i < e.Length; i++) list.Add(e[i].ToString());
        return string.Join(",", list);
    }

    private static int MyKpm()
    {
        SaveData sd = CurrentSaveData();
        if (sd == null || sd.Status == null) return 0;
        return Mathf.Clamp(sd.Status[st.Kpm], 0, 2000);     // ルールの範囲（0〜2000）
    }

    private static SaveData CurrentSaveData()
    {
        GameManager gm = FindObjectOfType<GameManager>();
        return (gm != null) ? gm.savedata : null;
    }

    private void ResetRoom()
    {
        InRoom = false;
        Code = null;
        MySeat = 0;
        IsHost = false;
        Odai = null;
        Started = false;
        ClosedReason = null;
        seats.Clear();
        IsRaceRoom = false;
        Round = 0;
        RanRound = 0;
        Admitted = false;
        HostAway = false;
        RankRound = 0;
        MyRank = 0;
        RankTotal = 0;
        LastRaceCount = -1;
        RoundDoneRound = 0;
        RaceExitError = null;
        RaceCourseKpm = 0;
        entrants.Clear();
    }

    private EntrantInfo GetEntrant(int id)
    {
        if (!entrants.TryGetValue(id, out EntrantInfo info))
        {
            info = new EntrantInfo { id = id };
            entrants[id] = info;
        }
        return info;
    }

    private SeatInfo GetSeat(int seat)
    {
        if (!seats.TryGetValue(seat, out SeatInfo info))
        {
            info = new SeatInfo { seat = seat };
            seats[seat] = info;
        }
        return info;
    }

    private static T Parse<T>(string json) where T : class
    {
        try { return JsonUtility.FromJson<T>(json); }
        catch (Exception e)
        {
            Debug.LogWarning($"OnlineRace: 受け取ったデータを読めませんでした（{json}）: {e.Message}");
            return null;
        }
    }

    // ============================================================
    // netrace.js から届く（SendMessage）
    // ============================================================

    public void OnRaceReady(string _)
    {
        IsConnected = true;
        Ready?.Invoke();
    }

    public void OnRaceError(string code)
    {
        Debug.Log($"OnlineRace: エラー {code}");
        if (InRoom && IsRaceRoom && (code == "full" || code == "other")) RaceExitError = code;
        Error?.Invoke(code);
    }

    public void OnRaceCreated(string json)
    {
        RoomMsg m = Parse<RoomMsg>(json);
        if (m == null) return;
        EnterRoom(m.code, m.seat, true, m.odai, m.kind, m.round);
    }

    public void OnRaceJoined(string json)
    {
        RoomMsg m = Parse<RoomMsg>(json);
        if (m == null) return;
        EnterRoom(m.code, m.seat, m.host, m.odai, m.kind, m.round);
    }

    private void EnterRoom(string code, int seat, bool host, string odai, string kind, int round)
    {
        // 席の知らせは入室の知らせより先に届くことがあるので、席の一覧はここでは消さない
        InRoom = true;
        Code = code;
        MySeat = seat;
        IsHost = host;
        Odai = odai;
        Started = false;
        ClosedReason = null;
        seats.Remove(seat);
        IsRaceRoom = (kind == RaceKind);
        Round = round;      // 回の間に入った子は、前の回の番号（次のスタートで 1 つ進む）
        Entered?.Invoke();
    }

    public void OnRaceSeat(string json)
    {
        SeatMsg m = Parse<SeatMsg>(json);
        if (m == null || m.seat == MySeat) return;
        SeatInfo info = GetSeat(m.seat);
        info.equip = m.e ?? "";
        info.kpm = m.k;
        SeatChanged?.Invoke(info);
    }

    public void OnRaceStart(string json)
    {
        StartMsg m = Parse<StartMsg>(json);
        if (m == null) return;
        Started = true;
        StartSeed = m.seed;
        StartKpm = m.k;
        StartAt = Time.realtimeSinceStartup + m.startInMs / 1000f;
        if (IsRaceRoom)
        {
            // 主催者：参加者の数・結果・順位は回ごとに数え直す。
            // 主催者が戻ったときに届く「今の回」のスタートでは消さない（先に届いたその回の結果・順位を残す）
            if (m.round != Round)
            {
                foreach (var e in entrants.Values)
                {
                    e.count = 0;
                    e.hasFinal = false;
                    e.rank = 0;
                    e.total = 0;
                }
            }
            Round = m.round;
        }
        RaceStarted?.Invoke();
    }

    public void OnRaceProgress(string json)
    {
        ProgressMsg m = Parse<ProgressMsg>(json);
        if (m == null) return;
        SeatInfo info = GetSeat(m.seat);
        info.count = Mathf.Max(info.count, m.c);
        Progress?.Invoke(info);
    }

    public void OnRaceFinal(string json)
    {
        FinalMsg m = Parse<FinalMsg>(json);
        if (m == null) return;
        SeatInfo info = GetSeat(m.seat);
        info.hasFinal = true;
        info.finalCount = m.c;
        info.finalMiss = m.x;
        Final?.Invoke(info);
    }

    public void OnRaceDisconnected(string json)
    {
        SeatOnlyMsg m = Parse<SeatOnlyMsg>(json);
        if (m == null) return;
        SeatInfo info = GetSeat(m.seat);
        info.gone = true;
        SeatGone?.Invoke(info);
    }

    public void OnRaceReconnected(string json)
    {
        SeatOnlyMsg m = Parse<SeatOnlyMsg>(json);
        if (m == null) return;
        SeatInfo info = GetSeat(m.seat);
        info.gone = false;
        SeatBack?.Invoke(info);
    }

    public void OnRaceClosed(string reason)
    {
        if (!InRoom) return;
        InRoom = false;
        ClosedReason = string.IsNullOrEmpty(reason) ? "closed" : reason;
        Closed?.Invoke(ClosedReason);
    }

    public void OnRaceLeft(string _)
    {
        Left?.Invoke();
    }

    // ---- レース：子ども ----

    public void OnRaceAdmitted(string json)
    {
        AdmittedMsg m = Parse<AdmittedMsg>(json);
        if (m == null) return;
        Admitted = true;
        RaceAdmitted?.Invoke();
    }

    public void OnRaceHostAway(string json)
    {
        HostAwayMsg m = Parse<HostAwayMsg>(json);
        if (m == null) return;
        HostAway = m.away;
        HostAwayChanged?.Invoke(m.away);
    }

    public void OnRaceRank(string json)
    {
        RankMsg m = Parse<RankMsg>(json);
        if (m == null) return;
        // この端末が走った回の順位だけを受ける（回の間に戻った子に、前の回の順位を出さない）
        if (m.round <= 0 || m.round != RanRound)
        {
            Debug.Log($"OnlineRace: 走っていない回（{m.round}）の順位なので使いません。");
            return;
        }
        RankRound = m.round;
        MyRank = m.rank;
        RankTotal = m.total;
        RankArrived?.Invoke();
    }

    // ---- レース：主催者（②-4 の観戦画面で使う） ----

    public void OnRaceEntrant(string json)
    {
        EntrantMsg m = Parse<EntrantMsg>(json);
        if (m == null) return;
        EntrantInfo info = GetEntrant(m.id);
        info.equip = m.e ?? "";
        info.kpm = m.k;
        info.gone = m.gone;
        EntrantChanged?.Invoke(info);
    }

    public void OnRaceEntrantGone(string json)
    {
        EntrantIdMsg m = Parse<EntrantIdMsg>(json);
        if (m == null) return;
        EntrantInfo info = GetEntrant(m.id);
        info.gone = true;
        EntrantGone?.Invoke(info);
    }

    public void OnRaceEntrantBack(string json)
    {
        EntrantIdMsg m = Parse<EntrantIdMsg>(json);
        if (m == null) return;
        EntrantInfo info = GetEntrant(m.id);
        info.gone = false;
        EntrantBack?.Invoke(info);
    }

    public void OnRaceEntrantProgress(string json)
    {
        EntrantProgressMsg m = Parse<EntrantProgressMsg>(json);
        if (m == null) return;
        EntrantInfo info = GetEntrant(m.id);
        info.count = Mathf.Max(info.count, m.c);
        EntrantProgress?.Invoke(info);
    }

    public void OnRaceEntrantFinal(string json)
    {
        EntrantFinalMsg m = Parse<EntrantFinalMsg>(json);
        if (m == null) return;
        EntrantInfo info = GetEntrant(m.id);
        info.hasFinal = true;
        info.finalCount = m.c;
        info.finalMiss = m.x;
        EntrantFinal?.Invoke(info);
    }

    public void OnRaceEntrantRank(string json)
    {
        EntrantRankMsg m = Parse<EntrantRankMsg>(json);
        if (m == null) return;
        EntrantInfo info = GetEntrant(m.id);
        info.rank = m.rank;
        info.total = m.total;
        EntrantRank?.Invoke(info);
    }

    public void OnRaceRoundDone(string json)
    {
        RoundDoneMsg m = Parse<RoundDoneMsg>(json);
        if (m == null) return;
        RoundDoneRound = m.round;
        RoundDone?.Invoke(m.round);
    }

    // ============================================================
    // エディタ用の「にせの相手」
    // ============================================================
#if !(UNITY_WEBGL && !UNITY_EDITOR)
    private IEnumerator EditorInvoke(float delay, Action action)
    {
        yield return new WaitForSecondsRealtime(delay);
        action();
    }

    private IEnumerator EditorCreate(string code, string odai, bool race)
    {
        yield return new WaitForSecondsRealtime(0.3f);
        if (race)
        {
            // レースの主催者：にせの子どもは Update で Editor Race Entrants の数まで少しずつ入ってくる
            OnRaceCreated(JsonUtility.ToJson(new RoomMsg { code = code, seat = 0, odai = odai, host = true, kind = RaceKind }));
            editorNextEntrantAt = Time.realtimeSinceStartup + editorFakeDelay;
            yield break;
        }
        OnRaceCreated(JsonUtility.ToJson(new RoomMsg { code = code, seat = 1, odai = odai, host = true }));
        if (!editorFakeOpponent) yield break;
        yield return new WaitForSecondsRealtime(editorFakeDelay);
        if (!InRoom) yield break;
        OnRaceSeat(JsonUtility.ToJson(new SeatMsg { seat = 2, e = editorFakeEquip, k = editorFakeKpm }));
    }

    private IEnumerator EditorJoin(string code)
    {
        yield return new WaitForSecondsRealtime(0.3f);
        // 主催者（席 1）がいるへやに、席 2 で入ったことにする。お題は 0fileList の最初のもの
        List<string> names = LoadOdaiNames();
        string odai = OdaiPrefix + (names.Count > 0 ? names[0] : "");
        if (editorJoinRace)
        {
            // レースの子ども：入ってから少しして許可が出る。スタートは右クリックの「にせの主催者がスタートする」
            OnRaceJoined(JsonUtility.ToJson(new RoomMsg { code = code, seat = 0, odai = odai, host = false, kind = RaceKind }));
            yield return new WaitForSecondsRealtime(1f);
            if (InRoom) OnRaceAdmitted(JsonUtility.ToJson(new AdmittedMsg { no = 1 }));
            yield break;
        }
        if (editorFakeOpponent)
        {
            OnRaceSeat(JsonUtility.ToJson(new SeatMsg { seat = 1, e = editorFakeEquip, k = editorFakeKpm }));
        }
        OnRaceJoined(JsonUtility.ToJson(new RoomMsg { code = code, seat = 2, odai = odai, host = false }));
    }

    // 主催者のスタート（netrace.js の startRace と同じ確かめ方）
    private IEnumerator EditorStart()
    {
        if (!InRoom || !IsHost) { OnRaceError("nothost"); yield break; }
        if (IsRaceRoom)
        {
            yield return EditorRaceHostStart();
            yield break;
        }
        if (Started) yield break;
        int k = MyKpm();
        int active = 0;
        foreach (var info in seats.Values)
        {
            if (info.gone) continue;
            active++;
            k = Mathf.Max(k, info.kpm);
        }
        if (active < 1) { OnRaceError("notenough"); yield break; }
        yield return new WaitForSecondsRealtime(0.2f);
        EditorFakeStartNow(k);
    }

    private void EditorFakeStartNow(int k)
    {
        int seed = UnityEngine.Random.Range(0, int.MaxValue);
        OnRaceStart(JsonUtility.ToJson(new StartMsg { seed = seed, k = k, startInMs = 5000 }));
        StartCoroutine(EditorFakeRun());
    }

    // にせの相手が走る：5 秒ごとに適当な数を送り、60 秒で結果を送る
    private IEnumerator EditorFakeRun()
    {
        var counts = new Dictionary<int, float>();
        for (int i = 1; i <= 11; i++)
        {
            float at = StartAt + i * 5f;
            while (Time.realtimeSinceStartup < at) yield return null;
            if (!InRoom) yield break;
            foreach (var info in new List<SeatInfo>(seats.Values))
            {
                if (info.gone) continue;
                counts.TryGetValue(info.seat, out float c);
                // ふだんの速さ（Kpm）の 6〜13 割でゆらす。出だしの 5 秒は遅め
                float mul = UnityEngine.Random.Range(0.6f, 1.3f);
                if (editorFakeFalls)
                {
                    // こける確認用：ふだんはふつうの速さで、20 秒で少し・35 秒で大きく・50 秒でとても大きく落とす
                    mul = (i == 4) ? 0.65f : (i == 7) ? 0.4f : (i == 10) ? 0.1f : 1f;
                }
                float pace = Mathf.Max(info.kpm, 10) / 60f * mul * (i == 1 ? 0.6f : 1f);
                c += pace * 5f;
                counts[info.seat] = c;
                OnRaceProgress(JsonUtility.ToJson(new ProgressMsg { seat = info.seat, c = Mathf.FloorToInt(c) }));
            }
        }
        while (Time.realtimeSinceStartup < StartAt + RaceTime + 0.5f) yield return null;
        if (!InRoom) yield break;
        // 自分の結果をもとに、勝つ・負ける・同じ数 を決める（Random はこれまでどおり）
        TypingSoft ts = FindObjectOfType<TypingSoft>();
        int myCount = (ts != null) ? ts.CorrectCount : 0;
        int myMiss = (ts != null) ? ts.MistakeCount : 0;
        foreach (var info in new List<SeatInfo>(seats.Values))
        {
            if (info.gone) continue;
            counts.TryGetValue(info.seat, out float c);
            c += Mathf.Max(info.kpm, 10) / 60f * 5f;
            int fc = Mathf.FloorToInt(c);
            int fx = UnityEngine.Random.Range(0, 10);
            switch (editorFakeResult)
            {
                case EditorFakeResult.Win: fc = myCount + 10; break;
                case EditorFakeResult.Lose: fc = Mathf.Max(0, myCount - 10); break;
                case EditorFakeResult.Same: fc = myCount; fx = myMiss; break;
            }
            OnRaceFinal(JsonUtility.ToJson(new FinalMsg { seat = info.seat, c = fc, x = fx }));
        }
    }

    // ---- レース ----
    private bool editorRaceRunning = false;
    private float editorNextEntrantAt;

    // レースの主催者：にせの子どもの数を Editor Race Entrants に合わせる（走っている間は変えない。通信はしない）。
    // 増やすときは 1 匹ずつ入ってくる（切れていた子は戻る）。減らすときは番号の大きい子から切れる
    void Update()
    {
        if (!InRoom || !IsRaceRoom || !IsHost || editorRaceRunning) return;
        if (Time.realtimeSinceStartup < editorNextEntrantAt) return;
        int want = Mathf.Clamp(editorRaceEntrants, 0, 40);
        for (int id = 1; id <= want; id++)
        {
            if (entrants.TryGetValue(id, out EntrantInfo e) && !e.gone) continue;
            if (e == null) OnRaceEntrant(JsonUtility.ToJson(new EntrantMsg { id = id, e = EditorRandomEquip(), k = UnityEngine.Random.Range(40, 220) }));
            else OnRaceEntrantBack(JsonUtility.ToJson(new EntrantIdMsg { id = id }));
            editorNextEntrantAt = Time.realtimeSinceStartup + editorRaceEntrantInterval;
            return;
        }
        foreach (var e in new List<EntrantInfo>(entrants.Values))
        {
            if (e.id > want && !e.gone) OnRaceEntrantGone(JsonUtility.ToJson(new EntrantIdMsg { id = e.id }));
        }
    }

    // にせの子どもの装備（体・両手・頭・メガネを、今あるアイテムぜんぶからいろいろに。紹介用の画面にも使えるように）
    // 体 201〜209、手 1〜25（25 は大きいカメ）・241・242（イベント）、メガネ 121〜133、ぼうし 151〜164。何も持たない・かぶらないも少しまぜる
    private static readonly int[] EditorHands = { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23, 24, 25, 241, 242 };
    private static readonly int[] EditorGlasses = { 121, 122, 123, 124, 125, 126, 127, 128, 129, 130, 131, 132, 133 };
    private static readonly int[] EditorHeads = { 151, 152, 153, 154, 155, 156, 157, 158, 159, 160, 161, 162, 163, 164 };

    private static string EditorRandomEquip()
    {
        int[] v = new int[8];
        v[eq.CatBody] = UnityEngine.Random.Range(201, 210);
        v[eq.RightHand] = (UnityEngine.Random.value < 0.1f) ? 0 : EditorPick(EditorHands);
        // 左手は半分くらい。大きいカメ（25）は右手だけ
        if (UnityEngine.Random.value < 0.5f)
        {
            int left = EditorPick(EditorHands);
            v[eq.LeftHand] = (left == 25) ? 0 : left;
        }
        v[eq.Head] = (UnityEngine.Random.value < 0.2f) ? 0 : EditorPick(EditorHeads);
        v[eq.Glasses] = (UnityEngine.Random.value < 0.4f) ? 0 : EditorPick(EditorGlasses);
        v[eq.BackpackType] = (v[eq.RightHand] == 25 || UnityEngine.Random.value < 0.15f) ? 25 : 0;
        return string.Join(",", v);
    }

    private static int EditorPick(int[] list)
    {
        return list[UnityEngine.Random.Range(0, list.Length)];
    }

    [ContextMenu("レース（主催者）：今の回のスタートがもう一度届く（主催者が戻ったときの確認）")]
    private void EditorResendStart()
    {
        if (!InRoom || !IsRaceRoom || !IsHost || Round <= 0) return;
        int inMs = Mathf.RoundToInt((StartAt - Time.realtimeSinceStartup) * 1000f);
        OnRaceStart(JsonUtility.ToJson(new StartMsg { seed = StartSeed, k = StartKpm, startInMs = inMs, round = Round }));
    }

    // レースの主催者のスタート（netrace.js の startRaceRound と同じ確かめ方）
    private IEnumerator EditorRaceHostStart()
    {
        if (editorRaceRunning) { OnRaceError("running"); yield break; }
        if (Round >= RaceMaxRounds) { OnRaceError("maxround"); yield break; }
        if (ActiveEntrantCount < 1) { OnRaceError("notenough"); yield break; }
        yield return new WaitForSecondsRealtime(0.2f);
        int k = 0;
        foreach (var e in entrants.Values) if (!e.gone) k = Mathf.Max(k, e.kpm);
        int round = Round + 1;
        OnRaceStart(JsonUtility.ToJson(new StartMsg { seed = UnityEngine.Random.Range(0, int.MaxValue), k = k, startInMs = 10000, round = round }));
        StartCoroutine(EditorRaceHostRun(round));
    }

    // にせの子どもが走る：5 秒ごとに数、60 秒で結果、少しして順位と「書き終えた」
    private IEnumerator EditorRaceHostRun(int round)
    {
        editorRaceRunning = true;
        var list = new List<EntrantInfo>(entrants.Values);
        var counts = new Dictionary<int, float>();
        for (int i = 1; i <= 12; i++)
        {
            while (Time.realtimeSinceStartup < StartAt + i * 5f) yield return null;
            if (!InRoom) { editorRaceRunning = false; yield break; }
            foreach (var e in list)
            {
                if (e.gone) continue;
                counts.TryGetValue(e.id, out float c);
                c += Mathf.Max(e.kpm, 10) / 60f * 5f * UnityEngine.Random.Range(0.6f, 1.3f);
                counts[e.id] = c;
                if (i < 12) OnRaceEntrantProgress(JsonUtility.ToJson(new EntrantProgressMsg { id = e.id, c = Mathf.FloorToInt(c) }));
                else OnRaceEntrantFinal(JsonUtility.ToJson(new EntrantFinalMsg { id = e.id, c = Mathf.FloorToInt(c), x = UnityEngine.Random.Range(0, 10) }));
            }
        }
        yield return new WaitForSecondsRealtime(2f);
        if (!InRoom) { editorRaceRunning = false; yield break; }
        list.Sort((a, b) => b.finalCount.CompareTo(a.finalCount));
        int total = 0;
        foreach (var e in list) if (e.hasFinal) total++;
        int rank = 0;
        foreach (var e in list)
        {
            if (!e.hasFinal) continue;
            rank++;
            OnRaceEntrantRank(JsonUtility.ToJson(new EntrantRankMsg { id = e.id, rank = rank, total = total }));
        }
        editorRaceRunning = false;
        OnRaceRoundDone(JsonUtility.ToJson(new RoundDoneMsg { round = round, total = total }));
    }

    // レースの子ども：にせの主催者がスタートし、時間切れのあとに順位が届く
    private void EditorRaceChildStart()
    {
        if (editorRaceRunning) return;
        int round = Round + 1;
        OnRaceStart(JsonUtility.ToJson(new StartMsg { seed = UnityEngine.Random.Range(0, int.MaxValue), k = 0, startInMs = 10000, round = round }));
        StartCoroutine(EditorRaceChildRank(round));
    }

    private IEnumerator EditorRaceChildRank(int round)
    {
        editorRaceRunning = true;
        while (Time.realtimeSinceStartup < StartAt + RaceTime + 1f) yield return null;
        editorRaceRunning = false;      // 時間切れのあとは、つぎの回をスタートできる（順位を待たずに進む確認もできる）
        yield return new WaitForSecondsRealtime(editorRaceRankDelay);
        if (!InRoom) yield break;
        int rank = (editorRaceRank > 0) ? editorRaceRank : UnityEngine.Random.Range(1, 16);
        OnRaceRank(JsonUtility.ToJson(new RankMsg { round = round, rank = rank, total = Mathf.Max(rank, editorRaceTotal) }));
    }

    [ContextMenu("レース：にせの主催者が切れる")]
    private void EditorFakeHostAway()
    {
        OnRaceHostAway(JsonUtility.ToJson(new HostAwayMsg { away = true }));
    }

    [ContextMenu("レース：にせの主催者が戻る")]
    private void EditorFakeHostReturn()
    {
        OnRaceHostAway(JsonUtility.ToJson(new HostAwayMsg { away = false }));
    }

    [ContextMenu("にせの主催者がスタートする（へやに はいったとき。レースは つぎの回も）")]
    private void EditorFakeHostStart()
    {
        if (!InRoom || IsHost) return;
        if (IsRaceRoom)
        {
            if (Admitted) EditorRaceChildStart();
            return;
        }
        if (Started) return;
        int k = MyKpm();
        foreach (var info in seats.Values) k = Mathf.Max(k, info.kpm);
        EditorFakeStartNow(k);
    }

    [ContextMenu("にせの相手：もう 1 匹入る（席 3）")]
    private void EditorFakeThird()
    {
        OnRaceSeat(JsonUtility.ToJson(new SeatMsg { seat = 3, e = "0,8,0,0,205,0,0,25", k = 80 }));
    }

    [ContextMenu("にせの相手：席 2 が切れる")]
    private void EditorFakeGone()
    {
        OnRaceDisconnected(JsonUtility.ToJson(new SeatOnlyMsg { seat = 2 }));
    }

    [ContextMenu("にせの相手：席 2 が戻る")]
    private void EditorFakeBack()
    {
        OnRaceReconnected(JsonUtility.ToJson(new SeatOnlyMsg { seat = 2 }));
    }

    [ContextMenu("にせの相手：主催者が抜けて、へやが消える")]
    private void EditorFakeClosed()
    {
        OnRaceClosed("host");
    }
#endif
}

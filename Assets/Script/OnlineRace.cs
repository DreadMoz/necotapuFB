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
/// </summary>
public class OnlineRace : MonoBehaviour
{
    public static OnlineRace Instance { get; private set; }

#if UNITY_WEBGL && !UNITY_EDITOR
    [DllImport("__Internal")] private static extern void RaceConnectJslib();
    [DllImport("__Internal")] private static extern void RaceCreateRoomJslib(string code, string odai, string equip, int kpm);
    [DllImport("__Internal")] private static extern void RaceJoinRoomJslib(string code, string equip, int kpm);
    [DllImport("__Internal")] private static extern void RaceStartJslib();
    [DllImport("__Internal")] private static extern void RaceSendProgressJslib(int count);
    [DllImport("__Internal")] private static extern void RaceSendFinalJslib(int count, int miss);
    [DllImport("__Internal")] private static extern void RaceLeaveJslib();
#endif

    public const string OdaiPrefix = "c";               // お題の番号は "c" + TextCustom のファイル名
    public const string OdaiFolder = "TextCustom/";
    public const float RaceTime = 60f;                  // 対戦の時間（お題の timer に関係なく 60 秒）

    [Header("エディタ用（WebGL ビルドでは使わない）")]
    [SerializeField] private bool editorFakeOpponent = true;    // にせの相手を出す
    [SerializeField] private float editorFakeDelay = 2f;        // にせの相手が入ってくるまでの秒数
    [SerializeField] private string editorFakeEquip = "3,5,0,0,203,0,0,0";  // にせの相手の装備（Equipment の 0〜7）
    [SerializeField] private int editorFakeKpm = 120;
    [SerializeField] private EditorFakeResult editorFakeResult = EditorFakeResult.Random;  // にせの相手の結果（順位の確認用）
    [SerializeField] private bool editorFakeFalls = false;      // にせの相手のペースを 20・35・50 秒で急に落とす（こける確認用）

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

    /// <summary>相手の席（自分は入らない）。</summary>
    public IEnumerable<SeatInfo> Seats => seats.Values;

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

    // ---- SendMessage で届く JSON の形 ----
    [Serializable] private class RoomMsg { public string code; public int seat; public string odai; public bool host; public bool rejoin; }
    [Serializable] private class SeatMsg { public int seat; public string e; public int k; }
    [Serializable] private class StartMsg { public int seed; public int k; public int startInMs; }
    [Serializable] private class ProgressMsg { public int seat; public int c; }
    [Serializable] private class FinalMsg { public int seat; public int c; public int x; }
    [Serializable] private class SeatOnlyMsg { public int seat; }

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

    /// <summary>へやを作る。odaiName は TextCustom のファイル名（例 "country"）。</summary>
    public void CreateRoom(string code, string odaiName)
    {
        string odai = OdaiPrefix + odaiName;
        Debug.Log($"OnlineRace: へやを作ります（あいことば={code}、お題={odai}）。");
        ResetRoom();
#if UNITY_WEBGL && !UNITY_EDITOR
        RaceCreateRoomJslib(code, odai, MyEquip(), MyKpm());
#else
        StartCoroutine(EditorCreate(code, odai));
#endif
    }

    /// <summary>へやに入る。</summary>
    public void JoinRoom(string code)
    {
        Debug.Log($"OnlineRace: へやに入ります（あいことば={code}）。");
        ResetRoom();    // 席の知らせは入室の知らせより先に届くことがあるので、ここで前のへやの情報を消す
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
        StartCoroutine(EditorInvoke(0.1f, () => OnRaceLeft("")));
#endif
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
        Error?.Invoke(code);
    }

    public void OnRaceCreated(string json)
    {
        RoomMsg m = Parse<RoomMsg>(json);
        if (m == null) return;
        EnterRoom(m.code, m.seat, true, m.odai);
    }

    public void OnRaceJoined(string json)
    {
        RoomMsg m = Parse<RoomMsg>(json);
        if (m == null) return;
        EnterRoom(m.code, m.seat, m.host, m.odai);
    }

    private void EnterRoom(string code, int seat, bool host, string odai)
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

    // ============================================================
    // エディタ用の「にせの相手」
    // ============================================================
#if !(UNITY_WEBGL && !UNITY_EDITOR)
    private IEnumerator EditorInvoke(float delay, Action action)
    {
        yield return new WaitForSecondsRealtime(delay);
        action();
    }

    private IEnumerator EditorCreate(string code, string odai)
    {
        yield return new WaitForSecondsRealtime(0.3f);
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

    [ContextMenu("にせの主催者がスタートする（へやに はいったとき）")]
    private void EditorFakeHostStart()
    {
        if (!InRoom || IsHost || Started) return;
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

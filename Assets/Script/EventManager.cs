using System;
using System.Collections;
using System.Runtime.InteropServices;
using UnityEngine;

/// <summary>
/// イベント用ランキング（②端末）の通信の窓口。TitleScene に置き、シーンをまたいで残る。
/// 実際の通信と送り直しは index.html の JavaScript が行う（EventBridge.jslib 経由）。
/// 通行証（tok）は JavaScript だけが持ち、ここには来ない。
/// GameObject 名は JavaScript から SendMessage で呼ぶため「EventManager」に固定する。
/// エディタでは JavaScript を呼ばず、Inspector で選んだ「にせの返事」を少し待ってから返す。
/// </summary>
public class EventManager : MonoBehaviour
{
#if UNITY_WEBGL && !UNITY_EDITOR
    [DllImport("__Internal")] private static extern string EvGetPassJslib();
    [DllImport("__Internal")] private static extern void EvInfoJslib();
    [DllImport("__Internal")] private static extern void EvSubmitJslib(string div, string rid, int k, string e);
    [DllImport("__Internal")] private static extern void EvNameJslib(string div, string rid, string n, string c);
    [DllImport("__Internal")] private static extern void EvForgetPassJslib();
#endif

    public enum FakeInfo { Open, Closed, Ended, Pass, Offline }
    public enum FakeSubmit { Top10, Outside, Offline, Closed }

    // ---- 受け取る返事の形（index.html の evInfo / evSubmit の返事と合わせる） ----
    [Serializable] public class GhostRec { public int k; public string e; }
    [Serializable] public class GhostDiv { public GhostRec top; public GhostRec tenth; public int count; }
    [Serializable] public class GhostSet { public GhostDiv s; public GhostDiv h; public GhostDiv a; public GhostDiv o; }
    [Serializable]
    public class InfoMsg
    {
        public bool ok;
        public string code;     // ok が false のとき："pass"（通行証が無効）・"noevent"・"net"（つながらない）
        public string name;     // イベント名
        public string state;    // "open"・"late"・"closed"・"ended"
        public string label;    // 端末の名札
        public GhostSet ghosts;
        public long tot;        // みんなのたぷたぷの合計
        public int[] goals;     // 目標（昇順）
    }
    [Serializable]
    public class SubmitMsg
    {
        public bool ok;
        public string code;     // ok が false のとき："closed"・"ended"・"pass"・"bad"・"net"
        public string rid;
        public bool top10;
        public int rank;
        public int gap;
    }
    [Serializable] private class PassMsg { public string id; public string label; }

    [Header("エディタでの確認（WebGL のビルドでは使わない）")]
    [SerializeField] private bool editorEventMode = false;          // エディタでイベントモードにする
    [SerializeField] private string editorLabel = "1ばん";          // にせの端末の名札
    [SerializeField] private string editorEventName = "ねこたぷ たいかい";
    [SerializeField] private FakeInfo editorInfo = FakeInfo.Open;       // 受付の状態の返事
    [SerializeField] private FakeSubmit editorSubmit = FakeSubmit.Top10; // 記録の返事
    [SerializeField] private int editorRank = 3;                    // 返事が「10 位以内」のときの順位
    [SerializeField] private int editorGap = 25;                    // 返事が「10 位外」のときの「あと ○」
    [SerializeField] private float editorDelayMin = 0.5f;           // にせの返事までの秒数
    [SerializeField] private float editorDelayMax = 2f;
    [SerializeField] private int editorGhostCount = 10;             // 0 で「ゴーストは まだ いないよ」
    [SerializeField] private int editorGhostTopKpm = 220;
    [SerializeField] private string editorGhostTopEquip = "3,5,0,0,203,0,0,0";
    [SerializeField] private int editorGhostTenthKpm = 90;
    [SerializeField] private string editorGhostTenthEquip = "0,0,4,2,207,0,0,0";

    public static EventManager Instance { get; private set; }

    /// <summary>最後に届いた evInfo の返事（ゴーストに使う）。</summary>
    public InfoMsg Info { get; private set; }

    /// <summary>いま選んでいる部門（"s"：小学生、"h"：中学生・高校生、"a"：大人、"o"：シニア）。</summary>
    public string CurrentDiv { get; set; } = "s";

    public event Action<InfoMsg> InfoReceived;
    public event Action<SubmitMsg> SubmitReceived;

#if UNITY_EDITOR
    private string savedataBackup;      // エディタでは SaveData（アセット）を書き換えるので、終了時に戻す
#endif

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        gameObject.name = "EventManager";   // JS の SendMessage の宛先
        DontDestroyOnLoad(gameObject);
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

#if UNITY_EDITOR
    void OnApplicationQuit()
    {
        RestoreSaveData();
    }

    public void BackupSaveData(SaveData sd)
    {
        if (savedataBackup == null && sd != null) savedataBackup = JsonUtility.ToJson(sd);
    }

    private void RestoreSaveData()
    {
        if (savedataBackup == null) return;
        GameManager gm = FindObjectOfType<GameManager>();
        if (gm != null && gm.savedata != null) JsonUtility.FromJsonOverwrite(savedataBackup, gm.savedata);
        savedataBackup = null;
    }
#else
    public void BackupSaveData(SaveData sd) { }
#endif

    /// <summary>イベントの端末なら true（label に名札が入る）。</summary>
    public bool TryGetPass(out string label)
    {
        label = "";
#if UNITY_EDITOR
        if (editorEventMode)
        {
            label = editorLabel;
            return true;
        }
        return false;
#elif UNITY_WEBGL
        string json = EvGetPassJslib();
        if (string.IsNullOrEmpty(json)) return false;
        PassMsg p = JsonUtility.FromJson<PassMsg>(json);
        if (p == null || string.IsNullOrEmpty(p.id)) return false;
        label = p.label ?? "";
        return true;
#else
        return false;
#endif
    }

    /// <summary>イベントの端末か。</summary>
    public static bool IsEventDevice()
    {
        return Instance != null && Instance.TryGetPass(out _);
    }

    // ---- Unity → JavaScript ----

    /// <summary>受付の状態とゴースト用の記録を問い合わせる（返事は InfoReceived）。</summary>
    public void RequestInfo()
    {
#if UNITY_EDITOR
        StartCoroutine(FakeInfoRoutine());
#elif UNITY_WEBGL
        EvInfoJslib();
#endif
    }

    /// <summary>記録を送る（返事は SubmitReceived）。送れなかったときの送り直しは JavaScript が行う。</summary>
    public void Submit(string div, string rid, int kpm, string equip)
    {
#if UNITY_EDITOR
        StartCoroutine(FakeSubmitRoutine(rid));
#elif UNITY_WEBGL
        EvSubmitJslib(div, rid, kpm, equip);
#endif
    }

    /// <summary>名前を送る。記録が送れてから JavaScript が送る。school は学校の code（「その他」は OTHER、聞かないときは空）。</summary>
    public void SubmitName(string div, string rid, string name, string school = "")
    {
#if UNITY_EDITOR
        Debug.Log($"EventManager（エディタ）：名前を送ります div={div} rid={rid} name={name} school={school}");
#elif UNITY_WEBGL
        EvNameJslib(div, rid, name, school ?? "");
#endif
    }

    /// <summary>通行証が無効だったとき、端末の通行証を消す。</summary>
    public void ForgetPass()
    {
#if UNITY_EDITOR
        Debug.Log("EventManager（エディタ）：通行証を消します（にせ）");
        editorEventMode = false;
#elif UNITY_WEBGL
        EvForgetPassJslib();
#endif
    }

    // ---- JavaScript → Unity（SendMessage の宛先。名前は index.html と合わせる） ----

    public void OnEvInfo(string json)
    {
        InfoMsg msg = null;
        try { msg = JsonUtility.FromJson<InfoMsg>(json); }
        catch (Exception e) { Debug.LogWarning($"EventManager：evInfo の返事を読めません：{e.Message}"); }
        if (msg == null) msg = new InfoMsg { ok = false, code = "net" };
        if (msg.ok) Info = msg;
        InfoReceived?.Invoke(msg);
    }

    public void OnEvSubmit(string json)
    {
        SubmitMsg msg = null;
        try { msg = JsonUtility.FromJson<SubmitMsg>(json); }
        catch (Exception e) { Debug.LogWarning($"EventManager：evSubmit の返事を読めません：{e.Message}"); }
        if (msg == null) msg = new SubmitMsg { ok = false, code = "net" };
        SubmitReceived?.Invoke(msg);
    }

    public void OnEvName(string json)
    {
        Debug.Log($"EventManager：名前の返事 {json}");
    }

    // ---- エディタ用のにせの返事 ----

#if UNITY_EDITOR
    private IEnumerator FakeInfoRoutine()
    {
        yield return new WaitForSecondsRealtime(UnityEngine.Random.Range(editorDelayMin, editorDelayMax));
        InfoMsg msg;
        switch (editorInfo)
        {
            case FakeInfo.Pass:
                msg = new InfoMsg { ok = false, code = "pass" };
                break;
            case FakeInfo.Offline:
                msg = new InfoMsg { ok = false, code = "net" };
                break;
            default:
                string state = editorInfo == FakeInfo.Open ? "open" : (editorInfo == FakeInfo.Closed ? "closed" : "ended");
                GhostDiv div = new GhostDiv
                {
                    count = editorGhostCount,
                    top = new GhostRec { k = editorGhostTopKpm, e = editorGhostTopEquip },
                    tenth = new GhostRec { k = editorGhostTenthKpm, e = editorGhostTenthEquip },
                };
                if (editorGhostCount <= 0)
                {
                    div.top = new GhostRec();
                    div.tenth = new GhostRec();
                }
                msg = new InfoMsg
                {
                    ok = true, name = editorEventName, state = state, label = editorLabel,
                    ghosts = new GhostSet { s = div, h = div, a = div, o = div },
                    tot = 12345, goals = new[] { 10000, 50000, 100000 },
                };
                break;
        }
        OnEvInfo(JsonUtility.ToJson(msg));
    }

    private IEnumerator FakeSubmitRoutine(string rid)
    {
        if (editorSubmit == FakeSubmit.Offline) yield break;     // 返事が来ない（EventResult の 12 秒の待ちを確かめる）
        yield return new WaitForSecondsRealtime(UnityEngine.Random.Range(editorDelayMin, editorDelayMax));
        SubmitMsg msg;
        switch (editorSubmit)
        {
            case FakeSubmit.Top10:
                msg = new SubmitMsg { ok = true, rid = rid, top10 = true, rank = editorRank };
                break;
            case FakeSubmit.Outside:
                msg = new SubmitMsg { ok = true, rid = rid, top10 = false, gap = editorGap };
                break;
            default:
                msg = new SubmitMsg { ok = false, rid = rid, code = "closed" };
                break;
        }
        OnEvSubmit(JsonUtility.ToJson(msg));
    }
#endif
}

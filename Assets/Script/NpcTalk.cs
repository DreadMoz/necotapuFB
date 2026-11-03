using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// ワールドの NPC ねこが、プレイヤーが近づくとしゃべる（吹き出し SpeechBubble を使う）。
/// - セリフは Resources/NpcTalk.json。行を足すだけで増やせる（反映はビルドのとき）。
/// - 一定の間隔で、いちばん近い NPC との距離だけを見る（物理のトリガーは使わない）。
/// - 吹き出しは一度に 1 匹だけ。表示時間が過ぎるか、範囲を出るか、ウィンドウを開くと消える。
/// - セリフの順番は static で持つ（ワールドに戻っても続きから。保存はしない）。
/// </summary>
public class NpcTalk : MonoBehaviour
{
    [SerializeField] private GameManager gm;
    [SerializeField] private NpcManager npcManager;         // NPC の親（子が NPC ねこ）
    [SerializeField] private Transform player;
    [SerializeField] private SpeechBubble bubble;           // NPC 用の吹き出し（ひつじ用とは別に置く）
    [SerializeField] private Setting setting;               // 設定ウィンドウ
    [SerializeField] private CollectionMedal collection;    // コレクションウィンドウ
    [SerializeField] private RaceReception raceReception;   // 対戦の受付
    [SerializeField] private Player playerScript;           // ドアで移る途中の判定用

    [SerializeField] private float talkRange = 10f;         // しゃべりはじめる距離
    [SerializeField] private float checkInterval = 0.3f;    // 距離を見る間隔（秒）
    [SerializeField] private float showSeconds = 5f;        // 吹き出しを出している時間（秒）
    [SerializeField] private float cooldownSeconds = 3f;    // 消えたあと、次に出すまであける時間（秒）
    [SerializeField] private int starsLowLimit = 90;        // getTotalMedal がこの値より小さい子を starsLow にする
    [SerializeField, Range(0, 3)] private int conditionalEvery = 3;  // 何回に 1 回、条件付きのセリフにするか（0 で条件付きなし）

    private const string ResourcePath = "NpcTalk";

    [System.Serializable] private class TalkGroup { public string memo; public string when; public string[] lines; }
    [System.Serializable] private class TalkFile { public TalkGroup[] talks; }

    // 順番は static（シーンをまたいで続きから）。ブラウザを閉じたらやり直し
    private class Deck
    {
        public List<string> all = new List<string>();
        public List<string> order = new List<string>();
        public int pos = 0;
        public string last;
    }
    private static readonly Deck alwaysDeck = new Deck();
    private static readonly Dictionary<string, Deck> condDecks = new Dictionary<string, Deck>();
    private static int talkCount = 0;
    private static bool loaded = false;

    private Transform speaker;
    private float nextCheck;
    private float hideAt;
    private float readyAt;

    void Start()
    {
        Load();
    }

    // JSON を読む。読めなければ LogError を出して何もしゃべらない
    private void Load()
    {
        if (loaded) return;
        loaded = true;
        TextAsset ta = Resources.Load<TextAsset>(ResourcePath);
        if (ta == null)
        {
            Debug.LogError("NpcTalk: Resources/NpcTalk.json が見つかりません。NPC はしゃべりません。");
            return;
        }
        TalkFile file;
        try { file = JsonUtility.FromJson<TalkFile>(ta.text); }
        catch (System.Exception e)
        {
            Debug.LogError("NpcTalk: NpcTalk.json を読めません。NPC はしゃべりません。 " + e.Message);
            return;
        }
        if (file == null || file.talks == null)
        {
            Debug.LogError("NpcTalk: NpcTalk.json に talks がありません。NPC はしゃべりません。");
            return;
        }
        foreach (var g in file.talks)
        {
            if (g == null || g.lines == null || g.lines.Length == 0) continue;
            if (!IsKnownWhen(g.when))
            {
                Debug.LogWarning($"NpcTalk: 知らない when「{g.when}」のグループ「{g.memo}」は使いません。");
                continue;
            }
            Deck deck;
            if (g.when == "always") deck = alwaysDeck;
            else
            {
                if (!condDecks.TryGetValue(g.when, out deck)) { deck = new Deck(); condDecks[g.when] = deck; }
            }
            foreach (var line in g.lines)
            {
                if (!string.IsNullOrEmpty(line)) deck.all.Add(line);
            }
        }
    }

    // ===== 条件（when）はここ 1 か所にまとめる。新しい条件を足すときは、この 2 つの関数に同じ名前を足す =====
    private static bool IsKnownWhen(string when)
    {
        switch (when)
        {
            case "always":
            case "ghostOff":
            case "mailOff":
            case "notGuest":
            case "starsLow":
                return true;
        }
        return false;
    }

    private bool Matches(string when)
    {
        switch (when)
        {
            case "always": return true;
            case "ghostOff": return gm.savedata.Settings[se.Ghost] == 0;
            case "mailOff": return gm.savedata.Settings[se.MailChar] == 0 && !GameManager.guestMode;
            case "notGuest": return !GameManager.guestMode;
            case "starsLow": return gm.savedata.getTotalMedal() < starsLowLimit;
        }
        return false;
    }
    // ===== 条件ここまで =====

    void Update()
    {
        if (bubble == null || player == null || npcManager == null || gm == null) return;

        // NPC が作り直されて消えたら、吹き出しも消す
        if (speaker == null && bubble.IsShown) Hide();

        if (Time.time < nextCheck) return;
        nextCheck = Time.time + checkInterval;

        if (IsBusy())
        {
            if (speaker != null || bubble.IsShown) Hide(false);
            return;
        }

        if (speaker != null)
        {
            bool timeUp = Time.time >= hideAt;
            bool outOfRange = Distance(speaker) > talkRange;
            if (timeUp || outOfRange) Hide();
            return;
        }

        if (Time.time < readyAt) return;
        Transform nearest = FindNearest();
        if (nearest == null) return;
        string text = NextLine();
        if (string.IsNullOrEmpty(text)) return;
        speaker = nearest;
        hideAt = Time.time + showSeconds;
        bubble.Show(speaker, text.Replace(" / ", "\n"));
    }

    private void Hide(bool cooldown = true)
    {
        speaker = null;
        if (bubble != null) bubble.Hide();
        if (cooldown) readyAt = Time.time + cooldownSeconds;
    }

    // ウィンドウを開いている間と、ドアで移る間は出さない
    private bool IsBusy()
    {
        if (gm.getWindowOpen()) return true;                                  // インベントリ・ランキング（ショップ含む）
        if (gm.shopRoom != null && gm.shopRoom.activeSelf) return true;
        if (setting != null && setting.IsWindowShown) return true;
        if (collection != null && collection.IsWindowShown) return true;
        if (raceReception != null && raceReception.IsOpen) return true;
        if (playerScript != null && playerScript.IsDoorTransition) return true;
        return false;
    }

    private float Distance(Transform t)
    {
        Vector3 d = t.position - player.position;
        d.y = 0f;
        return d.magnitude;
    }

    // 範囲の中でいちばん近い NPC（壊れた子は null になるので飛ばす）
    private Transform FindNearest()
    {
        Transform best = null;
        float bestDist = talkRange;
        foreach (Transform child in npcManager.transform)
        {
            if (child == null || !child.gameObject.activeInHierarchy) continue;
            float d = Distance(child);
            if (d <= bestDist) { best = child; bestDist = d; }
        }
        return best;
    }

    // 3 回に 1 回は条件付き（当てはまるものがなければ always）、残りは always
    private string NextLine()
    {
        talkCount++;
        if (conditionalEvery > 0 && talkCount % conditionalEvery == 0)
        {
            List<Deck> candidates = new List<Deck>();
            foreach (var kv in condDecks)
            {
                if (kv.Value.all.Count > 0 && Matches(kv.Key)) candidates.Add(kv.Value);
            }
            if (candidates.Count > 0)
            {
                // 当てはまる条件の全セリフを 1 つの山として、順番に出す
                return DrawFromGroups(candidates);
            }
        }
        return Draw(alwaysDeck);
    }

    // 山から 1 つ出す。全部言い終えるまで同じセリフを出さない。一巡したらシャッフルし直す
    private static string Draw(Deck d)
    {
        if (d.all.Count == 0) return null;
        if (d.pos >= d.order.Count)
        {
            d.order = new List<string>(d.all);
            Shuffle(d.order);
            // 次の最初が前回の最後と同じにならないようにする
            if (d.order.Count > 1 && d.order[0] == d.last)
            {
                int j = Random.Range(1, d.order.Count);
                string t = d.order[0]; d.order[0] = d.order[j]; d.order[j] = t;
            }
            d.pos = 0;
        }
        string line = d.order[d.pos++];
        d.last = line;
        return line;
    }

    // 条件付きは、当てはまる山を順に回す（条件が変わっても、各山の進み具合は保たれる）
    private static int groupCursor = 0;
    private static string DrawFromGroups(List<Deck> decks)
    {
        Deck d = decks[groupCursor % decks.Count];
        groupCursor++;
        return Draw(d);
    }

    private static void Shuffle(List<string> list)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = Random.Range(0, i + 1);
            string t = list[i]; list[i] = list[j]; list[j] = t;
        }
    }
}

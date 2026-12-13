using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// レース（②）の子どもの画面で、自分のねこの奥を走るダミーのねこを出す係。
/// - 出すのはレースの子どもだけ（ふだんのタイピング・ゴースト・対戦・レースの主催者では何もしない）。
/// - 見た目：手元のランキング（savedata.ExRankings）から Kpm が自分に近いねこを選び、その装備を使う（自分は選ばない・同じねこを重ねない）。
///   足りないとき・ランキングがないときは、固定の装備（体はいろいろ、手はフォーク・肉・魚）を使う。名前は出さない。
///   ランキングの読み直しや、ほかの子の情報の受信はしない（通信は増えない）。
/// - 動き：自分のねこには合わせない。ねこごとに「自分の Kpm × kpmRatioMin〜kpmRatioMax」の速さを決め、波のある動きで走る。
///   自分が調子よく打てば追い越せる。打つのが止まると離れていく。
/// - ねこごとに、1 回のレースで fallCountMin〜fallCountMax 回、ランダムな時刻にこける。こけたあとは少し止まって歩き、また走る。
/// - 実際の順位は反映しない。
/// - 出すのはカウントダウンから時間切れまで。待合室・結果画面では非表示で、毎フレームの処理もしない。
/// - 見え方：ゴーストと同じ半透明で、影は出さない。自分のねこより小さくし、1 匹ずつ右上の奥へずらして重ならないようにする。
///   半透明のマテリアルは元のマテリアルごとに 1 つだけ作り、ダミーどうしで共有する（子どもの PC で重くならないように）。
/// </summary>
public class RaceDummyCats : MonoBehaviour
{
    [SerializeField] private TypingSoft typingSoft;
    [SerializeField] private GameManager gm;
    [SerializeField] private GameObject catPrefab;      // ダミーのねこ（typeNeco のプレハブ）
    [SerializeField] private Camera targetCamera;       // タイピング画面のカメラ（奥の向きを決める）

    [SerializeField] private Material ghostMaterial;    // 半透明用のマテリアル（GhostFade）

    [Header("数と見え方")]
    [SerializeField] private int count = 6;                 // ダミーの数
    [SerializeField] private float catScale = 0.7f;         // ダミーの大きさ（自分のねこの大きさに掛ける）
    [SerializeField] private float alpha = 0.72f;           // 不透明度
    [SerializeField] private float sideStep = 1f;           // 1 匹ごとに右へずらす量
    [SerializeField] private float depthStep = 3f;          // 1 匹ごとに奥へずらす量
    [SerializeField] private float heightStep = 1.8f;       // 1 匹ごとに上へずらす量

    [Header("動き")]
    [SerializeField] private float kpmRatioMin = 0.7f;      // ダミーの速さ（自分の Kpm の何倍か）の最小
    [SerializeField] private float kpmRatioMax = 1.1f;      // 同じく最大
    [SerializeField] private float paceWander = 0.25f;      // 走っている間の速さの増減（ねこごとに別々の波）
    [SerializeField] private float paceWaveSpeed = 0.15f;   // 波の速さ（大きいほど速く変わる）
    [SerializeField] private int defaultKpm = 60;           // 自分の Kpm がないときの ふだんの速さ

    [Header("こける")]
    [SerializeField] private int fallCountMin = 1;          // 1 回のレースでこける最小の回数
    [SerializeField] private int fallCountMax = 4;          // 同じく最大
    [SerializeField] private float fallFirstTime = 8f;      // 走り始めてから、こけ始めるまでの秒数
    [SerializeField] private float fallLastTime = 52f;      // これより後はこけない
    [SerializeField] private float fallGap = 8f;            // 同じねこがこける最短の間隔
    [SerializeField] private string[] fallStateNames = { "Damage", "DieA", "DieB" };    // つまずく・こける・おもいっきりこける
    [SerializeField] private float[] fallDurations = { 1f, 2f, 2.5f };                  // それぞれ止まっている秒数
    [SerializeField] private float afterFallSpeed = 0.4f;   // こけたあとの速さ（ふだんの何倍か）
    [SerializeField] private float afterFallTime = 3f;      // こけたあと、遅い速さが続く秒数

    [Header("アニメ（主人公と同じく段階で上がる。速さの比＝ダミーの今の速さ ÷ 自分のふだんの速さ）")]
    [SerializeField] private float[] stageRatios = { 0.6f, 0.7f, 0.85f, 1f, 1.15f, 1.3f };  // 段階が 1 つ上がる速さの比（Stages より 1 つ少ない）
    [SerializeField] private float animHoldMin = 1f;        // アニメを切り替えたあと、次に切り替えるまでの最短の秒数（ねこごとに変える）
    [SerializeField] private float animHoldMax = 2.5f;      // 同じく最長
    [SerializeField] private float kamaeDelayMax = 0.6f;    // カウントダウンで構えるまでの遅れ（0〜この秒数でばらす）

#if UNITY_EDITOR
    [Header("エディタだけ")]
    [SerializeField] private bool editorUseTestRankings = true;     // ランキングに自分がいないとき、テスト用のランキング（5 匹）を使う。外すと「ランキングなし」を試せる
#endif

    // 固定の装備（ランキングが足りないとき）
    private static readonly int[] FallbackBodies = { 201, 202, 203, 204, 205, 206, 207, 208, 209 };
    private static readonly int[] FallbackHands = { 1, 2, 3, 0 };   // フォーク・干し魚・肉・なし

    private const int AnimAlert = 3;
    private static readonly string[] AnimStateNames = { "Walk", "Move", "Run", "Alert" };
    // 段階：アニメ（0 歩く・1 走る・2 全力）と再生速度
    private static readonly int[] StageAnims = { 0, 0, 1, 1, 2, 2, 2 };
    private static readonly float[] StageSpeeds = { 1f, 2f, 1f, 2f, 1f, 2f, 3f };
    private static readonly string[] AnimSpeedParams = { "walkSpeed", "moveSpeed", "runSpeed" };

    private class Dummy
    {
        public GameObject obj;
        public Animator animator;
        public float noiseSeed;
        public float rate;          // ゆらぎの速さの倍率
        public float paceScale;     // 進む速さ（自分の Kpm の何倍か）
        public float animHold;      // アニメを保つ最短の秒数
        public int place;           // 自分のねこから何番目の位置か（1〜）
        public float keys;          // 今の打鍵数（表示用）
        public float speed;         // 今の速さ（打鍵数／秒、なめらかにしたもの）
        public int animState = -1;
        public int stage = -1;      // 今のアニメの段階（-1 ならまだ）
        public float animChangedAt = -999f;
        public float kamaeAt = -1f; // この時刻に構える（-1 なし）
        public List<float> falls = new List<float>();   // こける時刻（走り始めからの秒数）
        public float fallUntil = -1f;   // この時刻まで止まっている（走り始めからの秒数）
        public float slowUntil = -1f;   // この時刻まで遅い
    }

    private readonly List<Dummy> dummies = new List<Dummy>();
    private readonly Dictionary<Material, Material> fadeMaterials = new Dictionary<Material, Material>();    // 元のマテリアル → 半透明用
    private bool active = false;        // カウントダウンから時間切れまで
    private bool running = false;       // 走っている
    private float pace = 1f;            // 自分のふだんの速さ（打鍵数／秒）
    private float runStartedAt;

    void Start()
    {
        if (!GameManager.isOnlineRace) return;
        OnlineRace race = OnlineRace.Instance;
        if (race == null || !race.IsRaceRoom || race.IsHost) return;     // レースの子どもだけ
        if (typingSoft == null || catPrefab == null)
        {
            Debug.LogWarning("RaceDummyCats: TypingSoft またはねこのプレハブが設定されていないため、ダミーを出しません。");
            return;
        }
        if (gm == null) gm = FindObjectOfType<GameManager>();
        if (targetCamera == null) targetCamera = Camera.main;

        typingSoft.OnlineCountdownStarted += OnCountdownStarted;
        typingSoft.OnlineRunStarted += OnRunStarted;
        typingSoft.OnlineRunFinished += OnRunFinished;
        CreateDummies();
    }

    void OnDestroy()
    {
        foreach (Material fade in fadeMaterials.Values) Destroy(fade);
        if (typingSoft != null)
        {
            typingSoft.OnlineCountdownStarted -= OnCountdownStarted;
            typingSoft.OnlineRunStarted -= OnRunStarted;
            typingSoft.OnlineRunFinished -= OnRunFinished;
        }
    }

    // ============================================================
    // 作る（待合室の間に作って隠しておく）
    // ============================================================

    private void CreateDummies()
    {
        int n = Mathf.Max(0, count);
        if (n == 0) return;
        List<ExRank> looks = ChooseLooks(n, out int fromRanking);

        if (ghostMaterial == null) Debug.LogWarning("RaceDummyCats: 半透明用のマテリアルが設定されていないため、半透明にしません。");
        // 位置は毎回まぜる（打鍵数の前後と、画面の並びが揃いすぎないように）
        List<int> places = Enumerable.Range(1, n).OrderBy(_ => Random.value).ToList();
        for (int i = 0; i < n; i++)
        {
            var d = new Dummy
            {
                noiseSeed = Random.Range(0f, 100f),
                rate = Random.Range(0.6f, 1.6f),
                paceScale = Random.Range(kpmRatioMin, kpmRatioMax),
                animHold = Random.Range(animHoldMin, animHoldMax),
                place = places[i],
            };
            d.obj = Instantiate(catPrefab);
            d.obj.name = $"RaceDummyCat{i + 1}";
            // プレハブの大きさではなく、画面の自分のねこの大きさに合わせる
            Transform player = typingSoft.PlayerTransform;
            Vector3 baseScale = (player != null) ? player.lossyScale : catPrefab.transform.localScale;
            d.obj.transform.localScale = baseScale * catScale;
            d.obj.SetActive(true);      // ChibiCat の Awake を先に実行させる
            d.animator = d.obj.GetComponentInChildren<Animator>(true);
            ApplyLook(d.obj, looks[i]);
            d.obj.SetActive(false);
            dummies.Add(d);
        }
        Debug.Log($"RaceDummyCats: ダミーのねこを {n} 匹用意しました（ランキングの装備 {fromRanking} 匹、固定の装備 {n - fromRanking} 匹）。");
    }

    // 見た目を選ぶ：ランキングで Kpm が自分に近いねこから順に（自分と同じねこの重なりは除く）。足りない分は固定の装備
    private List<ExRank> ChooseLooks(int n, out int fromRanking)
    {
        var looks = new List<ExRank>();
        foreach (ExRank r in NearRankings(n)) looks.Add(r);
        fromRanking = looks.Count;

        // 固定の装備：体は重ならないように混ぜ、手はフォーク・肉・魚を順に
        var bodies = FallbackBodies.OrderBy(_ => Random.value).ToList();
        int k = 0;
        while (looks.Count < n)
        {
            looks.Add(new ExRank
            {
                CatBody = bodies[k % bodies.Count],
                RightHand = FallbackHands[k % FallbackHands.Length],
            });
            k++;
        }
        // どの位置（前・後ろ）にどのねこが来るかは毎回まぜる
        return looks.OrderBy(_ => Random.value).ToList();
    }

    // 手元のランキングから、Kpm が自分に近い順に n 匹まで（自分・同じねこ・Kpm のないねこは除く）
    private List<ExRank> NearRankings(int n)
    {
        var result = new List<ExRank>();
        if (GameManager.guestMode || gm == null || gm.savedata == null) return result;
        List<ExRank> rankings = gm.savedata.ExRankings;
        string myUid = gm.savedata.Uid;
        int myKpm = gm.savedata.Status[st.Kpm];

#if UNITY_EDITOR
        // エディタではランキングが届かないので、GhostRunner と同じテスト用ランキングを使う（WebGL ビルドには含まれない）
        if (editorUseTestRankings && (rankings == null || !rankings.Any(r => r != null && r.Uid == myUid)))
        {
            rankings = GhostRunner.CreateEditorTestRankings(myUid, myKpm);
            Debug.Log("RaceDummyCats: エディタ用のテストランキングを使用します。");
        }
#endif
        if (rankings == null) return result;

        var used = new HashSet<string>();
        foreach (ExRank r in rankings
            .Where(r => r != null && r.Kpm > 0 && !string.IsNullOrEmpty(r.Uid) && r.Uid != myUid)
            .OrderBy(r => Mathf.Abs(r.Kpm - myKpm)))
        {
            if (!used.Add(r.Uid)) continue;
            result.Add(r);
            if (result.Count >= n) break;
        }
        return result;
    }

    // 装備を反映し、半透明にする。名前は出さない
    private void ApplyLook(GameObject cat, ExRank look)
    {
        var chibiCat = cat.GetComponentInChildren<ChibiCat>(true);
        if (chibiCat != null && look != null)
        {
            chibiCat.setChara(look.CatBody);
            int bagItem = (look.BackpackType == 25) ? 0x10 : 0;
            chibiCat.changeEquipHands(look.RightHand, look.LeftHand, bagItem);
            chibiCat.changeEquipHead(look.Head);
            chibiCat.changeEquipGlasses(look.Glasses);
        }
        foreach (var text in cat.GetComponentsInChildren<TMP_Text>(true))
        {
            text.text = "";
        }
        // 非表示の装備も、あとで表示されたときのために差し替えておく
        foreach (var rend in cat.GetComponentsInChildren<Renderer>(true))
        {
            if (!(rend is MeshRenderer || rend is SkinnedMeshRenderer)) continue;
            if (rend.GetComponent<TMP_Text>() != null) continue;    // 3D 文字は対象外
            rend.shadowCastingMode = ShadowCastingMode.Off;
            rend.receiveShadows = false;
            if (ghostMaterial == null) continue;
            Material[] originals = rend.sharedMaterials;
            Material[] replaced = new Material[originals.Length];
            for (int i = 0; i < originals.Length; i++) replaced[i] = FadeMaterial(originals[i]);
            rend.sharedMaterials = replaced;
        }
    }

    // 元のマテリアルごとに 1 つだけ半透明用を作る
    private Material FadeMaterial(Material original)
    {
        if (original == null) return null;
        if (!fadeMaterials.TryGetValue(original, out Material fade))
        {
            fade = GhostRunner.BuildGhostMaterial(ghostMaterial, original, alpha);
            fadeMaterials[original] = fade;
        }
        return fade;
    }

    // ============================================================
    // 出す・走る・隠す
    // ============================================================

    private void OnCountdownStarted()
    {
        if (dummies.Count == 0) return;
        pace = Mathf.Max(1, CourseKpm()) / 60f;
        active = true;
        running = false;
        foreach (var d in dummies)
        {
            d.keys = 0f;
            d.speed = 0f;
            d.animState = -1;
            d.stage = -1;
            d.obj.SetActive(true);
            d.kamaeAt = Time.time + Random.Range(0f, kamaeDelayMax);    // 少しずつ遅れて構える
        }
        PlaceAll();
    }

    private void OnRunStarted()
    {
        if (!active) return;
        running = true;
        runStartedAt = Time.time;
        foreach (var d in dummies)
        {
            d.kamaeAt = -1f;
            d.stage = 2;
            PlayAnim(d, StageAnims[2], 0.25f);     // 構えから走り出す
            d.animator?.SetFloat(AnimSpeedParams[StageAnims[2]], StageSpeeds[2]);
            ChooseFalls(d);
        }
    }

    private void OnRunFinished()
    {
        if (!active) return;
        active = false;
        running = false;
        foreach (var d in dummies) d.obj.SetActive(false);
    }

    // コースの基準と同じ Kpm（へやに入ったときの自分の Kpm）
    private int CourseKpm()
    {
        int kpm = (OnlineRace.Instance != null) ? OnlineRace.Instance.RaceCourseKpm : 0;
        if (kpm <= 0 && gm != null && gm.savedata != null) kpm = gm.savedata.Status[st.Kpm];
        return (kpm > 0) ? kpm : defaultKpm;
    }

    void Update()
    {
        if (!active) return;

        if (!running)
        {
            // カウントダウン中：順に構える
            foreach (var d in dummies)
            {
                if (d.kamaeAt > 0f && Time.time >= d.kamaeAt)
                {
                    d.kamaeAt = -1f;
                    PlayAnim(d, AnimAlert, 0.25f);
                }
            }
            return;
        }

        float dt = Time.deltaTime;
        if (dt <= 0f) return;
        float time = Time.time - runStartedAt;
        foreach (var d in dummies)
        {
            if (UpdateFall(d, time)) continue;

            // 自分のねことは関係なく、ねこごとの速さと波で進む
            float wave = Mathf.PerlinNoise(d.noiseSeed, time * paceWaveSpeed * d.rate) * 2f - 1f;
            float rate = (time < d.slowUntil) ? afterFallSpeed : d.paceScale * (1f + wave * paceWander);
            float next = d.keys + pace * rate * dt;

            float speedNow = (next - d.keys) / dt;
            d.speed = Mathf.Lerp(d.speed, speedNow, 1f - Mathf.Exp(-dt / 0.5f));
            d.keys = next;
            UpdateAnim(d, d.speed / pace);
        }
    }

    void LateUpdate()
    {
        if (active) PlaceAll();
    }

    // 自分のねこと同じコースの上を、ダミーの打鍵数で進む。カメラから見て自分のねこの奥に並べる
    private void PlaceAll()
    {
        Transform player = typingSoft.PlayerTransform;
        if (player == null) return;
        TypingCourse course = typingSoft.Course;

        Vector3 away = Vector3.forward;
        if (targetCamera != null)
        {
            away = player.position - targetCamera.transform.position;
            away.y = 0f;
            away = (away.sqrMagnitude > 0.0001f) ? away.normalized : Vector3.forward;
        }
        foreach (var d in dummies)
        {
            Vector3 pos = player.position;
            if (course != null) pos.x = course.XAt(d.keys);
            pos += Vector3.right * sideStep * d.place + away * depthStep * d.place + Vector3.up * heightStep * d.place;
            d.obj.transform.position = pos;
            d.obj.transform.rotation = player.rotation;
        }
    }

    // ============================================================
    // こける（実際の順位には関係しない）
    // ============================================================

    // ねこごとに、こける回数と時刻を決める
    private void ChooseFalls(Dummy d)
    {
        d.falls.Clear();
        d.fallUntil = -1f;
        d.slowUntil = -1f;
        int n = Random.Range(fallCountMin, Mathf.Max(fallCountMin, fallCountMax) + 1);
        for (int tries = 0; tries < 100 && d.falls.Count < n; tries++)
        {
            float t = Random.Range(fallFirstTime, fallLastTime);
            if (d.falls.All(other => Mathf.Abs(other - t) >= fallGap)) d.falls.Add(t);
        }
        d.falls.Sort();
    }

    // こけている間は true を返す（位置を止める）
    private bool UpdateFall(Dummy d, float time)
    {
        if (d.fallUntil > 0f)
        {
            if (time < d.fallUntil) return true;
            d.fallUntil = -1f;
            d.slowUntil = time + afterFallTime;
            d.speed = pace * afterFallSpeed;
            d.stage = 0;
            PlayAnim(d, StageAnims[0], 0.25f);      // 起き上がって歩く
            d.animator?.SetFloat(AnimSpeedParams[StageAnims[0]], StageSpeeds[0]);
            return false;
        }
        if (d.falls.Count == 0 || time < d.falls[0] || fallStateNames.Length == 0) return false;

        d.falls.RemoveAt(0);
        // こけるときは思いっきり（die1・die2 と同じ DieA・DieB。つまずく Damage は使わない）
        int kind = Random.Range(Mathf.Min(1, fallStateNames.Length - 1), fallStateNames.Length);
        d.fallUntil = time + ((kind < fallDurations.Length) ? fallDurations[kind] : 1f);
        d.speed = 0f;
        if (d.animator != null && d.animator.isActiveAndEnabled)
        {
            d.animator.SetBool("walk", false);
            d.animator.SetBool("move", false);
            d.animator.SetBool("run", false);
            d.animator.CrossFadeInFixedTime(fallStateNames[kind], 0.1f, 0);
            d.animChangedAt = Time.time;
        }
        return true;
    }

    // ============================================================
    // アニメ
    // ============================================================

    private void UpdateAnim(Dummy d, float ratio)
    {
        if (d.animator == null || !d.animator.isActiveAndEnabled) return;
        int wanted = 0;
        while (wanted < StageAnims.Length - 1 && wanted < stageRatios.Length && ratio >= stageRatios[wanted]) wanted++;
        if (wanted == d.stage || Time.time - d.animChangedAt < d.animHold) return;

        // 主人公のように 1 段ずつ上がり下がりする
        d.stage = (d.stage < 0) ? wanted : d.stage + ((wanted > d.stage) ? 1 : -1);
        int anim = StageAnims[d.stage];
        if (anim != d.animState) PlayAnim(d, anim, 0.25f);
        else d.animChangedAt = Time.time;
        d.animator.SetFloat(AnimSpeedParams[anim], StageSpeeds[d.stage]);
    }

    // Animator の遷移を通らず、直接そのアニメへ切り替える（GhostRunner と同じ）
    private void PlayAnim(Dummy d, int state, float fade)
    {
        if (d.animator == null || !d.animator.isActiveAndEnabled) return;
        d.animator.SetBool("walk", false);
        d.animator.SetBool("move", false);
        d.animator.SetBool("run", false);
        d.animator.CrossFadeInFixedTime(AnimStateNames[state], fade, 0);
        d.animState = state;
        d.animChangedAt = Time.time;
    }
}

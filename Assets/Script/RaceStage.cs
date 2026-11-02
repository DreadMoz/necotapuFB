using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// タイピング画面（typingStage）のネット対戦（B）用の表示係。
/// ①-2a では待合室だけを受け持つ：「まってね」の表示、相手のねこを奥に立たせる、切れた相手を消す、
/// へやが消えたら闘技場前に戻る。スタート・進み具合・順位は ①-2b・①-2c で足す。
/// ふだんのタイピング（GameManager.isOnlineRace が false）では何もしない。
/// </summary>
public class RaceStage : MonoBehaviour
{
    [SerializeField] private TypingSoft typingSoft;
    [SerializeField] private GhostRunner[] opponentRunners;     // 相手のねこの表示係（3 匹対戦の相手 2 匹分）
    [SerializeField] private TMP_Text waitText;                 // 「まってね」の表示
    [SerializeField] private float closedReturnDelay = 3f;      // へやが消えてから闘技場前に戻るまでの秒数

    private readonly Dictionary<int, GhostRunner> runnerBySeat = new Dictionary<int, GhostRunner>();
    private OnlineRace race;
    private bool closing = false;

    void Start()
    {
        if (!GameManager.isOnlineRace)
        {
            SetWaitText(null);
            return;
        }
        race = OnlineRace.Instance;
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
        UpdateWaitText();
    }

    void OnDestroy()
    {
        if (race == null) return;
        race.SeatChanged -= OnSeatChanged;
        race.SeatGone -= OnSeatGone;
        race.SeatBack -= OnSeatBack;
        race.Closed -= OnClosed;
    }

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
        if (closing) return;
        closing = true;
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

    private void UpdateWaitText()
    {
        if (closing || race == null) return;
        string text = $"あいことば {race.Code}\n{RaceMessages.Waiting}";
        SetWaitText(text);
    }

    private void SetWaitText(string text)
    {
        if (waitText == null) return;
        waitText.gameObject.SetActive(!string.IsNullOrEmpty(text));
        waitText.text = text ?? "";
    }
}

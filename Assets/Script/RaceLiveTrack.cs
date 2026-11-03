using UnityEngine;

/// <summary>
/// ネット対戦（B）の相手 1 匹の「5 秒ごとに届く数（正しく打った数）」から、表示用の打鍵数を作る補完係。
/// - 最後に分かった速さで進み続け、新しい数が届いたらなめらかに合わせる。
/// - 表示の数は後ろには戻さない（届いた数が表示より少ないときは、追いつくまで止まって待つ）。
/// - 結果が届いたら、その数に合わせて止まる。
/// - こけたとき（Hold）は、しばらく止まり、そのあと少し遅く進んでから、予想の位置へ追いつく。
/// 時刻はすべて「走り始めてからの秒数」。
/// </summary>
public class RaceLiveTrack
{
    private const float FollowRate = 1.5f;      // 予想の位置へ近づく強さ（1 秒あたり。大きいほど早く合わせる）
    private const float MaxAhead = 7f;          // 最後に届いてから、この秒数より先は予想で進めない（届かなくなったら止まる）
    private const float RateSmoothTime = 0.6f;  // アニメに使う速さをならす秒数（ちらつき防止）

    private readonly float averageRate;         // その子のふだんの速さ（1 秒あたりの打鍵数。Kpm から）
    private readonly float raceTime;
    private float lastTime = 0f;                // 最後に数が届いた時刻
    private float lastCount = 0f;               // 最後に届いた数
    private float rate;                         // 最後に分かった速さ（1 秒あたり）
    private bool hasFinal = false;
    private float finalCount = 0f;
    private float shown = 0f;                   // 表示している数
    private float shownRate = 0f;               // 表示の進む速さ（ならしたもの）
    private int sampleCount = 0;                // 届いた進み具合の数
    private float stopUntil = -1f;              // この時刻までは止まる（こけている）
    private float slowUntil = -1f;              // この時刻までは遅く進む（起き上がって歩いている）
    private float slowRate = 0f;                // 遅く進むときの速さの上限（1 秒あたり）

    /// <summary>表示用の打鍵数。</summary>
    public float Count => shown;

    /// <summary>今の速さ ÷ その子のふだんの速さ（アニメの歩く／走る／全力に使う）。</summary>
    public float PaceRatio => shownRate / averageRate;

    /// <summary>結果が届き、表示がその数に追いついた。</summary>
    public bool Finished => hasFinal && shown >= finalCount - 0.5f;

    /// <summary>最後に届いた数から求めた速さ ÷ その子のふだんの速さ（こけるかどうかに使う）。</summary>
    public float SampleRatio => rate / averageRate;

    /// <summary>届いた進み具合の数。</summary>
    public int SampleCount => sampleCount;

    public RaceLiveTrack(int kpm, float raceTime)
    {
        averageRate = Mathf.Max(kpm, 10) / 60f;     // Kpm が 0 の子も止まって見えないよう、下限を付ける
        rate = averageRate;                         // 最初の数が届くまでは、ふだんの速さで進む
        shownRate = averageRate;
        this.raceTime = raceTime;
    }

    /// <summary>進み具合が届いた。time は届いた時刻（走り始めてからの秒数）。</summary>
    public void AddSample(float time, int count)
    {
        float dt = time - lastTime;
        if (dt > 0.5f)
        {
            rate = Mathf.Max(0f, (count - lastCount) / dt);
        }
        lastTime = time;
        lastCount = Mathf.Max(lastCount, count);
        sampleCount++;
    }

    /// <summary>
    /// こけた。time から stopTime 秒は止まり、そのあと slowTime 秒は slowRatio（ふだんの何倍か）の速さまでで進む。
    /// </summary>
    public void Hold(float time, float stopTime, float slowTime, float slowRatio)
    {
        stopUntil = time + Mathf.Max(0f, stopTime);
        slowUntil = stopUntil + Mathf.Max(0f, slowTime);
        slowRate = averageRate * Mathf.Max(0f, slowRatio);
    }

    /// <summary>結果（最後の数）が届いた。</summary>
    public void SetFinal(int count)
    {
        hasFinal = true;
        finalCount = Mathf.Max(count, lastCount);
    }

    /// <summary>毎フレーム呼ぶ。time は今の時刻（走り始めてからの秒数）。</summary>
    public void Update(float time, float deltaTime)
    {
        if (deltaTime <= 0f) return;

        float target;
        if (hasFinal)
        {
            target = finalCount;
        }
        else
        {
            float ahead = Mathf.Clamp(Mathf.Min(time, raceTime) - lastTime, 0f, MaxAhead);
            target = lastCount + rate * ahead;
        }

        // 予想の位置へなめらかに近づく。後ろには戻さない
        float next = Mathf.Lerp(shown, target, 1f - Mathf.Exp(-FollowRate * deltaTime));
        next = Mathf.Max(shown, next);
        if (time < stopUntil) next = shown;                                                     // こけている間は止まる
        else if (time < slowUntil) next = Mathf.Min(next, shown + slowRate * deltaTime);        // 起き上がってしばらくは遅く進む
        float frameRate = (next - shown) / deltaTime;
        shown = next;
        shownRate = Mathf.Lerp(shownRate, frameRate, 1f - Mathf.Exp(-deltaTime / RateSmoothTime));
    }
}

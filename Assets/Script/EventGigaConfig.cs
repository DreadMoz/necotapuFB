using System;
using UnityEngine;

/// <summary>
/// なら共育フェス（イベント）の入口の「時期」を判断する。
/// 端末の時計（日本時間）だけで決め、通信はしない。
/// 時期：予告（〜1/29）・当日（1/30・31）・あと（2/1〜3/31）・おわり（4/1〜）。
/// </summary>
public static class EventGigaConfig
{
    public enum Phase { Preview, Day, After, Over }

    // 日付（日本時間）。ここだけ直せば時期が変わる
    public static readonly DateTime DayStart = new DateTime(2027, 1, 30);   // 当日の最初の日
    public static readonly DateTime AfterStart = new DateTime(2027, 2, 1);  // 当日が終わった次の日
    public static readonly DateTime OverStart = new DateTime(2027, 4, 1);   // この日からイベントねこは出さない

    public const string OfficialUrl = "https://nara-kyoiku-fes.org/";

    /// <summary>端末の時計（日本時間）から時期を返す。</summary>
    public static Phase GetPhase()
    {
        return GetPhase(NowJst());
    }

    public static Phase GetPhase(DateTime jst)
    {
        DateTime d = jst.Date;
        if (d < DayStart) return Phase.Preview;
        if (d < AfterStart) return Phase.Day;
        if (d < OverStart) return Phase.After;
        return Phase.Over;
    }

    /// <summary>
    /// 現在の時期。fixedPhase が -1 以外ならそれを返す（エディタの確認用）。
    /// ビルドでは固定を無視して、必ず端末の時計で決める。
    /// </summary>
    public static Phase Resolve(int fixedPhase)
    {
#if UNITY_EDITOR
        if (fixedPhase >= 0 && fixedPhase <= (int)Phase.Over) return (Phase)fixedPhase;
#endif
        return GetPhase();
    }

    private static DateTime NowJst()
    {
        return DateTime.UtcNow.AddHours(9);
    }
}

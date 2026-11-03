/// <summary>
/// ネット対戦（B）のエラーコードを、画面に出すやさしい文言に変える。
/// コードは netrace.js の OnRaceError と、Unity 側で決めたもの（badodai・closed など）。
/// 小学校低学年も使うため、漢字は使わない。
/// </summary>
public static class RaceMessages
{
    public static string Get(string code)
    {
        switch (code)
        {
            case "guest": return "ゲストでは あそべないよ。ログインしてね";
            case "limit": return "きょうの たいせんは おしまい。また あしたね";
            case "wait": return "すこし まってから つくってね";
            case "used": return "その あいことばは いま つかわれているよ";
            case "badcode": return "メ〜メ〜 すうじを 4つ いれてね";
            case "notfound": return "その あいことばの へやは ないよ";
            case "started": return "もう はじまっているよ";
            case "full": return "へやが いっぱいだよ";
            case "notenough": return "あいてが くるまで まってね（2ひき いないと はじめられないよ）";
            case "nothost": return "へやを つくった ひとが スタートするよ";
            case "busy": return "いま こんでいるよ。もういちど おしてね";
            case "offline": return "つながらなかったよ。もういちど ためしてね";
            case "denied": return "この へやには はいれないよ";
            case "load": return "じゅんびが できなかったよ。がめんを よみこみなおしてね";
            case "badodai": return "その おだいは つかえないよ";
            case "noodai": return "メ〜メ〜 おだいを えらんでね";
            case "closed": return "へやが なくなったよ";
            default: return "うまく いかなかったよ。もういちど ためしてね";
        }
    }

    public const string Connecting = "つないでいるよ…";
    public const string ChooseMode = "メ〜メ〜 ともだちとあそぶ へやをつくる？  それとも ともだちのつくった へやにはいる？";
    public const string InputCodeCreate = "タイピングの おだいをえらんでね。そして へやにはいる あいことばを きめてね（すうじ 4つ）";
    public const string InputCodeJoin = "ともだちの あいことばを いれてね（すうじ 4つ）";
    public const string Waiting = "まってね";
    public const string WaitFriend = "ともだちを まってね";
    public const string PressStart = "スタートを おしてね（スペースキーでも はじまるよ）";
    public const string Starting = "はじまるよ！";
    public const string ResultWaiting = "けっかを まってね…";
    public const string NoOpponentResult = "けっかが とどかなかったよ";

    /// <summary>結果画面の順位（例「2位 / 3匹」）。順位の表示だけは隊長の決定で漢字を使う。</summary>
    public static string Rank(int rank, int total)
    {
        return $"{rank}位 / {total}匹";
    }
}

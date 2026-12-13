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
            case "wait": return "へやを つくれるのは 1ぷんに 1かいだよ。1ぷん まってから もういちど つくってね";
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
            // レース（②）
            case "other": return "ほかの がめんで おなじ ひとが はいったよ";
            case "running": return "いま はしっているよ。おわるまで まってね";
            case "maxround": return "この へやで はしれるのは 10かい までだよ";
            case "racelimit": return "きょうの レースは おしまい。また あしたね";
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

    // ---- レース（②） ----
    public const string InputCodeCreateKind = "たいせんか レースを えらんでね。タイピングの おだいと、へやに はいる あいことばも きめてね（すうじ 4つ）";
    public const string WaitTeacher = "せんせいを まってね";
    public const string WaitNextRace = "つぎの レースを まってね";
    public const string RaceWaitEntrant = "ともだちが はいるのを まってね";
    public const string RaceNotEnough = "ともだちが はいってから スタートしてね";
    public const string RaceHostPressStart = "スタートを おしてね（スペースキーでも はじまるよ）";
    public const string RaceHostNext = "つぎの レースは スタートを おしてね";
    public const string RaceHostMax = "この へやの レースは おしまい";

    // ---- レースの観戦画面（②-4） ----
    public const string ViewPressStart = "「スタート」を おしてね（スペースキーでも はじまるよ）";
    public const string ViewPressAgain = "つぎの レースは「もういちど」を おしてね";
    public const string ViewWaitResult = "はしっているよ。けっかを まってね…";

    /// <summary>主催者の画面に大きく出す数字の上の小さな文字。</summary>
    public const string CodeLabel = "あいことば";

    /// <summary>観戦画面の上の行（例「さんか 38ひき」改行「3かいめ　ゴール 5 / 38匹　のこり 42びょう」）。あいことばは大きな表示に出すので、ここには入れない。</summary>
    public static string ViewHeader(int entrants, int round, int goals, int runners, int restSeconds)
    {
        string second = "";
        if (round > 0) second += $"{round}かいめ";
        if (runners > 0) second += $"　ゴール {goals} / {runners}匹";
        if (restSeconds >= 0) second += $"　のこり {restSeconds}びょう";
        string first = $"さんか {entrants}ひき";
        return string.IsNullOrEmpty(second) ? first : first + "\n" + second.TrimStart('　');
    }

    /// <summary>観戦画面のカウントダウン（例「スタートまで 8」）。</summary>
    public static string ViewCountdown(int seconds)
    {
        return $"スタートまで {seconds}";
    }

    /// <summary>上位 3 匹の発表（例「1位\n152たぷたぷ」）。順位の表示だけは隊長の決定で漢字を使う。</summary>
    public static string Podium(int rank, int count)
    {
        return $"{rank}位\n{count}たぷたぷ";
    }

    /// <summary>観戦画面の 3D のねこの数（例「表示ねこ 20匹」）。</summary>
    public static string ViewShowCount(int n)
    {
        return $"表示ねこ {n}匹";
    }

    /// <summary>前の回との差（例「さっきより +12たぷたぷ」）。</summary>
    public static string CountDiff(int diff)
    {
        if (diff == 0) return "さっきと おなじ";
        return (diff > 0) ? $"さっきより +{diff}たぷたぷ" : $"さっきより {diff}たぷたぷ";
    }

    /// <summary>主催者の仮の画面（②-4 の観戦画面までのあいだ）の表示。</summary>
    public static string RaceHostStatus(int entrants, int round, bool running, int finals)
    {
        string line = $"さんか {entrants}ひき";
        if (round > 0) line += running ? $"　{round}かいめ はしっているよ（ゴール {finals}ひき）" : $"　{round}かいめ おわり";
        return line;
    }

    /// <summary>結果画面の順位（例「2位 / 3匹」）。順位の表示だけは隊長の決定で漢字を使う。</summary>
    public static string Rank(int rank, int total)
    {
        return $"{rank}位 / {total}匹";
    }
}

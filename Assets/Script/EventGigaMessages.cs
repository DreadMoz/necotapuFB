/// <summary>
/// なら共育フェスの入口（イベントねこ）の文言。小学生が読むので、やさしい日本語にする。
/// </summary>
public static class EventGigaMessages
{
    public static string Get(EventGigaConfig.Phase phase)
    {
        switch (phase)
        {
            case EventGigaConfig.Phase.Preview:
                return "1月30・31日、なら共育フェスで ねこたぷの 大会が あるよ！\nきてくれたら この つのが もらえるよ";
            case EventGigaConfig.Phase.Day:
                return "かいじょうの モニタの すうじを いれてね";
            case EventGigaConfig.Phase.After:
                return "きてくれて ありがとう！\nカードを もらった人は ここで いれてね";
            default:
                return "";
        }
    }

    public const string ButtonInfo = "くわしく みる";
    public const string AfterInfo = "おうちの人と いっしょに きてね";   // 「くわしく みる」で公式サイトを開いたあと
    public const string ButtonJoin = "さんか";
    public const string ButtonCard = "カード";
    public const string ButtonBack = "もどる";
}

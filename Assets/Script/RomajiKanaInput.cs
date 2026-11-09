using System.Collections.Generic;
using System.Text;

/// <summary>
/// ローマ字入力をひらがなにする（イベントの名前入力用）。
/// 変換の表は、お題のローマ字の表（GenerateSentence.RomanTypeEntries）を逆にして作る。
/// 「nn」と「n＋子音」で「ん」、子音が 2 つ重なると「っ」、「-」で「ー」。
/// </summary>
public class RomajiKanaInput
{
    private static Dictionary<string, string> romanToKana;
    private static HashSet<string> prefixes;

    private readonly StringBuilder kana = new StringBuilder();
    private string pending = "";
    private readonly int maxLength;

    public RomajiKanaInput(int maxLength)
    {
        this.maxLength = maxLength;
        BuildTable();
    }

    /// <summary>確定したひらがな。</summary>
    public string Kana => kana.ToString();

    /// <summary>まだひらがなになっていないローマ字（「k」など）。</summary>
    public string Pending => pending;

    /// <summary>画面に出す文字（確定したひらがな＋途中のローマ字）。</summary>
    public string Display => kana.ToString() + pending;

    private static bool IsNameChar(char c)
    {
        return (c >= 'ぁ' && c <= 'ん') || c == 'ー';
    }

    private static void BuildTable()
    {
        if (romanToKana != null) return;
        romanToKana = new Dictionary<string, string>();
        prefixes = new HashSet<string>();
        foreach (var entry in GenerateSentence.RomanTypeEntries)
        {
            string k = entry.Key;
            if (k.Length == 0 || k.Length > 2) continue;
            bool ok = true;
            foreach (char c in k)
            {
                if (!IsNameChar(c)) ok = false;
            }
            if (!ok) continue;
            if (k.Length > 1 && (k[0] == 'ん' || k[0] == 'っ')) continue;   // 「んふ」などは使わない
            if (k == "っ" || k == "ー") continue;   // 「っ」は子音の重なり、「ー」は「-」で入れる
            foreach (string roman in entry.Value)
            {
                if (roman == "n") continue;         // 「n」だけで「ん」にすると「na」が打てない
                if (!romanToKana.ContainsKey(roman)) romanToKana[roman] = k;
                for (int i = 1; i < roman.Length; i++) prefixes.Add(roman.Substring(0, i));
            }
        }
        // 「ん」は「nn」で入れる。「n＋子音」は Add の中で扱う。「n」「nn」の途中も待てるようにする
        prefixes.Add("n");
    }

    private static bool IsVowel(char c)
    {
        return c == 'a' || c == 'i' || c == 'u' || c == 'e' || c == 'o';
    }

    private bool IsFull => kana.Length >= maxLength;

    /// <summary>1 文字の入力を受ける。使えない文字は無視する。</summary>
    public void Add(char c)
    {
        c = char.ToLowerInvariant(c);
        if (c == '-')
        {
            pending = "";
            if (!IsFull) kana.Append('ー');
            return;
        }
        if (c < 'a' || c > 'z') return;
        if (IsFull) { pending = ""; return; }

        pending += c;
        while (pending.Length > 0)
        {
            // 「nn」は「ん」
            if (pending == "nn")
            {
                Commit("ん");
                pending = "";
                return;
            }
            if (romanToKana.TryGetValue(pending, out string k))
            {
                Commit(k);
                pending = "";
                return;
            }
            // 「n＋子音」は「ん」になって、子音が次の頭になる（「nk」→「ん」＋「k」）。母音・y・n・' が来るなら「な行」などを待つ
            if (pending.Length == 2 && pending[0] == 'n' && !IsVowel(pending[1]) && pending[1] != 'y' && pending[1] != 'n')
            {
                Commit("ん");
                pending = pending.Substring(1);
                continue;
            }
            // 子音が 2 つ重なると「っ」（「kk」→「っ」＋「k」）
            if (pending.Length == 2 && pending[0] == pending[1] && !IsVowel(pending[0]))
            {
                Commit("っ");
                pending = pending.Substring(1);
                continue;
            }
            if (prefixes.Contains(pending)) return;     // まだ途中
            // どれにも当てはまらない：途中のローマ字を捨てて、いまの 1 文字から入れ直す
            pending = prefixes.Contains(c.ToString()) ? c.ToString() : "";
            return;
        }
    }

    private void Commit(string s)
    {
        if (kana.Length + s.Length > maxLength) return;
        kana.Append(s);
    }

    /// <summary>1 文字消す（途中のローマ字があればそれを先に消す）。</summary>
    public void Backspace()
    {
        if (pending.Length > 0)
        {
            pending = pending.Substring(0, pending.Length - 1);
        }
        else if (kana.Length > 0)
        {
            kana.Length -= 1;
        }
    }

    /// <summary>入力を終える。途中の「n」は「ん」にして、確定したひらがなを返す。</summary>
    public string Finish()
    {
        if (pending == "n") Commit("ん");
        pending = "";
        return kana.ToString();
    }
}

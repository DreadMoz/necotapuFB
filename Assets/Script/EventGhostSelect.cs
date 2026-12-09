using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// イベント用のゴースト切り替え（なし／1 い／10 い）。typingStage に置く。
/// ふだんのゴーストスイッチ（GhostSwitch）の代わりに出す。スタート前だけ切り替えられ、カウントダウンが始まると固定する。
/// ゴーストは、選んだ部門の 1 位（または 10 位）の Kpm と装備で走る（GhostRunner.SetupFixed）。
/// Button の OnClick に SelectNone / SelectTop / SelectTenth をつなぐ。
/// </summary>
public class EventGhostSelect : MonoBehaviour
{
    [SerializeField] private GhostRunner ghostRunner;
    [SerializeField] private TypingVoice voice;
    [SerializeField] private Button noneButton;
    [SerializeField] private Button topButton;
    [SerializeField] private Button tenthButton;
    [SerializeField] private Color selectedColor = new Color(1f, 0.85f, 0.3f);
    [SerializeField] private Color normalColor = Color.white;

    private const int ModeNone = 0;
    private const int ModeTop = 1;
    private const int ModeTenth = 2;

    private float totalTime;
    private int mode = ModeTenth;   // 最初は 10 い（1 位は強すぎるため。2026-11-09 隊長の決定）
    private bool locked = false;

    /// <summary>TypingSoft の Start から呼ぶ。お題の時間を受け取り、1 い のゴーストを用意する。</summary>
    public void Begin(float time)
    {
        totalTime = time;
        locked = false;
        gameObject.SetActive(true);
        SetButtons(true);
        // GhostSwitch の Start（保存値でゴーストの表示を決める）より後に反映するため、1 フレーム待つ
        StartCoroutine(ApplyNextFrame());
    }

    private IEnumerator ApplyNextFrame()
    {
        yield return null;
        Apply();
    }

    /// <summary>カウントダウンが始まったら呼ぶ。以後は切り替えられない。</summary>
    public void Lock()
    {
        locked = true;
        SetButtons(false);
    }

    public void SelectNone() { Select(ModeNone); }
    public void SelectTop() { Select(ModeTop); }
    public void SelectTenth() { Select(ModeTenth); }

    private void Select(int newMode)
    {
        if (locked || newMode == mode) return;
        mode = newMode;
        if (voice != null) voice.sayColtu();
        Apply();
        if (UnityEngine.EventSystems.EventSystem.current != null)
        {
            UnityEngine.EventSystems.EventSystem.current.SetSelectedGameObject(null);   // フォーカスをクリア（スペースで押し直さない）
        }
    }

    private void Apply()
    {
        if (ghostRunner == null) return;
        if (mode == ModeNone)
        {
            ghostRunner.SetSwitch(false, false);
        }
        else
        {
            EventManager.GhostRec rec = FindGhost(mode == ModeTop);
            ghostRunner.SetupFixed(totalTime, rec != null ? rec.e : null, rec != null ? rec.k : 0);
            ghostRunner.SetSwitch(true, true);      // 記録がなければ「ゴーストは まだ いないよ」が出る
        }
        ShowSelected();
    }

    private static EventManager.GhostDiv DivOf(EventManager.GhostSet g, string code)
    {
        switch (code)
        {
            case "h": return g.h;
            case "a": return g.a;
            case "o": return g.o;
            default: return g.s;
        }
    }

    // 選んだ部門の 1 位または 10 位の記録（なければ null）
    private EventManager.GhostRec FindGhost(bool top)
    {
        EventManager em = EventManager.Instance;
        if (em == null || em.Info == null || em.Info.ghosts == null) return null;
        EventManager.GhostDiv div = DivOf(em.Info.ghosts, em.CurrentDiv);
        if (div == null || div.count <= 0) return null;
        EventManager.GhostRec rec = top ? div.top : div.tenth;
        return (rec != null && rec.k > 0 && !string.IsNullOrEmpty(rec.e)) ? rec : null;
    }

    private void SetButtons(bool interactable)
    {
        if (noneButton != null) noneButton.interactable = interactable;
        if (topButton != null) topButton.interactable = interactable;
        if (tenthButton != null) tenthButton.interactable = interactable;
    }

    private void ShowSelected()
    {
        Paint(noneButton, mode == ModeNone);
        Paint(topButton, mode == ModeTop);
        Paint(tenthButton, mode == ModeTenth);
    }

    private void Paint(Button button, bool selected)
    {
        if (button == null) return;
        Image image = button.targetGraphic as Image;
        if (image != null) image.color = selected ? selectedColor : normalColor;
    }
}

using System.Collections;
using UnityEngine;

/// <summary>
/// ネット対戦（B）の受付のひつじ（WorldScene の RaceSheep に付ける）。
/// - ふだんは頭の上に目印（吹き出し SpeechBubble で「たいせん」）を浮かべ、ゆっくり上下させる。受付・装備・アイテム・ランキングを開いている間は消す。
/// - 話しかけられたら（Player.cs から Talk）、プレイヤーのほうを向いて、ぴょんとジャンプする。
/// アニメはコントローラーを変えずに、ステート名（jump・Idle）を直接再生する。
/// </summary>
public class RaceSheep : MonoBehaviour
{
    [SerializeField] private Animator animator;             // ひつじの Animator（空なら子から探す）
    [SerializeField] private RaceReception reception;       // 受付（開いている間は目印を消す）
    [SerializeField] private SpeechBubble mark;             // 頭の上の目印
    [SerializeField] private string markText = "たいせん";
    [SerializeField] private string jumpState = "jump";     // 話しかけられたときのアニメのステート名
    [SerializeField] private string idleState = "Idle";    // ジャンプのあとに戻るステート名
    [SerializeField] private float turnSpeed = 540f;        // プレイヤーのほうを向く速さ（1 秒あたりの角度）

    private GameManager gm;                                 // 装備・アイテム・ランキングの開閉を見る
    private Quaternion? lookRotation;
    private Coroutine jumpRoutine;
    private bool markShown = false;

    void Awake()
    {
        if (animator == null) animator = GetComponentInChildren<Animator>();
        gm = FindObjectOfType<GameManager>();
    }

    void Update()
    {
        // 目印：受付・装備・アイテム・ランキングを開いている間は消す（UI なので主人公の手前に出てしまうため）
        bool wantMark = mark != null && (reception == null || !reception.IsOpen) && (gm == null || !gm.getWindowOpen());
        if (wantMark != markShown)
        {
            markShown = wantMark;
            if (mark != null)
            {
                if (wantMark) mark.Show(transform, markText);
                else mark.Hide();
            }
        }

        // プレイヤーのほうへなめらかに向く
        if (lookRotation.HasValue)
        {
            transform.rotation = Quaternion.RotateTowards(transform.rotation, lookRotation.Value, turnSpeed * Time.deltaTime);
            if (Quaternion.Angle(transform.rotation, lookRotation.Value) < 0.5f) lookRotation = null;
        }
    }

    /// <summary>話しかけられた。player のほうを向いてジャンプする。</summary>
    public void Talk(Transform player)
    {
        if (player != null)
        {
            Vector3 dir = player.position - transform.position;
            dir.y = 0f;
            if (dir.sqrMagnitude > 0.0001f) lookRotation = Quaternion.LookRotation(dir);
        }
        if (jumpRoutine != null) StopCoroutine(jumpRoutine);
        jumpRoutine = StartCoroutine(Jump());
    }

    private IEnumerator Jump()
    {
        if (animator == null || !animator.isActiveAndEnabled || !HasState(jumpState))
        {
            Debug.LogWarning($"RaceSheep: アニメのステート「{jumpState}」が見つかりません。");
            jumpRoutine = null;
            yield break;
        }
        animator.CrossFadeInFixedTime(jumpState, 0.1f, 0);
        yield return new WaitForSeconds(ClipLength(jumpState, 1f));
        if (HasState(idleState)) animator.CrossFadeInFixedTime(idleState, 0.2f, 0);
        jumpRoutine = null;
    }

    private bool HasState(string state)
    {
        return animator != null && animator.HasState(0, Animator.StringToHash(state));
    }

    // ステートと同じ名前のアニメの長さ（見つからなければ fallback）
    private float ClipLength(string clipName, float fallback)
    {
        if (animator == null || animator.runtimeAnimatorController == null) return fallback;
        foreach (var clip in animator.runtimeAnimatorController.animationClips)
        {
            if (clip != null && clip.name == clipName) return clip.length;
        }
        return fallback;
    }
}

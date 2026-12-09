using UnityEngine;

/// <summary>
/// なら共育フェスの入口になるイベントねこ（WorldScene に置く。鹿の角のカチューシャをかぶっている）。
/// - 時期が「おわり」（4/1〜）のときは、ねこごと出さない。
/// - 話しかけられたら（Player.cs から Talk）、プレイヤーのほうを向く。
/// 見た目は既存の NPC ねこ（NpcNeco まわり）のプレハブを使い回す。オブジェクト名は「EventGigaNeko」にすること。
/// </summary>
public class EventGigaNeko : MonoBehaviour
{
    [SerializeField] private EventGigaReception reception;   // 時期の判断と受付
    [SerializeField] private float turnSpeed = 540f;         // 向きを変える速さ（1 秒あたりの角度）

    private Quaternion? lookRotation;

    void Start()
    {
        if (reception != null && reception.CurrentPhase == EventGigaConfig.Phase.Over)
        {
            gameObject.SetActive(false);
        }
    }

    void Update()
    {
        if (lookRotation.HasValue)
        {
            transform.rotation = Quaternion.RotateTowards(transform.rotation, lookRotation.Value, turnSpeed * Time.deltaTime);
            if (Quaternion.Angle(transform.rotation, lookRotation.Value) < 0.5f) lookRotation = null;
        }
    }

    /// <summary>話しかけられた。player のほうを向く。</summary>
    public void Talk(Transform player)
    {
        if (player == null) return;
        Vector3 dir = player.position - transform.position;
        dir.y = 0f;
        if (dir.sqrMagnitude > 0.0001f) lookRotation = Quaternion.LookRotation(dir);
    }
}

using UnityEngine;

/// <summary>
/// なら共育フェスの入口になるイベントねこ（WorldScene に置く。鹿の角のカチューシャをかぶっている）。
/// - 時期が「おわり」（4/1〜）のときは、ねこごと出さない。
/// - 話しかけられたら（Player.cs から Talk）、プレイヤーのほうを向く。
/// - 見た目（からだ・手・頭・メガネ・名前）は Inspector の番号で決める。
///   ChibiCat は Awake で装備を全部外すので、シーンでチェックを入れても消える。ここで付け直す。
/// 見た目は既存の NPC ねこ（NpcNeco まわり）のプレハブを使い回す。オブジェクト名は「EventGigaNeko」にすること。
/// </summary>
public class EventGigaNeko : MonoBehaviour
{
    [SerializeField] private EventGigaReception reception;   // 時期の判断と受付
    [SerializeField] private float turnSpeed = 540f;         // 向きを変える速さ（1 秒あたりの角度）

    [Header("見た目（アイテムの番号。0 は なし）")]
    [SerializeField] private int catBody = 0;                // からだ（201〜209。0 はふつうのねこ）
    [SerializeField] private int rightHand = 0;              // 右手
    [SerializeField] private int leftHand = 0;               // 左手
    [SerializeField] private int head = 0;                   // 頭（鹿の角はシーンのチェックで出しているので、ここは 0 のままでよい）
    [SerializeField] private int glasses = 0;                // メガネ
    [SerializeField] private string catName = "";            // 頭の上の名前（空なら変えない）

    private Quaternion? lookRotation;

    void Start()
    {
        if (reception != null && reception.CurrentPhase == EventGigaConfig.Phase.Over)
        {
            gameObject.SetActive(false);
            return;
        }
        ApplyLook();
    }

    // ChibiCat の Awake のあとに、Inspector の番号で装備を付け直す（NpcManager と同じ順番）
    private void ApplyLook()
    {
        ChibiCat chibi = GetComponentInChildren<ChibiCat>(true);
        if (chibi == null)
        {
            Debug.LogWarning("EventGigaNeko: ChibiCat が見つからないため、見た目を変えられません。");
            return;
        }
        if (!string.IsNullOrEmpty(catName)) chibi.setName(catName);
        if (catBody != 0) chibi.setChara(catBody);
        chibi.releaseAllEquip();
        chibi.changeEquipHands(rightHand, leftHand, 0);
        chibi.changeEquipHead(head);
        chibi.changeEquipGlasses(glasses);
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

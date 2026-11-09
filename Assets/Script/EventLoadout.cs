using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// イベント用のランダムなねこ。タイトルに来るたびに決め直す。
/// 決める部位は体・頭・メガネ・右手・左手の 5 つ。表情・称号・リュックはふつう（0）のまま。
/// 候補は ShopData から読む（商品が増えれば自動で入る）。体はショップで売っていないので、タイトルで選べる 201〜209。
/// 頭・メガネ・手の「なし」が出る確率は Inspector で調整する。右手と左手は同じものにしない。
/// </summary>
public class EventLoadout : MonoBehaviour
{
    [SerializeField] private ShopData shopData;
    [SerializeField] private int bodyMin = 201;
    [SerializeField] private int bodyMax = 209;

    [Header("「なし」になる確率（0〜1）")]
    [SerializeField, Range(0f, 1f)] private float noneHead = 0.3f;
    [SerializeField, Range(0f, 1f)] private float noneGlasses = 0.5f;
    [SerializeField, Range(0f, 1f)] private float noneRightHand = 0.2f;
    [SerializeField, Range(0f, 1f)] private float noneLeftHand = 0.5f;

    [Header("手の動きの速さ用の Kpm")]
    [SerializeField] private int handKpm = 100;

    /// <summary>
    /// 前の人のデータを出さないように、メモリの中の SaveData をイベント用に初期化する（保存はしない）。
    /// </summary>
    public void PrepareSaveData(SaveData sd)
    {
        EventManager.Instance?.BackupSaveData(sd);
        sd.InitializeEmptyData();
        sd.Status[st.Kpm] = handKpm;
        sd.Settings[se.Volume] = 20;
        sd.Settings[se.Mute] = 0;
    }

    /// <summary>新しいねこを決めて、SaveData の Equipment に入れる（保存はしない）。</summary>
    public void Roll(SaveData sd)
    {
        int[] e = sd.Equipment;
        e[eq.CatBody] = Random.Range(bodyMin, bodyMax + 1);
        e[eq.CatFace] = 0;
        e[eq.NicknameNo] = 0;
        e[eq.BackpackType] = 0;
        e[eq.Head] = Pick(shopData != null ? shopData.hatIDs : null, noneHead, 0);
        e[eq.Glasses] = Pick(shopData != null ? shopData.glassesIDs : null, noneGlasses, 0);
        int right = Pick(shopData != null ? shopData.weaponIDs : null, noneRightHand, 0);
        e[eq.RightHand] = right;
        e[eq.LeftHand] = Pick(shopData != null ? shopData.weaponIDs : null, noneLeftHand, right);
    }

    // list から 1 つ選ぶ。none の確率か、候補がないときは 0。exclude と同じものは選ばない（0 は除外しない）
    private static int Pick(List<int> list, float noneProbability, int exclude)
    {
        if (list == null || list.Count == 0) return 0;
        if (Random.value < noneProbability) return 0;
        for (int i = 0; i < 20; i++)
        {
            int id = list[Random.Range(0, list.Count)];
            if (id != 0 && (exclude == 0 || id != exclude)) return id;
        }
        return 0;
    }
}

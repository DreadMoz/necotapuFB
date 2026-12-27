using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// レベルの計算だけを行う（画面には触れない）。
/// ポイント ＝ 練習モードの星の数 ＋ 持っているアイテムの数（どちらも 1 こ 1 点）。
/// レベル L に必要なポイント ＝ ceil(0.73 × (L−1)^1.5)。
/// </summary>
public static class LevelSystem
{
    /// <summary>練習モードのステージ数（Medals の先頭からこの数だけ数える）。</summary>
    public const int StageCount = 66;

    private const double Coefficient = 0.73;

    /// <summary>練習モードの星の数。Medals の値が 2→星1、3→星2、4→星3。それ以外（0・1・5）は 0。</summary>
    public static int CountStars(SaveData data)
    {
        if (data == null || data.Medals == null) return 0;
        int sum = 0;
        int n = Mathf.Min(StageCount, data.Medals.Length);
        for (int i = 0; i < n; i++)
        {
            int m = data.Medals[i];
            if (m >= 2 && m <= 4) sum += m - 1;
        }
        return sum;
    }

    /// <summary>持っているアイテムの数。図鑑（CollectionItem）と同じく、ShopData の 4 つの一覧に入っている ID だけを数える。</summary>
    public static int CountItems(SaveData data, ShopData shop)
    {
        if (data == null || data.Items == null || shop == null) return 0;
        return CountOwned(data.Items, shop.weaponIDs)
             + CountOwned(data.Items, shop.glassesIDs)
             + CountOwned(data.Items, shop.hatIDs)
             + CountOwned(data.Items, shop.eventIDs);
    }

    private static int CountOwned(bool[] items, List<int> ids)
    {
        if (ids == null) return 0;
        int sum = 0;
        for (int i = 0; i < ids.Count; i++)
        {
            int id = ids[i];
            if (id >= 0 && id < items.Length && items[id]) sum++;
        }
        return sum;
    }

    public static int Points(SaveData data, ShopData shop)
    {
        return CountStars(data) + CountItems(data, shop);
    }

    /// <summary>レベル level になるのに必要なポイント（レベル 1 は 0）。</summary>
    public static int NeedFor(int level)
    {
        if (level <= 1) return 0;
        return (int)System.Math.Ceiling(Coefficient * System.Math.Pow(level - 1, 1.5));
    }

    /// <summary>ポイント points のときのレベル（1 以上。上限なし）。</summary>
    public static int LevelOf(int points)
    {
        int level = 1;
        while (NeedFor(level + 1) <= points) level++;
        return level;
    }

    /// <summary>次のレベルまでの進み具合（0〜1）。</summary>
    public static float Progress(int points)
    {
        int level = LevelOf(points);
        int from = NeedFor(level);
        int to = NeedFor(level + 1);
        if (to <= from) return 1f;
        return Mathf.Clamp01((points - from) / (float)(to - from));
    }

    /// <summary>計画の表（L2=1, L3=3, L5=6, L10=20, L20=61, L30=115, L40=178, L50=251）と一致するか確かめ、結果を Debug.Log に出す。</summary>
    public static bool SelfCheck()
    {
        int[] levels = { 2, 3, 5, 10, 20, 30, 40, 50 };
        int[] expected = { 1, 3, 6, 20, 61, 115, 178, 251 };
        bool ok = true;
        for (int i = 0; i < levels.Length; i++)
        {
            int need = NeedFor(levels[i]);
            if (need != expected[i] || LevelOf(expected[i]) != levels[i] || LevelOf(expected[i] - 1) != levels[i] - 1)
            {
                ok = false;
                Debug.LogError($"LevelSystem: レベル {levels[i]} の必要ポイントが表と合いません（計算 {need}、表 {expected[i]}）");
            }
        }
        if (ok) Debug.Log("LevelSystem: 必要ポイントの表と一致しました");
        return ok;
    }
}

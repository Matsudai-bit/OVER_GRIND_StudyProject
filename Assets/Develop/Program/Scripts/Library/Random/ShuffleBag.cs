using System;
using System.Collections.Generic;

/// <summary>
/// 候補を一巡するまで同じ要素位置を選択しない抽選機構です。
/// ワイヤー射出順・通電順など、異なる用途ごとにインスタンスを保持します。
/// </summary>
/// <typeparam name="T">抽選対象のデータ型。</typeparam>
public sealed class ShuffleBag<T>
{
    // 順序の変更から候補の元リストを保護するコピー
    private readonly List<T> m_items;
    // その周回で使用できるインデックス
    private readonly List<int> m_remaining = new();
    // 乱数生成器
    private readonly Random m_random;

    /// <summary>全候補数。</summary>
    public int Count => m_items.Count;
    /// <summary>現在の周回で未使用の候補数。</summary>
    public int RemainingCount => m_remaining.Count;

    /// <summary>抽選候補を登録します。</summary>
    /// <param name="items">候補リスト。同じ値が複数登録された場合は別の候補位置として扱う。</param>
    /// <param name="random">テスト用固定シードを指定できる乱数生成器。</param>
    public ShuffleBag(IEnumerable<T> items, Random random = null)
    {
        m_items = items == null ? new List<T>() : new List<T>(items);
        m_random = random ?? new Random();
        Reset();
    }

    /// <summary>候補を一つ抽選します。一巡した場合のみ自動的に次の周回を開始します。</summary>
    /// <param name="value">抽選された候補。</param>
    /// <returns>true：取得成功。false：候補なし。</returns>
    public bool TryDraw(out T value)
    {
        value = default;

        // 必要な参照と処理条件を確認します。
        if (m_items.Count == 0) return false;
        if (m_remaining.Count == 0) Reset();

        int selection = m_random.Next(m_remaining.Count);
        int index = m_remaining[selection];

        // 以降の処理に必要な値を計算します。
        int last = m_remaining.Count - 1;

        // 末尾と入れ替えて削除するため、選択済みリストを毎回全走査しない。
        m_remaining[selection] = m_remaining[last];
        m_remaining.RemoveAt(last);
        value = m_items[index];

        // 処理結果を呼び出し元へ返します。
        return true;
    }

    /// <summary>新しい戦闘等に合わせ、現在の周回を明示的に初期化します。</summary>
    public void Reset()
    {
        m_remaining.Clear();
        for (int index = 0; index < m_items.Count; ++index)
            m_remaining.Add(index);
    }
}

/// <summary>P2の要求優先度の比較処理です。</summary>
public static class S2P2BossRequestPolicy
{
    /// <summary>保留中の要求を新しい要求で置換できるか確認します。</summary>
    /// <param name="current">保留中の優先度。</param>
    /// <param name="incoming">新しい要求の優先度。</param>
    /// <param name="replaceEqual">同一優先度でも再要求を許容するか。</param>
    /// <returns>true：置換可能。false：既存の要求を維持。</returns>
    public static bool CanReplace(S2P2BossRequestPriority current,
        S2P2BossRequestPriority incoming, bool replaceEqual)
    {
        return (int)incoming > (int)current || (incoming == current && replaceEqual);
    }
}

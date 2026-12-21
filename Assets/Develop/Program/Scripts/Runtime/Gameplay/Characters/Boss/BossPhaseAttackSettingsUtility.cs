using System;
using System.Collections.Generic;

/// <summary>フェーズの攻撃設定を検証し、本体Hitboxの実行時グループを生成します。</summary>
public static class BossPhaseAttackSettingsUtility
{
    /// <summary>本体攻撃の全グループに有効な判定とダメージが存在するか検証します。</summary>
    /// <typeparam name="THitboxId">Hitbox ID列挙型。</typeparam>
    /// <param name="asset">ダメージAsset。</param>
    /// <param name="bindings">Hitbox対応表。</param>
    /// <param name="groups">攻撃IDと使用Hitboxの対応表。</param>
    /// <param name="runtimeGroups">生成結果。</param>
    /// <param name="error">失敗の原因。</param>
    /// <returns>true：全設定が有効。false：不備があり生成していません。</returns>
    public static bool TryBuild<THitboxId>(
        AttackDamageParameterAsset<THitboxId> asset,
        IReadOnlyList<AttackHitboxBinding<THitboxId>> bindings,
        IReadOnlyList<AttackHitboxGroup<THitboxId>> groups,
        out List<AttackHitboxRuntimeGroup> runtimeGroups, out string error)
        where THitboxId : struct, Enum
    {
        runtimeGroups = new List<AttackHitboxRuntimeGroup>();
        error = string.Empty;

        // 全ての本体攻撃を登録する段階で設定を要求します。
        if (asset == null || bindings == null || bindings.Count == 0 ||
            groups == null || groups.Count == 0)
        {
            error = "ダメージAsset・Hitbox対応・攻撃グループを設定してください。";
            return false;
        }

        var hitboxMap = new Dictionary<THitboxId, IReadOnlyList<AttackHitbox>>();
        var registeredHitboxes = new HashSet<AttackHitbox>();
        foreach (var binding in bindings)
        {
            if (binding == null || !Enum.IsDefined(typeof(THitboxId), binding.HitboxId) ||
                hitboxMap.ContainsKey(binding.HitboxId) ||
                binding.AttackHitboxes == null || binding.AttackHitboxes.Count == 0)
            {
                error = "Hitbox対応に未設定・無効ID・重複IDがあります。";
                return false;
            }

            foreach (var hitbox in binding.AttackHitboxes)
            {
                if (hitbox == null || !registeredHitboxes.Add(hitbox))
                {
                    error = $"{binding.HitboxId} の判定が未設定または重複しています。";
                    return false;
                }
            }
            hitboxMap.Add(binding.HitboxId, binding.AttackHitboxes);
        }

        // ダメージAssetのAttack ID重複は先頭一致による曖昧な適用を防ぐため拒否します。
        var damageAttackIds = new HashSet<AttackIdentifier>();
        if (asset.AttackParameters == null)
        {
            error = "ダメージAssetの攻撃一覧が未設定です。";
            return false;
        }
        foreach (var parameter in asset.AttackParameters)
        {
            if (parameter == null || parameter.AttackIdentifier == null ||
                !damageAttackIds.Add(parameter.AttackIdentifier))
            {
                error = "ダメージAssetにAttack IDの未設定または重複があります。";
                return false;
            }
        }

        // 既存Assetのダメージと実際に有効化する本体判定を一致させます。
        var attackIds = new HashSet<AttackIdentifier>();
        var builtGroups = new List<AttackHitboxRuntimeGroup>();
        foreach (var group in groups)
        {
            if (group == null || group.AttackIdentifier == null ||
                !attackIds.Add(group.AttackIdentifier) ||
                group.HitboxIds == null || group.HitboxIds.Count == 0)
            {
                error = "攻撃グループに未設定・重複Attack IDまたは空のHitbox一覧があります。";
                return false;
            }

            var attackId = group.AttackIdentifier;
            if (!asset.TryGetAttackParameter(attackId, out var attackParameter) ||
                attackParameter.HitboxDamageParameters == null)
            {
                error = $"{attackId.name} のダメージ設定がありません。";
                return false;
            }

            var damageIds = new HashSet<THitboxId>();
            foreach (var damage in attackParameter.HitboxDamageParameters)
            {
                if (damage == null || damage.Damage < 0 || !hitboxMap.ContainsKey(damage.HitboxId) ||
                    !damageIds.Add(damage.HitboxId))
                {
                    error = $"{attackId.name} に未設定・負数・重複または対応先のないダメージ設定があります。";
                    return false;
                }
            }

            var ids = new HashSet<THitboxId>();
            var hitboxes = new List<AttackHitbox>();
            foreach (var id in group.HitboxIds)
            {
                if (!ids.Add(id) || !hitboxMap.TryGetValue(id, out var mappedHitboxes) ||
                    !damageIds.Contains(id))
                {
                    error = $"{attackId.name} / {id} の判定・ダメージ設定が不足または重複しています。";
                    return false;
                }
                hitboxes.AddRange(mappedHitboxes);
            }

            // 未使用のダメージ設定が別攻撃の判定に影響しないよう、同じID集合を要求します。
            if (!ids.SetEquals(damageIds))
            {
                error = $"{attackId.name} の攻撃グループとダメージ設定のHitbox IDが一致しません。";
                return false;
            }
            builtGroups.Add(new AttackHitboxRuntimeGroup(attackId, hitboxes));
        }

        runtimeGroups = builtGroups;

        // 処理結果を呼び出し元へ返します。
        return true;
    }
}

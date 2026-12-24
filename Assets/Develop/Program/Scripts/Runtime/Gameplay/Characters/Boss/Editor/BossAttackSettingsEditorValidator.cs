using System.Collections.Generic;
using OverGrind.EditorUI;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;
using static BossAttackSettingsEditorUtility;

/// <summary>攻撃設定の重複/未設定/対応関係を読み取り専用で検証します。</summary>
public static class BossAttackSettingsEditorValidator
{
    /// <summary>検証結果とその重要度を保持します。</summary>
    public sealed class Report
    {
        // 検証で発見したエラーの一覧。
        private readonly List<string> m_errors = new();
        // 検証で発見した警告の一覧。
        private readonly List<string> m_warnings = new();
        /// <summary>検証で発見したエラー一覧。</summary>
        public IReadOnlyList<string> Errors => m_errors;
        /// <summary>検証で発見した警告一覧。</summary>
        public IReadOnlyList<string> Warnings => m_warnings;
        /// <summary>検証結果にエラーを追加します。</summary>
        /// <param name="message">表示・記録するメッセージ。</param>
        public void Error(string message) => m_errors.Add(message);
        /// <summary>検証結果に警告を追加します。</summary>
        /// <param name="message">表示・記録するメッセージ。</param>
        public void Warning(string message) => m_warnings.Add(message);

        /// <summary>検証件数と原因を表示します。</summary>
        /// <param name="details">個別のエラー・警告を表示するか。</param>
        public void Draw(bool details = true)
        {
            // 現在の設定と操作用コントロールを描画します。
            EditorUi.Status($"設定検証：エラー {m_errors.Count} / 注意 {m_warnings.Count}",
                m_errors.Count > 0 ? EditorUi.Tone.ERROR :
                m_warnings.Count > 0 ? EditorUi.Tone.WARNING : EditorUi.Tone.SUCCESS);
            if (!details) return;
            foreach (string error in m_errors) EditorGUILayout.HelpBox(error, MessageType.Error);
            foreach (string warning in m_warnings) EditorGUILayout.HelpBox(warning, MessageType.Warning);
        }
    }

    /// <summary>攻撃種類・ID・Triggerの設定を検証します。</summary>
    /// <param name="list">編集または検証対象のSerializedProperty配列。</param>
    /// <param name="requiresTrigger">攻撃設定でAnimator Triggerを必須とするか。</param>
    /// <param name="triggers">Animatorで利用可能なTrigger名の集合。</param>
    /// <returns>攻撃設定に対する検証結果。</returns>
    public static Report ValidateAttacks(SerializedProperty list, bool requiresTrigger, HashSet<string> triggers)
    {
        var report = new Report();
        var types = new HashSet<int>();

        // 必要な参照と処理条件を確認します。
        if (list == null || list.arraySize == 0)
        {
            report.Warning("攻撃設定がまだありません。");
            return report;
        }
        for (int index = 0; index < list.arraySize; ++index)
        {
            var element = list.GetArrayElementAtIndex(index);
            string prefix = $"攻撃 {index + 1}：";
            var type = element.FindPropertyRelative(ATTACK_TYPE);
            if (!ValidateEnum(type, types)) report.Error(prefix + "攻撃種類が重複または無効です。");
            if (GetObject(element.FindPropertyRelative(ATTACK_ID)) == null)
                report.Error(prefix + "AttackIdentifierを設定してください。");
            string trigger = element.FindPropertyRelative(TRIGGER)?.stringValue ?? "";
            if (requiresTrigger && string.IsNullOrEmpty(trigger)) report.Error(prefix + "Animator Triggerが未設定です。");
            else if (triggers != null && !string.IsNullOrEmpty(trigger) && !triggers.Contains(trigger))
                report.Warning(prefix + $"Trigger「{trigger}」が指定Controllerに存在しません。");
        }

        // 処理結果を呼び出し元へ返します。
        return report;
    }

    /// <summary>攻撃・Hitboxごとのダメージ設定を検証します。</summary>
    /// <param name="list">編集または検証対象のSerializedProperty配列。</param>
    /// <returns>ダメージ設定に対する検証結果。</returns>
    public static Report ValidateDamage(SerializedProperty list)
    {
        var report = new Report();

        // 必要な参照と処理条件を確認します。
        if (list == null || list.arraySize == 0)
        {
            report.Warning("攻撃ダメージ設定がまだありません。");
            return report;
        }

        var attackIds = new HashSet<Object>();
        for (int index = 0; index < list.arraySize; ++index)
        {
            var element = list.GetArrayElementAtIndex(index);
            string prefix = $"{GetAttackName(element)} ({index + 1})：";
            var attackId = GetObject(element.FindPropertyRelative(ATTACK_ID));
            if (attackId == null || !attackIds.Add(attackId)) report.Error(prefix + "Attack IDが未設定または重複しています。");
            var damages = element.FindPropertyRelative(DAMAGES);
            if (damages == null || damages.arraySize == 0)
            {
                report.Warning(prefix + "Hitbox別ダメージがありません。");
                continue;
            }
            var ids = new HashSet<int>();
            for (int i = 0; i < damages.arraySize; ++i)
            {
                var damage = damages.GetArrayElementAtIndex(i);
                if (!ValidateEnum(damage.FindPropertyRelative(HITBOX_ID), ids))
                    report.Error(prefix + "Hitbox IDが重複または無効です。");
                if (damage.FindPropertyRelative(DAMAGE).intValue < 0)
                    report.Error(prefix + "ダメージは0以上に設定してください。");
            }
        }

        // 処理結果を呼び出し元へ返します。
        return report;
    }

    /// <summary>攻撃グループ、実際の判定、ダメージを照合する一覧用の1行です。</summary>
    public sealed class MappingRow
    {
        /// <summary>攻撃設定の表示名。</summary>
        public string AttackName { get; }
        /// <summary>判定オブジェクトの表示名。</summary>
        public string HitboxName { get; }
        /// <summary>判定に登録されたColliderの個数。</summary>
        public int ColliderCount { get; }
        /// <summary>解決できたダメージ値。未設定時はnull。</summary>
        public int? DamageValue { get; }
        /// <summary>判定とダメージ設定が有効か。</summary>
        public bool IsValid => ColliderCount > 0 && DamageValue.HasValue && DamageValue.Value >= 0;
        /// <summary>攻撃とHitboxの対応を表示する検証行を初期化します。</summary>
        /// <param name="attackName">攻撃の表示名。</param>
        /// <param name="hitboxName">Hitbox IDの表示名。</param>
        /// <param name="colliderCount">対応する攻撃判定の個数。</param>
        /// <param name="damage">判定に設定されたダメージ量（未設定の場合はnull）。</param>
        public MappingRow(string attackName, string hitboxName, int colliderCount, int? damage)
        {
            AttackName = attackName;
            HitboxName = hitboxName;
            ColliderCount = colliderCount;
            DamageValue = damage;
        }
    }

    /// <summary>Provider設定に対して、実行時処理を呼び出さずに照合します。</summary>
    /// <param name="source">検証対象のProviderのSerializedObject。</param>
    /// <param name="rows">攻撃とHitboxの対応を示す検証行の一覧を返す出力先。</param>
    /// <returns>フェーズ設定の対応関係の検証結果。</returns>
    public static Report ValidateProvider(SerializedObject source, out List<MappingRow> rows)
    {
        var report = new Report();
        rows = new List<MappingRow>();

        // 処理対象の参照を取得します。
        var bindings = source.FindProperty(BINDINGS);
        var groups = source.FindProperty(GROUPS);
        var asset = GetObject(source.FindProperty(PARAMETER_ASSET));
        bool strict = source.targetObject is S2BossPhaseAttackSettingsProvider;

        var provider = source.targetObject as Component;

        // 必要な参照と処理条件を確認します。
        if (GetObject(source.FindProperty(CONTROLLER)) == null &&
            FindDamageController(provider) == null)
            report.Error("親階層に対応するDamageControllerがありません。");
        if (GetObject(source.FindProperty(REGISTRY)) == null &&
            (provider == null || provider.GetComponentInParent<AttackHitboxRegistry>(true) == null))
            report.Error("親階層にAttackHitboxRegistryがありません。");

        if (strict && provider != null)
        {
            var owner = provider.GetComponentInParent<BossController>(true);
            var controller = GetObject(source.FindProperty(CONTROLLER)) as AttackDamageControllerBase ??
                FindDamageController(provider);
            var registry = GetObject(source.FindProperty(REGISTRY)) as AttackHitboxRegistry ??
                provider.GetComponentInParent<AttackHitboxRegistry>(true);
            if (owner == null || controller == null || registry == null ||
                controller.gameObject != owner.gameObject || registry.gameObject != owner.gameObject ||
                owner.GetComponent<AttackDamageControllerBase>() != controller ||
                (owner.AttackDamageController != null && owner.AttackDamageController != controller))
                report.Error("S2：DamageController・Registryを同一BossRootに配置してください。");
        }

        var counts = new Dictionary<int, int>();
        var mappedHitboxes = new HashSet<Object>();
        var bindingIds = new HashSet<int>();
        if (bindings == null || bindings.arraySize == 0) report.Error("Hitbox対応が未登録です。");
        else for (int i = 0; i < bindings.arraySize; ++i)
        {
            var binding = bindings.GetArrayElementAtIndex(i);
            var id = binding.FindPropertyRelative(HITBOX_ID);
            string name = GetEnumName(id);
            if (!ValidateEnum(id, bindingIds)) report.Error($"{name}：Hitbox対応IDの重複または無効値。");
            var hitboxes = binding.FindPropertyRelative(HITBOXES);
            int count = 0;
            if (hitboxes != null)
            {
                for (int j = 0; j < hitboxes.arraySize; ++j)
                {
                    var hitbox = GetObject(hitboxes.GetArrayElementAtIndex(j));
                    if (hitbox == null || !mappedHitboxes.Add(hitbox))
                        report.Error($"{name}：判定が未設定または複数箇所に登録されています。");
                    else ++count;
                }
            }
            if (count == 0) report.Error($"{name}：使用するAttackHitboxがありません。");
            if (id != null && !counts.ContainsKey(id.intValue)) counts.Add(id.intValue, count);
        }

        // 攻撃ID -> Hitbox ID -> ダメージという順で読み込みます。
        var damageMap = new Dictionary<Object, Dictionary<int, int>>();
        if (asset == null) report.Error("ダメージパラメータAssetが未設定です。");
        else
        {
            using (var damageSource = new SerializedObject(asset))
            {
                var parameters = damageSource.FindProperty(PARAMETERS);
                var damageReport = ValidateDamage(parameters);
                foreach (string error in damageReport.Errors) report.Error(error);
                foreach (string warning in damageReport.Warnings) report.Warning(warning);
                if (parameters != null) for (int i = 0; i < parameters.arraySize; ++i)
                {
                    var p = parameters.GetArrayElementAtIndex(i);
                    var attack = GetObject(p.FindPropertyRelative(ATTACK_ID));
                    if (attack == null || damageMap.ContainsKey(attack)) continue;
                    var values = new Dictionary<int, int>();
                    var damages = p.FindPropertyRelative(DAMAGES);
                    if (damages != null) for (int j = 0; j < damages.arraySize; ++j)
                    {
                        var entry = damages.GetArrayElementAtIndex(j);
                        var id = entry.FindPropertyRelative(HITBOX_ID);
                        if (id != null && !values.ContainsKey(id.intValue))
                            values.Add(id.intValue, entry.FindPropertyRelative(DAMAGE).intValue);
                    }
                    damageMap.Add(attack, values);
                }
            }
        }

        var usedAttacks = new HashSet<Object>();
        if (groups == null || groups.arraySize == 0) report.Error("攻撃グループが未登録です。");
        else for (int i = 0; i < groups.arraySize; ++i)
        {
            var group = groups.GetArrayElementAtIndex(i);
            var attack = GetObject(group.FindPropertyRelative(ATTACK_ID));
            string name = GetAttackName(group);
            if (attack == null || !usedAttacks.Add(attack))
                report.Error($"{name}：攻撃グループIDが未設定または重複しています。");
            Dictionary<int, int> damageValues = null;
            if (attack != null) damageMap.TryGetValue(attack, out damageValues);
            var ids = group.FindPropertyRelative(HITBOX_IDS);
            var usedIds = new HashSet<int>();
            if (ids == null || ids.arraySize == 0)
            {
                report.Error($"{name}：使用Hitbox IDがありません。");
                continue;
            }
            for (int j = 0; j < ids.arraySize; ++j)
            {
                var id = ids.GetArrayElementAtIndex(j);
                string hitboxName = GetEnumName(id);
                if (!ValidateEnum(id, usedIds)) report.Error($"{name} / {hitboxName}：重複または無効なHitbox ID。");
                counts.TryGetValue(id.intValue, out int count);
                int? damage = damageValues != null && damageValues.TryGetValue(id.intValue, out int value)
                    ? value : (int?)null;
                rows.Add(new MappingRow(name, hitboxName, count, damage));
                if (count == 0) report.Error($"{name} / {hitboxName}：対応する判定がありません。");
                if (!damage.HasValue) ReportMismatch(report, strict, $"{name} / {hitboxName}：ダメージ設定がありません。");
            }
            if (damageValues != null)
                foreach (int id in damageValues.Keys)
                    if (!usedIds.Contains(id))
                        ReportMismatch(report, strict, $"{name}：グループにないHitbox ID ({id}) のダメージが登録されています。");
        }

        // 同一オブジェクトにある攻撃設定と照合します。別階層の構成は推測しません。
        if (provider != null)
        {
            var settings = provider.GetComponent<BossAttackSettingsBase>();
            if (settings != null)
            {
                using (var settingsSource = new SerializedObject(settings))
                {
                    var entries = settingsSource.FindProperty(ATTACK_SETTINGS);
                    if (entries != null) for (int i = 0; i < entries.arraySize; ++i)
                    {
                        var id = GetObject(entries.GetArrayElementAtIndex(i).FindPropertyRelative(ATTACK_ID));
                        if (id != null && !usedAttacks.Contains(id))
                            report.Warning($"{id.name}：同一オブジェクトの攻撃設定にありますが、グループに未登録です。");
                    }
                }
            }
        }

        // 処理結果を呼び出し元へ返します。
        return report;
    }

    /// <summary>Providerに対応する親のDamageControllerを取得します。</summary>
    /// <param name="provider">参照元のフェーズ攻撃設定コンポーネント。</param>
    /// <returns>親階層のダメージ管理コンポーネント。取得できなければnull。</returns>
    public static AttackDamageControllerBase FindDamageController(Component provider)
    {
        if (provider is S1BossPhaseAttackSettingsProvider) return provider.GetComponentInParent<S1BossAttackDamageController>(true);
        if (provider is S2BossPhaseAttackSettingsProvider) return provider.GetComponentInParent<S2BossAttackDamageController>(true);
        return provider != null ? provider.GetComponentInParent<AttackDamageControllerBase>(true) : null;
    }

    /// <summary>列挙値が有効かつ未使用であることを検証します。</summary>
    /// <param name="id">検証対象の列挙型プロパティ。</param>
    /// <param name="used">登録済みIDを保持する集合。</param>
    /// <returns>true：有効な未使用の列挙値です。false：不正または重複した値です。</returns>
    private static bool ValidateEnum(SerializedProperty id, HashSet<int> used)
    {
        return id != null && id.propertyType == SerializedPropertyType.Enum &&
            id.enumValueIndex >= 0 && id.enumValueIndex < id.enumNames.Length && used.Add(id.intValue);
    }

    /// <summary>検証の厳格度に応じて不一致をエラーまたは警告として報告します。</summary>
    /// <param name="report">エラー・警告を記録する検証結果。</param>
    /// <param name="strict">不一致を警告ではなくエラーにするか。</param>
    /// <param name="message">表示・記録するメッセージ。</param>
    private static void ReportMismatch(Report report, bool strict, string message)
    {
        if (strict) report.Error(message);
        else report.Warning(message);
    }
}

using System;
using System.Collections.Generic;
using System.Reflection;
using OverGrind.EditorUI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

/// <summary>ボス2のRoot・攻撃設定の契約を保存済みAssetに触れずに確認します。</summary>
public static class S2P2RootAttackCheckEditor
{
    // Editorでのメニュー登録先。
    private const string MENU = "Tools/OVER GRIND/Boss2/P2/Run Root Attack Checks";

    /// <summary>BossRootと攻撃設定チェックのレポートウィンドウを開きます。</summary>
    [MenuItem(MENU)]
    private static void RunChecks()
    {
        EditorCheckReportEditor.Open("Boss2 Root / Attack Checks", Collect);
    }

    /// <summary>Play Mode外でチェックを実行できるか確認します。</summary>
    /// <returns>true：Play Modeへの移行中でも実行中でもありません。false：実行を許可しない状態です。</returns>
    [MenuItem(MENU, true)]
    private static bool CanRunChecks() => !EditorApplication.isPlayingOrWillChangePlaymode;

    /// <summary>各検証項目を実行し個別の結果を収集します。</summary>
    /// <returns>実行した各検証の結果一覧。</returns>
    private static List<EditorCheckReportEditor.Result> Collect()
    {
        var results = new List<EditorCheckReportEditor.Result>();
        EditorCheckReportEditor.Check(results, "型別フェーズパラメータ", CheckParameters);
        EditorCheckReportEditor.Check(results, "S1/S2 Trigger契約", CheckTriggerContract);
        EditorCheckReportEditor.Check(results, "本体攻撃のダメージ照合", CheckGroups);

        // 処理結果を呼び出し元へ返します。
        return results;
    }

    /// <summary>型別の登録と既存Emptyの独立性を検証します。</summary>
    private static void CheckParameters()
    {
        var asset = ScriptableObject.CreateInstance<S2P2BossStateParameterAsset>();
        try
        {
            var parameters = BossPhaseParameters.Create(asset);
            Require(parameters.TryGet<S2P2BossStateParameterAsset>(out var found) && found == asset, "型別取得");
            Require(!parameters.TryGet<S2P2BossAnimationParameterAsset>(out _), "未登録型");
            Require(!BossPhaseParameters.Empty.TryGet<S2P2BossStateParameterAsset>(out _), "Emptyへ影響しない");
        }
        finally { Object.DestroyImmediate(asset); }
    }

    /// <summary>同じAttackIdentifierでもS1ではTrigger必須、S2では任意となることを検証します。</summary>
    private static void CheckTriggerContract()
    {
        var scene = EditorSceneManager.NewPreviewScene();
        var attack = ScriptableObject.CreateInstance<AttackIdentifier>();
        GameObject go = null;
        try
        {
            go = new GameObject("BossAttackSettings Check");
            SceneManager.MoveGameObjectToScene(go, scene);
            var s1 = go.AddComponent<S1P2BossAttackSettings>();
            var s2 = go.AddComponent<S2P2BossAttackSettings>();
            SetAttack(s1, attack, "");
            SetAttack(s2, attack, "");
            Require(!s1.TryGetAttackSetting(S1P2BossAttackType.CHARGING, out _, out _), "S1のTrigger必須");
            Require(s2.TryGetAttackSetting(S2P2BossAttackType.TURN_FOOT_FL, out var result, out _) && result == attack,
                "S2はTrigger不要");
            Require(s2.TryGetAttackIdentifier(S2P2BossAttackType.TURN_FOOT_FL, out result) && result == attack,
                "Triggerに依存しないID取得");
            SetAttack(s1, attack, "Charge");
            Require(s1.TryGetAttackSetting(S1P2BossAttackType.CHARGING, out result, out var trigger) &&
                result == attack && trigger == "Charge", "S1の既存設定取得");
        }
        finally
        {
            if (go != null) Object.DestroyImmediate(go);
            Object.DestroyImmediate(attack);
            EditorSceneManager.ClosePreviewScene(scene);
        }
    }

    /// <summary>検証用コンポーネントに攻撃識別子とTriggerを設定します。</summary>
    /// <param name="settings">検証用の攻撃設定コンポーネント。</param>
    /// <param name="attack">検証用の攻撃識別子。</param>
    /// <param name="trigger">設定するAnimator Trigger名。</param>
    private static void SetAttack(Component settings, AttackIdentifier attack, string trigger)
    {
        using var serialized = new SerializedObject(settings);

        // 処理対象の参照を取得します。
        var list = serialized.FindProperty("m_attackSettings");
        Require(list != null, "既存SerializedFieldを取得");
        list.arraySize = 1;
        var element = list.GetArrayElementAtIndex(0);
        element.FindPropertyRelative("m_attackType").enumValueIndex = 0;
        element.FindPropertyRelative("m_attackIdentifier").objectReferenceValue = attack;
        element.FindPropertyRelative("m_animationTriggerName").stringValue = trigger;
        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    /// <summary>実際のHitbox参照を使い、設定の正常系・不備拒否を検証します。</summary>
    private static void CheckGroups()
    {
        var scene = EditorSceneManager.NewPreviewScene();
        var attack = ScriptableObject.CreateInstance<AttackIdentifier>();
        var asset = ScriptableObject.CreateInstance<S2BossAttackDamageParameterAsset>();
        GameObject go = null;
        try
        {
            go = new GameObject("Hitbox Check");
            SceneManager.MoveGameObjectToScene(go, scene);
            go.AddComponent<BoxCollider>();
            var hitbox = go.AddComponent<AttackHitbox>();
            var binding = new AttackHitboxBinding<S2BossHitboxId>();
            var group = new AttackHitboxGroup<S2BossHitboxId>();
            var parameter = new AttackDamageParameter<S2BossHitboxId>();
            var damage = new HitboxDamageParameter<S2BossHitboxId>();

            // 一時テストデータにInspectorと同じ値を設定する。永続Assetには触れない。
            SetField(binding, "m_hitboxId", S2BossHitboxId.FOOT_FL);
            SetField(binding, "m_attackHitboxes", new List<AttackHitbox> { hitbox });
            SetField(group, "m_attackIdentifier", attack);
            SetField(group, "m_hitboxIds", new List<S2BossHitboxId> { S2BossHitboxId.FOOT_FL });
            SetField(parameter, "m_attackIdentifier", attack);
            SetField(damage, "m_hitboxId", S2BossHitboxId.FOOT_FL);
            SetField(damage, "m_damage", 0);
            SetField(parameter, "m_hitboxDamageParameters", new List<HitboxDamageParameter<S2BossHitboxId>> { damage });
            SetField(asset, "m_attackDamageParameters", new List<AttackDamageParameter<S2BossHitboxId>> { parameter });

            var bindings = new[] { binding };
            var groups = new[] { group };
            Require(BossPhaseAttackSettingsUtility.TryBuild(asset, bindings, groups, out var built, out _) &&
                built.Count == 1 && built[0].Hitboxes.Count == 1 && built[0].Hitboxes[0] == hitbox, "正常設定（ダメージ0は有効）");
            Require(!BossPhaseAttackSettingsUtility.TryBuild(asset, new[] { binding, binding }, groups,
                out built, out _) && built.Count == 0, "重複Binding拒否");
            Require(!BossPhaseAttackSettingsUtility.TryBuild(asset, bindings, new[] { group, group },
                out built, out _) && built.Count == 0, "重複グループ拒否");

            SetField(damage, "m_damage", -1);
            Require(!BossPhaseAttackSettingsUtility.TryBuild(asset, bindings, groups, out built, out _) &&
                built.Count == 0, "負数拒否");
            SetField(damage, "m_damage", 0);
            SetField(damage, "m_hitboxId", S2BossHitboxId.FOOT_FR);
            Require(!BossPhaseAttackSettingsUtility.TryBuild(asset, bindings, groups, out built, out _) &&
                built.Count == 0, "Hitboxダメージ不足拒否");
            SetField(damage, "m_hitboxId", S2BossHitboxId.FOOT_FL);
            SetField(asset, "m_attackDamageParameters", new List<AttackDamageParameter<S2BossHitboxId>> { parameter, parameter });
            Require(!BossPhaseAttackSettingsUtility.TryBuild(asset, bindings, groups, out built, out _) &&
                built.Count == 0, "ダメージAssetのAttack ID重複拒否");
        }
        finally
        {
            if (go != null) Object.DestroyImmediate(go);
            Object.DestroyImmediate(asset);
            Object.DestroyImmediate(attack);
            EditorSceneManager.ClosePreviewScene(scene);
        }
    }

    /// <summary>一時オブジェクトにだけ値を設定します。基底ジェネリック型のフィールドも検索します。</summary>
    /// <param name="target">設定を書き込む検証用オブジェクト。</param>
    /// <param name="name">設定するフィールド名。</param>
    /// <param name="value">フィールドに設定する値。</param>
    private static void SetField(object target, string name, object value)
    {
        for (Type type = target.GetType(); type != null; type = type.BaseType)
        {
            var field = type.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
            if (field == null) continue;
            field.SetValue(target, value);
            return;
        }
        throw new InvalidOperationException("テスト対象の設定項目がありません: " + name);
    }

    /// <summary>検証条件が満たされない場合に例外を送出します。</summary>
    /// <param name="condition">検証する条件。</param>
    /// <param name="message">表示・記録するメッセージ。</param>
    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}

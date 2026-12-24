#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>デバッグ表示のON/OFFと項目選択をプロジェクトごとに保存します。</summary>
public static class PlayerDebugLivePreferences
{
    private static string Prefix => "Yagi.PlayerDebugLive." + Application.dataPath + ".";
    private static HashSet<string> s_selectedCustomItems;

    /// <summary>プレイモード中の表示設定を取得・変更します。</summary>
    public static bool Visible
    {
        get => EditorPrefs.GetBool(Prefix + "Visible", true);
        set => EditorPrefs.SetBool(Prefix + "Visible", value);
    }

    /// <summary>指定項目の表示設定を取得します。</summary>
    /// <returns>表示する場合true、非表示の場合false。</returns>
    public static bool IsEnabled(PlayerDebugMetric metric)
    {
        return EditorPrefs.GetBool(Prefix + metric, IsEnabledByDefault(metric));
    }

    /// <summary>指定項目の表示設定を変更します。</summary>
    public static void SetEnabled(PlayerDebugMetric metric, bool enabled)
    {
        EditorPrefs.SetBool(Prefix + metric, enabled);
    }

    /// <summary>項目の選択を初期値へ戻します。</summary>
    public static void ResetItems()
    {
        foreach (PlayerDebugMetric metric in Enum.GetValues(typeof(PlayerDebugMetric)))
            EditorPrefs.DeleteKey(Prefix + metric);
        EditorPrefs.DeleteKey(Prefix + "CustomSelected");
        s_selectedCustomItems = null;
    }

    /// <summary>PrefabやScriptableObjectから見つけた数値の表示状態を取得します。</summary>
    /// <returns>選択されている場合true、それ以外はfalse。</returns>
    public static bool IsCustomEnabled(string id) => GetSelectedCustomItems().Contains(id);

    /// <summary>PrefabやScriptableObjectから見つけた数値の表示状態を保存します。</summary>
    public static void SetCustomEnabled(string id, bool enabled)
    {
        HashSet<string> selected = GetSelectedCustomItems();
        if (enabled) selected.Add(id);
        else selected.Remove(id);
        EditorPrefs.SetString(Prefix + "CustomSelected", string.Join("\n", selected));
    }

    /// <summary>プロジェクトで選ばれた追加項目を読み込みます。</summary>
    private static HashSet<string> GetSelectedCustomItems()
    {
        if (s_selectedCustomItems != null) return s_selectedCustomItems;
        string saved = EditorPrefs.GetString(Prefix + "CustomSelected", string.Empty);
        s_selectedCustomItems = new HashSet<string>(saved.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries));
        return s_selectedCustomItems;
    }

    /// <summary>項目の日本語名を返します。</summary>
    public static string GetLabel(PlayerDebugMetric metric)
    {
        return metric switch
        {
            PlayerDebugMetric.STATE => "現在の状態",
            PlayerDebugMetric.GROUND_STATE => "接地状態",
            PlayerDebugMetric.HORIZONTAL_SPEED => "水平速度",
            PlayerDebugMetric.VERTICAL_SPEED => "上下速度",
            PlayerDebugMetric.TOTAL_SPEED => "合成速度",
            PlayerDebugMetric.MAX_MOVE_SPEED => "現在の速度上限",
            PlayerDebugMetric.SPEED_TO_LIMIT_RATE => "速度上限に対する割合",
            PlayerDebugMetric.BRAKING => "ブレーキ中",
            PlayerDebugMetric.CHARGE_RATE => "チャージ割合",
            PlayerDebugMetric.BOOST_REMAINING_RATE => "ブースト残量",
            PlayerDebugMetric.CHARGE_MOVE_SPEED_MULTIPLIER => "移動チャージ中の速度倍率",
            PlayerDebugMetric.BOOST_RANK => "ブーストランク",
            PlayerDebugMetric.RANK_INITIAL_SPEED => "ランク別の初速上限",
            PlayerDebugMetric.RANK_STABLE_SPEED => "ランク別の巡航上限",
            PlayerDebugMetric.RANK_SPEED_MULTIPLIER => "ランク別の巡航速度倍率",
            PlayerDebugMetric.RANK_ATTACK_RATE => "ランク別の攻撃ヒット数／秒",
            PlayerDebugMetric.RANK_ATTACK_MULTIPLIER => "ランク別の攻撃レート倍率",
            PlayerDebugMetric.ATTACK_HIT_RATE => "現在の攻撃ヒット数／秒",
            PlayerDebugMetric.ATTACK_DAMAGE => "攻撃判定ごとのダメージ",
            PlayerDebugMetric.HEALTH => "現在の体力",
            PlayerDebugMetric.INVINCIBLE => "無敵状態",
            PlayerDebugMetric.GROUND_SLOPE => "地面の傾斜角",
            PlayerDebugMetric.POSITION => "ワールド位置",
            PlayerDebugMetric.INPUT_DEVICE => "入力デバイス",
            PlayerDebugMetric.CAMERA_SENSITIVITY => "カメラ感度",
            _ => metric.ToString()
        };
    }

    /// <summary>項目の意味と単位を短く説明します。</summary>
    public static string GetDescription(PlayerDebugMetric metric)
    {
        return metric switch
        {
            PlayerDebugMetric.STATE => "PlayerStatusProviderが公開する状態フラグから主要な状態を表示します。",
            PlayerDebugMetric.HORIZONTAL_SPEED => "実際に移動している水平速度です。単位はm/sです。",
            PlayerDebugMetric.VERTICAL_SPEED => "上昇・落下方向の速度です。単位はm/sです。",
            PlayerDebugMetric.MAX_MOVE_SPEED => "PlayerMotorが現在使用している移動速度の上限です。",
            PlayerDebugMetric.SPEED_TO_LIMIT_RATE => "水平速度 ÷ 現在の速度上限。100%で上限速度です。",
            PlayerDebugMetric.CHARGE_RATE => "チャージ中に蓄積している割合です。0～100%で表示します。",
            PlayerDebugMetric.BOOST_REMAINING_RATE => "ブースト中または中断中に残っているゲージ割合です。",
            PlayerDebugMetric.CHARGE_MOVE_SPEED_MULTIPLIER => "移動しながらチャージするときに使用する速度倍率です。",
            PlayerDebugMetric.BOOST_RANK => "現在のチャージ量またはゲージ残量から決まるランクです。",
            PlayerDebugMetric.RANK_SPEED_MULTIPLIER => "選択ランクの巡航速度上限 ÷ ランク0の巡航速度上限です。",
            PlayerDebugMetric.RANK_ATTACK_MULTIPLIER => "選択ランクのヒット数/秒 ÷ ランク0のヒット数/秒です。",
            PlayerDebugMetric.ATTACK_DAMAGE => "攻撃判定ごとの現在ダメージです。対象側のダメージ倍率は含みません。",
            PlayerDebugMetric.HEALTH => "Healthコンポーネントの現在HP / 最大HPです。",
            _ => "Play中の現在値を表示します。必要な項目だけチェックしてください。"
        };
    }

    /// <summary>最初から表示する項目を決めます。</summary>
    /// <returns>初期表示項目ならtrue、それ以外はfalse。</returns>
    private static bool IsEnabledByDefault(PlayerDebugMetric metric)
    {
        return metric switch
        {
            PlayerDebugMetric.TOTAL_SPEED or PlayerDebugMetric.BRAKING or
                PlayerDebugMetric.GROUND_SLOPE or PlayerDebugMetric.POSITION or
                PlayerDebugMetric.INPUT_DEVICE or PlayerDebugMetric.CAMERA_SENSITIVITY => false,
            _ => true
        };
    }
}
#endif

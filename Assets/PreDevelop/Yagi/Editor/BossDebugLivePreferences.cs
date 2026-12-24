using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>Bossの実行時デバッグ項目をプロジェクトごとに保存します。</summary>
public static class BossDebugLivePreferences
{
    /// <summary>Bossウィンドウの主要指標です。</summary>
    public enum Metric
    {
        CURRENT_PHASE,
        CURRENT_STATE,
        PHASE_ACTIVE,
        TRANSITIONING,
        HORIZONTAL_SPEED,
        MOVE_SPEED_LIMIT,
        SPEED_RATE,
        WEAK_POINT_HEALTH,
        WEAK_POINT_STATE,
        ATTACK_DAMAGE,
        WORLD_POSITION
    }

    private static string Prefix => "Yagi.BossDebugLive." + Application.dataPath + ".";
    private static HashSet<string> s_selectedCustomItems;

    /// <summary>値の表示ON/OFFです。</summary>
    public static bool Visible
    {
        get => EditorPrefs.GetBool(Prefix + "Visible", true);
        set => EditorPrefs.SetBool(Prefix + "Visible", value);
    }

    /// <summary>現在選択しているフェーズです。</summary>
    public static BossPhaseID SelectedPhase
    {
        get => (BossPhaseID)EditorPrefs.GetInt(Prefix + "Phase", 0);
        set => EditorPrefs.SetInt(Prefix + "Phase", (int)value);
    }

    /// <summary>主要指標の表示状態を取得します。</summary>
    public static bool IsEnabled(Metric metric)
    {
        return EditorPrefs.GetBool(Prefix + metric, metric != Metric.WORLD_POSITION);
    }

    /// <summary>主要指標の表示状態を変更します。</summary>
    public static void SetEnabled(Metric metric, bool enabled)
    {
        EditorPrefs.SetBool(Prefix + metric, enabled);
    }

    /// <summary>追加数値の表示状態を取得します。</summary>
    public static bool IsCustomEnabled(string id) => GetSelectedCustomItems().Contains(id);

    /// <summary>追加数値の表示状態を変更します。</summary>
    public static void SetCustomEnabled(string id, bool enabled)
    {
        HashSet<string> selected = GetSelectedCustomItems();
        if (enabled) selected.Add(id);
        else selected.Remove(id);
        EditorPrefs.SetString(Prefix + "CustomSelected", string.Join("\n", selected));
    }

    /// <summary>表示項目を初期状態へ戻します。</summary>
    public static void ResetItems()
    {
        foreach (Metric metric in Enum.GetValues(typeof(Metric)))
            EditorPrefs.DeleteKey(Prefix + metric);
        EditorPrefs.DeleteKey(Prefix + "CustomSelected");
        s_selectedCustomItems = null;
    }

    /// <summary>主要指標の日本語表示名を返します。</summary>
    public static string GetLabel(Metric metric)
    {
        return metric switch
        {
            Metric.CURRENT_PHASE => "現在フェーズ",
            Metric.CURRENT_STATE => "現在の行動状態",
            Metric.PHASE_ACTIVE => "選択フェーズの有効状態",
            Metric.TRANSITIONING => "フェーズ遷移中",
            Metric.HORIZONTAL_SPEED => "水平速度",
            Metric.MOVE_SPEED_LIMIT => "通常移動の設定速度",
            Metric.SPEED_RATE => "設定速度に対する割合",
            Metric.WEAK_POINT_HEALTH => "弱点部位の現在HP",
            Metric.WEAK_POINT_STATE => "弱点部位の状態",
            Metric.ATTACK_DAMAGE => "攻撃判定ごとのダメージ",
            Metric.WORLD_POSITION => "ワールド位置",
            _ => metric.ToString()
        };
    }

    /// <summary>項目の意味と単位を短く説明します。</summary>
    public static string GetDescription(Metric metric)
    {
        return metric switch
        {
            Metric.CURRENT_PHASE => "BossPhaseControllerが管理する現在フェーズです。左上で選ぶ監視対象とは別です。",
            Metric.CURRENT_STATE => "BossControllerのステートマシンが実行中の行動です。",
            Metric.PHASE_ACTIVE => "選択したPhase Rootがシーン内で有効かを示します。",
            Metric.HORIZONTAL_SPEED => "BossMotorの実際の水平速度です。単位はm/sです。",
            Metric.MOVE_SPEED_LIMIT => "BossMotorに設定された通常移動速度です。単位はm/sです。",
            Metric.SPEED_RATE => "実際の水平速度 ÷ 通常移動の設定速度です。",
            Metric.WEAK_POINT_HEALTH => "破壊可能部位ごとのHealthの現在HP / 最大HPです。",
            Metric.WEAK_POINT_STATE => "破壊可能部位の通常・破壊・消滅状態です。",
            Metric.ATTACK_DAMAGE => "攻撃判定ごとの現在ダメージです。対象側のダメージ倍率は含みません。",
            _ => "Play中の現在値を表示します。必要な項目だけチェックしてください。"
        };
    }

    /// <summary>選択済みの追加数値を読み込みます。</summary>
    private static HashSet<string> GetSelectedCustomItems()
    {
        if (s_selectedCustomItems != null) return s_selectedCustomItems;
        string saved = EditorPrefs.GetString(Prefix + "CustomSelected", string.Empty);
        s_selectedCustomItems = new HashSet<string>(saved.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries));
        return s_selectedCustomItems;
    }
}

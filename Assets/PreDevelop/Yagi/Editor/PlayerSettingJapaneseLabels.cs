using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEditor;

/// <summary>設定チェッカー内だけで使用する日本語の項目名を提供します。</summary>
public static class PlayerSettingJapaneseLabels
{
    private static readonly Dictionary<string, string> EXACT_LABELS = new(StringComparer.Ordinal)
    {
        { "m_parameterAsset", "設定アセット" },
        { "m_maxHealth", "最大体力" },
        { "m_hpValue", "体力" },
        { "m_maxMoveSpeed", "最高移動速度" },
        { "m_timeToMaxSpeed", "最高速度までの時間" },
        { "m_timeToStop", "停止までの時間" },
        { "m_reverseBrakeMultiplier", "逆方向入力の減速倍率" },
        { "m_rotationSpeed", "旋回速度" },
        { "m_jumpPower", "ジャンプ力" },
        { "m_jumpInputDuration", "ジャンプ入力受付時間" },
        { "m_airMaxMoveSpeed", "空中の最高移動速度" },
        { "m_airTimeToMaxSpeed", "空中で最高速度までの時間" },
        { "m_airResistance", "空気抵抗" },
        { "m_maxFallSpeed", "最大落下速度" },
        { "m_baseHitsPerSecond", "通常攻撃のヒット数／秒" },
        { "m_chargedHitsPerSecond", "チャージ攻撃のヒット数／秒" },
        { "m_hitsPerSecond", "ヒット数／秒" },
        { "m_requiredCharge", "ゲージ必要量" },
        { "m_initialBoostMaxSpeed", "初速ダッシュ最高速度" },
        { "m_stableBoostMaxSpeed", "通常ブースト最高速度" },
        { "m_rankSettings", "ブーストランク別設定" },
        { "m_canReceiveDamage", "ダメージを受ける" },
        { "m_damageMultiplier", "ダメージ倍率" },
        { "m_postHitDuration", "被弾後の無敵時間" },
        { "m_obstacleSkinWidth", "障害物との余白" },
        { "m_obstacleDecelerationPerSecond", "障害物による減速量／秒" },
        { "m_maxStepHeight", "乗り越えられる最大段差" },
        { "m_stepCheckDistance", "段差の検知距離" },
        { "m_stepLowerCheckHeight", "段差下側の検知高さ" },
        { "m_stepForwardOffset", "段差検知の前方位置" },
        { "m_stepClearanceSkin", "段差通過時の余白" },
        { "m_groundCheckRadius", "接地判定の半径" },
        { "m_groundProbeDistance", "地面検知の距離" },
        { "m_maxClimbSlopeAngle", "登れる最大斜面角度" },
        { "m_moveInputSqrThreshold", "移動入力の判定値（二乗）" },
        { "m_vBoostHoldTime", "Vブーストの長押し時間" },
        { "m_requiredGaugeRate", "必要なゲージ割合" },
        { "m_backwardInputThreshold", "後方入力の判定値" },
        { "m_slowMotionScale", "スローモーション倍率" },
        { "m_noChargeTimeout", "チャージなしの制限時間" },
        { "m_explosionRadius", "爆発の半径" },
        { "m_explosionDamage", "爆発ダメージ" },
        { "m_airAttachHoldDuration", "空中張り付きの保持時間" },
        { "m_airAttachFallAcceleration", "空中張り付き時の落下加速度" },
        { "m_airAttachMaxDistance", "空中張り付きの最大距離" },
        { "m_airAttackFallSpeed", "空中攻撃時の落下速度" },
        { "m_airHitStopDuration", "空中ヒットストップ時間" },
        { "m_screenMargin", "画面端の余白" },
        { "m_minimumDistance", "最短距離" }
    };

    private static readonly Dictionary<string, string> WORDS = new(StringComparer.OrdinalIgnoreCase)
    {
        { "player", "Player" }, { "v", "V" }, { "hp", "体力" }, { "health", "体力" },
        { "max", "最大" }, { "min", "最小" }, { "minimum", "最小" }, { "base", "基本" },
        { "initial", "初期" }, { "stable", "通常" }, { "required", "必要" }, { "total", "合計" },
        { "move", "移動" }, { "movement", "移動" }, { "speed", "速度" }, { "acceleration", "加速度" },
        { "deceleration", "減速度" }, { "rotation", "回転" }, { "turn", "旋回" }, { "facing", "向き" },
        { "jump", "ジャンプ" }, { "fall", "落下" }, { "ground", "地面" }, { "air", "空中" },
        { "attack", "攻撃" }, { "hit", "ヒット" }, { "hits", "ヒット数" }, { "damage", "ダメージ" },
        { "charge", "チャージ" }, { "charged", "チャージ" }, { "boost", "ブースト" }, { "rank", "ランク" },
        { "target", "ターゲット" }, { "lock", "ロック" }, { "on", "オン" }, { "camera", "カメラ" },
        { "rail", "レール" }, { "grind", "走行" }, { "drift", "ドリフト" }, { "steering", "操舵" },
        { "obstacle", "障害物" }, { "step", "段差" }, { "collision", "衝突" }, { "check", "判定" },
        { "probe", "検知" }, { "radius", "半径" }, { "distance", "距離" }, { "height", "高さ" },
        { "width", "幅" }, { "depth", "深さ" }, { "offset", "オフセット" }, { "angle", "角度" },
        { "pitch", "上下角度" }, { "horizontal", "水平" }, { "vertical", "垂直" },
        { "forward", "前方" }, { "backward", "後方" }, { "side", "側面" }, { "sideways", "横方向" },
        { "up", "上" }, { "down", "下" }, { "inward", "内側" }, { "outward", "外側" },
        { "input", "入力" }, { "output", "出力" }, { "threshold", "しきい値" }, { "dead", "無効" },
        { "zone", "範囲" }, { "time", "時間" }, { "duration", "継続時間" }, { "delay", "遅延" },
        { "timeout", "制限時間" }, { "interval", "間隔" }, { "grace", "猶予" },
        { "rate", "割合" }, { "ratio", "比率" }, { "scale", "倍率" }, { "multiplier", "倍率" },
        { "amount", "量" }, { "count", "数" }, { "per", "毎" }, { "second", "秒" },
        { "settings", "設定" }, { "setting", "設定" }, { "parameter", "パラメータ" },
        { "asset", "アセット" }, { "profile", "プロファイル" }, { "prefab", "Prefab" },
        { "effect", "エフェクト" }, { "animation", "アニメーション" }, { "audio", "音声" },
        { "layer", "レイヤー" }, { "mask", "マスク" }, { "color", "色" }, { "sprite", "画像" },
        { "sensitivity", "感度" }, { "response", "反応" }, { "smooth", "平滑化" },
        { "resistance", "抵抗" }, { "gravity", "重力" }, { "force", "力" },
        { "launch", "打ち上げ" }, { "landing", "着地" }, { "explosion", "爆発" },
        { "recovery", "復帰" }, { "retreat", "後退" }, { "knockback", "ノックバック" },
        { "slow", "低速" }, { "motion", "動作" }, { "hold", "保持" }, { "start", "開始" },
        { "stop", "停止" }, { "end", "終了" }, { "enabled", "有効" }, { "active", "有効" },
        { "can", "可能" }, { "is", "状態" }, { "use", "使用" }, { "show", "表示" },
        { "receive", "受ける" }, { "post", "後" }, { "before", "前" }, { "after", "後" },
        { "normal", "通常" }, { "reverse", "逆方向" }, { "counter", "逆方向" },
        { "neutral", "ニュートラル" }, { "moving", "移動中" }, { "stationary", "停止中" },
        { "free", "自由" }, { "body", "本体" }, { "skin", "余白" }, { "clearance", "余白" },
        { "slope", "斜面" }, { "detection", "検知" }, { "monitor", "監視" },
        { "action", "アクション" }, { "reference", "参照" }, { "name", "名前" },
        { "value", "値" }, { "data", "データ" }, { "debug", "デバッグ" },
        { "lifetime", "持続時間" }, { "falloff", "減衰" }, { "curve", "曲線" },
        { "actions", "アクション" }, { "airborne", "空中" }, { "apply", "適用" },
        { "assist", "補助" }, { "at", "時" }, { "attach", "張り付き" },
        { "away", "離れる" }, { "blend", "ブレンド" }, { "brake", "ブレーキ" },
        { "center", "中心" }, { "charging", "チャージ中" }, { "contact", "接触" },
        { "cooldown", "再使用待機時間" }, { "damp", "減衰" }, { "dash", "ダッシュ" },
        { "default", "既定" }, { "difference", "差" }, { "direction", "方向" },
        { "dot", "内積" }, { "electric", "電気" }, { "environment", "環境" },
        { "event", "イベント" }, { "exit", "終了" }, { "focus", "注視" },
        { "from", "から" }, { "full", "満タン" }, { "grounded", "接地中" },
        { "half", "半分" }, { "hitboxes", "攻撃判定" }, { "identifier", "識別子" },
        { "ignore", "無視" }, { "influence", "影響" }, { "invincibility", "無敵" },
        { "key", "キー" }, { "layers", "レイヤー" }, { "lift", "上昇" },
        { "local", "ローカル" }, { "log", "ログ" }, { "look", "視線" },
        { "low", "低い" }, { "natural", "自然" }, { "no", "なし" },
        { "orbit", "周回" }, { "origin", "原点" }, { "padding", "余白" },
        { "parallel", "平行" }, { "parameters", "パラメータ" }, { "prevention", "防止" },
        { "receiver", "受信先" }, { "recharge", "再充填" }, { "reduction", "低下量" },
        { "reticle", "照準" }, { "ride", "乗る" }, { "sample", "サンプル" },
        { "search", "検索" }, { "stick", "スティック" }, { "tilt", "傾き" },
        { "to", "まで" }, { "transfer", "移動" }, { "ui", "UI" },
        { "x", "X" }, { "y", "Y" }, { "chain", "チェーン" },
        { "changed", "変更済み" }, { "component", "コンポーネント" },
        { "controller", "制御" }, { "device", "デバイス" }, { "emitter", "発生元" },
        { "hurtbox", "被弾判定" }, { "left", "左" }, { "machine", "機構" },
        { "manager", "管理" }, { "mode", "モード" }, { "model", "モデル" },
        { "motor", "移動処理" }, { "place", "表示位置" }, { "presenter", "表示" },
        { "preset", "プリセット" }, { "process", "処理" }, { "provider", "提供元" },
        { "reader", "読込" }, { "right", "右" }, { "rumble", "振動" },
        { "sequence", "順序" }, { "sequential", "連続" }, { "shoe", "シューズ" },
        { "spline", "曲線" }, { "state", "状態" }, { "status", "状態" },
        { "table", "一覧" }, { "transform", "位置・回転" },
        { "animator", "アニメーター" }, { "behavior", "行動" }, { "bool", "真偽値" },
        { "boss", "Boss" }, { "broken", "破壊済み" }, { "clip", "クリップ" },
        { "collider", "当たり判定" }, { "control", "制御" }, { "core", "コア" },
        { "decal", "デカール" }, { "decision", "判断" }, { "definitions", "定義" },
        { "destruction", "破壊" }, { "draw", "描画" }, { "drop", "落下" },
        { "emissive", "発光" }, { "final", "最終" }, { "fire", "発射" },
        { "footprint", "接地範囲" }, { "gameplay", "ゲーム進行" }, { "gizmo", "ギズモ" },
        { "hitbox", "攻撃判定" }, { "id", "識別子" }, { "ids", "識別子" },
        { "int", "整数" }, { "mesh", "メッシュ" }, { "missile", "ミサイル" },
        { "navigation", "移動経路" }, { "object", "オブジェクト" }, { "objective", "達成条件" },
        { "oil", "オイル" }, { "parent", "親" }, { "parts", "部位" },
        { "phase", "フェーズ" }, { "point", "地点" }, { "points", "地点" },
        { "property", "プロパティ" }, { "qte", "QTE" }, { "references", "参照" },
        { "registry", "登録一覧" }, { "request", "要求" }, { "root", "Root" },
        { "route", "経路" }, { "shared", "共有" }, { "sound", "音声" },
        { "trigger", "トリガー" }, { "type", "種類" }, { "visual", "表示" }
    };

    /// <summary>既に日本語のInspector名を優先し、それ以外をチェッカー専用の日本語名に変換します。</summary>
    /// <returns>このチェッカー内で表示する項目名。</returns>
    public static string GetLabel(SerializedProperty property)
    {
        if (Regex.IsMatch(property.displayName, "[ぁ-んァ-ヶ一-龯]")) return property.displayName;
        return GetLabel(property.name);
    }

    /// <summary>実行時プロパティやフィールド名をチェッカー用の日本語名に変換します。</summary>
    /// <returns>日本語の項目名。</returns>
    public static string GetLabel(string rawName)
    {
        if (EXACT_LABELS.TryGetValue(rawName, out string exact)) return exact;
        if (rawName.StartsWith("data[", StringComparison.Ordinal))
        {
            string indexText = rawName.Substring(5).TrimEnd(']');
            return int.TryParse(indexText, out int index) ? $"要素 {index + 1}" : "要素";
        }

        string name = rawName.StartsWith("m_", StringComparison.Ordinal)
            ? rawName.Substring(2)
            : rawName;
        MatchCollection parts = Regex.Matches(name, "[A-Z]+(?=[A-Z][a-z]|$)|[A-Z]?[a-z]+|[0-9]+");
        if (parts.Count == 0) return rawName;
        string label = string.Empty;
        foreach (Match part in parts)
            label += WORDS.TryGetValue(part.Value, out string japanese) ? japanese : part.Value;
        return label;
    }
}

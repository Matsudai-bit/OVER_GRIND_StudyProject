/// <summary>
/// IK 計算の基準となるボーン姿勢の扱い方を定義します。
/// </summary>
public enum IkPoseSourceMode
{
    /// <summary>
    /// アニメーション再生の有無を自動判定し、停止中や未設定時は基準ポーズから追従します。
    /// </summary>
    POSE_MODE_AUTO,

    /// <summary>
    /// 毎フレーム現在のアニメーション姿勢を基準として IK で上書きします。
    /// </summary>
    POSE_MODE_ANIMATION_OVERRIDE,

    /// <summary>
    /// 常に記録済みの基準ポーズへ戻してから IK を適用します。
    /// </summary>
    POSE_MODE_STATIC_POSE
}
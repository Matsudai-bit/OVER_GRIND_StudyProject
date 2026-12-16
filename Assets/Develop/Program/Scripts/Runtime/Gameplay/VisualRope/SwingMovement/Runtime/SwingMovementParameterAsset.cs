// SwingMovementParameterAsset.cs
// Unity 6.3 / ボスのモデルアニメーションと移動カーブの同期設定
using UnityEngine;

/// <summary>Clip全体の正規化時間で評価する移動カーブを保持します。</summary>
[CreateAssetMenu(fileName = "SwingMovementParameters", menuName = "Rope/Swing Movement Parameters")]
public sealed class SwingMovementParameterAsset : ScriptableObject
{
    [Header("同期するアニメーション")]
    // モデルの動作を定義するClip（ルート移動は別管理）
    [SerializeField] private AnimationClip m_animationClip;

    [Header("移動カーブ（横軸：Clip全体の0～1）")]
    // アンカー周りの角度進行率。負の値で振りかぶる。
    [SerializeField] private AnimationCurve m_swingCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
    // アンカーとの距離の進行率（0～1に制限）
    [SerializeField] private AnimationCurve m_radiusCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
    // 開始姿勢から着地姿勢までの回転進行率
    [SerializeField] private AnimationCurve m_rotationCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

    /// <summary>同期対象のClipを取得します。</summary>
    public AnimationClip AnimationClip => m_animationClip;
    /// <summary>角度の進行率を取得します。</summary>
    public AnimationCurve SwingCurve => m_swingCurve;
    /// <summary>半径の進行率を取得します。</summary>
    public AnimationCurve RadiusCurve => m_radiusCurve;
    /// <summary>姿勢の進行率を取得します。</summary>
    public AnimationCurve RotationCurve => m_rotationCurve;
    /// <summary>Clipの長さ（秒）を取得します。</summary>
    public float Duration => m_animationClip != null ? m_animationClip.length : 0f;
    /// <summary>Clipのサンプル間隔から計算した終端フレームを取得します。</summary>
    public float EndFrame => m_animationClip != null ? Duration * m_animationClip.frameRate : 0f;

    /// <summary>カーブが開始・終了地点を連続的に通るか検証します。</summary>
    /// <param name="reason">無効な場合の理由。</param>
    /// <returns>true：有効。false：設定不備。</returns>
    public bool TryValidate(out string reason)
    {
        if (Duration <= 0f || EndFrame <= 0f)
        {
            reason = "長さのあるAnimationClipを設定してください。";
            return false;
        }
        if (!IsValidCurve(m_swingCurve) || !IsValidCurve(m_radiusCurve) || !IsValidCurve(m_rotationCurve))
        {
            reason = "各カーブの最初のキーを(0, 0)、最後を(1, 1)にしてください。";
            return false;
        }
        reason = string.Empty;
        return true;
    }

    /// <summary>カーブの定義域と端点を検証します。</summary>
    private static bool IsValidCurve(AnimationCurve curve)
    {
        const float tolerance = 0.00001f;
        if (curve == null || curve.length < 2) return false;
        Keyframe first = curve[0];
        Keyframe last = curve[curve.length - 1];
        if (Mathf.Abs(first.time) > tolerance || Mathf.Abs(first.value) > tolerance ||
            Mathf.Abs(last.time - 1f) > tolerance || Mathf.Abs(last.value - 1f) > tolerance) return false;
        for (int i = 0; i < curve.length; i++)
        {
            Keyframe key = curve[i];
            if (float.IsNaN(key.time) || float.IsInfinity(key.time) ||
                float.IsNaN(key.value) || float.IsInfinity(key.value) ||
                float.IsNaN(key.inTangent) || float.IsNaN(key.outTangent)) return false;
        }
        return true;
    }
}

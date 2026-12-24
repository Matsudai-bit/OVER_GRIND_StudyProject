using UnityEngine;

namespace CameraShakeSystem
{
    /// <summary>
    /// カメラ振動の再生リクエスト情報です。
    /// </summary>
    public readonly struct CameraShakeRequest
    {
        /// <summary>使用する振動プリセット。</summary>
        public CameraShakePreset Preset { get; }

        /// <summary>空間計算モード。</summary>
        public CameraShakeSpace Space { get; }

        /// <summary>発生源のワールド座標（AT_POSITION 時）。</summary>
        public Vector3 Position { get; }

        /// <summary>追従対象の Transform（FOLLOW_TARGET 時）。</summary>
        public Transform Target { get; }

        /// <summary>ループ設定の上書き値（null の場合はプリセット設定を使用）。</summary>
        public bool? LoopOverride { get; }

        /// <summary>強度倍率。</summary>
        public float StrengthMultiplier { get; }

        /// <summary>
        /// リクエストを生成します。
        /// </summary>
        private CameraShakeRequest(CameraShakePreset preset, CameraShakeSpace space,
            Vector3 position, Transform target, bool? loopOverride, float strengthMultiplier)
        {
            Preset = preset;
            Space = space;
            Position = position;
            Target = target;
            LoopOverride = loopOverride;
            StrengthMultiplier = Mathf.Max(0f, strengthMultiplier);
        }

        /// <summary>
        /// 2D 振動リクエストを生成します。
        /// </summary>
        /// <param name="preset">振動プリセット。</param>
        /// <param name="loopOverride">ループ設定の上書き（任意）。</param>
        /// <param name="strengthMultiplier">強度倍率。</param>
        /// <returns>生成されたリクエスト。</returns>
        public static CameraShakeRequest Create2D(CameraShakePreset preset,
            bool? loopOverride = null, float strengthMultiplier = 1f)
        {
            return new CameraShakeRequest(preset, CameraShakeSpace.TWO_DIMENSIONAL, Vector3.zero, null, loopOverride, strengthMultiplier);
        }

        /// <summary>
        /// 指定座標での 3D 振動リクエストを生成します。
        /// </summary>
        /// <param name="preset">振動プリセット。</param>
        /// <param name="position">発生源のワールド座標。</param>
        /// <param name="loopOverride">ループ設定の上書き（任意）。</param>
        /// <param name="strengthMultiplier">強度倍率。</param>
        /// <returns>生成されたリクエスト。</returns>
        public static CameraShakeRequest Create3DAtPosition(CameraShakePreset preset, Vector3 position,
            bool? loopOverride = null, float strengthMultiplier = 1f)
        {
            return new CameraShakeRequest(preset, CameraShakeSpace.AT_POSITION, position, null, loopOverride, strengthMultiplier);
        }

        /// <summary>
        /// Transform 追従型の 3D 振動リクエストを生成します。
        /// </summary>
        /// <param name="preset">振動プリセット。</param>
        /// <param name="target">追従対象の Transform。</param>
        /// <param name="loopOverride">ループ設定の上書き（任意）。</param>
        /// <param name="strengthMultiplier">強度倍率。</param>
        /// <returns>生成されたリクエスト。</returns>
        public static CameraShakeRequest Create3DFollowing(CameraShakePreset preset, Transform target,
            bool? loopOverride = null, float strengthMultiplier = 1f)
        {
            return new CameraShakeRequest(preset, CameraShakeSpace.FOLLOW_TARGET, Vector3.zero, target, loopOverride, strengthMultiplier);
        }
    }
}
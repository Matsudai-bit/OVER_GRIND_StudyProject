using UnityEngine;

/// <summary>
/// 片脚の接地ロック状態・ハイブリッド判定（自動／Animatorカーブ／外部制御）・ワールド固定座標を管理します。
/// </summary>
public sealed class MechFootLockTracker
{
    /// <summary>
    /// 足の接地ロック判定方式を示す列挙型です。
    /// </summary>
    public enum LockDetectionMode
    {
        /// <summary>アニメーション上の足裏高さと上昇速度から自動判定します。</summary>
        LOCK_AUTO,

        /// <summary>Animator の Float カーブパラメータのみで判定します。</summary>
        LOCK_ANIMATOR_CURVE,

        /// <summary>カーブが設定されていればカーブを優先し、未設定なら自動判定＋外部制御を使用します。</summary>
        LOCK_HYBRID
    }

    /// <summary>ゼロ除算回避用のイプシロン。</summary>
    private const float EPSILON = 0.0001f;

    /// <summary>Animator カーブ値をロック状態とみなす閾値。</summary>
    private const float CURVE_LOCK_THRESHOLD = 0.5f;

    /// <summary>ロック中かどうか。</summary>
    private bool m_isLocked;

    /// <summary>現在補間中のロックウェイト（0〜1）。</summary>
    private float m_currentLockWeight;

    /// <summary>接地ロックした瞬間のエンドエフェクタのワールド位置。</summary>
    private Vector3 m_lockedWorldPosition;

    /// <summary>接地ロックした瞬間のエンドエフェクタのワールド回転。</summary>
    private Quaternion m_lockedWorldRotation = Quaternion.identity;

    /// <summary>接地ロックした瞬間のキャラクター本体 Y 軸角度（度）。</summary>
    private float m_lockedBodyYawDegrees;

    /// <summary>前フレームの接地基準点の床面からの高さ。</summary>
    private float m_previousGroundHeight;

    /// <summary>前フレーム高さが初期化済みかどうか。</summary>
    private bool m_hasPreviousHeight;

    /// <summary>外部スクリプトによる強制ロック上書きが有効かどうか。</summary>
    private bool m_hasExternalOverride;

    /// <summary>外部スクリプトによる強制ロック状態。</summary>
    private bool m_externalLockState;

    /// <summary>直近のアニメーション足位置とロック位置の水平ズレ距離（メートル）。</summary>
    private float m_lastDriftDistance;

    /// <summary>直近の接地基準点の床面からの高さ（メートル）。</summary>
    private float m_lastHeightAboveGround;

    /// <summary>現在ロック中かどうかを取得します。</summary>
    public bool IsLocked => m_isLocked;

    /// <summary>現在のロックウェイト（0〜1）を取得します。</summary>
    public float CurrentLockWeight => m_currentLockWeight;

    /// <summary>現在ロックしているワールド座標を取得します。</summary>
    public Vector3 LockedWorldPosition => m_lockedWorldPosition;

    /// <summary>現在ロックしているワールド回転を取得します。</summary>
    public Quaternion LockedWorldRotation => m_lockedWorldRotation;

    /// <summary>ロックした瞬間のキャラクター本体 Y 軸角度（度）を取得します。</summary>
    public float LockedBodyYawDegrees => m_lockedBodyYawDegrees;

    /// <summary>直近のアニメーション足位置とロック位置のズレ距離（メートル）を取得します。</summary>
    public float LastDriftDistance => m_lastDriftDistance;

    /// <summary>直近の接地基準点の床面からの高さ（メートル）を取得します。</summary>
    public float LastHeightAboveGround => m_lastHeightAboveGround;

    /// <summary>
    /// 外部スクリプトから強制的にロック状態を指定します。
    /// </summary>
    /// <param name="isLocked">true でロック、false で強制解除します。</param>
    public void SetExternalLockOverride(bool isLocked)
    {
        m_hasExternalOverride = true;
        m_externalLockState = isLocked;
    }

    /// <summary>
    /// 外部スクリプトからのロック上書きを解除し、通常判定へ戻します。
    /// </summary>
    public void ClearExternalLockOverride()
    {
        m_hasExternalOverride = false;
    }

    /// <summary>
    /// ロック状態を完全にリセットします（テレポート時や無効化時に使用）。
    /// </summary>
    public void ResetLockState()
    {
        m_isLocked = false;
        m_currentLockWeight = 0f;
        m_hasPreviousHeight = false;
        m_lastDriftDistance = 0f;
        m_lastHeightAboveGround = 0f;
    }

    /// <summary>
    /// 今フレームのロック状態・固定ワールド座標・有効ウェイトを更新します。
    /// </summary>
    /// <param name="endEffectorWorldPos">アニメーション上の足先（エンドエフェクタ）ワールド座標。</param>
    /// <param name="endEffectorWorldRot">アニメーション上の足先（エンドエフェクタ）ワールド回転。</param>
    /// <param name="contactPointWorldPos">接地判定に使う足裏／つま先基準点のワールド座標。</param>
    /// <param name="rootBoneWorldPos">脚の付け根ボーンのワールド座標。</param>
    /// <param name="totalChainLength">脚チェーンの合計長さ。</param>
    /// <param name="groundPlaneY">平面の床 Y 座標。</param>
    /// <param name="bodyYawDegrees">キャラクター本体の現在 Y 軸角度（度）。</param>
    /// <param name="detectionMode">ロック判定方式。</param>
    /// <param name="hasValidCurve">Animator に有効なカーブパラメータが存在するかどうか。</param>
    /// <param name="curveValue">Animator カーブの現在値（0〜1）。</param>
    /// <param name="lockEnterHeight">自動ロックを開始する床面からの高さ。</param>
    /// <param name="lockExitHeight">自動ロックを解除する床面からの高さ。</param>
    /// <param name="unlockRiseSpeed">自動ロックを解除する足の上昇速度閾値（m/s、0 で無効）。</param>
    /// <param name="maxLockDriftRatio">脚長に対する最大許容ズレ比率。</param>
    /// <param name="maxReachRatio">脚長に対する最大到達リーチ比率。</param>
    /// <param name="lockInSpeed">ロック開始時のウェイト立ち上がり速度。</param>
    /// <param name="lockOutSpeed">ロック解除時のウェイト減衰速度。</param>
    /// <param name="deltaTime">フレーム経過時間（秒）。</param>
    /// <returns>今フレームで IK に適用すべき最終ロックウェイト（0〜1）。</returns>
    public float UpdateLockState(
        Vector3 endEffectorWorldPos,
        Quaternion endEffectorWorldRot,
        Vector3 contactPointWorldPos,
        Vector3 rootBoneWorldPos,
        float totalChainLength,
        float groundPlaneY,
        float bodyYawDegrees,
        LockDetectionMode detectionMode,
        bool hasValidCurve,
        float curveValue,
        float lockEnterHeight,
        float lockExitHeight,
        float unlockRiseSpeed,
        float maxLockDriftRatio,
        float maxReachRatio,
        float lockInSpeed,
        float lockOutSpeed,
        float deltaTime)
    {
        float heightAboveGround = contactPointWorldPos.y - groundPlaneY;
        m_lastHeightAboveGround = heightAboveGround;

        // 接地基準点の上昇速度を算出する。
        float verticalVelocity = 0f;
        if (m_hasPreviousHeight && deltaTime > EPSILON)
        {
            verticalVelocity = (heightAboveGround - m_previousGroundHeight) / deltaTime;
        }

        m_previousGroundHeight = heightAboveGround;
        m_hasPreviousHeight = true;

        // ハイブリッド判定で今フレームの目標ロック有無およびカーブ重みを決定する。
        bool shouldLock = EvaluateShouldLock(
            detectionMode,
            hasValidCurve,
            curveValue,
            heightAboveGround,
            verticalVelocity,
            lockEnterHeight,
            lockExitHeight,
            unlockRiseSpeed,
            out float targetRawWeight);

        // 新たに接地ロックした瞬間、エンドエフェクタの現在ワールド位置・回転と本体向きを記録する。
        if (shouldLock && !m_isLocked)
        {
            m_isLocked = true;
            m_lockedWorldPosition = endEffectorWorldPos;
            m_lockedWorldRotation = endEffectorWorldRot;
            m_lockedBodyYawDegrees = bodyYawDegrees;
        }
        else if (!shouldLock)
        {
            m_isLocked = false;
        }

        // 未ロック時はロック座標をアニメーション足位置へ追従させ、次のロック開始時の跳ねを防ぐ。
        if (!m_isLocked && m_currentLockWeight <= EPSILON)
        {
            m_lockedWorldPosition = endEffectorWorldPos;
            m_lockedWorldRotation = endEffectorWorldRot;
            m_lockedBodyYawDegrees = bodyYawDegrees;
        }

        // 本体の移動・回転によるズレ量と脚の物理リーチ限界を評価し、破綻前にソフト制御する。
        float safeFactor = 1f;
        if (m_isLocked || m_currentLockWeight > EPSILON)
        {
            Vector3 driftVector = m_lockedWorldPosition - endEffectorWorldPos;
            driftVector.y = 0f;
            float driftDistance = driftVector.magnitude;
            m_lastDriftDistance = driftDistance;

            float maxDriftDistance = Mathf.Max(0.1f, totalChainLength * maxLockDriftRatio);
            float driftFadeStart = maxDriftDistance * 0.7f;

            // 最大ズレ距離を超えた場合はロック座標自体を許容範囲内へソフトドラッグして極端な引きずりを防ぐ。
            if (driftDistance > maxDriftDistance && driftDistance > EPSILON)
            {
                Vector3 clampedHorizontal = endEffectorWorldPos + (driftVector / driftDistance) * maxDriftDistance;
                m_lockedWorldPosition.x = clampedHorizontal.x;
                m_lockedWorldPosition.z = clampedHorizontal.z;
                m_lastDriftDistance = maxDriftDistance;
            }

            float driftWeight = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(driftFadeStart, maxDriftDistance, driftDistance));

            // 脚の付け根からロック位置までの距離がリーチ限界に近づいたら滑らかに緩める。
            float reachDistance = Vector3.Distance(rootBoneWorldPos, m_lockedWorldPosition);
            float maxReachDistance = Mathf.Max(0.1f, totalChainLength * maxReachRatio);
            float reachFadeStart = maxReachDistance * 0.92f;
            float reachWeight = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(reachFadeStart, maxReachDistance * 1.05f, reachDistance));

            safeFactor = Mathf.Min(driftWeight, reachWeight);
        }
        else
        {
            m_lastDriftDistance = 0f;
        }

        // ロック開始は素早く、解除は滑らかにウェイトを補間する。
        float desiredWeight = targetRawWeight * safeFactor;
        float blendSpeed = desiredWeight > m_currentLockWeight ? lockInSpeed : lockOutSpeed;
        float blend = 1f - Mathf.Exp(-blendSpeed * Mathf.Max(0f, deltaTime));
        m_currentLockWeight = Mathf.Lerp(m_currentLockWeight, desiredWeight, blend);

        return m_currentLockWeight;
    }

    /// <summary>
    /// 外部上書き・Animator カーブ・自動判定から今フレームのロック目標を評価します。
    /// </summary>
    /// <returns>
    /// true：足を地面へロックすべき状態です。
    /// false：ロックを解除すべき状態です。
    /// </returns>
    private bool EvaluateShouldLock(
        LockDetectionMode detectionMode,
        bool hasValidCurve,
        float curveValue,
        float heightAboveGround,
        float verticalVelocity,
        float lockEnterHeight,
        float lockExitHeight,
        float unlockRiseSpeed,
        out float targetRawWeight)
    {
        // 1. 外部スクリプトからの強制上書きが有効な場合は最優先する。
        if (m_hasExternalOverride)
        {
            targetRawWeight = m_externalLockState ? 1f : 0f;
            return m_externalLockState;
        }

        // 2. Animator カーブを使用するモードで有効なパラメータがある場合はカーブ値で制御する。
        bool useCurve = (detectionMode == LockDetectionMode.LOCK_ANIMATOR_CURVE ||
                         detectionMode == LockDetectionMode.LOCK_HYBRID) && hasValidCurve;
        if (useCurve)
        {
            float clampedCurve = Mathf.Clamp01(curveValue);
            targetRawWeight = clampedCurve;
            return clampedCurve >= CURVE_LOCK_THRESHOLD;
        }

        if (detectionMode == LockDetectionMode.LOCK_ANIMATOR_CURVE)
        {
            targetRawWeight = 0f;
            return false;
        }

        // 3. 自動判定（ヒステリシス付き高さ判定＋上昇速度による早期離地判定）。
        float safeExitHeight = Mathf.Max(lockEnterHeight + 0.05f, lockExitHeight);
        bool nextLockState;

        if (m_isLocked)
        {
            bool isTooHigh = heightAboveGround >= safeExitHeight;
            bool isRisingFast = unlockRiseSpeed > EPSILON &&
                                verticalVelocity >= unlockRiseSpeed &&
                                heightAboveGround > lockEnterHeight * 0.5f;
            nextLockState = !isTooHigh && !isRisingFast;
        }
        else
        {
            bool isLowEnough = heightAboveGround <= lockEnterHeight;
            bool isNotRisingFast = unlockRiseSpeed <= EPSILON || verticalVelocity < unlockRiseSpeed;
            nextLockState = isLowEnough && isNotRisingFast;
        }

        targetRawWeight = nextLockState ? 1f : 0f;
        return nextLockState;
    }
}
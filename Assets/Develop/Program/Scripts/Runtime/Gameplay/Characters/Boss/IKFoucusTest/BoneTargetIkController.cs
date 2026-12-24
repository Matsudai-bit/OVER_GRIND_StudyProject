using System.Collections.Generic;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// ボーンの一部を制御し、ターゲットオブジェクトへ追従させる IK コンポーネントです。
/// アニメーションの上書き、静止モデルでの追従、Edit モードでのリアルタイム確認に対応します。
/// </summary>
[ExecuteAlways]
public class BoneTargetIkController : MonoBehaviour
{
    // デフォルトの反復回数
    private const int DEFAULT_ITERATIONS = 10;

    // 最小の反復回数
    private const int MIN_ITERATIONS = 1;

    // 最大の反復回数
    private const int MAX_ITERATIONS = 50;

    // 位置モード時のデフォルト許容距離（メートル）
    private const float DEFAULT_POSITION_TOLERANCE = 0.001f;

    // エイムモード時のデフォルト許容角度（度）
    private const float DEFAULT_AIM_ANGLE_TOLERANCE = 0.1f;

    // 最小ウェイト値
    private const float MIN_WEIGHT = 0.0f;

    // 最大ウェイト値
    private const float MAX_WEIGHT = 1.0f;

    // 最小追従速度（0 で即時追従）
    private const float MIN_FOLLOW_SPEED = 0.0f;

    // デフォルトの最大曲げ角度（度）
    private const float DEFAULT_MAX_BEND_ANGLE = 180.0f;

    // アニメーション更新の有無を判別する回転差のしきい値（度）
    private const float ROTATION_MATCH_TOLERANCE = 0.01f;

    // ターゲット自動作成時の前方オフセット距離（メートル）
    private const float AUTO_TARGET_OFFSET_DISTANCE = 1.0f;

    // ギズモの球半径
    private const float GIZMO_SPHERE_RADIUS = 0.03f;

    // ギズモの軸表示長さ
    private const float GIZMO_AXIS_LENGTH = 0.3f;

    // 追従対象のターゲット Transform
    [Header("1. ターゲット設定")]
    [SerializeField, Tooltip("ボーンの先端を向けたい・近づけたいターゲットオブジェクトを指定します。")]
    private Transform m_targetTransform = null;

    // ターゲットへの追従速度（0 以下で即時追従）
    [SerializeField, Min(MIN_FOLLOW_SPEED), Tooltip("ターゲットへの追従速度です。0 で遅延なく即時追従します。")]
    private float m_targetFollowSpeed = MIN_FOLLOW_SPEED;

    // IK の解決モード
    [Header("2. ボーン・先端設定")]
    [SerializeField, Tooltip("IK_MODE_AIM：先端の向きを合わせる / IK_MODE_POSITION：先端の位置を合わせる")]
    private IkSolveMode m_solveMode = IkSolveMode.IK_MODE_AIM;

    // ボーンチェーン自動構築用の開始ボーン（親側）
    [SerializeField, Tooltip("自動取得に使う開始ボーン（親側：例 Spine や UpperArm）。")]
    private Transform m_rootBoneTransform = null;

    // 先端位置または向きを表す Transform
    [SerializeField, Tooltip("ターゲットへ向ける先端 Transform（例 Head、銃口、手先など）。")]
    private Transform m_tipTransform = null;

    // エイムモード時にターゲットへ向ける先端のローカル軸
    [SerializeField, Tooltip("IK_MODE_AIM 時にターゲットへ向ける先端のローカル軸です。Scene ビューの青い線を目安にします。")]
    private Vector3 m_localAimAxis = Vector3.forward;

    // 制御するボーン設定のリスト（親から子の順）
    [SerializeField, Tooltip("IK で回転させるボーンのリストです（必ず親から子の順に並べます）。")]
    private List<IkBoneSetting> m_boneSettings = new List<IkBoneSetting>();

    // 全体の IK 影響度（0.0：無効、1.0：完全適用）
    [Header("3. IK 調整・動作モード")]
    [SerializeField, Range(MIN_WEIGHT, MAX_WEIGHT), Tooltip("IK の影響度です（0 で元の姿勢、1 で完全に IK を適用）。")]
    private float m_ikWeight = MAX_WEIGHT;

    // 基準ポーズの扱い方
    [SerializeField, Tooltip("通常は POSE_MODE_AUTO のままでアニメーション有無を自動判定します。")]
    private IkPoseSourceMode m_poseSourceMode = IkPoseSourceMode.POSE_MODE_AUTO;

    // IK ソルバーの反復計算回数
    [SerializeField, Range(MIN_ITERATIONS, MAX_ITERATIONS), Tooltip("計算精度です。ボーン数が多い場合は増やしてください。")]
    private int m_iterations = DEFAULT_ITERATIONS;

    // 位置追従モード時の許容誤差（メートル）
    [SerializeField, Min(0.0f), Tooltip("IK_MODE_POSITION 時に到達とみなす誤差距離（メートル）です。")]
    private float m_positionTolerance = DEFAULT_POSITION_TOLERANCE;

    // エイムモード時の許容角度誤差（度）
    [SerializeField, Min(0.0f), Tooltip("IK_MODE_AIM 時に一致とみなす誤差角度（度）です。")]
    private float m_aimAngleTolerance = DEFAULT_AIM_ANGLE_TOLERANCE;

    // Edit モード（再生前）でも Scene ビューへリアルタイム反映するかどうか
    [Header("4. シーンビュープレビュー・デバッグ")]
    [SerializeField, Tooltip("オンにすると再生していない Edit モード中でも Scene ビューでリアルタイムに追従確認できます。")]
    private bool m_previewInEditMode = true;

    // Scene ビューにギズモを表示するかどうか
    [SerializeField, Tooltip("Scene ビューにボーンの接続線・エイム軸・ターゲットへの線を表示します。")]
    private bool m_drawDebugGizmos = true;

    // Scene ビュー上でターゲット移動ハンドルを表示するかどうか
    [SerializeField, Tooltip("このオブジェクト選択中に Scene ビューでターゲットを直接ドラッグ移動できるようにします。")]
    private bool m_showSceneTargetHandle = true;

    // IK 計算ソルバー
    private readonly CcdIkSolver m_ikSolver = new CcdIkSolver();

    // 参照キャッシュ用 Animator
    private Animator m_cachedAnimator = null;

    // 参照キャッシュ用レガシー Animation
    private Animation m_cachedLegacyAnimation = null;

    // 各ボーンの直近アニメーション姿勢キャッシュ（Play モード自動判定用）
    private Quaternion[] m_lastAnimatedLocalRotations = null;

    // 各ボーンの直近 IK 適用後姿勢キャッシュ（Play モード自動判定用）
    private Quaternion[] m_lastIkAppliedLocalRotations = null;

    // 前フレームで IK により回転が変更されたかどうかのフラグ配列
    private bool[] m_wasModifiedByIkLastFrame = null;

    // 補間後の現在のターゲット座標
    private Vector3 m_currentTargetPosition = Vector3.zero;

    // ターゲット座標が初期化済みかどうか
    private bool m_hasInitializedTargetPosition = false;

    /// <summary>
    /// 現在のターゲット Transform を取得します。
    /// </summary>
    public Transform TargetTransform => m_targetTransform;

    /// <summary>
    /// 開始ボーン Transform を取得します。
    /// </summary>
    public Transform RootBoneTransform => m_rootBoneTransform;

    /// <summary>
    /// 先端 Transform を取得します。
    /// </summary>
    public Transform TipTransform => m_tipTransform;

    /// <summary>
    /// 全体の IK 影響度を取得します。
    /// </summary>
    public float IkWeight => m_ikWeight;

    /// <summary>
    /// 現在の IK 解決モードを取得します。
    /// </summary>
    public IkSolveMode SolveMode => m_solveMode;

    /// <summary>
    /// 現在の基準ポーズ取得モードを取得します。
    /// </summary>
    public IkPoseSourceMode PoseSourceMode => m_poseSourceMode;

    /// <summary>
    /// Edit モードでのリアルタイムプレビューが有効かどうかを取得します。
    /// </summary>
    public bool PreviewInEditMode => m_previewInEditMode;

    /// <summary>
    /// Scene ビュー上でターゲット操作ハンドルを表示するかどうかを取得します。
    /// </summary>
    public bool ShowSceneTargetHandle => m_showSceneTargetHandle;

    /// <summary>
    /// 登録されているボーン設定リストを読み取り専用で取得します。
    /// </summary>
    public IReadOnlyList<IkBoneSetting> BoneSettings => m_boneSettings;

    /// <summary>
    /// アニメーション関連コンポーネントの参照と基準ポーズを初期化します。
    /// </summary>
    private void Awake()
    {
        CacheAnimationComponents();
        EnsureInitialPoseCaptured();
    }

    /// <summary>
    /// 有効化時の初期化および Edit モードプレビュー購読を行います。
    /// </summary>
    private void OnEnable()
    {
        CacheAnimationComponents();
        EnsureInitialPoseCaptured();
        ResetPlayModeTrackingBuffers();
        m_hasInitializedTargetPosition = false;

#if UNITY_EDITOR
        EditorApplication.update -= UpdateEditorPreview;
        EditorApplication.update += UpdateEditorPreview;
        EditorApplication.playModeStateChanged -= HandlePlayModeStateChanged;
        EditorApplication.playModeStateChanged += HandlePlayModeStateChanged;
#endif
    }

    /// <summary>
    /// 無効化時に Edit モードプレビュー購読を解除し、Edit モードなら基準ポーズへ復元します。
    /// </summary>
    private void OnDisable()
    {
#if UNITY_EDITOR
        EditorApplication.update -= UpdateEditorPreview;
        EditorApplication.playModeStateChanged -= HandlePlayModeStateChanged;
#endif

        if (!Application.isPlaying)
        {
            RestoreInitialPose();
        }
    }

    /// <summary>
    /// Play モード中にアニメーション評価後のボーンへ IK を適用します。
    /// </summary>
    private void LateUpdate()
    {
        if (!Application.isPlaying)
        {
            return;
        }

        EvaluatePlayModeIk();
    }

    /// <summary>
    /// 追従対象のターゲット Transform を変更します。
    /// </summary>
    /// <param name="targetTransform">新しいターゲット Transform。null を渡すと追従を停止します。</param>
    /// <param name="snapImmediately">true の場合、補間を待たず即座に新ターゲット位置へ切り替えます。</param>
    public void SetTarget(Transform targetTransform, bool snapImmediately = false)
    {
        m_targetTransform = targetTransform;

        if (snapImmediately || m_targetTransform == null)
        {
            m_hasInitializedTargetPosition = false;
        }
    }

    /// <summary>
    /// 全体の IK 影響度を設定します。
    /// </summary>
    /// <param name="weight">IK 影響度（0.0 ～ 1.0）。</param>
    public void SetIkWeight(float weight)
    {
        m_ikWeight = Mathf.Clamp(weight, MIN_WEIGHT, MAX_WEIGHT);
    }

    /// <summary>
    /// IK の解決モードを設定します。
    /// </summary>
    /// <param name="solveMode">設定する解決モード。</param>
    public void SetSolveMode(IkSolveMode solveMode)
    {
        m_solveMode = solveMode;
    }

    /// <summary>
    /// 先端ボーンのローカルエイム軸を設定します。
    /// </summary>
    /// <param name="localAimAxis">ターゲットへ向けるローカル方向ベクトル。</param>
    public void SetLocalAimAxis(Vector3 localAimAxis)
    {
        m_localAimAxis = localAimAxis;
    }

    /// <summary>
    /// 開始ボーンと先端ボーンからボーンチェーンを自動で構築します。
    /// </summary>
    /// <param name="errorMessage">失敗時の理由メッセージ。</param>
    /// <returns>
    /// true：ボーンチェーンの自動構築に成功しました。
    /// false：ボーンの親子関係が不正などの理由で構築に失敗しました。
    /// </returns>
    public bool BuildBoneChainFromRootToTip(out string errorMessage)
    {
        errorMessage = string.Empty;

        if (m_rootBoneTransform == null || m_tipTransform == null)
        {
            errorMessage = "開始ボーン（Root Bone）と先端ボーン（Tip Transform）の両方を設定してください。";
            return false;
        }

        // Edit モードプレビューで曲がっている場合は、取得前に元の基準ポーズへ戻す
        if (!Application.isPlaying)
        {
            RestoreInitialPose();
        }

        // 先端から親方向へ辿って開始ボーンまでの階層を収集
        List<Transform> reversedChain = new List<Transform>();
        Transform current = m_tipTransform;
        bool reachedRoot = false;

        while (current != null)
        {
            reversedChain.Add(current);
            if (current == m_rootBoneTransform)
            {
                reachedRoot = true;
                break;
            }

            current = current.parent;
        }

        if (!reachedRoot)
        {
            errorMessage = "先端ボーン（Tip Transform）は、開始ボーン（Root Bone）の子孫である必要があります。";
            return false;
        }

        // 親から子の順番へ並べ替え
        reversedChain.Reverse();

        // 位置追従モード時は、先端自身ではなくその親までを回転対象とする
        int targetBoneCount = m_solveMode == IkSolveMode.IK_MODE_POSITION
            ? reversedChain.Count - 1
            : reversedChain.Count;

        if (targetBoneCount <= 0)
        {
            errorMessage = "IK_MODE_POSITION では、先端（Tip Transform）に開始ボーンより子階層のオブジェクトを指定してください。";
            return false;
        }

        // 新しいボーン設定リストを生成し、モードに応じたおすすめウェイトを割り当て
        m_boneSettings.Clear();
        for (int index = 0; index < targetBoneCount; index++)
        {
            IkBoneSetting boneSetting = new IkBoneSetting();
            boneSetting.SetBoneTransform(reversedChain[index]);
            boneSetting.SetMaxBendAngle(DEFAULT_MAX_BEND_ANGLE);

            if (m_solveMode == IkSolveMode.IK_MODE_AIM && targetBoneCount > 1)
            {
                // エイム時は根元から先端へ段階的にウェイトを高め、自然なカーブを作る
                float gradientWeight = (float)(index + 1) / targetBoneCount;
                boneSetting.SetWeight(Mathf.Round(gradientWeight * 100.0f) * 0.01f);
            }
            else
            {
                boneSetting.SetWeight(MAX_WEIGHT);
            }

            boneSetting.CaptureInitialRotation();
            m_boneSettings.Add(boneSetting);
        }

        ResetPlayModeTrackingBuffers();
        return true;
    }

    /// <summary>
    /// 現在のボーン姿勢を基準ポーズとして記録します。
    /// </summary>
    public void CaptureInitialPose()
    {
        for (int boneIndex = 0; boneIndex < m_boneSettings.Count; boneIndex++)
        {
            IkBoneSetting boneSetting = m_boneSettings[boneIndex];
            if (boneSetting != null && boneSetting.IsValid())
            {
                boneSetting.CaptureInitialRotation();
            }
        }

        ResetPlayModeTrackingBuffers();
    }

    /// <summary>
    /// 記録済みの基準ポーズへすべてのボーンを復元します。
    /// </summary>
    public void RestoreInitialPose()
    {
        for (int boneIndex = 0; boneIndex < m_boneSettings.Count; boneIndex++)
        {
            IkBoneSetting boneSetting = m_boneSettings[boneIndex];
            if (boneSetting != null && boneSetting.IsValid())
            {
                boneSetting.RestoreInitialRotation();
            }
        }
    }

    /// <summary>
    /// 先端前方に新しいターゲットオブジェクトを作成して割り当てます。
    /// </summary>
    /// <returns>作成されたターゲットオブジェクトの Transform。</returns>
    public Transform CreateDefaultTargetObject()
    {
        Transform referenceTransform = ResolveTipTransform();
        if (referenceTransform == null)
        {
            referenceTransform = transform;
        }

        Vector3 aimAxis = m_localAimAxis.sqrMagnitude > 0.0f
            ? m_localAimAxis.normalized
            : Vector3.forward;
        Vector3 worldForward = referenceTransform.TransformDirection(aimAxis);

        GameObject targetObject = new GameObject($"{gameObject.name}_IkTarget");
        targetObject.transform.position = referenceTransform.position + (worldForward * AUTO_TARGET_OFFSET_DISTANCE);
        targetObject.transform.rotation = Quaternion.identity;

        m_targetTransform = targetObject.transform;
        m_hasInitializedTargetPosition = false;

        return targetObject.transform;
    }

    /// <summary>
    /// 現在アニメーション再生コンポーネントが有効に動作しているかを判定します。
    /// </summary>
    /// <returns>
    /// true：Animator または Animation が有効に動作しています。
    /// false：アニメーション再生コンポーネントは動作していません。
    /// </returns>
    public bool HasActiveAnimationDriver()
    {
        if (m_cachedAnimator == null && m_cachedLegacyAnimation == null)
        {
            CacheAnimationComponents();
        }

        if (m_cachedAnimator != null &&
            m_cachedAnimator.isActiveAndEnabled &&
            m_cachedAnimator.runtimeAnimatorController != null &&
            m_cachedAnimator.speed > 0.0f)
        {
            return true;
        }

        if (m_cachedLegacyAnimation != null &&
            m_cachedLegacyAnimation.isActiveAndEnabled &&
            m_cachedLegacyAnimation.isPlaying)
        {
            return true;
        }

        return false;
    }

    /// <summary>
    /// 有効な先端 Transform を取得します。
    /// </summary>
    /// <returns>計算に使用する先端 Transform。見つからない場合は null。</returns>
    public Transform ResolveTipTransform()
    {
        if (m_tipTransform != null)
        {
            return m_tipTransform;
        }

        // 先端が未指定の場合は、リスト末尾側から最初に見つかった有効ボーンを使用
        for (int boneIndex = m_boneSettings.Count - 1; boneIndex >= 0; boneIndex--)
        {
            IkBoneSetting boneSetting = m_boneSettings[boneIndex];
            if (boneSetting != null && boneSetting.IsValid())
            {
                return boneSetting.BoneTransform;
            }
        }

        return null;
    }

    /// <summary>
    /// 現在の設定に不足や注意すべき点があるかを確認します。
    /// </summary>
    /// <returns>
    /// true：ターゲットとボーンが揃っており IK を実行可能です。
    /// false：必須項目が未設定のため IK を実行できません。
    /// </returns>
    public bool CanExecuteIk()
    {
        if (m_targetTransform == null || m_boneSettings == null || m_boneSettings.Count == 0)
        {
            return false;
        }

        return ResolveTipTransform() != null;
    }

    /// <summary>
    /// Play モード時の IK 評価処理を実行します。
    /// </summary>
    private void EvaluatePlayModeIk()
    {
        EnsureInitialPoseCaptured();
        EnsurePlayModeTrackingBuffers();

        // 基準姿勢の準備（アニメーションなし・停止中・キーなしボーンを自動復元）
        PrepareBasePoseForPlayMode();

        // ターゲット未設定やウェイト 0 の場合は計算をスキップ
        if (!CanExecuteIk() || m_ikWeight <= MIN_WEIGHT)
        {
            ClearModifiedFlags();
            return;
        }

        Transform resolvedTip = ResolveTipTransform();
        UpdateFollowTargetPosition();

        // IK 適用前のローカル回転を一時保存（次フレームの自動判定用）
        int boneCount = m_boneSettings.Count;
        for (int boneIndex = 0; boneIndex < boneCount; boneIndex++)
        {
            IkBoneSetting boneSetting = m_boneSettings[boneIndex];
            if (boneSetting != null && boneSetting.IsValid())
            {
                m_lastAnimatedLocalRotations[boneIndex] = boneSetting.BoneTransform.localRotation;
            }
        }

        // IK ソルバーを実行
        float tolerance = m_solveMode == IkSolveMode.IK_MODE_POSITION
            ? m_positionTolerance
            : m_aimAngleTolerance;

        m_ikSolver.SolveIk(
            m_boneSettings,
            resolvedTip,
            m_currentTargetPosition,
            m_solveMode,
            m_localAimAxis,
            m_iterations,
            tolerance,
            m_ikWeight);

        // IK 適用後のローカル回転を記録
        RecordPostIkState();
    }

    /// <summary>
    /// Play モードで IK 計算前に各ボーンの基準姿勢を整えます。
    /// </summary>
    private void PrepareBasePoseForPlayMode()
    {
        if (m_poseSourceMode == IkPoseSourceMode.POSE_MODE_ANIMATION_OVERRIDE)
        {
            return;
        }

        bool hasActiveAnimation = HasActiveAnimationDriver();

        // 静止ポーズ固定、またはアニメーション非再生時は毎回基準ポーズへ戻す
        if (m_poseSourceMode == IkPoseSourceMode.POSE_MODE_STATIC_POSE || !hasActiveAnimation)
        {
            RestoreInitialPose();
            return;
        }

        // アニメーション再生中でも、キーが無いボーンは前フレームの IK 結果が残り続けるため自動復元
        int boneCount = m_boneSettings.Count;
        for (int boneIndex = 0; boneIndex < boneCount; boneIndex++)
        {
            IkBoneSetting boneSetting = m_boneSettings[boneIndex];
            if (boneSetting == null || !boneSetting.IsValid())
            {
                continue;
            }

            if (!m_wasModifiedByIkLastFrame[boneIndex])
            {
                continue;
            }

            Transform boneTransform = boneSetting.BoneTransform;
            float angleDiff = Quaternion.Angle(
                boneTransform.localRotation,
                m_lastIkAppliedLocalRotations[boneIndex]);

            if (angleDiff <= ROTATION_MATCH_TOLERANCE)
            {
                boneTransform.localRotation = m_lastAnimatedLocalRotations[boneIndex];
            }
        }
    }

    /// <summary>
    /// IK 適用後の回転結果と変更有無を記録します。
    /// </summary>
    private void RecordPostIkState()
    {
        int boneCount = m_boneSettings.Count;
        for (int boneIndex = 0; boneIndex < boneCount; boneIndex++)
        {
            IkBoneSetting boneSetting = m_boneSettings[boneIndex];
            if (boneSetting == null || !boneSetting.IsValid())
            {
                m_wasModifiedByIkLastFrame[boneIndex] = false;
                continue;
            }

            Quaternion postIkRotation = boneSetting.BoneTransform.localRotation;
            m_lastIkAppliedLocalRotations[boneIndex] = postIkRotation;

            float appliedDelta = Quaternion.Angle(m_lastAnimatedLocalRotations[boneIndex], postIkRotation);
            m_wasModifiedByIkLastFrame[boneIndex] = appliedDelta > ROTATION_MATCH_TOLERANCE;
        }
    }

    /// <summary>
    /// 追従速度に応じて現在のターゲット座標を更新します。
    /// </summary>
    private void UpdateFollowTargetPosition()
    {
        Vector3 desiredPosition = m_targetTransform.position;

        // 初回フレームまたは即時追従設定の場合はそのまま代入
        if (!m_hasInitializedTargetPosition || m_targetFollowSpeed <= MIN_FOLLOW_SPEED)
        {
            m_currentTargetPosition = desiredPosition;
            m_hasInitializedTargetPosition = true;
            return;
        }

        // フレームレート非依存の指数補間で滑らかに追従
        float lerpFactor = 1.0f - Mathf.Exp(-m_targetFollowSpeed * Time.deltaTime);
        m_currentTargetPosition = Vector3.Lerp(m_currentTargetPosition, desiredPosition, lerpFactor);
    }

    /// <summary>
    /// 自身および親階層からアニメーション再生コンポーネントを検索してキャッシュします。
    /// </summary>
    private void CacheAnimationComponents()
    {
        m_cachedAnimator = GetComponentInParent<Animator>();
        m_cachedLegacyAnimation = GetComponentInParent<Animation>();
    }

    /// <summary>
    /// 基準ポーズが未記録のボーンについて現在の回転を記録します。
    /// </summary>
    private void EnsureInitialPoseCaptured()
    {
        if (m_boneSettings == null)
        {
            return;
        }

        for (int boneIndex = 0; boneIndex < m_boneSettings.Count; boneIndex++)
        {
            IkBoneSetting boneSetting = m_boneSettings[boneIndex];
            if (boneSetting != null && boneSetting.IsValid())
            {
                boneSetting.EnsureInitialRotationCaptured();
            }
        }
    }

    /// <summary>
    /// Play モードの自動判定用バッファ配列を確保します。
    /// </summary>
    private void EnsurePlayModeTrackingBuffers()
    {
        int boneCount = m_boneSettings.Count;
        if (m_lastAnimatedLocalRotations != null && m_lastAnimatedLocalRotations.Length == boneCount)
        {
            return;
        }

        m_lastAnimatedLocalRotations = new Quaternion[boneCount];
        m_lastIkAppliedLocalRotations = new Quaternion[boneCount];
        m_wasModifiedByIkLastFrame = new bool[boneCount];

        for (int boneIndex = 0; boneIndex < boneCount; boneIndex++)
        {
            IkBoneSetting boneSetting = m_boneSettings[boneIndex];
            Quaternion initialRot = (boneSetting != null && boneSetting.IsValid())
                ? boneSetting.InitialLocalRotation
                : Quaternion.identity;

            m_lastAnimatedLocalRotations[boneIndex] = initialRot;
            m_lastIkAppliedLocalRotations[boneIndex] = initialRot;
            m_wasModifiedByIkLastFrame[boneIndex] = false;
        }
    }

    /// <summary>
    /// Play モードの自動判定用バッファを初期化します。
    /// </summary>
    private void ResetPlayModeTrackingBuffers()
    {
        m_lastAnimatedLocalRotations = null;
        m_lastIkAppliedLocalRotations = null;
        m_wasModifiedByIkLastFrame = null;
    }

    /// <summary>
    /// 前フレームの変更フラグをすべてクリアします。
    /// </summary>
    private void ClearModifiedFlags()
    {
        if (m_wasModifiedByIkLastFrame == null)
        {
            return;
        }

        for (int boneIndex = 0; boneIndex < m_wasModifiedByIkLastFrame.Length; boneIndex++)
        {
            m_wasModifiedByIkLastFrame[boneIndex] = false;
        }
    }

#if UNITY_EDITOR
    /// <summary>
    /// Edit モード中に Scene ビューでリアルタイムに IK をプレビュー更新します。
    /// </summary>
    private void UpdateEditorPreview()
    {
        if (this == null || Application.isPlaying || !isActiveAndEnabled)
        {
            return;
        }

        // Prefab アセット自身には適用しない
        if (EditorUtility.IsPersistent(this))
        {
            return;
        }

        EnsureInitialPoseCaptured();

        // プレビュー無効・ターゲット未設定・ウェイト 0 の場合は基準ポーズへ戻す
        if (!m_previewInEditMode || !CanExecuteIk() || m_ikWeight <= MIN_WEIGHT)
        {
            RestoreInitialPose();
            return;
        }

        // 基準ポーズから毎回再計算することで回転の累積を防止
        RestoreInitialPose();

        Transform resolvedTip = ResolveTipTransform();
        float tolerance = m_solveMode == IkSolveMode.IK_MODE_POSITION
            ? m_positionTolerance
            : m_aimAngleTolerance;

        m_ikSolver.SolveIk(
            m_boneSettings,
            resolvedTip,
            m_targetTransform.position,
            m_solveMode,
            m_localAimAxis,
            m_iterations,
            tolerance,
            m_ikWeight);
    }

    /// <summary>
    /// Play モード移行直前に Edit モードのプレビュー変形を基準ポーズへ戻します。
    /// </summary>
    private void HandlePlayModeStateChanged(PlayModeStateChange stateChange)
    {
        if (this == null)
        {
            return;
        }

        if (stateChange == PlayModeStateChange.ExitingEditMode)
        {
            RestoreInitialPose();
        }
    }
#endif

    /// <summary>
    /// Scene ビュー上でボーンチェーン・先端軸・ターゲットを可視化します。
    /// </summary>
    private void OnDrawGizmosSelected()
    {
        if (!m_drawDebugGizmos || m_boneSettings == null || m_boneSettings.Count == 0)
        {
            return;
        }

        // ボーン同士の接続ラインを描画
        Gizmos.color = Color.cyan;
        Transform previousBone = null;

        for (int boneIndex = 0; boneIndex < m_boneSettings.Count; boneIndex++)
        {
            IkBoneSetting boneSetting = m_boneSettings[boneIndex];
            if (boneSetting == null || !boneSetting.IsValid())
            {
                continue;
            }

            Transform currentBone = boneSetting.BoneTransform;
            Gizmos.DrawWireSphere(currentBone.position, GIZMO_SPHERE_RADIUS);

            if (previousBone != null)
            {
                Gizmos.DrawLine(previousBone.position, currentBone.position);
            }

            previousBone = currentBone;
        }

        // 先端 Transform とエイム軸を描画
        Transform resolvedTip = ResolveTipTransform();
        if (resolvedTip != null)
        {
            if (previousBone != null && previousBone != resolvedTip)
            {
                Gizmos.DrawLine(previousBone.position, resolvedTip.position);
            }

            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(resolvedTip.position, GIZMO_SPHERE_RADIUS * 1.25f);

            if (m_solveMode == IkSolveMode.IK_MODE_AIM)
            {
                Vector3 axis = m_localAimAxis.sqrMagnitude > 0.0f
                    ? m_localAimAxis.normalized
                    : Vector3.forward;
                Vector3 worldAimDir = resolvedTip.TransformDirection(axis);

                Gizmos.color = Color.blue;
                Gizmos.DrawRay(resolvedTip.position, worldAimDir * GIZMO_AXIS_LENGTH);
            }

            // ターゲットへのラインを描画
            if (m_targetTransform != null)
            {
                Gizmos.color = Color.green;
                Gizmos.DrawLine(resolvedTip.position, m_targetTransform.position);
                Gizmos.DrawWireSphere(m_targetTransform.position, GIZMO_SPHERE_RADIUS * 1.5f);
            }
        }
    }
}
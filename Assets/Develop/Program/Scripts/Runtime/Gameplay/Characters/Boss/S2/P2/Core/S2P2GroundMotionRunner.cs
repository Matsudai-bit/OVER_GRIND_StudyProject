using MotionCurves;
using UnityEngine;
using UnityEngine.AI;

/// <summary>1区間のAnimation・MotionCurve・物理適用を同期します。Stateの選択は行いません。</summary>
public sealed class S2P2GroundMotionRunner
{
    // カーブの評価と物理姿勢提出の管理。
    private readonly MotionCurvePlayback m_playback = new();
    // Triggerから実際のState再生時刻を監視する汎用セッション。
    private readonly AnimatorTriggerPlayback m_animation = new();
    // 行動を実行するボス本体。
    private BossController m_owner;
    // 区間モーションを再生するAnimator。
    private Animator m_animator;
    // 現フェーズの共通参照。
    private BossPhaseReferences m_refs;
    // 地上モーションのパラメータ。
    private S2P2BossGroundParameterAsset m_parameters;
    // 物理姿勢の適用先。
    private Rigidbody m_body;
    // 区間モーションを再生するAnimatorレイヤー。
    private int m_layer;
    // 行動開始前に保存したAnimatorの再生速度。
    private float m_savedSpeed;
    // ランナー初期化済みか。
    private bool m_initialized;
#if UNITY_EDITOR
    // Scene View表示用の目標位置を公開する参照。
    private S2P2BossGroundReferences m_debugGround;
#endif
    // 経路検証を省略できる微小距離の二乗。
    private const float MIN_PATH_DISTANCE_SQUARED = 0.000001f;
    // 区間再生開始からの経過秒数。
    private float m_elapsed;
    // 待機診断の最短間隔（実時間）。
    private const float WAIT_TRACE_INTERVAL = 1f;
    private float m_nextWaitingTrace;
    // 現在区間にMotionCurveが設定されているか。
    private bool m_hasCurve;
    // 区間完了時の目標物理姿勢。
    private Pose m_endPose;
    // 要求した区間とAnimator設定を失敗時の診断情報として保持します。
    private S2P2GroundAnimationPhase m_tracePhase;
    private string m_traceIdentifier;
    private string m_traceTrigger;
    // 同じ監視状態を毎フレーム出力しないための直前の状態。
    private AnimatorTriggerPlayback.Status? m_traceLastStatus;

    /// <summary>現在の処理が完了したか。</summary>
    public bool IsCompleted { get; private set; }
    /// <summary>実行中に失敗が発生したか。</summary>
    public bool Failed { get; private set; }

    /// <summary>対象Animator・物理・共通参照を取得します。</summary>
    /// <param name="owner">行動を所有するボス本体のコントローラ。</param>
    /// <param name="refs">P2で使用するシーン参照設定。</param>
    /// <param name="parameters">行動に使用するパラメータアセット。</param>
    /// <returns>true：必要な参照とAnimatorパラメータの検証が完了しました。false：初期化できませんでした。</returns>
    public bool Initialize(BossController owner, S2P2BossReferences refs, S2P2BossGroundParameterAsset parameters)
    {
        // モーション再生で必要になるボス・Animator・物理参照を確保します。
        m_owner = owner;
        m_parameters = parameters;
        m_animator = owner.AnimationController?.CurrentAnimator;
        m_body = owner.Motor?.Body;
        m_layer = refs.AnimationParameters != null ? refs.AnimationParameters.LayerIndex : -1;

        // Root Motionの二重適用や無効なレイヤーを避けるため、前提条件を検証します。
        if (m_body == null || m_animator == null || parameters == null ||
            !owner.PhaseController.TryGetCurrentPhaseComponent<BossPhaseReferences>(out m_refs) ||
            !m_animator.isActiveAndEnabled || m_animator.applyRootMotion ||
            m_layer < 0 || m_layer >= m_animator.layerCount)
        {
            S2P2GroundActionLog.Warn(owner, "Motion",
                $"初期化中止: Body={m_body != null}, Animator={m_animator != null}, Parameters={parameters != null}, " +
                $"PhaseReferences={m_refs != null}, AnimatorEnabled={m_animator != null && m_animator.isActiveAndEnabled}, " +
                $"RootMotion={m_animator != null && m_animator.applyRootMotion}, Layer={m_layer}, LayerCount={(m_animator != null ? m_animator.layerCount : 0)}");
            return false;
        }

        // 区間番号と区間更新Triggerの型を確認します。
        if (!AnimatorTriggerPlayback.HasParameter(m_animator, parameters.PhaseParameter, AnimatorControllerParameterType.Int) ||
            !AnimatorTriggerPlayback.HasParameter(m_animator, parameters.AdvanceTrigger, AnimatorControllerParameterType.Trigger))
        {
            Debug.LogError($"[S2P2 Motion] AnimatorにInt {parameters.PhaseParameter} とTrigger {parameters.AdvanceTrigger} が必要です。", owner);
            S2P2GroundActionLog.Warn(owner, "Motion", $"初期化中止: Int {parameters.PhaseParameter} / Trigger {parameters.AdvanceTrigger} の登録または型が不正");
            return false;
        }

        // 終了時に元の速度へ戻せるように保存し、既存の水平移動を止めます。
        m_savedSpeed = m_animator.speed;
        m_initialized = true;
#if UNITY_EDITOR
        m_debugGround = m_refs.GetComponent<S2P2BossGroundReferences>();
#endif
        owner.Motor.StopHorizontalMovement();
        return true;
    }

    /// <summary>実行前に曲線上の予測姿勢を確認します。失敗時は再生を開始しません。</summary>
    /// <param name="segment">再生・検証対象のアニメーション区間設定。</param>
    /// <param name="euler">開始姿勢基準の回転差分（度）。</param>
    /// <param name="speed">区間に適用する再生速度倍率。</param>
    /// <param name="requireCurve">MotionCurveの登録を必須とするか。</param>
    /// <param name="error">設定不備の詳細を返す出力先。</param>
    /// <param name="drawValidPrediction">true：成功時も表示。false：失敗時のみ表示（継続可否の確認用）。</param>
    /// <returns>true：区間を安全に再生できます。false：設定不備または安全条件を満たしません。</returns>
    public bool CanPlay(S2P2GroundMotionSegment segment, Vector3 euler, float speed, bool requireCurve,
        out string error, bool drawValidPrediction = true)
    {
        // 区間の再生条件とカーブの設定を検証します。
        error = $"区間・速度倍率・Animatorが不正です。Initialized={m_initialized}, Animator={m_animator != null}, " +
            $"Body={m_body != null}, Segment={segment != null}, Speed={speed}";
        if (!m_initialized || m_animator == null || m_body == null || segment == null ||
            !MotionCurveAxis.IsFinite(speed) || speed <= 0f ||
            !MotionCurveAxis.IsFinite(segment.Speed * speed))
        {
            DrawInvalidPrediction(segment, euler);
            return false;
        }

        if (!segment.TryValidate(euler, requireCurve, out error))
        {
            DrawInvalidPrediction(segment, euler);
            return false;
        }

        if (segment.Curve == null) return true;

        // 表示が有効な試行だけ予測姿勢を保存します。先頭は現在の物理姿勢です。
        var start = new Pose(m_body.position, m_body.rotation);
        int count = Mathf.Clamp(m_parameters.PreflightSamples, 4, 64);
        Pose[] samples = CanDrawPrediction() ? new Pose[count + 2] : null;
        if (samples != null) samples[0] = start;

        // 最初の安全性NGでNavMesh検証を打ち切ります。表示時のみ残区間の曲線評価を続けます。
        int firstRejectedIndex = -1;
        Pose previous = start;
        for (int i = 0; i <= count; ++i)
        {
            Pose pose = MotionCurveEvaluator.Evaluate(segment.Curve, start, segment.Translation, euler,
                segment.PositionExcursionScale, segment.RotationExcursionScale, (float)i / count);
            if (samples != null) samples[i + 1] = pose;

            if (firstRejectedIndex < 0 && !TryValidatePose(previous, pose, out string rejection, out Vector3? rejectedPoint))
            {
                error = $"移動・回転曲線上でFootprintがNavMesh外へ出ます。Sample={i}/{count}, " +
                    $"NormalizedTime={(float)i / count:F3}, Position={pose.position}, Rotation={pose.rotation.eulerAngles}, 理由={rejection}";
                DrawRejectedPoint(rejectedPoint);
                if (samples == null) return false;

                firstRejectedIndex = i + 1;
            }

            previous = pose;
        }

        // 成功時の事前確認と実再生時の二重表示は避け、失敗した試行はすべて表示します。
        if (samples != null && (drawValidPrediction || firstRejectedIndex >= 0))
        {
            DrawPrediction(samples, firstRejectedIndex);
        }

        return firstRejectedIndex < 0;
    }

    /// <summary>PhaseとTriggerを設定し、Animatorの遷移による再生を要求します。</summary>
    /// <param name="segment">再生・検証対象のアニメーション区間設定。</param>
    /// <param name="phase">再生するアニメーション区間番号。</param>
    /// <param name="euler">開始姿勢基準の回転差分（度）。</param>
    /// <param name="speed">区間に適用する再生速度倍率。</param>
    /// <param name="requireCurve">MotionCurveの登録を必須とするか。</param>
    /// <returns>true：クリップ再生要求とモーション準備に成功しました。false：再生できませんでした。</returns>
    public bool TryPlay(S2P2GroundMotionSegment segment, S2P2GroundAnimationPhase phase, Vector3 euler, float speed = 1f, bool requireCurve = true)
    {
#if UNITY_EDITOR
        if (m_debugGround != null) m_debugGround.DebugMotionTarget = null;
#endif
        // 試行単位で監視情報を初期化し、要求内容を記録します。
        m_tracePhase = phase;
        m_traceIdentifier = segment?.StateIdentifier;
        m_traceTrigger = phase == S2P2GroundAnimationPhase.START ? segment?.StartTrigger : m_parameters?.AdvanceTrigger;
        m_traceLastStatus = null;
        S2P2GroundActionLog.Info(m_owner, "Motion",
            $"区間要求: Phase={phase}, Trigger={m_traceTrigger}, 監視State/Tag={m_traceIdentifier}, " +
            $"移動量={segment?.Translation}, 回転量={euler}, 速度={segment?.Speed * speed}, Curve={(segment != null && segment.Curve != null ? segment.Curve.name : "未設定")}");

        // 安全性を事前検証し、不適切な区間は再生しません。
        if (!CanPlay(segment, euler, speed, requireCurve, out string error))
        {
            Debug.LogWarning("[S2P2 Motion] " + error, m_owner);
            S2P2GroundActionLog.Warn(m_owner, "Motion", $"事前検証NG: Phase={phase}, State={m_traceIdentifier}, {error}");
            return false;
        }

        // 開始時だけ行動固有Triggerを使用し、以降は共通TriggerとPhaseで区間を選択します。
        string trigger = phase == S2P2GroundAnimationPhase.START ? segment.StartTrigger : m_parameters.AdvanceTrigger;
        if (!AnimatorTriggerPlayback.HasParameter(m_animator, trigger, AnimatorControllerParameterType.Trigger))
        {
            Debug.LogError($"[S2P2 Motion] Triggerが未設定または型が不正です: {trigger} / {segment.StateIdentifier}", m_owner);
            S2P2GroundActionLog.Warn(m_owner, "Motion", $"再生中止: Trigger={trigger} の登録または型が不正, State={m_traceIdentifier}");
            return false;
        }

        // 前区間を破棄し、現在の物理姿勢を基準に新しいカーブを開始します。
        m_playback.Cancel();
        m_hasCurve = segment.Curve != null;
        var start = new Pose(m_body.position, m_body.rotation);
        if (m_hasCurve && !m_playback.TryStart(segment.Curve, start, segment.Translation, euler, 0f, 1f,
                segment.PositionExcursionScale, segment.RotationExcursionScale, out error))
        {
            S2P2GroundActionLog.Warn(m_owner, "Motion", $"再生中止: MotionCurvePlayback準備失敗, {error}");
            return false;
        }

        // 正常終了判定に使用する目標姿勢を先に計算します。
        m_endPose = m_hasCurve ? MotionCurveEvaluator.Evaluate(segment.Curve, start, segment.Translation, euler,
            segment.PositionExcursionScale, segment.RotationExcursionScale, 1f) : start;

        // Phase・速度を設定してからAnimator Controllerへ遷移要求を発行します。
        m_animator.SetInteger(m_parameters.PhaseParameter, (int)phase);
        m_animator.speed = segment.Speed * speed;
        m_elapsed = 0f;
        m_nextWaitingTrace = Time.realtimeSinceStartup + WAIT_TRACE_INTERVAL;
        Failed = false;
        IsCompleted = false;
        // 通知先は要求ごとに固定し、前区間のCancelを新規区間と混同しないようにします。
        System.Action<string> diagnostic = null;
        if (S2P2GroundActionLog.IsDetailEnabled(m_parameters, S2P2GroundDiagnosticCategory.ANIMATOR))
        {
            string identifier = segment.StateIdentifier;
            diagnostic = message => S2P2GroundActionLog.Detail(m_owner, S2P2GroundDiagnosticCategory.ANIMATOR,
                "Animator", $"Motion Phase={phase}, State/Tag={identifier}, {message}");
            diagnostic($"SetInteger({m_parameters.PhaseParameter}, {(int)phase})");
        }

        if (!m_animation.TryBegin(m_animator, m_layer, trigger, segment.StateIdentifier, out error, diagnostic))
        {
            Fail(error);
            return false;
        }

#if UNITY_EDITOR
        if (m_debugGround != null && m_hasCurve) m_debugGround.DebugMotionTarget = m_endPose.position;
#endif

        S2P2GroundActionLog.Info(m_owner, "Motion",
            $"Trigger発行: {trigger}, ActionPhase={phase}, 開始座標={start.position}, 目標座標={m_endPose.position}, " +
            $"開始回転={start.rotation.eulerAngles}, 目標回転={m_endPose.rotation.eulerAngles}");
        return true;
    }

    /// <summary>実際の正規化再生時刻と物理終端を監視します。</summary>
    /// <param name="deltaTime">前回更新からの経過秒数。</param>
    public void Tick(float deltaTime)
    {
        // 終了済みの区間は処理せず、監視時間超過や参照の喪失を失敗として扱います。
        if (Failed || IsCompleted) return;
        m_elapsed += deltaTime;
        if (m_animator == null || m_body == null || m_elapsed > m_parameters.SegmentWatchdog)
        {
            Fail("Animatorの開始・完了または物理終端の待機上限を超えました。Trigger、ActionPhase、監視State、Transitionを確認してください。");
            return;
        }

        // 実際の遷移先Stateが再生されるまで待機し、ブレンド中も再生時刻を追跡します。
        var status = m_animation.Poll(out float normalizedTime, out string error);
        if (status == AnimatorTriggerPlayback.Status.FAILED)
        {
            Fail(error);
            return;
        }

        // 監視状態の変化だけを通知し、長い区間や待機中でもログを連続出力しません。
        if (m_traceLastStatus != status)
        {
            S2P2GroundActionLog.Info(m_owner, "Motion",
                $"Animator監視: {status}, NormalizedTime={normalizedTime:F3}, {GetAnimatorDetail()}");
            if (status == AnimatorTriggerPlayback.Status.COMPLETED)
                S2P2GroundActionLog.Info(m_owner, "Motion", $"Animator終端到達・物理終端確認: {GetPoseDetail()}");

            m_traceLastStatus = status;
        }

        if (status == AnimatorTriggerPlayback.Status.WAITING)
        {
            TraceWaiting("Animator開始待ち");
            return;
        }

        // 移動カーブはTrigger発行時刻ではなく、対象Stateの実再生時刻に同期させます。
        if (m_hasCurve && m_playback.SampleNormalizedTime(normalizedTime) == MotionCurvePlaybackStatus.STATE_LOST)
        {
            Fail("アニメーション時刻が不正です。");
            return;
        }

        // Animatorと物理の両方が終端に達するまで区間を終了しません。
        if (status != AnimatorTriggerPlayback.Status.COMPLETED) return;
        IsCompleted = !m_hasCurve || (m_playback.IsEndPoseSubmitted &&
            Vector3.Distance(m_body.position, m_endPose.position) <= m_parameters.PositionTolerance &&
            Quaternion.Angle(m_body.rotation, m_endPose.rotation) <= m_parameters.RotationTolerance);

        if (IsCompleted)
            S2P2GroundActionLog.Info(m_owner, "Motion", $"区間完了: {GetAnimatorDetail()}, {GetPoseDetail()}");
        else TraceWaiting("物理終端待ち");
    }

    /// <summary>物理フレームで最新の曲線姿勢を適用します。</summary>
    public void FixedTick()
    {
        // 未適用の姿勢があり、区間が有効な場合だけ物理更新を行います。
        if (Failed || IsCompleted || !m_hasCurve || !m_playback.TryGetPendingPose(out Pose pose)) return;

        // 再生中も地形の安全条件を再検証します。
        if (!TryValidatePose(new Pose(m_body.position, m_body.rotation), pose, out string rejection, out Vector3? rejectedPoint))
        {
            // 事前予測が通過しても、再生中に拒否された物理姿勢を別途表示します。
            DrawRejectedPoint(rejectedPoint);
            if (CanDrawPrediction())
            {
                DrawPrediction(new[] { new Pose(m_body.position, m_body.rotation), pose }, 1);
            }

            Fail($"再生中にFootprintの安全条件を満たさなくなりました。Position={pose.position}, " +
                $"Rotation={pose.rotation.eulerAngles}, 理由={rejection}");
            return;
        }

        // 位置と回転を同一物理ステップで適用し、適用済みとして通知します。
        m_owner.Motor.MovePosition(pose.position);
        m_owner.Motor.MoveRotation(pose.rotation);
        bool previouslySubmitted = m_playback.IsEndPoseSubmitted;
        m_playback.MarkPoseSubmitted();
        if (!previouslySubmitted && m_playback.IsEndPoseSubmitted)
            S2P2GroundActionLog.Detail(m_owner, S2P2GroundDiagnosticCategory.MOTION, "Motion",
                $"FixedTick 終端姿勢提出: {GetPoseDetail()}");
    }

    /// <summary>割り込み時は終端へ飛ばさず、現在姿勢を維持します。</summary>
    public void Stop()
    {
        // カーブと未消費のTriggerを中断し、保存したAnimator速度へ戻します。
        if (m_initialized)
            S2P2GroundActionLog.Detail(m_owner, S2P2GroundDiagnosticCategory.MOTION, "Motion",
                $"Stop: Completed={IsCompleted}, Failed={Failed}, {GetAnimatorDetail()}, {GetPoseDetail()}");

        m_animation.Cancel();
        m_playback.Cancel();
        if (m_animator != null && m_initialized) m_animator.speed = m_savedSpeed;
        m_initialized = false;
#if UNITY_EDITOR
        if (m_debugGround != null) m_debugGround.DebugMotionTarget = null;
        m_debugGround = null;
#endif

        // 残留移動を停止します。
        m_owner?.Motor?.StopHorizontalMovement();
    }

    /// <summary>現在区間から発生した攻撃イベントか照合します。</summary>
    /// <param name="state">AnimationEventを発行したAnimator State。</param>
    /// <returns>true：現在区間のイベントです。false：終了済みまたは別区間です。</returns>
    public bool AcceptsEvent(AnimatorStateInfo state)
    {
        return !IsCompleted && !Failed && m_animation.AcceptsEvent(state);
    }

    /// <summary>現在の実行環境と設定で予測線を表示できるか確認します。</summary>
    /// <returns>true：予測線を表示できます。false：表示OFF、参照不足、または通常Buildです。</returns>
    private bool CanDrawPrediction() => (Application.isEditor || Debug.isDebugBuild) &&
        m_parameters != null && m_parameters.ShowMotionPrediction && m_body != null;

    /// <summary>予測姿勢と安全性NGの位置をデバッグ描画します。</summary>
    /// <param name="samples">現在姿勢から終端までの予測姿勢。</param>
    /// <param name="firstRejectedIndex">最初の安全性NGの番号。-1はすべて検証通過。</param>
    private void DrawPrediction(Pose[] samples, int firstRejectedIndex)
    {
        // Footprintの表示は任意とし、参照不足時もRootの経路を表示します。
        BossNavMeshFootprint footprint = m_parameters.ShowPredictionFootprint && m_refs != null
            ? m_refs.NavMeshFootprint : null;

        S2P2GroundPredictionDebug.Draw(samples, firstRejectedIndex,
            m_parameters.PredictionDisplaySeconds, footprint, m_body.transform);
    }

    /// <summary>区間設定自体が無効な場合に予定変位の直線と失敗位置を表示します。</summary>
    /// <param name="segment">要求された区間設定。未設定の場合は現在位置のみ表示します。</param>
    /// <param name="euler">要求された回転差分（度）。</param>
    private void DrawInvalidPrediction(S2P2GroundMotionSegment segment, Vector3 euler)
    {
        if (!CanDrawPrediction()) return;

        // 曲線を評価できない場合は予定変位のみを赤で表示します。
        var start = new Pose(m_body.position, m_body.rotation);
        if (segment == null ||
            !MotionCurveEvaluator.IsFinite(segment.Translation) ||
            !MotionCurveEvaluator.IsFinite(euler))
        {
            DrawPrediction(new[] { start }, 0);
            return;
        }

        var end = new Pose(start.position + start.rotation * segment.Translation,
            start.rotation * Quaternion.Euler(euler));
        DrawPrediction(new[] { start, end }, 1);
    }

    /// <summary>経路検証で拒否された実地点を予測線と独立して表示します。</summary>
    /// <param name="point">拒否地点。特定できない場合はnull。</param>
    private void DrawRejectedPoint(Vector3? point)
    {
        if ((Application.isEditor || Debug.isDebugBuild) && m_parameters != null &&
            m_parameters.ShowRejectedPoint && point.HasValue)
        {
            S2P2GroundPredictionDebug.DrawRejectedPoint(point.Value,
                m_parameters.FootprintTolerance, m_parameters.PredictionDisplaySeconds);
        }
    }

    /// <summary>元の検証順序を維持し、拒否理由と地点を取得します。</summary>
    /// <param name="from">移動前の姿勢。</param>
    /// <param name="to">検証対象の姿勢。</param>
    /// <param name="reason">最初に失敗した検証の内容。</param>
    /// <param name="rejectedPoint">最初に失敗した頂点または経路衝突地点。</param>
    /// <returns>true：安全条件を満たします。false：姿勢または経路が不正です。</returns>
    private bool TryValidatePose(Pose from, Pose to, out string reason, out Vector3? rejectedPoint)
    {
        rejectedPoint = null;
        // まず元の占有範囲検証を実施し、失敗時の参照不足と範囲NGを区別します。
        if (m_refs == null || m_refs.NavMeshSurface == null || m_refs.NavMeshFootprint == null || m_owner.Navigation == null)
        {
            reason = "NavMeshSurface / Footprint / BossNavigation / PhaseReferences の参照不足";
            return false;
        }

        bool details = S2P2GroundActionLog.IsDetailEnabled(m_parameters, S2P2GroundDiagnosticCategory.FOOTPRINT);
        var corners = m_refs.NavMeshFootprint.GetWorldCorners(m_body.transform, to.position, to.rotation);
        var filter = new NavMeshQueryFilter
        {
            agentTypeID = m_refs.NavMeshSurface.agentTypeID,
            areaMask = NavMesh.AllAreas
        };
        if (!BossNavigation.AreFootprintCornersInsideNavMesh(corners, filter, m_parameters.FootprintTolerance,
            m_parameters.FootprintSampleDistance, out reason, details, out int rejectedCorner))
        {
            if (rejectedCorner >= 0) rejectedPoint = corners[rejectedCorner];
            if (string.IsNullOrEmpty(reason)) reason = "指定姿勢のFootprint底面がNavMesh上の許容範囲を満たさない";
            return false;
        }

        // 同じAgent Type・探索半径で頂点間の経路を検証します。
        return CanTraverse(from, to, filter, out reason, out rejectedPoint);
    }

    /// <summary>待機状態が長引く場合に一定間隔で診断します。</summary>
    /// <param name="reason">現在の待機理由。</param>
    private void TraceWaiting(string reason)
    {
        if (!S2P2GroundActionLog.IsDetailEnabled(m_parameters, S2P2GroundDiagnosticCategory.MOTION) ||
            Time.realtimeSinceStartup < m_nextWaitingTrace) return;

        m_nextWaitingTrace = Time.realtimeSinceStartup + WAIT_TRACE_INTERVAL;
        S2P2GroundActionLog.Detail(m_owner, S2P2GroundDiagnosticCategory.MOTION, "Motion",
            $"{reason}: Watchdog={m_elapsed:F2}/{m_parameters.SegmentWatchdog:F2}s, TimeScale={Time.timeScale:F2}, {GetAnimatorDetail()}, {GetPoseDetail()}");
    }

    /// <summary>予測姿勢間の各底面頂点がNavMeshの穴・境界を横切らないか確認します。</summary>
    /// <param name="from">移動前のワールド姿勢。</param>
    /// <param name="to">移動先のワールド姿勢。</param>
    /// <param name="filter">占有判定と共通のNavMesh検索条件。</param>
    /// <param name="reason">失敗した頂点・検証条件。</param>
    /// <param name="rejectedPoint">投影不能な頂点またはRaycast衝突地点。</param>
    /// <returns>true：全底面頂点の移動経路がNavMesh上で有効です。false：経路または投影が不正です。</returns>
    private bool CanTraverse(Pose from, Pose to, NavMeshQueryFilter filter, out string reason, out Vector3? rejectedPoint)
    {
        rejectedPoint = null;
        // 両姿勢の底面頂点を取得し、対応関係を確認します。
        var footprint = m_refs.NavMeshFootprint;
        var fromCorners = footprint.GetWorldCorners(m_body.transform, from.position, from.rotation);
        var toCorners = footprint.GetWorldCorners(m_body.transform, to.position, to.rotation);
        reason = string.Empty;
        if (fromCorners.Length == 0 || fromCorners.Length != toCorners.Length)
        {
            reason = $"Footprint頂点不足または数が不一致: From={fromCorners.Length}, To={toCorners.Length}";
            return false;
        }

        // 各頂点の投影点を結ぶ経路がNavMeshの境界や穴を横切らないか検査します。
        for (int i = 0; i < fromCorners.Length; ++i)
        {
            if ((fromCorners[i] - toCorners[i]).sqrMagnitude <= MIN_PATH_DISTANCE_SQUARED) continue;
            if (!NavMesh.SamplePosition(fromCorners[i], out var start, m_parameters.FootprintSampleDistance, filter))
            {
                rejectedPoint = fromCorners[i];
                reason = $"Corner[{i}] 開始位置のNavMesh投影失敗: {fromCorners[i]}, SampleDistance={m_parameters.FootprintSampleDistance:F3}m";
                return false;
            }

            if (!NavMesh.SamplePosition(toCorners[i], out var end, m_parameters.FootprintSampleDistance, filter))
            {
                rejectedPoint = toCorners[i];
                reason = $"Corner[{i}] 終了位置のNavMesh投影失敗: {toCorners[i]}, SampleDistance={m_parameters.FootprintSampleDistance:F3}m";
                return false;
            }

            if (NavMesh.Raycast(start.position, end.position, out var hit, filter))
            {
                rejectedPoint = hit.position;
                reason = $"Corner[{i}] NavMesh境界・穴を横切る: From={start.position}, To={end.position}, Hit={hit.position}";
                return false;
            }
        }
        return true;
    }

    /// <summary>Animatorの現在の監視対象、再生時刻、遷移状況を取得します。</summary>
    /// <returns>区間とAnimatorの観測情報。</returns>
    private string GetAnimatorDetail()
    {
        // レイヤーやAnimator自体の喪失時も失敗理由を表示できるようにします。
        string detail = $"Phase={m_tracePhase}, Trigger={m_traceTrigger}, State/Tag={m_traceIdentifier}, Layer={m_layer}, 経過={m_elapsed:F2}s";
        if (m_animator == null || !m_animator.isActiveAndEnabled || m_animator.runtimeAnimatorController == null ||
            m_layer < 0 || m_layer >= m_animator.layerCount) return detail + ", Animator監視不可";

        // 現Stateと遷移先のハッシュ・時刻を区別します。
        var current = m_animator.GetCurrentAnimatorStateInfo(m_layer);
        var currentClips = m_animator.GetCurrentAnimatorClipInfo(m_layer);
        string currentClip = currentClips.Length > 0 && currentClips[0].clip != null ? currentClips[0].clip.name : "-";
        detail += $", CurrentHash={current.fullPathHash}, CurrentClip={currentClip}, Time={current.normalizedTime:F3}, Loop={current.loop}";
        if (m_parameters != null && AnimatorTriggerPlayback.HasParameter(m_animator,
            m_parameters.PhaseParameter, AnimatorControllerParameterType.Int))
            detail += $", AnimatorPhase={m_animator.GetInteger(m_parameters.PhaseParameter)}";
        if (m_animator.IsInTransition(m_layer))
        {
            var next = m_animator.GetNextAnimatorStateInfo(m_layer);
            var nextClips = m_animator.GetNextAnimatorClipInfo(m_layer);
            string nextClip = nextClips.Length > 0 && nextClips[0].clip != null ? nextClips[0].clip.name : "-";
            var transition = m_animator.GetAnimatorTransitionInfo(m_layer);
            detail += $", TransitionHash={transition.fullPathHash}, AnyState={transition.anyState}, BlendTime={transition.normalizedTime:F3}, Duration={transition.duration:F3}";
            detail += $", NextHash={next.fullPathHash}, NextClip={nextClip}, NextTime={next.normalizedTime:F3}, NextLoop={next.loop}";
        }

        return detail;
    }

    /// <summary>物理終端との差分を取得します。</summary>
    /// <returns>現在姿勢・目標姿勢・終端許容誤差。</returns>
    private string GetPoseDetail()
    {
        if (m_body == null || m_parameters == null) return "Rigidbody / Parameters監視不可";
        if (!m_hasCurve) return "MotionCurveなし";

        return $"現在座標={m_body.position}, 目標座標={m_endPose.position}, " +
            $"位置誤差={Vector3.Distance(m_body.position, m_endPose.position):F3}/{m_parameters.PositionTolerance:F3}m, " +
            $"回転誤差={Quaternion.Angle(m_body.rotation, m_endPose.rotation):F3}/{m_parameters.RotationTolerance:F3}°, " +
            $"終端提出済み={m_playback.IsEndPoseSubmitted}";
    }

    /// <summary>ランナーの異常を通知して失敗状態にします。</summary>
    /// <param name="message">表示・記録するメッセージ。</param>
    private void Fail(string message)
    {
        // 操作・実行結果を通知します。
        Debug.LogWarning("[S2P2 Motion] " + message, m_owner);
        S2P2GroundActionLog.Warn(m_owner, "Motion", $"中止: {message}, {GetAnimatorDetail()}, {GetPoseDetail()}");
        Failed = true;
    }
}

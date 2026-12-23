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
    // 既存BossNavigationの範囲検索と同様に、底面のNavMesh投影を行います。
    private const float NAV_SAMPLE_DISTANCE = 2f;
    // 経路検証を省略できる微小距離の二乗。
    private const float MIN_PATH_DISTANCE_SQUARED = 0.000001f;
    // 区間再生開始からの経過秒数。
    private float m_elapsed;
    // 現在区間にMotionCurveが設定されているか。
    private bool m_hasCurve;
    // 区間完了時の目標物理姿勢。
    private Pose m_endPose;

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
            m_layer < 0 || m_layer >= m_animator.layerCount) return false;

        // 区間番号と区間更新Triggerの型を確認します。
        if (!AnimatorTriggerPlayback.HasParameter(m_animator, parameters.PhaseParameter, AnimatorControllerParameterType.Int) ||
            !AnimatorTriggerPlayback.HasParameter(m_animator, parameters.AdvanceTrigger, AnimatorControllerParameterType.Trigger))
        {
            Debug.LogError($"[S2P2 Motion] AnimatorにInt {parameters.PhaseParameter} とTrigger {parameters.AdvanceTrigger} が必要です。", owner);
            return false;
        }

        // 終了時に元の速度へ戻せるように保存し、既存の水平移動を止めます。
        m_savedSpeed = m_animator.speed;
        m_initialized = true;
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
        error = "区間・速度倍率・Animatorが未設定です。";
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

            if (firstRejectedIndex < 0 && (!IsSafe(pose) || !CanTraverse(previous, pose)))
            {
                error = "移動・回転曲線上でFootprintがNavMesh外へ出ます。";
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
        // 安全性を事前検証し、不適切な区間は再生しません。
        if (!CanPlay(segment, euler, speed, requireCurve, out string error))
        {
            Debug.LogWarning("[S2P2 Motion] " + error, m_owner);
            return false;
        }

        // 開始時だけ行動固有Triggerを使用し、以降は共通TriggerとPhaseで区間を選択します。
        string trigger = phase == S2P2GroundAnimationPhase.START ? segment.StartTrigger : m_parameters.AdvanceTrigger;
        if (!AnimatorTriggerPlayback.HasParameter(m_animator, trigger, AnimatorControllerParameterType.Trigger))
        {
            Debug.LogError($"[S2P2 Motion] Triggerが未設定または型が不正です: {trigger} / {segment.StateIdentifier}", m_owner);
            return false;
        }

        // 前区間を破棄し、現在の物理姿勢を基準に新しいカーブを開始します。
        m_playback.Cancel();
        m_hasCurve = segment.Curve != null;
        var start = new Pose(m_body.position, m_body.rotation);
        if (m_hasCurve && !m_playback.TryStart(segment.Curve, start, segment.Translation, euler, 0f, 1f,
                segment.PositionExcursionScale, segment.RotationExcursionScale, out error)) return false;

        // 正常終了判定に使用する目標姿勢を先に計算します。
        m_endPose = m_hasCurve ? MotionCurveEvaluator.Evaluate(segment.Curve, start, segment.Translation, euler,
            segment.PositionExcursionScale, segment.RotationExcursionScale, 1f) : start;

        // Phase・速度を設定してからAnimator Controllerへ遷移要求を発行します。
        m_animator.SetInteger(m_parameters.PhaseParameter, (int)phase);
        m_animator.speed = segment.Speed * speed;
        m_elapsed = 0f;
        Failed = false;
        IsCompleted = false;
        if (!m_animation.TryBegin(m_animator, m_layer, trigger, segment.StateIdentifier, out error))
        {
            Fail(error);
            return false;
        }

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

        if (status == AnimatorTriggerPlayback.Status.WAITING) return;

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
    }

    /// <summary>物理フレームで最新の曲線姿勢を適用します。</summary>
    public void FixedTick()
    {
        // 未適用の姿勢があり、区間が有効な場合だけ物理更新を行います。
        if (Failed || IsCompleted || !m_hasCurve || !m_playback.TryGetPendingPose(out Pose pose)) return;

        // 再生中も地形の安全条件を再検証します。
        if (!IsSafe(pose) || !CanTraverse(new Pose(m_body.position, m_body.rotation), pose))
        {
            // 事前予測が通過しても、再生中に拒否された物理姿勢を別途表示します。
            if (CanDrawPrediction())
            {
                DrawPrediction(new[] { new Pose(m_body.position, m_body.rotation), pose }, 1);
            }

            Fail("再生中にFootprintの安全条件を満たさなくなりました。");
            return;
        }

        // 位置と回転を同一物理ステップで適用し、適用済みとして通知します。
        m_owner.Motor.MovePosition(pose.position);
        m_owner.Motor.MoveRotation(pose.rotation);
        m_playback.MarkPoseSubmitted();
    }

    /// <summary>割り込み時は終端へ飛ばさず、現在姿勢を維持します。</summary>
    public void Stop()
    {
        // カーブと未消費のTriggerを中断し、保存したAnimator速度へ戻します。
        m_animation.Cancel();
        m_playback.Cancel();
        if (m_animator != null && m_initialized) m_animator.speed = m_savedSpeed;
        m_initialized = false;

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

    /// <summary>指定姿勢でNavMesh内にFootprintが収まるか確認します。</summary>
    /// <param name="pose">検証するワールド姿勢。</param>
    /// <returns>true：指定姿勢でFootprintの安全条件を満たします。false：条件を満たさないか参照が不足しています。</returns>
    private bool IsSafe(Pose pose) => m_refs != null && m_refs.NavMeshSurface != null &&
        m_owner.Navigation != null && m_owner.Navigation.IsFootprintInsideNavMesh(
            m_refs.NavMeshFootprint, m_body.transform, pose.position, pose.rotation);

    /// <summary>予測姿勢間の各底面頂点がNavMeshの穴・境界を横切らないか確認します。</summary>
    /// <param name="from">移動前のワールド姿勢。</param>
    /// <param name="to">移動先のワールド姿勢。</param>
    /// <returns>true：全底面頂点の移動経路がNavMesh上で有効です。false：経路または投影が不正です。</returns>
    private bool CanTraverse(Pose from, Pose to)
    {
        // 両姿勢の底面頂点を取得し、対応関係を確認します。
        var footprint = m_refs.NavMeshFootprint;
        var fromCorners = footprint.GetWorldCorners(m_body.transform, from.position, from.rotation);
        var toCorners = footprint.GetWorldCorners(m_body.transform, to.position, to.rotation);
        if (fromCorners.Length == 0 || fromCorners.Length != toCorners.Length) return false;

        // 対象のNavMesh Surfaceと同じエージェント種別を使用します。
        var filter = new NavMeshQueryFilter
        {
            agentTypeID = m_refs.NavMeshSurface.agentTypeID,
            areaMask = NavMesh.AllAreas
        };

        // 各頂点の投影点を結ぶ経路がNavMeshの境界や穴を横切らないか検査します。
        for (int i = 0; i < fromCorners.Length; ++i)
        {
            if ((fromCorners[i] - toCorners[i]).sqrMagnitude <= MIN_PATH_DISTANCE_SQUARED) continue;
            if (!NavMesh.SamplePosition(fromCorners[i], out var start, NAV_SAMPLE_DISTANCE, filter) ||
                !NavMesh.SamplePosition(toCorners[i], out var end, NAV_SAMPLE_DISTANCE, filter) ||
                NavMesh.Raycast(start.position, end.position, out _, filter)) return false;
        }
        return true;
    }

    /// <summary>ランナーの異常を通知して失敗状態にします。</summary>
    /// <param name="message">表示・記録するメッセージ。</param>
    private void Fail(string message)
    {
        // 操作・実行結果を通知します。
        Debug.LogWarning("[S2P2 Motion] " + message, m_owner);
        Failed = true;
    }
}

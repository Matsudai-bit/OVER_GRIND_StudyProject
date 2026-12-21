using MotionCurves;
using UnityEngine;
using UnityEngine.AI;

/// <summary>1区間のAnimation・MotionCurve・物理適用を同期します。Stateの選択は行いません。</summary>
public sealed class S2P2GroundMotionRunner
{
    // カーブの評価と物理姿勢提出の管理。
    private readonly MotionCurvePlayback m_playback = new();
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
    // Animator.Playを要求したフレーム番号。
    private int m_requestedFrame;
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
    // 要求したAnimator Stateの開始を観測したか。
    private bool m_seen;
    // 現在区間にMotionCurveが設定されているか。
    private bool m_hasCurve;
    // Clipが末端まで再生されたか。
    private bool m_animationEnded;
    // 区間完了時の目標物理姿勢。
    private Pose m_endPose;

    /// <summary>現在のAnimator Stateのフルパスハッシュ。</summary>
    public int StateHash { get; private set; }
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

        // 指定のPhaseパラメータがAnimatorに整数型で登録されているか確認します。
        bool found = false;
        foreach (var parameter in m_animator.parameters)
            if (parameter.name == parameters.PhaseParameter && parameter.type == AnimatorControllerParameterType.Int)
                found = true;
        if (!found) return false;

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
    /// <returns>true：区間を安全に再生できます。false：設定不備または安全条件を満たしません。</returns>
    public bool CanPlay(S2P2GroundMotionSegment segment, Vector3 euler, float speed, bool requireCurve, out string error)
    {
        // 区間の再生条件とカーブの設定を検証します。
        error = "クリップ・速度倍率・Animator Stateが未設定です。";
        if (segment == null || !MotionCurveAxis.IsFinite(speed) || speed <= 0f ||
            !MotionCurveAxis.IsFinite(segment.Speed * speed) ||
            !m_animator.HasState(m_layer, Animator.StringToHash(segment.StatePath ?? string.Empty))) return false;
        if (!segment.TryValidate(euler, requireCurve, out error)) return false;
        if (segment.Curve == null) return true;

        // 開始姿勢から終端までサンプリングし、隣り合う予測姿勢間もNavMesh上に収まることを確認します。
        var start = new Pose(m_body.position, m_body.rotation);
        int count = Mathf.Clamp(m_parameters.PreflightSamples, 4, 64);
        Pose previous = start;
        for (int i = 0; i <= count; ++i)
        {
            Pose pose = MotionCurveEvaluator.Evaluate(segment.Curve, start, segment.Translation, euler,
                segment.PositionExcursionScale, segment.RotationExcursionScale, (float)i / count);
            if (!IsSafe(pose) || !CanTraverse(previous, pose))
            {
                error = "移動・回転曲線上でFootprintがNavMesh外へ出ます。";
                return false;
            }
            previous = pose;
        }
        return true;
    }

    /// <summary>Phase値を設定し、1クリップを先頭から再生します。</summary>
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

        // 前区間を破棄し、現在の物理姿勢を基準に新しいカーブを開始します。
        m_playback.Cancel();
        m_hasCurve = segment.Curve != null;
        var start = new Pose(m_body.position, m_body.rotation);
        if (m_hasCurve && !m_playback.TryStart(segment.Curve, start, segment.Translation, euler, 0f, 1f,
                segment.PositionExcursionScale, segment.RotationExcursionScale, out error)) return false;

        // 正常終了判定に使用する目標姿勢を先に計算します。
        m_endPose = m_hasCurve ? MotionCurveEvaluator.Evaluate(segment.Curve, start, segment.Translation, euler,
            segment.PositionExcursionScale, segment.RotationExcursionScale, 1f) : start;

        // AnimatorのPhaseと速度を設定し、再生監視用の状態を初期化します。
        StateHash = Animator.StringToHash(segment.StatePath);
        m_animator.SetInteger(m_parameters.PhaseParameter, (int)phase);
        m_animator.speed = segment.Speed * speed;
        m_requestedFrame = Time.frameCount;
        m_seen = false;
        m_animationEnded = false;
        m_elapsed = 0f;
        Failed = false;
        IsCompleted = false;

        // 指定区間を先頭から再生します。
        m_animator.Play(StateHash, m_layer, 0f);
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
            Fail("Animatorまたは物理終端の待機上限を超えました。");
            return;
        }

        // Play直後の古いStateInfoを参照しない。
        if (Time.frameCount == m_requestedFrame) return;

        // 実際に再生されたClipの時刻を使用し、想定外の遷移やループを検出します。
        if (!m_animationEnded)
        {
            AnimatorStateInfo info = m_animator.GetCurrentAnimatorStateInfo(m_layer);
            if (info.fullPathHash != StateHash || m_animator.IsInTransition(m_layer))
            {
                if (m_seen) Fail("アニメーションが途中で遷移しました。");
                return;
            }
            if (info.loop)
            {
                Fail("区間クリップのLoop TimeをOFFにしてください。");
                return;
            }
            m_seen = true;
            if (m_hasCurve && m_playback.SampleNormalizedTime(info.normalizedTime) == MotionCurvePlaybackStatus.STATE_LOST)
            {
                Fail("アニメーション時刻が不正です。");
                return;
            }
            m_animationEnded = info.normalizedTime >= 1f;
        }

        // 実際に再生されたClipの時刻を使用し、想定外の遷移やループを検出します。
        if (!m_animationEnded) return;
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
        // カーブを中断し、保存したAnimator速度へ戻します。
        m_playback.Cancel();
        if (m_animator != null && m_initialized) m_animator.speed = m_savedSpeed;
        m_initialized = false;

        // 残留移動とイベント照合用のStateハッシュを解除します。
        m_owner?.Motor?.StopHorizontalMovement();
        StateHash = 0;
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

using MotionCurves;
using UnityEngine;
using UnityEngine.AI;

/// <summary>1区間のAnimation・MotionCurve・物理適用を同期します。Stateの選択は行いません。</summary>
public sealed class S2P2GroundMotionRunner
{
    private readonly MotionCurvePlayback m_playback = new();
    private BossController m_owner;
    private Animator m_animator;
    private BossPhaseReferences m_refs;
    private S2P2BossGroundParameterAsset m_parameters;
    private Rigidbody m_body;
    private int m_layer;
    private int m_requestedFrame;
    private float m_savedSpeed;
    private bool m_initialized;
    // 既存BossNavigationの範囲検索と同様に、底面のNavMesh投影を行います。
    private const float NAV_SAMPLE_DISTANCE = 2f;
    private const float MIN_PATH_DISTANCE_SQUARED = 0.000001f;
    private float m_elapsed;
    private bool m_seen;
    private bool m_hasCurve;
    private bool m_animationEnded;
    private Pose m_endPose;

    public int StateHash { get; private set; }
    public bool IsCompleted { get; private set; }
    public bool Failed { get; private set; }

    /// <summary>対象Animator・物理・共通参照を取得します。</summary>
    public bool Initialize(BossController owner, S2P2BossReferences refs, S2P2BossGroundParameterAsset parameters)
    {
        m_owner = owner;
        m_parameters = parameters;
        m_animator = owner.AnimationController?.CurrentAnimator;
        m_body = owner.Motor?.Body;
        m_layer = refs.AnimationParameters != null ? refs.AnimationParameters.LayerIndex : -1;
        if (m_body == null || m_animator == null || parameters == null ||
            !owner.PhaseController.TryGetCurrentPhaseComponent<BossPhaseReferences>(out m_refs) ||
            !m_animator.isActiveAndEnabled || m_animator.applyRootMotion ||
            m_layer < 0 || m_layer >= m_animator.layerCount) return false;
        bool found = false;
        foreach (var parameter in m_animator.parameters)
            if (parameter.name == parameters.PhaseParameter && parameter.type == AnimatorControllerParameterType.Int)
                found = true;
        if (!found) return false;
        m_savedSpeed = m_animator.speed;
        m_initialized = true;
        owner.Motor.StopHorizontalMovement();
        return true;
    }

    /// <summary>実行前に曲線上の予測姿勢を確認します。失敗時は再生を開始しません。</summary>
    public bool CanPlay(S2P2GroundMotionSegment segment, Vector3 euler, float speed, bool requireCurve, out string error)
    {
        error = "クリップ・速度倍率・Animator Stateが未設定です。";
        if (segment == null || !MotionCurveAxis.IsFinite(speed) || speed <= 0f ||
            !MotionCurveAxis.IsFinite(segment.Speed * speed) ||
            !m_animator.HasState(m_layer, Animator.StringToHash(segment.StatePath ?? string.Empty))) return false;
        if (!segment.TryValidate(euler, requireCurve, out error)) return false;
        if (segment.Curve == null) return true;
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
    public bool TryPlay(S2P2GroundMotionSegment segment, S2P2GroundAnimationPhase phase, Vector3 euler, float speed = 1f, bool requireCurve = true)
    {
        if (!CanPlay(segment, euler, speed, requireCurve, out string error))
        {
            Debug.LogWarning("[S2P2 Motion] " + error, m_owner);
            return false;
        }
        m_playback.Cancel();
        m_hasCurve = segment.Curve != null;
        var start = new Pose(m_body.position, m_body.rotation);
        if (m_hasCurve && !m_playback.TryStart(segment.Curve, start, segment.Translation, euler, 0f, 1f,
                segment.PositionExcursionScale, segment.RotationExcursionScale, out error)) return false;
        m_endPose = m_hasCurve ? MotionCurveEvaluator.Evaluate(segment.Curve, start, segment.Translation, euler,
            segment.PositionExcursionScale, segment.RotationExcursionScale, 1f) : start;
        StateHash = Animator.StringToHash(segment.StatePath);
        m_animator.SetInteger(m_parameters.PhaseParameter, (int)phase);
        m_animator.speed = segment.Speed * speed;
        m_requestedFrame = Time.frameCount;
        m_seen = false;
        m_animationEnded = false;
        m_elapsed = 0f;
        Failed = false;
        IsCompleted = false;
        m_animator.Play(StateHash, m_layer, 0f);
        return true;
    }

    /// <summary>実際の正規化再生時刻と物理終端を監視します。</summary>
    public void Tick(float deltaTime)
    {
        if (Failed || IsCompleted) return;
        m_elapsed += deltaTime;
        if (m_animator == null || m_body == null || m_elapsed > m_parameters.SegmentWatchdog)
        {
            Fail("Animatorまたは物理終端の待機上限を超えました。");
            return;
        }
        // Play直後の古いStateInfoを参照しない。
        if (Time.frameCount == m_requestedFrame) return;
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
        if (!m_animationEnded) return;
        IsCompleted = !m_hasCurve || (m_playback.IsEndPoseSubmitted &&
            Vector3.Distance(m_body.position, m_endPose.position) <= m_parameters.PositionTolerance &&
            Quaternion.Angle(m_body.rotation, m_endPose.rotation) <= m_parameters.RotationTolerance);
    }

    /// <summary>物理フレームで最新の曲線姿勢を適用します。</summary>
    public void FixedTick()
    {
        if (Failed || IsCompleted || !m_hasCurve || !m_playback.TryGetPendingPose(out Pose pose)) return;
        if (!IsSafe(pose) || !CanTraverse(new Pose(m_body.position, m_body.rotation), pose))
        {
            Fail("再生中にFootprintの安全条件を満たさなくなりました。");
            return;
        }
        m_owner.Motor.MovePosition(pose.position);
        m_owner.Motor.MoveRotation(pose.rotation);
        m_playback.MarkPoseSubmitted();
    }

    /// <summary>割り込み時は終端へ飛ばさず、現在姿勢を維持します。</summary>
    public void Stop()
    {
        m_playback.Cancel();
        if (m_animator != null && m_initialized) m_animator.speed = m_savedSpeed;
        m_initialized = false;
        m_owner?.Motor?.StopHorizontalMovement();
        StateHash = 0;
    }

    private bool IsSafe(Pose pose) => m_refs != null && m_refs.NavMeshSurface != null &&
        m_owner.Navigation != null && m_owner.Navigation.IsFootprintInsideNavMesh(
            m_refs.NavMeshFootprint, m_body.transform, pose.position, pose.rotation);

    /// <summary>予測姿勢間の各底面頂点がNavMeshの穴・境界を横切らないか確認します。</summary>
    private bool CanTraverse(Pose from, Pose to)
    {
        var footprint = m_refs.NavMeshFootprint;
        var fromCorners = footprint.GetWorldCorners(m_body.transform, from.position, from.rotation);
        var toCorners = footprint.GetWorldCorners(m_body.transform, to.position, to.rotation);
        if (fromCorners.Length == 0 || fromCorners.Length != toCorners.Length) return false;
        var filter = new NavMeshQueryFilter
        {
            agentTypeID = m_refs.NavMeshSurface.agentTypeID,
            areaMask = NavMesh.AllAreas
        };
        for (int i = 0; i < fromCorners.Length; ++i)
        {
            if ((fromCorners[i] - toCorners[i]).sqrMagnitude <= MIN_PATH_DISTANCE_SQUARED) continue;
            if (!NavMesh.SamplePosition(fromCorners[i], out var start, NAV_SAMPLE_DISTANCE, filter) ||
                !NavMesh.SamplePosition(toCorners[i], out var end, NAV_SAMPLE_DISTANCE, filter) ||
                NavMesh.Raycast(start.position, end.position, out _, filter)) return false;
        }
        return true;
    }

    private void Fail(string message)
    {
        Debug.LogWarning("[S2P2 Motion] " + message, m_owner);
        Failed = true;
    }
}

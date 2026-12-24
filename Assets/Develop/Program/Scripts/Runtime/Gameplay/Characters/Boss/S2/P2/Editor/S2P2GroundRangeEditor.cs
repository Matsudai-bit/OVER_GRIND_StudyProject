using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;

/// <summary>地上行動の距離とNavMesh許容誤差をScene Viewに表示します。</summary>
internal static class S2P2GroundRangeEditor
{
    // 各判定範囲の表示色。
    private static readonly Color STOMP_COLOR = new(1f, 0.9f, 0.15f);
    private static readonly Color ANGLE_COLOR = new(1f, 0.5f, 0.05f);
    private static readonly Color FOOTPRINT_COLOR = new(0.15f, 0.85f, 1f);
    private static readonly Color TARGET_COLOR = new(0.8f, 0.45f, 1f);
    private static readonly Color PASS_COLOR = new(0.2f, 1f, 0.4f);
    private static readonly Color FAIL_COLOR = new(1f, 0.25f, 0.25f);
    private static readonly Color UNKNOWN_COLOR = new(0.85f, 0.85f, 0.85f);
    // カメラ距離に応じたラベルのオフセット倍率。
    private const float LABEL_OFFSET_SCALE = 0.15f;

    /// <summary>指定したPhaseRootの判定範囲を描画します。</summary>
    /// <param name="ground">地上行動参照。</param>
    public static void Draw(S2P2BossGroundReferences ground)
    {
        // 描画時のみ計測し、SceneやPrefabを変更しません。
        if (Event.current.type != EventType.Repaint || ground == null || ground.Parameters == null) return;
        var phase = ground.GetComponent<BossPhaseReferences>();
        if (phase == null) return;
        var parameters = ground.Parameters;

        // ボスのモデルに隠れても表示し、他ツールの設定は復元します。
        Color savedColor = Handles.color;
        CompareFunction savedZTest = Handles.zTest;
        try
        {
            Handles.zTest = CompareFunction.Always;
            DrawAttackRanges(ground, phase, parameters);
            DrawFootprint(phase, parameters);
            if (Application.isPlaying && parameters.ShowPositionTolerance && ground.DebugMotionTarget.HasValue)
                DrawPositionTolerance(ground.DebugMotionTarget.Value, parameters.PositionTolerance);
        }
        finally
        {
            Handles.color = savedColor;
            Handles.zTest = savedZTest;
        }
    }

    /// <summary>Originからの距離、攻撃可能角度、Playerまでの計測線を表示します。</summary>
    /// <param name="ground">地上行動参照。</param>
    /// <param name="phase">Phase共通参照。</param>
    /// <param name="parameters">地上行動設定。</param>
    private static void DrawAttackRanges(S2P2BossGroundReferences ground, BossPhaseReferences phase,
        S2P2BossGroundParameterAsset parameters)
    {
        // Origin未設定時に別の原点を代用しません。
        if (phase.Origin == null) return;
        Vector3 origin = phase.Origin.position;

        // 攻撃可能距離は水平面の円で描画します。
        if (parameters.ShowStompRange)
        {
            Handles.color = STOMP_COLOR;
            Handles.DrawWireDisc(origin, Vector3.up, parameters.StompRange);
            DrawLabel(origin + Vector3.right * parameters.StompRange, $"踏みつけ範囲 {parameters.StompRange:F2} m");
        }

        // 実際のRigidbodyの前方とStateParametersを使用します。
        if (parameters.ShowStompAngle)
        {
            var refs = ground.GetComponent<S2P2BossReferences>();
            var owner = ground.GetComponentInParent<BossController>(true);
            var motor = owner != null ? owner.Motor : null;
            if (motor == null && owner != null) motor = owner.GetComponent<BossMotor>();
            var body = motor != null ? motor.Body : null;
            if (refs != null && refs.StateParameters != null && body != null)
            {
                Vector3 forward = Vector3.ProjectOnPlane(body.rotation * Vector3.forward, Vector3.up).normalized;
                if (forward.sqrMagnitude > Mathf.Epsilon)
                    DrawAttackAngle(origin, forward, parameters.StompRange, refs.StateParameters.TurnTolerance);
            }
        }

        // Player位置をOriginと同じ高さに投影して水平距離を描画します。
        if (parameters.ShowPlayerDistance && phase.PlayerTransform != null)
        {
            Vector3 offset = Vector3.ProjectOnPlane(phase.PlayerTransform.position - origin, Vector3.up);
            Vector3 projected = origin + offset;
            Handles.color = Color.white;
            Handles.DrawLine(origin, projected);
            DrawLabel(origin + offset * 0.5f, $"Origin → Player {offset.magnitude:F2} m");
        }
    }

    /// <summary>正面方向の許容角度を扇形で描画します。</summary>
    /// <param name="origin">距離判定原点。</param>
    /// <param name="forward">ボスの正規化された水平前方。</param>
    /// <param name="radius">踏みつけ可能距離。</param>
    /// <param name="angle">正面の片側の許容角（度）。</param>
    private static void DrawAttackAngle(Vector3 origin, Vector3 forward, float radius, float angle)
    {
        // 実際の判定と同じ左右境界を計算します。
        Vector3 left = Quaternion.AngleAxis(-angle, Vector3.up) * forward;
        Vector3 right = Quaternion.AngleAxis(angle, Vector3.up) * forward;

        // 扇形と正面の方向を描画します。
        Handles.color = ANGLE_COLOR;
        Handles.DrawWireArc(origin, Vector3.up, left, angle * 2f, radius);
        Handles.DrawLine(origin, origin + left * radius);
        Handles.DrawLine(origin, origin + right * radius);
        Handles.DrawLine(origin, origin + forward * radius);
        DrawLabel(origin + forward * radius, $"正面 ±{angle:F1}°");
    }

    /// <summary>Footprint底面と頂点ごとの許容誤差を描画します。</summary>
    /// <param name="phase">Phase共通参照。</param>
    /// <param name="parameters">地上行動設定。</param>
    private static void DrawFootprint(BossPhaseReferences phase, S2P2BossGroundParameterAsset parameters)
    {
        // 表示対象が存在する場合だけ頂点を取得します。
        if ((!parameters.ShowFootprintOutline && !parameters.ShowFootprintTolerance) ||
            phase.NavMeshFootprint == null) return;
        Vector3[] corners = phase.NavMeshFootprint.GetWorldCorners();

        // 底面の輪郭は合否にかかわらず水色で表示します。
        if (parameters.ShowFootprintOutline)
        {
            Handles.color = FOOTPRINT_COLOR;
            for (int i = 0; i < corners.Length; ++i)
                Handles.DrawLine(corners[i], corners[(i + 1) % corners.Length]);
        }

        // 許容誤差の表示がONの場合のみNavMesh検索を行います。
        if (!parameters.ShowFootprintTolerance) return;
        var filter = new NavMeshQueryFilter
        {
            agentTypeID = phase.NavMeshSurface != null ? phase.NavMeshSurface.agentTypeID : 0,
            areaMask = NavMesh.AllAreas
        };
        bool hasSurface = phase.NavMeshSurface != null && phase.NavMeshSurface.isActiveAndEnabled &&
            phase.NavMeshSurface.navMeshData != null;
        for (int index = 0; index < corners.Length; ++index)
            DrawCorner(corners[index], index, hasSurface, filter, parameters);
    }

    /// <summary>各頂点の許容誤差と投影結果を描画します。</summary>
    /// <param name="corner">Footprint底面の頂点。</param>
    /// <param name="index">頂点番号。</param>
    /// <param name="hasSurface">対象NavMeshSurfaceの有効性。</param>
    /// <param name="filter">NavMesh検索条件。</param>
    /// <param name="parameters">地上行動設定。</param>
    private static void DrawCorner(Vector3 corner, int index, bool hasSurface, NavMeshQueryFilter filter,
        S2P2BossGroundParameterAsset parameters)
    {
        // ランタイムと共通の関数で判定します。
        float tolerance = parameters.FootprintTolerance;
        NavMeshHit hit = default;
        float distance = float.PositiveInfinity;
        bool valid = hasSurface && BossNavigation.TryProjectFootprintCorner(corner, filter, tolerance,
            parameters.FootprintSampleDistance, out hit, out distance);
        bool projected = !float.IsPositiveInfinity(distance);

        // 合否・未評価を色と文字の両方で区別します。
        Handles.color = !hasSurface ? UNKNOWN_COLOR : valid ? PASS_COLOR : FAIL_COLOR;
        Handles.DrawWireDisc(corner, Vector3.up, tolerance);
        if (projected)
        {
            Handles.DrawLine(corner, hit.position);
            float markerRadius = HandleUtility.GetHandleSize(hit.position) * LABEL_OFFSET_SCALE;
            Handles.DrawWireDisc(hit.position, Vector3.up, markerRadius);
        }

        string status = !hasSurface ? $"未評価（許容 {tolerance:F2} m / Surface・Bake・Active確認）" :
            !projected ? $"投影NG（探索 {parameters.FootprintSampleDistance:F2} m）" :
            $"{(valid ? "OK" : "NG")} {distance:F2}/{tolerance:F2} m";
        DrawLabel(corner, $"Corner[{index}] {status}");
    }

    /// <summary>実行中の物理目標に対する3Dの位置許容誤差を表示します。</summary>
    /// <param name="target">再生区間の目標物理座標。</param>
    /// <param name="radius">位置許容誤差（m）。</param>
    private static void DrawPositionTolerance(Vector3 target, float radius)
    {
        // Vector3.Distanceを使用する実際の判定に合わせ球を表示します。
        Handles.color = TARGET_COLOR;
        Handles.DrawWireDisc(target, Vector3.up, radius);
        Handles.DrawWireDisc(target, Vector3.right, radius);
        Handles.DrawWireDisc(target, Vector3.forward, radius);
        DrawLabel(target + Vector3.up * radius, $"物理終端許容誤差 {radius:F2} m");
    }

    /// <summary>計測情報をワールド座標の近くに表示します。</summary>
    /// <param name="position">表示位置。</param>
    /// <param name="text">表示する計測情報。</param>
    private static void DrawLabel(Vector3 position, string text)
    {
        Vector3 offset = Vector3.up * HandleUtility.GetHandleSize(position) * LABEL_OFFSET_SCALE;
        Handles.Label(position + offset, text, EditorStyles.boldLabel);
    }
}

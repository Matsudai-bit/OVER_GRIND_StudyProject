// RopeXpbdSolver.cs
// Visual Rope / Unity 6.3

using System;
using UnityEngine;

/// <summary>
/// 両端を運動学的に固定した描画用ロープをXPBDで計算します。
/// ボスやアンカーへの反作用は発生させません。
/// </summary>
internal sealed class RopeXpbdSolver
{
    // 零距離や零分母を回避する閾値
    private const float EPSILON = 0.000001f;
    // 初期たわみの長さを合わせる二分探索回数
    private const int SAG_SEARCH_ITERATIONS = 20;
    // 二階差分の中央粒子の勾配係数
    private const float CENTER_GRADIENT = -2f;

    // 確定座標・予測座標・速度
    private Vector3[] m_positions;
    private Vector3[] m_predicted;
    private Vector3[] m_velocities;
    // 距離拘束ごとの累積乗数
    private float[] m_stretchLambdas;
    // 3成分の曲げ近似拘束の累積乗数
    private Vector3[] m_bendLambdas;
    // 両端の逆質量を0にした逆質量配列
    private float[] m_inverseMasses;

    // 描画側だけが読み取る確定座標
    internal Vector3[] Positions => m_positions;
    internal int ParticleCount => m_positions?.Length ?? 0;

    /// <summary>両端を結ぶ初期形状を生成し、速度と拘束履歴を消去します。</summary>
    internal void Reset(Vector3 start, Vector3 end, float restLength, int segmentCount)
    {
        int count = segmentCount + 1;
        if (ParticleCount != count)
        {
            m_positions = new Vector3[count];
            m_predicted = new Vector3[count];
            m_velocities = new Vector3[count];
            m_inverseMasses = new float[count];
            m_stretchLambdas = new float[segmentCount];
            m_bendLambdas = new Vector3[count - 2];
        }

        // 余長を持つロープを完全な直線から開始させない。
        Vector3 axis = end - start;
        Vector3 direction = axis.sqrMagnitude > EPSILON * EPSILON ? axis.normalized : Vector3.up;
        Vector3 sagDirection = Vector3.ProjectOnPlane(Vector3.down, direction);
        if (sagDirection.sqrMagnitude < EPSILON * EPSILON)
            sagDirection = Vector3.ProjectOnPlane(Vector3.right, direction);
        sagDirection.Normalize();

        float low = 0f;
        float high = restLength;
        if (axis.magnitude < restLength)
        {
            // 正弦状の初期形状の弧長が自然長になるように振幅を求める。
            for (int i = 0; i < SAG_SEARCH_ITERATIONS; i++)
            {
                float middle = (low + high) * 0.5f;
                if (MeasureInitialLength(start, end, sagDirection, middle, segmentCount) < restLength)
                    low = middle;
                else
                    high = middle;
            }
        }
        else
        {
            high = 0f;
        }

        float sag = (low + high) * 0.5f;
        for (int i = 0; i < count; i++)
        {
            float t = (float)i / segmentCount;
            m_positions[i] = EvaluateInitialPoint(start, end, sagDirection, sag, t);
        }
        m_positions[0] = start;
        m_positions[count - 1] = end;
        Array.Copy(m_positions, m_predicted, count);
        Array.Clear(m_velocities, 0, count);
    }

    /// <summary>1サブステップの予測・拘束・速度更新を行います。</summary>
    internal void Step(Vector3 start, Vector3 end, float restLength, float dt, RopeParameterAsset settings)
    {
        if (ParticleCount < 3 || dt <= EPSILON) return;

        int last = ParticleCount - 1;
        float segmentLength = restLength / last;
        float invMass = 1f / Mathf.Max(EPSILON, settings.LinearDensity * segmentLength);
        float stretchAlpha = (settings.StretchCompliance / last) / (dt * dt);
        float bendAlpha = settings.BendCompliance / (dt * dt);
        float decay = Mathf.Exp(-settings.Damping * dt);
        Vector3 gravity = Physics.gravity * settings.GravityScale;

        // 固定端は予測座標にも外部から直接設定する。
        m_inverseMasses[0] = m_inverseMasses[last] = 0f;
        m_predicted[0] = start;
        m_predicted[last] = end;
        for (int i = 1; i < last; i++)
        {
            m_inverseMasses[i] = invMass;
            m_velocities[i] = m_velocities[i] * decay + gravity * dt;
            m_predicted[i] = m_positions[i] + m_velocities[i] * dt;
        }

        // XPBDのλは各サブステップで初期化し、反復中は蓄積する。
        Array.Clear(m_stretchLambdas, 0, m_stretchLambdas.Length);
        Array.Clear(m_bendLambdas, 0, m_bendLambdas.Length);
        bool useTethers = settings.UseTetherConstraints && RopeLengthConstraint.IsReachable(
            start, end, RopeLengthConstraint.GetMaxDistance(restLength, settings.MaxStretchRatio));

        for (int iteration = 0; iteration < settings.SolverIterations; iteration++)
        {
            // 曲げの補正後に距離拘束を適用する。
            if (settings.UseBendConstraint)
            {
                for (int i = 1; i < last; i++) SolveBend(i, bendAlpha);
            }

            // 走査方向を交互にすることで片側への収束の偏りを軽減する。
            if ((iteration & 1) == 0)
            {
                for (int i = 0; i < last; i++) SolveDistance(i, segmentLength, stretchAlpha);
            }
            else
            {
                for (int i = last - 1; i >= 0; i--) SolveDistance(i, segmentLength, stretchAlpha);
            }

            // 長距離の誤差伝播を補助する、両端からの片側距離制約。
            // 局所距離とは異なり上限を超えた時だけ補正する。
            if (useTethers)
            {
                float maxSegmentLength = segmentLength * (1f + settings.MaxStretchRatio);
                for (int i = 1; i < last; i++)
                {
                    // 交互射影なので有限反復では両条件の厳密解を保証しない。
                    m_predicted[i] = RopeLengthConstraint.ConstrainAttachmentPosition(start, m_predicted[i], i * maxSegmentLength);
                    m_predicted[i] = RopeLengthConstraint.ConstrainAttachmentPosition(end, m_predicted[i], (last - i) * maxSegmentLength);
                }
            }
        }

        // 重力を再加算せず、拘束解決後の変位から速度を復元する。
        for (int i = 1; i < last; i++)
        {
            m_velocities[i] = (m_predicted[i] - m_positions[i]) / dt;
            m_positions[i] = m_predicted[i];
        }
        m_positions[0] = start;
        m_positions[last] = end;
    }

    /// <summary>隣接する2粒子の自然区間長を維持します。</summary>
    private void SolveDistance(int index, float restDistance, float alpha)
    {
        int next = index + 1;
        Vector3 offset = m_predicted[next] - m_predicted[index];
        float distance = offset.magnitude;
        Vector3 normal;
        if (distance > EPSILON)
        {
            normal = offset / distance;
        }
        else
        {
            // 重なった区間も等式拘束で離せるよう、直前の方向を使用する。
            Vector3 previous = m_positions[next] - m_positions[index];
            normal = previous.sqrMagnitude > EPSILON * EPSILON ? previous.normalized : Vector3.right;
        }

        float w0 = m_inverseMasses[index];
        float w1 = m_inverseMasses[next];
        float denominator = w0 + w1 + alpha;
        if (denominator <= EPSILON) return;

        // C = |x1 - x0| - restDistance。伸長・圧縮の両方を解決する。
        float constraint = distance - restDistance;
        float deltaLambda = (-constraint - alpha * m_stretchLambdas[index]) / denominator;
        m_stretchLambdas[index] += deltaLambda;
        m_predicted[index] -= w0 * normal * deltaLambda;
        m_predicted[next] += w1 * normal * deltaLambda;
    }

    /// <summary>3粒子の二階差分を抑え、局所的な折れを緩和します。</summary>
    private void SolveBend(int index, float alpha)
    {
        int previous = index - 1;
        int next = index + 1;
        float w0 = m_inverseMasses[previous];
        float w1 = m_inverseMasses[index];
        float w2 = m_inverseMasses[next];
        float denominator = w0 + CENTER_GRADIENT * CENTER_GRADIENT * w1 + w2 + alpha;
        if (denominator <= EPSILON) return;

        // C = x0 - 2*x1 + x2。簡易曲げ近似でありCosserat rodではない。
        Vector3 constraint = m_predicted[previous] + CENTER_GRADIENT * m_predicted[index] + m_predicted[next];
        Vector3 deltaLambda = (-constraint - alpha * m_bendLambdas[index - 1]) / denominator;
        m_bendLambdas[index - 1] += deltaLambda;
        m_predicted[previous] += w0 * deltaLambda;
        m_predicted[index] += CENTER_GRADIENT * w1 * deltaLambda;
        m_predicted[next] += w2 * deltaLambda;
    }

    private static Vector3 EvaluateInitialPoint(Vector3 start, Vector3 end, Vector3 sagDirection, float sag, float t)
    {
        return Vector3.LerpUnclamped(start, end, t) + sagDirection * (sag * Mathf.Sin(Mathf.PI * t));
    }

    private static float MeasureInitialLength(Vector3 start, Vector3 end, Vector3 sagDirection, float sag, int segments)
    {
        float length = 0f;
        Vector3 previous = start;
        for (int i = 1; i <= segments; i++)
        {
            Vector3 point = EvaluateInitialPoint(start, end, sagDirection, sag, (float)i / segments);
            length += Vector3.Distance(previous, point);
            previous = point;
        }
        return length;
    }
}

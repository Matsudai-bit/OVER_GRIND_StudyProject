// RopeLineRenderer.cs
// Visual Rope / Unity 6.3

using UnityEngine;

/// <summary>LineRendererによる軽量なロープ描画を行います。</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(LineRenderer))]
public sealed class RopeLineRenderer : RopeVisualRenderer
{
    // 参照をキャッシュする
    private LineRenderer m_lineRenderer;

    /// <inheritdoc/>
    public override void Draw(Vector3[] positions, float radius)
    {
        if (m_lineRenderer == null) m_lineRenderer = GetComponent<LineRenderer>();
        if (!enabled || !gameObject.activeInHierarchy || positions == null || positions.Length < 2) { Clear(); return; }
        m_lineRenderer.useWorldSpace = true;
        m_lineRenderer.widthMultiplier = radius * 2f;
        m_lineRenderer.positionCount = positions.Length;
        m_lineRenderer.SetPositions(positions);
    }

    /// <inheritdoc/>
    public override void Clear()
    {
        if (m_lineRenderer == null) m_lineRenderer = GetComponent<LineRenderer>();
        if (m_lineRenderer != null) m_lineRenderer.positionCount = 0;
    }

    private void OnDisable() => Clear();
}

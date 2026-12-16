// RopePreviewEditor.cs
// Unity 6.3 / EditMode専用のロープ描画・シミュレーション
using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>実行時とは独立したロープを、一時描画オブジェクトでプレビューします。</summary>
internal sealed class RopePreviewEditor : IDisposable
{
    // プレビュー専用の物理状態。シーン側のControllerには書き込まない。
    private readonly RopeSimulation m_simulation = new RopeSimulation();
    private GameObject m_previewObject;
    private RopeVisualRenderer m_previewRenderer;
    private RopeVisualRenderer m_sourceRenderer;
    private Material m_fallbackMaterial;
    private bool m_hasRenderer;

    /// <summary>描画中心線の長さを取得します。</summary>
    public float RenderedLength => m_simulation.RenderedLength;
    /// <summary>物理中心線の長さを取得します。</summary>
    public float SimulatedLength => m_simulation.SimulatedLength;
    /// <summary>メッシュまたはLineRendererでの描画が利用可能か取得します。</summary>
    public bool HasRenderer => m_hasRenderer;

    /// <summary>前回の揺れ・速度を破棄します。</summary>
    public void ResetSimulation()
    {
        m_simulation.Reset();
    }

    /// <summary>モデルのサンプリング後の接続点で物理・描画を更新します。</summary>
    public void Update(Vector3 start, Vector3 end, RopeController source, float deltaTime, bool draw)
    {
        if (source == null || source.Parameters == null) { Dispose(); return; }
        m_simulation.Update(start, end, source.RestLength, deltaTime, source.Parameters);
        if (!draw) return;
        EnsureRenderer(source.VisualRenderer);
        if (m_previewRenderer != null && m_hasRenderer)
            m_previewRenderer.Draw(m_simulation.RenderPositions, source.Parameters.Radius);
    }

    /// <summary>マテリアルが利用できない場合も、物理中心線をSceneViewに表示します。</summary>
    public void DrawFallback()
    {
        if (m_hasRenderer || m_simulation.RenderPositions == null) return;
        Color previous = Handles.color;
        Handles.color = new Color(0.96f, 0.85f, 0.48f);
        Handles.DrawAAPolyLine(3f, m_simulation.RenderPositions);
        Handles.color = previous;
    }

    /// <summary>実行時の描画方式をコピーし、シーンに保存されない描画用オブジェクトを作成します。</summary>
    private void EnsureRenderer(RopeVisualRenderer source)
    {
        if (m_previewObject != null && m_sourceRenderer == source) return;
        ReleaseRenderer();
        m_sourceRenderer = source;
        m_previewObject = new GameObject("Swing Rope Preview (temporary)") { hideFlags = HideFlags.HideAndDontSave };
        Renderer renderer;
        if (source is RopeLineRenderer && source.TryGetComponent(out LineRenderer sourceLine))
        {
            LineRenderer line = m_previewObject.AddComponent<LineRenderer>();
            line.alignment = sourceLine.alignment;
            line.textureMode = sourceLine.textureMode;
            line.textureScale = sourceLine.textureScale;
            line.colorGradient = sourceLine.colorGradient;
            line.widthCurve = sourceLine.widthCurve;
            line.numCapVertices = sourceLine.numCapVertices;
            line.numCornerVertices = sourceLine.numCornerVertices;
            line.generateLightingData = sourceLine.generateLightingData;
            line.loop = false;
            renderer = line;
            m_previewRenderer = m_previewObject.AddComponent<RopeLineRenderer>();
        }
        else
        {
            // 未設定時も立体形状で確認できるよう、筒状メッシュを既定にする。
            m_previewObject.AddComponent<MeshFilter>();
            renderer = m_previewObject.AddComponent<MeshRenderer>();
            RopeTubeRenderer tube = m_previewObject.AddComponent<RopeTubeRenderer>();
            if (source is RopeTubeRenderer)
            {
                SerializedObject from = new SerializedObject(source);
                SerializedObject to = new SerializedObject(tube);
                to.FindProperty("m_radialSegments").intValue = from.FindProperty("m_radialSegments").intValue;
                to.FindProperty("m_uvTilesPerMeter").floatValue = from.FindProperty("m_uvTilesPerMeter").floatValue;
                to.ApplyModifiedPropertiesWithoutUndo();
            }
            m_previewRenderer = tube;
        }
        // 元の共有マテリアルは参照するだけで、変更や破棄をしない。
        Renderer sourceRenderer = source != null ? source.GetComponent<Renderer>() : null;
        Material material = sourceRenderer != null ? sourceRenderer.sharedMaterial : null;
        if (material == null || material.shader == null || !material.shader.isSupported) material = CreateFallbackMaterial();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        m_hasRenderer = material != null;
        renderer.enabled = m_hasRenderer;
    }

    /// <summary>使用中のレンダーパイプラインに合わせた一時マテリアルを作成します。</summary>
    private Material CreateFallbackMaterial()
    {
        RenderPipelineAsset pipeline = GraphicsSettings.currentRenderPipeline;
        string pipelineName = pipeline != null ? pipeline.GetType().Name : string.Empty;
        string shaderName = pipelineName.Contains("Universal") ? "Universal Render Pipeline/Unlit" :
            pipelineName.Contains("HDRender") ? "HDRP/Unlit" : "Unlit/Color";
        Shader shader = Shader.Find(shaderName);
        if (shader == null || !shader.isSupported) return null;
        m_fallbackMaterial = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
        Color color = new Color(0.78f, 0.78f, 0.78f);
        if (m_fallbackMaterial.HasProperty("_BaseColor")) m_fallbackMaterial.SetColor("_BaseColor", color);
        if (m_fallbackMaterial.HasProperty("_UnlitColor")) m_fallbackMaterial.SetColor("_UnlitColor", color);
        if (m_fallbackMaterial.HasProperty("_Color")) m_fallbackMaterial.SetColor("_Color", color);
        return m_fallbackMaterial;
    }

    /// <summary>一時オブジェクトと生成したマテリアルだけを破棄します。</summary>
    private void ReleaseRenderer()
    {
        if (m_previewObject != null)
        {
            // EditModeではMonoBehaviour.OnDestroyの発火に依存せず、生成Meshを明示的に解放する。
            MeshFilter filter = m_previewObject.GetComponent<MeshFilter>();
            Mesh mesh = filter != null ? filter.sharedMesh : null;
            UnityEngine.Object.DestroyImmediate(m_previewObject);
            if (mesh != null) UnityEngine.Object.DestroyImmediate(mesh);
        }
        if (m_fallbackMaterial != null) UnityEngine.Object.DestroyImmediate(m_fallbackMaterial);
        m_previewObject = null;
        m_previewRenderer = null;
        m_fallbackMaterial = null;
        m_sourceRenderer = null;
        m_hasRenderer = false;
    }

    /// <summary>プレビュー専用のリソースをすべて解放します。</summary>
    public void Dispose()
    {
        ReleaseRenderer();
        m_simulation.Reset();
    }
}

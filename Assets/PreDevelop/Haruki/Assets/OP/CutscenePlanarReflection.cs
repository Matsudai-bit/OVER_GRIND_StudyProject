using System.Reflection;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// カットシーンおよびレコーディング向けに、通常の正立カメラ描画と Y 反転コピーを用いて
/// カメラに見えるシーン内のすべてを制限なくそのまま平面反射として描画します。
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
public sealed class CutscenePlanarReflection : MonoBehaviour
{
    // シェーダーグラフに渡す既定のグローバルテクスチャ名（既存の _PlanarReflectionTex と競合しない名称）
    private const string DEFAULT_REFLECTION_TEXTURE_NAME = "_CutscenePlanarReflectionTex";

    // 一時描画用 RenderTexture の識別名
    private const string RAW_REFLECTION_TEXTURE_NAME = "_CutscenePlanarReflectionRawTex";

    // RenderTexture の最小解像度
    private const int MIN_TEXTURE_SIZE = 1;

    // 深度バッファのビット数（24bit 深度 + ステンシル）
    private const int DEPTH_BUFFER_BITS = 24;

    // 解像度倍率の下限と上限（最大 2 倍のスーパーサンプリングに対応）
    private const float MIN_RESOLUTION_SCALE = 0.5f;
    private const float MAX_RESOLUTION_SCALE = 2.0f;

    // 回転計算時のゼロベクトル判定閾値
    private const float MIN_VECTOR_SQR_MAGNITUDE = 0.0001f;

    // URP 既定 Renderer を示すインデックス
    private const int DEFAULT_RENDERER_INDEX = -1;

    // 上下反転コピー用の UV スケールとオフセット
    private static readonly Vector2 Y_FLIP_SCALE = new Vector2(1.0f, -1.0f);
    private static readonly Vector2 Y_FLIP_OFFSET = new Vector2(0.0f, 1.0f);

    // 元カメラの URP Renderer Index を自動取得するためのリフレクションキャッシュ
    private static readonly FieldInfo RENDERER_INDEX_FIELD =
        typeof(UniversalAdditionalCameraData).GetField(
            "m_RendererIndex",
            BindingFlags.Instance | BindingFlags.NonPublic);

    // Profiler で反射描画を識別するマーカー
    private static readonly ProfilerMarker REFLECTION_RENDER_MARKER =
        new ProfilerMarker("CutscenePlanarReflection.RenderReflection");

    // 再帰描画を防止するための共有フラグ
    private static bool m_isReflectionRendering;

    [Header("シェーダー連携")]
    [SerializeField, Tooltip("シェーダーグラフへ渡すグローバルテクスチャ名です。既存の _PlanarReflectionTex とは別名にします。")]
    private string m_reflectionTextureName = DEFAULT_REFLECTION_TEXTURE_NAME;

    [Header("反射元カメラ")]
    [SerializeField, Tooltip("未指定の場合、MainCamera タグを持つ Game カメラおよび Scene ビューを使用します。")]
    private Camera m_sourceCamera;

    [Header("反射面")]
    [SerializeField, Tooltip("指定した場合、この Transform のワールド Y 座標を反射面の高さとして使用します。")]
    private Transform m_reflectionPlaneTransform;

    [SerializeField, Tooltip("Transform 未指定時に使用する水平反射面のワールド Y 座標です。")]
    private float m_planeHeight = 0.0f;

    [Header("解像度")]
    [SerializeField, Range(MIN_RESOLUTION_SCALE, MAX_RESOLUTION_SCALE), Tooltip("元カメラ解像度に対する倍率です。1.0 で等倍、2.0 で 2 倍スーパーサンプリングになります。")]
    private float m_resolutionScale = 1.0f;

    // 内部生成する反射専用カメラと URP 追加データ
    private Camera m_reflectionCamera;
    private UniversalAdditionalCameraData m_reflectionCameraData;

    // 正立カメラで通常描画する一時テクスチャと、Y 反転してシェーダーへ渡す最終反射テクスチャ
    private RenderTexture m_rawReflectionTexture;
    private RenderTexture m_reflectionTexture;

    // シェーダーのグローバルテクスチャプロパティ ID
    private int m_reflectionTextureId;

    // 現在反射カメラに適用している URP Renderer Index
    private int m_appliedRendererIndex = int.MinValue;

    /// <summary>
    /// 現在の反射面の高さを取得します。
    /// </summary>
    /// <returns>水平反射面のワールド Y 座標。</returns>
    public float GetPlaneHeight()
    {
        return ResolvePlaneHeight();
    }

    /// <summary>
    /// 反射面の高さを設定します。
    /// </summary>
    /// <param name="height">水平反射面のワールド Y 座標。</param>
    public void SetPlaneHeight(float height)
    {
        m_planeHeight = height;
    }

    /// <summary>
    /// シェーダーへ渡すグローバルテクスチャ名を取得します。
    /// </summary>
    /// <returns>グローバルテクスチャ名。</returns>
    public string GetReflectionTextureName()
    {
        return string.IsNullOrWhiteSpace(m_reflectionTextureName)
            ? DEFAULT_REFLECTION_TEXTURE_NAME
            : m_reflectionTextureName;
    }

    /// <summary>
    /// シェーダーへ渡すグローバルテクスチャ名を変更します。
    /// </summary>
    /// <param name="textureName">新しいグローバルテクスチャ名。</param>
    public void SetReflectionTextureName(string textureName)
    {
        string resolvedName = string.IsNullOrWhiteSpace(textureName)
            ? DEFAULT_REFLECTION_TEXTURE_NAME
            : textureName;

        if (m_reflectionTextureName == resolvedName)
        {
            return;
        }

        ClearCurrentGlobalTexture();
        m_reflectionTextureName = resolvedName;
        UpdateTexturePropertyId();

        if (m_reflectionTexture != null)
        {
            m_reflectionTexture.name = m_reflectionTextureName;
            Shader.SetGlobalTexture(m_reflectionTextureId, m_reflectionTexture);
        }
    }

    /// <summary>
    /// 現在生成されている最終反射テクスチャを取得します。
    /// </summary>
    /// <returns>反射用の RenderTexture。未生成の場合は null。</returns>
    public RenderTexture GetReflectionTexture()
    {
        return m_reflectionTexture;
    }

    /// <summary>
    /// カメラ描画開始イベントを購読し、初期テクスチャを設定します。
    /// </summary>
    private void OnEnable()
    {
        UpdateTexturePropertyId();

        RenderPipelineManager.beginCameraRendering -= HandleBeginCameraRendering;
        RenderPipelineManager.beginCameraRendering += HandleBeginCameraRendering;

        if (m_reflectionTexture == null)
        {
            Shader.SetGlobalTexture(m_reflectionTextureId, Texture2D.blackTexture);
        }
    }

    /// <summary>
    /// イベント購読を解除し、生成したリソースを解放します。
    /// </summary>
    private void OnDisable()
    {
        RenderPipelineManager.beginCameraRendering -= HandleBeginCameraRendering;
        ReleaseResources();
    }

    /// <summary>
    /// 破棄時にも確実にリソースを解放します。
    /// </summary>
    private void OnDestroy()
    {
        RenderPipelineManager.beginCameraRendering -= HandleBeginCameraRendering;
        ReleaseResources();
    }

    /// <summary>
    /// Inspector の設定値を安全な範囲へ補正します。
    /// </summary>
    private void OnValidate()
    {
        if (string.IsNullOrWhiteSpace(m_reflectionTextureName))
        {
            m_reflectionTextureName = DEFAULT_REFLECTION_TEXTURE_NAME;
        }

        m_resolutionScale = Mathf.Clamp(m_resolutionScale, MIN_RESOLUTION_SCALE, MAX_RESOLUTION_SCALE);
        UpdateTexturePropertyId();
    }

    /// <summary>
    /// カメラ描画開始時に反射テクスチャを更新します。
    /// </summary>
    /// <param name="context">SRP の描画コンテキスト。</param>
    /// <param name="camera">これから描画されるカメラ。</param>
    private void HandleBeginCameraRendering(ScriptableRenderContext context, Camera camera)
    {
        if (!ShouldRenderForCamera(camera))
        {
            return;
        }

        RenderReflection(context, camera);
    }

    /// <summary>
    /// 指定されたカメラに対して反射を描画すべきか判定します。
    /// </summary>
    /// <param name="camera">判定対象のカメラ。</param>
    /// <returns>
    /// true：反射を描画します。
    /// false：反射を描画しません。
    /// </returns>
    private bool ShouldRenderForCamera(Camera camera)
    {
        if (m_isReflectionRendering || camera == null || camera == m_reflectionCamera)
        {
            return false;
        }

        // Overlay カメラに対する重複起動を避け、Base カメラのタイミングで 1 回描画する
        UniversalAdditionalCameraData sourceCameraData = camera.GetUniversalAdditionalCameraData();
        if (sourceCameraData != null && sourceCameraData.renderType == CameraRenderType.Overlay)
        {
            return false;
        }

        // Scene ビューは Edit 中・Play 中を問わず常に反射を更新する
        if (camera.cameraType == CameraType.SceneView)
        {
            return true;
        }

        if (camera.cameraType != CameraType.Game)
        {
            return false;
        }

        if (m_sourceCamera != null)
        {
            return camera == m_sourceCamera;
        }

        return camera.CompareTag("MainCamera");
    }

    /// <summary>
    /// 正立した通常カメラとしてシーン全体を描画し、Y 軸反転して反射テクスチャを生成します。
    /// </summary>
    /// <param name="context">SRP の描画コンテキスト。</param>
    /// <param name="sourceCamera">反射の基準となるカメラ。</param>
    private void RenderReflection(ScriptableRenderContext context, Camera sourceCamera)
    {
        m_isReflectionRendering = true;

        try
        {
            using (REFLECTION_RENDER_MARKER.Auto())
            {
                EnsureResources(sourceCamera);
                CopyCameraSettings(sourceCamera);

                float planeHeight = ResolvePlaneHeight();
                UpdateReflectionCameraTransform(sourceCamera, planeHeight);

                // GL.invertCulling を使わず通常カメラとして正規 URP パイプラインで描画
                UniversalRenderPipeline.SingleCameraRequest request =
                    new UniversalRenderPipeline.SingleCameraRequest
                    {
                        destination = m_rawReflectionTexture
                    };

                if (RenderPipeline.SupportsRenderRequest(m_reflectionCamera, request))
                {
                    RenderPipeline.SubmitRenderRequest(m_reflectionCamera, request);
                }
                else
                {
                    UnityEngine.VFX.VFXManager.PrepareCamera(m_reflectionCamera);
#pragma warning disable CS0618
                    UniversalRenderPipeline.RenderSingleCamera(context, m_reflectionCamera);
#pragma warning restore CS0618
                }

                // 正立カメラで描画した結果を Y 反転して既存の反射 UV 座標系と完全一致させる
                FlipReflectionTextureVertically();

                Shader.SetGlobalTexture(m_reflectionTextureId, m_reflectionTexture);
            }
        }
        finally
        {
            m_isReflectionRendering = false;
        }
    }

    /// <summary>
    /// 現在の解像度と元カメラの URP Renderer に合わせてカメラとテクスチャを確保します。
    /// </summary>
    /// <param name="sourceCamera">解像度および Renderer の参照元カメラ。</param>
    private void EnsureResources(Camera sourceCamera)
    {
        int maxTextureSize = Mathf.Max(MIN_TEXTURE_SIZE, SystemInfo.maxTextureSize);
        int width = Mathf.Clamp(
            Mathf.RoundToInt(sourceCamera.pixelWidth * m_resolutionScale),
            MIN_TEXTURE_SIZE,
            maxTextureSize);
        int height = Mathf.Clamp(
            Mathf.RoundToInt(sourceCamera.pixelHeight * m_resolutionScale),
            MIN_TEXTURE_SIZE,
            maxTextureSize);

        // 解像度が変わった場合のみ RenderTexture を再生成
        if (m_rawReflectionTexture == null ||
            m_reflectionTexture == null ||
            m_reflectionTexture.width != width ||
            m_reflectionTexture.height != height ||
            !m_rawReflectionTexture.IsCreated() ||
            !m_reflectionTexture.IsCreated())
        {
            ReleaseReflectionTextures();

            m_rawReflectionTexture = CreateReflectionTexture(
                width,
                height,
                DEPTH_BUFFER_BITS,
                RAW_REFLECTION_TEXTURE_NAME);

            m_reflectionTexture = CreateReflectionTexture(
                width,
                height,
                0,
                GetReflectionTextureName());
        }

        // 反射カメラが未生成なら作成
        if (m_reflectionCamera == null)
        {
            GameObject cameraObject = new GameObject(
                "Cutscene Planar Reflection Camera (Generated)",
                typeof(Camera));
            cameraObject.hideFlags = HideFlags.DontSave;

            m_reflectionCamera = cameraObject.GetComponent<Camera>();
            m_reflectionCamera.enabled = false;
            m_reflectionCameraData = cameraObject.AddComponent<UniversalAdditionalCameraData>();
            m_appliedRendererIndex = int.MinValue;
        }

        // 元カメラと同じ URP Renderer を自動で引き継ぐ
        int targetRendererIndex = ResolveSourceRendererIndex(sourceCamera);
        if (m_reflectionCameraData != null && m_appliedRendererIndex != targetRendererIndex)
        {
            m_reflectionCameraData.SetRenderer(targetRendererIndex);
            m_appliedRendererIndex = targetRendererIndex;
        }
    }

    /// <summary>
    /// 指定サイズと深度ビット数で反射用 HDR RenderTexture を生成します。
    /// </summary>
    /// <param name="width">テクスチャ幅。</param>
    /// <param name="height">テクスチャ高さ。</param>
    /// <param name="depthBits">深度バッファのビット数。</param>
    /// <param name="textureName">テクスチャ識別名。</param>
    /// <returns>生成された RenderTexture。</returns>
    private static RenderTexture CreateReflectionTexture(
        int width,
        int height,
        int depthBits,
        string textureName)
    {
        RenderTextureDescriptor descriptor = new RenderTextureDescriptor(
            width,
            height,
            RenderTextureFormat.DefaultHDR,
            depthBits)
        {
            msaaSamples = 1,
            useMipMap = false,
            autoGenerateMips = false,
            sRGB = false
        };

        RenderTexture texture = new RenderTexture(descriptor)
        {
            name = textureName,
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear
        };
        texture.Create();

        return texture;
    }

    /// <summary>
    /// 元カメラと URP 追加設定を反射カメラへそのままコピーします。
    /// </summary>
    /// <param name="sourceCamera">コピー元のカメラ。</param>
    private void CopyCameraSettings(Camera sourceCamera)
    {
        m_reflectionCamera.ResetProjectionMatrix();
        m_reflectionCamera.ResetWorldToCameraMatrix();
        m_reflectionCamera.ResetCullingMatrix();

        // 元カメラの全設定をそのまま複製
        m_reflectionCamera.CopyFrom(sourceCamera);

        // 物理カメラの垂直レンズシフトのみ Y 反転方向に合わせて符号反転
        if (sourceCamera.usePhysicalProperties)
        {
            m_reflectionCamera.lensShift = new Vector2(
                sourceCamera.lensShift.x,
                -sourceCamera.lensShift.y);
        }

        // SceneView / Game どちらのカメラタイプもそのまま保持し、全レイヤーを制限なしで描画
        m_reflectionCamera.enabled = false;
        m_reflectionCamera.cameraType = sourceCamera.cameraType;
        m_reflectionCamera.rect = new Rect(0.0f, 0.0f, 1.0f, 1.0f);
        m_reflectionCamera.targetTexture = m_rawReflectionTexture;
        m_reflectionCamera.cullingMask = ~0;
        m_reflectionCamera.useOcclusionCulling = false;
        m_reflectionCamera.allowHDR = true;
        m_reflectionCamera.allowMSAA = false;

        // URP 追加データ（影・ポストプロセス・ボリューム・深度/不透明テクスチャ）も元カメラと一致させる
        if (m_reflectionCameraData != null)
        {
            UniversalAdditionalCameraData sourceCameraData =
                sourceCamera.GetUniversalAdditionalCameraData();

            if (sourceCameraData != null)
            {
                m_reflectionCameraData.renderShadows = sourceCameraData.renderShadows;
                m_reflectionCameraData.renderPostProcessing = sourceCameraData.renderPostProcessing;
                m_reflectionCameraData.antialiasing = sourceCameraData.antialiasing;
                m_reflectionCameraData.antialiasingQuality = sourceCameraData.antialiasingQuality;
                m_reflectionCameraData.volumeLayerMask = sourceCameraData.volumeLayerMask;
                m_reflectionCameraData.volumeTrigger = sourceCameraData.volumeTrigger;
                m_reflectionCameraData.stopNaN = sourceCameraData.stopNaN;
                m_reflectionCameraData.dithering = sourceCameraData.dithering;
            }
            else
            {
                m_reflectionCameraData.renderShadows = true;
                m_reflectionCameraData.renderPostProcessing = true;
            }

            m_reflectionCameraData.requiresDepthOption = CameraOverrideOption.On;
            m_reflectionCameraData.requiresColorOption = CameraOverrideOption.On;
        }
    }

    /// <summary>
    /// 水平反射面の高さに基づき、正立した通常カメラとして反射位置・回転を設定します。
    /// </summary>
    /// <param name="sourceCamera">基準となる元カメラ。</param>
    /// <param name="planeHeight">水平反射面のワールド Y 座標。</param>
    private void UpdateReflectionCameraTransform(Camera sourceCamera, float planeHeight)
    {
        // 水面を挟んで対称なワールド位置へ配置
        Vector3 sourcePosition = sourceCamera.transform.position;
        float mirrorDistance = 2.0f * (sourcePosition.y - planeHeight);
        m_reflectionCamera.transform.position = sourcePosition - Vector3.up * mirrorDistance;

        // 鏡映行列を使わず、正立した通常カメラ回転（行列式 +1）を設定
        Vector3 reflectedForward = Vector3.Reflect(sourceCamera.transform.forward, Vector3.up);
        Vector3 uprightReflectedUp = -Vector3.Reflect(sourceCamera.transform.up, Vector3.up);
        if (reflectedForward.sqrMagnitude > MIN_VECTOR_SQR_MAGNITUDE &&
            uprightReflectedUp.sqrMagnitude > MIN_VECTOR_SQR_MAGNITUDE)
        {
            m_reflectionCamera.transform.rotation =
                Quaternion.LookRotation(reflectedForward, uprightReflectedUp);
        }
    }

    /// <summary>
    /// 正立カメラで描画した一時テクスチャを上下反転して最終反射テクスチャへコピーします。
    /// </summary>
    private void FlipReflectionTextureVertically()
    {
        if (m_rawReflectionTexture == null || m_reflectionTexture == null)
        {
            return;
        }

        RenderTexture previousActive = RenderTexture.active;
        try
        {
            Graphics.Blit(
                m_rawReflectionTexture,
                m_reflectionTexture,
                Y_FLIP_SCALE,
                Y_FLIP_OFFSET);
        }
        finally
        {
            RenderTexture.active = previousActive;
        }
    }

    /// <summary>
    /// 現在の反射面ワールド Y 座標を解決します。
    /// </summary>
    /// <returns>水平反射面のワールド Y 座標。</returns>
    private float ResolvePlaneHeight()
    {
        if (m_reflectionPlaneTransform != null)
        {
            return m_reflectionPlaneTransform.position.y;
        }

        return m_planeHeight;
    }

    /// <summary>
    /// 元カメラが使用している URP Renderer Index を取得します。
    /// </summary>
    /// <param name="sourceCamera">参照元のカメラ。</param>
    /// <returns>URP Renderer Index。取得できない場合は既定 Renderer を示す -1。</returns>
    private static int ResolveSourceRendererIndex(Camera sourceCamera)
    {
        if (sourceCamera == null || RENDERER_INDEX_FIELD == null)
        {
            return DEFAULT_RENDERER_INDEX;
        }

        UniversalAdditionalCameraData sourceCameraData =
            sourceCamera.GetUniversalAdditionalCameraData();
        if (sourceCameraData == null)
        {
            return DEFAULT_RENDERER_INDEX;
        }

        object value = RENDERER_INDEX_FIELD.GetValue(sourceCameraData);
        return value is int rendererIndex ? rendererIndex : DEFAULT_RENDERER_INDEX;
    }

    /// <summary>
    /// グローバルテクスチャ名からシェーダープロパティ ID を更新します。
    /// </summary>
    private void UpdateTexturePropertyId()
    {
        m_reflectionTextureId = Shader.PropertyToID(GetReflectionTextureName());
    }

    /// <summary>
    /// 現在のグローバルテクスチャ参照を黒テクスチャへ戻します。
    /// </summary>
    private void ClearCurrentGlobalTexture()
    {
        if (m_reflectionTextureId != 0)
        {
            Shader.SetGlobalTexture(m_reflectionTextureId, Texture2D.blackTexture);
        }
    }

    /// <summary>
    /// 反射カメラと反射テクスチャをすべて解放します。
    /// </summary>
    private void ReleaseResources()
    {
        ReleaseReflectionCamera();
        ReleaseReflectionTextures();
        ClearCurrentGlobalTexture();
    }

    /// <summary>
    /// 生成した反射専用カメラを破棄します。
    /// </summary>
    private void ReleaseReflectionCamera()
    {
        if (m_reflectionCamera == null)
        {
            return;
        }

        GameObject cameraObject = m_reflectionCamera.gameObject;
        m_reflectionCamera = null;
        m_reflectionCameraData = null;
        m_appliedRendererIndex = int.MinValue;

        DestroyGeneratedObject(cameraObject);
    }

    /// <summary>
    /// 生成した一時テクスチャと最終反射テクスチャを破棄します。
    /// </summary>
    private void ReleaseReflectionTextures()
    {
        ClearCurrentGlobalTexture();

        ReleaseSingleTexture(ref m_rawReflectionTexture);
        ReleaseSingleTexture(ref m_reflectionTexture);
    }

    /// <summary>
    /// 単一の RenderTexture を安全に解放・破棄します。
    /// </summary>
    /// <param name="texture">破棄対象の RenderTexture 参照。</param>
    private static void ReleaseSingleTexture(ref RenderTexture texture)
    {
        if (texture == null)
        {
            return;
        }

        RenderTexture oldTexture = texture;
        texture = null;
        oldTexture.Release();

        DestroyGeneratedObject(oldTexture);
    }

    /// <summary>
    /// 実行状態に応じて生成オブジェクトを適切に破棄します。
    /// </summary>
    /// <param name="generatedObject">破棄対象のオブジェクト。</param>
    private static void DestroyGeneratedObject(UnityEngine.Object generatedObject)
    {
        if (generatedObject == null)
        {
            return;
        }

        if (Application.isPlaying)
        {
            Destroy(generatedObject);
        }
        else
        {
            DestroyImmediate(generatedObject);
        }
    }
}
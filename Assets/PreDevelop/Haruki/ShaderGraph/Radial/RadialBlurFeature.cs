using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.Rendering.RenderGraphModule;

/// <summary>
/// ラジアルブラーを適用するためのScriptableRendererFeature。
/// </summary>
public class RadialBlurFeature : ScriptableRendererFeature
{
    /// <summary>
    /// ラジアルブラーの描画処理を実行するRenderPass。
    /// </summary>
    private class RadialBlurPass : ScriptableRenderPass
    {
        // --- 定数定義 ---

        /// <summary>一時テクスチャの名前</summary>
        private const string TEMP_TEXTURE_NAME = "RadialBlur_Temp";
        /// <summary>ブラー適用パスの名前</summary>
        private const string APPLY_PASS_NAME = "RadialBlur_Apply";
        /// <summary>書き戻しパスの名前</summary>
        private const string COPY_BACK_PASS_NAME = "RadialBlur_CopyBack";
        /// <summary>使用するシェーダーのパスインデックス</summary>
        private const int SHADER_PASS_INDEX = 0;
        /// <summary>フルスクリーン三角形描画用の頂点数</summary>
        private const int FULLSCREEN_TRIANGLE_VERTEX_COUNT = 3;
        /// <summary>描画インスタンス数</summary>
        private const int DRAW_INSTANCE_COUNT = 1;

        /// <summary>画面中央のUV座標値</summary>
        private const float SCREEN_CENTER_COORD = 0.5f;
        /// <summary>画面領域の最小UV値</summary>
        private const float MIN_SCREEN_UV = 0.0f;
        /// <summary>画面領域の最大UV値</summary>
        private const float MAX_SCREEN_UV = 1.0f;
        /// <summary>減衰開始と終了の最小間隔（ゼロ除算防止用）</summary>
        private const float MIN_ATTENUATION_RANGE = 0.001f;
        /// <summary>描画を実行する最小の有効ブラー強度</summary>
        private const float MIN_ACTIVE_BLUR_STRENGTH = 0.0001f;

        /// <summary>Blit処理時のスケールとバイアス</summary>
        private static readonly Vector4 BLIT_SCALE_BIAS = new Vector4(1f, 1f, 0f, 0f);

        // --- シェーダープロパティID ---

        /// <summary>_BlitTextureのプロパティID</summary>
        private static readonly int PROP_BLIT_TEXTURE = Shader.PropertyToID("_BlitTexture");
        /// <summary>_BlitScaleBiasのプロパティID</summary>
        private static readonly int PROP_BLIT_SCALE_BIAS = Shader.PropertyToID("_BlitScaleBias");
        /// <summary>_BlurStrengthのプロパティID</summary>
        private static readonly int PROP_BLUR_STRENGTH = Shader.PropertyToID("_BlurStrength");
        /// <summary>_SampleCountのプロパティID</summary>
        private static readonly int PROP_SAMPLE_COUNT = Shader.PropertyToID("_SampleCount");
        /// <summary>_MaskRadiusのプロパティID</summary>
        private static readonly int PROP_MASK_RADIUS = Shader.PropertyToID("_MaskRadius");
        /// <summary>_MaskContrastのプロパティID</summary>
        private static readonly int PROP_MASK_CONTRAST = Shader.PropertyToID("_MaskContrast");
        /// <summary>_DitherStrengthのプロパティID</summary>
        private static readonly int PROP_DITHER_STRENGTH = Shader.PropertyToID("_DitherStrength");
        /// <summary>_BlurCenterのプロパティID</summary>
        private static readonly int PROP_BLUR_CENTER = Shader.PropertyToID("_BlurCenter");

        // --- 静的メンバー変数 ---

        /// <summary>マテリアルアセットを汚さずにパラメータを渡すための共有MaterialPropertyBlock</summary>
        private static readonly MaterialPropertyBlock m_sPropertyBlock = new MaterialPropertyBlock();

        // --- メンバー変数 ---

        /// <summary>ブラー描画用のマテリアル（読み取り専用として扱う）</summary>
        private Material m_blurMaterial;

        /// <summary>
        /// ブラー適用パス用のデータ受け渡しクラス。
        /// </summary>
        private class ApplyBlurPassData
        {
            /// <summary>入力元テクスチャハンドル</summary>
            public TextureHandle m_sourceTexture;
            /// <summary>描画に使用するマテリアル</summary>
            public Material m_material;
            /// <summary>減衰適用後のブラー強度</summary>
            public float m_blurStrength;
            /// <summary>サンプリング回数</summary>
            public int m_sampleCount;
            /// <summary>マスク半径</summary>
            public float m_maskRadius;
            /// <summary>マスクコントラスト</summary>
            public float m_maskContrast;
            /// <summary>ディザ強度</summary>
            public float m_ditherStrength;
            /// <summary>ブラーの中心UV座標</summary>
            public Vector2 m_blurCenter;
        }

        /// <summary>
        /// 書き戻しパス用のデータ受け渡しクラス。
        /// </summary>
        private class CopyBackPassData
        {
            /// <summary>入力元テクスチャハンドル</summary>
            public TextureHandle m_sourceTexture;
        }

        /// <summary>
        /// コンストラクタ。パスを初期化します。
        /// </summary>
        /// <param name="material">ラジアルブラー用のマテリアル。</param>
        public RadialBlurPass(Material material)
        {
            m_blurMaterial = material;

            // ポストプロセス時にカメラの映像を取得できるようにする設定
            requiresIntermediateTexture = true;
        }

        /// <summary>
        /// RenderGraphに描画パスを記録します。
        /// </summary>
        /// <param name="renderGraph">現在のRenderGraph。</param>
        /// <param name="frameData">フレーム単位のコンテキストデータ。</param>
        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            if (m_blurMaterial == null)
            {
                return;
            }

            // Volumeの取得と有効判定
            RadialBlurVolume volume = VolumeManager.instance.stack.GetComponent<RadialBlurVolume>();
            if (volume == null || !volume.IsActive())
            {
                return;
            }

            // カメラデータとリソースデータの取得
            UniversalResourceData resourceData = frameData.Get<UniversalResourceData>();
            UniversalCameraData cameraData = frameData.Get<UniversalCameraData>();

            TextureHandle sourceTexture = resourceData.activeColorTexture;
            if (!sourceTexture.IsValid())
            {
                return;
            }

            // ブラーの中心UV座標と減衰後の最終強度を計算（強度が0になった場合は描画をスキップ）
            if (!TryCalculateBlurParameters(volume, cameraData.camera, out Vector2 centerUV, out float effectiveBlurStrength))
            {
                return;
            }

            if (effectiveBlurStrength <= MIN_ACTIVE_BLUR_STRENGTH)
            {
                return;
            }

            // 作業用の一時テクスチャを作成
            TextureHandle tempTexture = CreateTempTexture(renderGraph, cameraData);

            // 1回目の描画：カメラ映像にブラーをかけて一時テクスチャへ出力
            RecordApplyBlurPass(renderGraph, sourceTexture, tempTexture, volume, centerUV, effectiveBlurStrength);

            // 2回目の描画：一時テクスチャからカメラ映像へ書き戻す
            RecordCopyBackPass(renderGraph, tempTexture, sourceTexture);
        }

        /// <summary>
        /// ブラーの中心UV座標と、画面端減衰・カメラ距離減衰を適用したブラー強度を計算します。
        /// </summary>
        /// <param name="volume">ラジアルブラーのVolumeコンポーネント。</param>
        /// <param name="camera">現在描画中のカメラ。</param>
        /// <param name="centerUV">計算された中心のUV座標。</param>
        /// <param name="effectiveBlurStrength">減衰適用後のブラー強度。</param>
        /// <returns>
        /// true：計算に成功しました。
        /// false：対象がカメラ背面にあるか減衰しきっているため描画不要です。
        /// </returns>
        private bool TryCalculateBlurParameters(RadialBlurVolume volume, Camera camera, out Vector2 centerUV, out float effectiveBlurStrength)
        {
            float baseStrength = volume.blurStrength.value;
            Transform targetTransform = RadialBlurVolume.GetTargetTransform();

            // オブジェクト追従を使用しない場合、または対象が未設定の場合は従来の2D UV座標を使用
            if (!volume.useTargetObject.value || targetTransform == null || camera == null)
            {
                centerUV = volume.blurCenter.value;
                effectiveBlurStrength = baseStrength;
                return true;
            }

            // 発生源オブジェクトのワールド座標をビューポート座標に変換
            Vector3 targetWorldPos = targetTransform.position;
            Vector3 viewportPos = camera.WorldToViewportPoint(targetWorldPos);

            // カメラの背面に回った場合は描画しない（そこに至る前に画面外減衰で滑らかに0になる）
            if (viewportPos.z <= 0f)
            {
                centerUV = Vector2.zero;
                effectiveBlurStrength = 0f;
                return false;
            }

            // 1. 画面端〜画面外への移動に伴う減衰率を計算
            float edgeAttenuation = CalculateScreenEdgeAttenuation(volume, viewportPos);
            if (edgeAttenuation <= 0f)
            {
                centerUV = Vector2.zero;
                effectiveBlurStrength = 0f;
                return false;
            }

            // 2. カメラとの距離に応じた減衰率を計算（オンの場合のみ）
            float distanceAttenuation = CalculateCameraDistanceAttenuation(volume, camera.transform.position, targetWorldPos);
            if (distanceAttenuation <= 0f)
            {
                centerUV = Vector2.zero;
                effectiveBlurStrength = 0f;
                return false;
            }

            // 3. 起点が画面端から外へ行き過ぎないようにマージン内でクランプ
            float margin = volume.maxCenterEdgeMargin.value;
            float clampedX = Mathf.Clamp(viewportPos.x, MIN_SCREEN_UV - margin, MAX_SCREEN_UV + margin);
            float clampedY = Mathf.Clamp(viewportPos.y, MIN_SCREEN_UV - margin, MAX_SCREEN_UV + margin);

            centerUV = new Vector2(clampedX, clampedY);
            effectiveBlurStrength = baseStrength * edgeAttenuation * distanceAttenuation;
            return true;
        }

        /// <summary>
        /// 画面中心から画面端・画面外への位置に応じた減衰率（0.0 ～ 1.0）を計算します。
        /// </summary>
        /// <param name="volume">ラジアルブラーのVolumeコンポーネント。</param>
        /// <param name="viewportPos">発生源のビューポート座標。</param>
        /// <returns>画面端・画面外の減衰率（1.0で減衰なし、0.0で完全に消滅）。</returns>
        private float CalculateScreenEdgeAttenuation(RadialBlurVolume volume, Vector3 viewportPos)
        {
            // 画面中央(0.5, 0.5)からの距離を計算（0.0が中央、0.5が画面端、0.5より大きいと画面外）
            float offsetX = Mathf.Abs(viewportPos.x - SCREEN_CENTER_COORD);
            float offsetY = Mathf.Abs(viewportPos.y - SCREEN_CENTER_COORD);
            float maxAxisOffset = Mathf.Max(offsetX, offsetY);

            float startOffset = volume.edgeAttenuationStart.value;
            float endOffset = Mathf.Max(startOffset + MIN_ATTENUATION_RANGE, volume.edgeAttenuationEnd.value);

            // 減衰開始位置より内側なら減衰なし
            if (maxAxisOffset <= startOffset)
            {
                return 1.0f;
            }

            // 減衰終了位置より外側なら完全に0
            if (maxAxisOffset >= endOffset)
            {
                return 0.0f;
            }

            // 画面端から画面外にかけてSmoothStepで滑らかに減衰させる
            float normalizedRatio = Mathf.InverseLerp(startOffset, endOffset, maxAxisOffset);
            return 1.0f - Mathf.SmoothStep(0.0f, 1.0f, normalizedRatio);
        }

        /// <summary>
        /// カメラと発生源オブジェクトの距離に応じた減衰率（0.0 ～ 1.0）を計算します。
        /// </summary>
        /// <param name="volume">ラジアルブラーのVolumeコンポーネント。</param>
        /// <param name="cameraPos">カメラのワールド座標。</param>
        /// <param name="targetPos">発生源オブジェクトのワールド座標。</param>
        /// <returns>距離減衰率（1.0で減衰なし、0.0で完全に消滅）。</returns>
        private float CalculateCameraDistanceAttenuation(RadialBlurVolume volume, Vector3 cameraPos, Vector3 targetPos)
        {
            // カメラ距離減衰がオフの場合は減衰させない
            if (!volume.enableCameraDistanceAttenuation.value)
            {
                return 1.0f;
            }

            float distance = Vector3.Distance(cameraPos, targetPos);
            float startDistance = volume.attenuationStartDistance.value;
            float maxDistance = Mathf.Max(startDistance + MIN_ATTENUATION_RANGE, volume.attenuationMaxDistance.value);

            if (distance <= startDistance)
            {
                return 1.0f;
            }

            if (distance >= maxDistance)
            {
                return 0.0f;
            }

            // 距離に応じて滑らかに減衰させる
            float normalizedRatio = Mathf.InverseLerp(startDistance, maxDistance, distance);
            return 1.0f - Mathf.SmoothStep(0.0f, 1.0f, normalizedRatio);
        }

        /// <summary>
        /// ブラー処理用の一時テクスチャを作成します。
        /// </summary>
        /// <param name="renderGraph">現在のRenderGraph。</param>
        /// <param name="cameraData">カメラデータ。</param>
        /// <returns>作成された一時テクスチャのハンドル。</returns>
        private TextureHandle CreateTempTexture(RenderGraph renderGraph, UniversalCameraData cameraData)
        {
            RenderTextureDescriptor descriptor = cameraData.cameraTargetDescriptor;
            descriptor.depthBufferBits = 0; // カラー情報のみ扱うため深度バッファは不要

            return UniversalRenderer.CreateRenderGraphTexture(renderGraph, descriptor, TEMP_TEXTURE_NAME, false);
        }

        /// <summary>
        /// カメラ映像にブラーを適用して一時テクスチャに書き込むパスを記録します。
        /// </summary>
        /// <param name="renderGraph">現在のRenderGraph。</param>
        /// <param name="sourceTexture">入力元のカメラ映像テクスチャ。</param>
        /// <param name="tempTexture">出力先の一時テクスチャ。</param>
        /// <param name="volume">ラジアルブラーのVolumeコンポーネント。</param>
        /// <param name="centerUV">ブラーの中心UV座標。</param>
        /// <param name="effectiveBlurStrength">減衰適用後のブラー強度。</param>
        private void RecordApplyBlurPass(
            RenderGraph renderGraph,
            TextureHandle sourceTexture,
            TextureHandle tempTexture,
            RadialBlurVolume volume,
            Vector2 centerUV,
            float effectiveBlurStrength)
        {
            using (IRasterRenderGraphBuilder builder = renderGraph.AddRasterRenderPass<ApplyBlurPassData>(APPLY_PASS_NAME, out ApplyBlurPassData passData))
            {
                // パス実行時に使用するデータをPassDataへ格納（マテリアル本体は書き換えない）
                passData.m_sourceTexture = sourceTexture;
                passData.m_material = m_blurMaterial;
                passData.m_blurStrength = effectiveBlurStrength;
                passData.m_sampleCount = volume.sampleCount.value;
                passData.m_maskRadius = volume.maskRadius.value;
                passData.m_maskContrast = volume.maskContrast.value;
                passData.m_ditherStrength = volume.ditherStrength.value;
                passData.m_blurCenter = centerUV;

                builder.UseTexture(sourceTexture, AccessFlags.Read);
                builder.SetRenderAttachment(tempTexture, 0);

                builder.SetRenderFunc((ApplyBlurPassData data, RasterGraphContext context) =>
                {
                    ExecuteApplyBlurPass(data, context);
                });
            }
        }

        /// <summary>
        /// MaterialPropertyBlockを使用してブラー描画コマンドを発行します。
        /// </summary>
        /// <param name="data">ブラー適用パスのデータ。</param>
        /// <param name="context">レンダーグラフのラスタコンテキスト。</param>
        private static void ExecuteApplyBlurPass(ApplyBlurPassData data, RasterGraphContext context)
        {
            // MaterialPropertyBlockにパラメータを詰めることで.matアセットの書き換えを防ぐ
            m_sPropertyBlock.Clear();
            m_sPropertyBlock.SetTexture(PROP_BLIT_TEXTURE, data.m_sourceTexture);
            m_sPropertyBlock.SetVector(PROP_BLIT_SCALE_BIAS, BLIT_SCALE_BIAS);
            m_sPropertyBlock.SetFloat(PROP_BLUR_STRENGTH, data.m_blurStrength);
            m_sPropertyBlock.SetInt(PROP_SAMPLE_COUNT, data.m_sampleCount);
            m_sPropertyBlock.SetFloat(PROP_MASK_RADIUS, data.m_maskRadius);
            m_sPropertyBlock.SetFloat(PROP_MASK_CONTRAST, data.m_maskContrast);
            m_sPropertyBlock.SetFloat(PROP_DITHER_STRENGTH, data.m_ditherStrength);
            m_sPropertyBlock.SetVector(PROP_BLUR_CENTER, data.m_blurCenter);

            // フルスクリーン三角形を描画
            context.cmd.DrawProcedural(
                Matrix4x4.identity,
                data.m_material,
                SHADER_PASS_INDEX,
                MeshTopology.Triangles,
                FULLSCREEN_TRIANGLE_VERTEX_COUNT,
                DRAW_INSTANCE_COUNT,
                m_sPropertyBlock);
        }

        /// <summary>
        /// 一時テクスチャの内容をカメラのカラーターゲットへ書き戻すパスを記録します。
        /// </summary>
        /// <param name="renderGraph">現在のRenderGraph。</param>
        /// <param name="tempTexture">入力元の一時テクスチャ。</param>
        /// <param name="destinationTexture">出力先のカメラ映像テクスチャ。</param>
        private void RecordCopyBackPass(RenderGraph renderGraph, TextureHandle tempTexture, TextureHandle destinationTexture)
        {
            using (IRasterRenderGraphBuilder builder = renderGraph.AddRasterRenderPass<CopyBackPassData>(COPY_BACK_PASS_NAME, out CopyBackPassData passData))
            {
                passData.m_sourceTexture = tempTexture;

                builder.UseTexture(tempTexture, AccessFlags.Read);
                builder.SetRenderAttachment(destinationTexture, 0);

                builder.SetRenderFunc((CopyBackPassData data, RasterGraphContext context) =>
                {
                    Blitter.BlitTexture(context.cmd, data.m_sourceTexture, BLIT_SCALE_BIAS, 0.0f, false);
                });
            }
        }

        /// <summary>
        /// 旧レンダリングパイプライン互換用の実行メソッド（RenderGraph環境では使用されません）。
        /// </summary>
        /// <param name="context">レンダーコンテキスト。</param>
        /// <param name="renderingData">レンダリングデータ。</param>
        [Obsolete("This rendering path is for compatibility mode only. Use Render Graph API instead.")]
        public override void Execute(ScriptableRenderContext context, ref RenderingData renderingData)
        {
        }
    }

    // --- Inspector設定項目（既存のシリアライズ維持のため変数名は固定） ---

    /// <summary>ラジアルブラーに使用するマテリアル</summary>
    [Tooltip("PostProcess/RadialBlurAdvancedシェーダーが設定されたマテリアルを指定します。")]
    [SerializeField] private Material material;

    /// <summary>パスを実行するタイミング</summary>
    [Tooltip("ポストプロセスを適用するレンダリングイベントのタイミングを指定します。")]
    [SerializeField] private RenderPassEvent renderEvent = RenderPassEvent.BeforeRenderingPostProcessing;

    // --- メンバー変数 ---

    /// <summary>生成されたカスタムレンダーパス</summary>
    private RadialBlurPass m_customPass;

    /// <summary>
    /// Featureの初期化時に呼び出され、RenderPassを生成します。
    /// </summary>
    public override void Create()
    {
        m_customPass = new RadialBlurPass(material);
        m_customPass.renderPassEvent = renderEvent;
    }

    /// <summary>
    /// フレームごとに呼び出され、条件を満たしている場合にRenderPassをキューに追加します。
    /// </summary>
    /// <param name="renderer">現在のScriptableRenderer。</param>
    /// <param name="renderingData">レンダリングデータ。</param>
    public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
    {
        if (material == null || m_customPass == null)
        {
            return;
        }

        RadialBlurVolume volume = VolumeManager.instance.stack.GetComponent<RadialBlurVolume>();
        if (volume != null && volume.IsActive())
        {
            renderer.EnqueuePass(m_customPass);
        }
    }
}
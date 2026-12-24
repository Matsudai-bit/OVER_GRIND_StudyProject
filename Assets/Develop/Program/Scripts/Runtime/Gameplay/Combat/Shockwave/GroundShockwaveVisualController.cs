using System;
using UnityEngine;

/// <summary>直接Prefab・既存エフェクト基盤・生成メッシュの切替と表示の寿命を担当します。</summary>
internal sealed class GroundShockwaveVisualController
{
    private const float MIN_REFERENCE_RADIUS = 0.01f;
    // 波の表示にのみ使用する参照。
    private readonly GroundShockwave m_wave;
    private readonly Transform m_directVisual;
    private readonly float m_referenceRadius;
    private readonly ParticleSystem[] m_particles;
    private readonly Mesh m_segmentMesh;
    private readonly Transform[] m_segments;
    private readonly Material m_material;
    // 使用中の表示方式のリソース。
    private GroundShockwaveMeshVisual m_meshVisual;
    private EffectHandle m_handle;
    private Vector3 m_directScale;
    private bool m_finished;

    /// <summary>実際に選択された表示方式。失敗時は生成メッシュへ変わります。</summary>
    public GroundShockwaveVisualMode ActiveMode { get; private set; }

    /// <summary>波の表示に必要な参照を保持します。</summary>
    /// <param name="wave">波本体。</param>
    /// <param name="directVisual">直接制御する子Transform。</param>
    /// <param name="referenceRadius">Prefabの原寸半径。</param>
    /// <param name="particles">終端で放出を止めるParticleSystem。</param>
    /// <param name="segmentMesh">判定の共有凸メッシュ。</param>
    /// <param name="segments">分割判定のTransform。</param>
    /// <param name="material">生成メッシュの任意Material。</param>
    public GroundShockwaveVisualController(GroundShockwave wave, Transform directVisual, float referenceRadius,
        ParticleSystem[] particles, Mesh segmentMesh, Transform[] segments, Material material)
    {
        m_wave = wave;
        m_directVisual = directVisual;
        m_referenceRadius = referenceRadius;
        m_particles = particles ?? Array.Empty<ParticleSystem>();
        m_segmentMesh = segmentMesh;
        m_segments = segments;
        m_material = material;
    }

    /// <summary>設定された表示を開始します。失敗時は生成メッシュへ切り替えます。</summary>
    /// <param name="mode">要求された表示方式。</param>
    /// <param name="emitter">既存基盤の発生元。</param>
    /// <param name="id">既存基盤のエフェクトID。</param>
    public void Begin(GroundShockwaveVisualMode mode, EffectEmitter emitter, EffectId id)
    {
        ActiveMode = mode;
        if (mode == GroundShockwaveVisualMode.DIRECT_PREFAB)
        {
            if (m_wave.TryValidateDirectVisual(out string error))
            {
                m_directScale = m_directVisual.localScale;
                return;
            }

            SwitchToMesh(error);
            return;
        }

        // 直接Prefabから別方式へ変更した呼び出しでも、旧Visualを同時に表示しません。
        HideDirectVisual();
        if (mode == GroundShockwaveVisualMode.EFFECT_FRAMEWORK)
        {
            // 発生時のワールド座標に生成し、その後はボスへ追従させません。
            if (emitter != null && id != EffectId.NONE)
            {
                try
                {
                    m_handle = emitter.PlayAt(id, m_wave.transform.position, m_wave.transform.rotation);
                    if (m_handle.IsValid) return;
                }
                catch (Exception exception)
                {
                    SwitchToMesh($"EffectEmitter再生例外: {exception.Message}");
                    return;
                }
            }

            SwitchToMesh($"EffectEmitterの再生失敗または未設定: ID={id}");
            return;
        }

        SwitchToMesh(null);
    }

    /// <summary>物理更新後の半径と判定姿勢に視覚表現を同期します。</summary>
    /// <param name="radius">現在の外周半径。</param>
    public void Sync(float radius)
    {
        if (m_finished) return;

        if (ActiveMode == GroundShockwaveVisualMode.DIRECT_PREFAB)
        {
            if (m_directVisual == null || !m_directVisual.gameObject.activeInHierarchy)
            {
                SwitchToMesh("直接制御Visualが拡大中に無効になりました。");
            }
            else
            {
                float ratio = radius / Mathf.Max(MIN_REFERENCE_RADIUS, m_referenceRadius);
                m_directVisual.localScale = Vector3.Scale(m_directScale, new Vector3(ratio, 1f, ratio));
            }
        }
        else if (ActiveMode == GroundShockwaveVisualMode.EFFECT_FRAMEWORK && !m_handle.IsValid)
        {
            // Particleが予定より早く終了した場合も判定を不可視にしません。
            SwitchToMesh("既存エフェクトが波の拡大中に終了しました。");
        }

        m_meshVisual?.Sync();
    }

    /// <summary>表示失敗時に判定と同じ生成メッシュへ移行します。</summary>
    /// <param name="reason">切替理由。nullはメッシュを最初から選択した場合。</param>
    private void SwitchToMesh(string reason)
    {
        if (!string.IsNullOrEmpty(reason))
            Debug.LogWarning($"[GroundShockwave] {reason} 生成メッシュへ切り替えます。", m_wave);

        // 自分が所有する再生だけを終了し、別の波やボスのEffectには触れません。
        if (ActiveMode == GroundShockwaveVisualMode.EFFECT_FRAMEWORK && m_handle.IsValid)
            m_handle.Stop(EffectStopMode.IMMEDIATE);
        if (ActiveMode == GroundShockwaveVisualMode.DIRECT_PREFAB) HideDirectVisual();

        ActiveMode = GroundShockwaveVisualMode.GENERATED_MESH;
        m_meshVisual = new GroundShockwaveMeshVisual(m_wave.transform, m_segments);
        if (!m_meshVisual.TryInitialize(m_segmentMesh, m_material))
        {
            // 描画の欠落をエラーで知らせ、既存の攻撃進行・終了条件は維持します。
            Debug.LogError("[GroundShockwave] 生成メッシュ表示を初期化できませんでした。", m_wave);
            m_meshVisual.Dispose();
            m_meshVisual = null;
        }
    }

    /// <summary>波自身の子Visualだけを無効化します。外部やRootの参照には触れません。</summary>
    private void HideDirectVisual()
    {
        if (m_directVisual != null && m_directVisual != m_wave.transform &&
            m_directVisual.IsChildOf(m_wave.transform))
            m_directVisual.gameObject.SetActive(false);
    }

    /// <summary>拡大終了でメッシュを消し、既存エフェクトの放出を停止します。</summary>
    public void FinishExpansion()
    {
        if (m_finished) return;
        m_finished = true;

        if (ActiveMode == GroundShockwaveVisualMode.DIRECT_PREFAB)
        {
            foreach (var particle in m_particles)
                if (particle != null) particle.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }
        else if (ActiveMode == GroundShockwaveVisualMode.EFFECT_FRAMEWORK)
        {
            m_handle.Stop(EffectStopMode.GRACEFUL);
        }

        m_meshVisual?.Hide();
    }

    /// <summary>波の完了・破棄時に所有する表示だけを解放します。</summary>
    public void Dispose()
    {
        // 余韻上限を過ぎても残る粒子は即時終了させ、共通プールへ返却します。
        m_handle.Stop(EffectStopMode.IMMEDIATE);
        m_meshVisual?.Dispose();
        m_meshVisual = null;
    }
}

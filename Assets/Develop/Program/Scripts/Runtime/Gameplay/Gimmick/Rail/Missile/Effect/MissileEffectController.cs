using UnityEngine;
using CameraShakeSystem;

/// <summary>
/// ミサイル発射・飛行・爆発の見た目とカメラ振動を制御します。
/// </summary>
[DisallowMultipleComponent]
public sealed class MissileEffectController : MonoBehaviour
{
    [SerializeField, Header("共有プール型：発射エフェクト")]
    private EffectId m_launchEffectId = EffectId.NONE;

    [SerializeField, Header("子配置型：飛行パーティクル")]
    private ParticleSystem m_flightParticle;

    [SerializeField, Header("共有プール型：爆発エフェクト")]
    private EffectId m_explosionEffectId = EffectId.NONE;

    [SerializeField, Header("ミサイルエフェクト 発射->移動中")]
    AudioSequentialAsset m_missileAudioSequentialAsset;

    [SerializeField, Header("爆発サウンド")]
    AudioOneShotAsset m_explosionAudioOneShotAsset;

    [SerializeField, Header("エミッター")]
    private SequentialAudioPlayer m_sequentialAudioPlayer;

    [SerializeField, Header("カメラ振動：発射時（位置指定3D）")]
    private CameraShakePreset m_launchShakePreset;

    [SerializeField, Header("カメラ振動：飛行中（追従ループ3D・任意）")]
    private CameraShakePreset m_flightShakePreset;

    [SerializeField, Header("カメラ振動：爆発時（位置指定3D）")]
    private CameraShakePreset m_explosionShakePreset;

    // EffectServiceにつながるシーン共通Emitter
    private EffectEmitter m_sceneEmitter;

    // 飛行中ループ振動の停止用ハンドル
    private CameraShakeHandle m_flightShakeHandle;

    /// <summary>共通Emitterを設定します。</summary>
    public void SetEmitter(EffectEmitter sceneEmitter)
    {
        m_sceneEmitter = sceneEmitter;
    }

    /// <summary>発射時の単発演出と、飛行中のループ演出を開始します。</summary>
    public void PlayLaunch()
    {
        if (m_sceneEmitter != null && m_launchEffectId != EffectId.NONE)
        {
            m_sceneEmitter.PlayAt(m_launchEffectId, transform.position, transform.rotation);
        }

        if (m_sequentialAudioPlayer != null)
        {
            m_sequentialAudioPlayer.PlayFollowing(m_missileAudioSequentialAsset, transform);
        }

        if (m_flightParticle != null)
        {
            m_flightParticle.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            m_flightParticle.Play(true);
        }

        if (CameraShakeManager.Instance != null)
        {
            // 発射瞬間の単発3D振動
            if (m_launchShakePreset != null)
            {
                CameraShakeManager.Instance.Play3DAtPosition(m_launchShakePreset, transform.position);
            }

            // 飛行中のミサイルに追従する3D振動（プレイヤーに近づくほど強くなる）
            StopFlightShake();
            if (m_flightShakePreset != null)
            {
                m_flightShakeHandle = CameraShakeManager.Instance.Play3DFollowing(m_flightShakePreset, transform);
            }
        }
    }

    /// <summary>飛行エフェクトと飛行中のカメラ振動を残さず停止します。</summary>
    public void StopFlight()
    {
        if (m_flightParticle != null)
        {
            m_flightParticle.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        StopFlightShake();
    }

    /// <summary>衝突位置で爆発の見た目とカメラ振動を再生します。</summary>
    public void PlayExplosion(Vector3 position)
    {
        StopFlightShake();

        if (m_sceneEmitter != null && m_explosionEffectId != EffectId.NONE)
        {
            m_sceneEmitter.PlayAt(m_explosionEffectId, position, Quaternion.identity);

            m_sequentialAudioPlayer.PlayOneShotAt(m_explosionAudioOneShotAsset, position);
        }

        if (CameraShakeManager.Instance != null && m_explosionShakePreset != null)
        {
            CameraShakeManager.Instance.Play3DAtPosition(m_explosionShakePreset, position);
        }
    }

    private void StopFlightShake()
    {
        if (m_flightShakeHandle != null)
        {
            m_flightShakeHandle.Stop();
            m_flightShakeHandle = null;
        }
    }

    private void OnDisable()
    {
        StopFlight();
    }
}
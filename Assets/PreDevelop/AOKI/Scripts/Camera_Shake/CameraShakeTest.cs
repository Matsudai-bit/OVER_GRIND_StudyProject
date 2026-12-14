using UnityEngine;
using UnityEngine.InputSystem;
using CameraShakeSystem;

/// <summary>
/// CameraShake の動作テスト（単発・ループ個別停止・Transform追従）を行うデバッグクラス。
/// </summary>
public class CameraShakeTest : MonoBehaviour
{
#if UNITY_EDITOR || DEVELOPMENT_BUILD
    [Header("単発プリセットテスト")]
    [Tooltip("単発テスト用のプリセット。")]
    [SerializeField] private CameraShakePreset m_singlePreset;

    [Tooltip("単発テストの実行キー。")]
    [SerializeField] private Key m_singleKey = Key.O;

    [Header("ループ再生＆Handle個別停止テスト")]
    [Tooltip("ループテスト用のプリセット。")]
    [SerializeField] private CameraShakePreset m_loopPreset;

    [Tooltip("ループ開始・停止の切り替えキー。")]
    [SerializeField] private Key m_loopToggleKey = Key.P;

    [Header("追従ターゲット（3D距離減衰）テスト")]
    [Tooltip("3D 追従テスト用のプリセット。")]
    [SerializeField] private CameraShakePreset m_followPreset;

    [Tooltip("追従対象の Transform。")]
    [SerializeField] private Transform m_followTarget;

    [Tooltip("3D 追従の開始・停止キー。")]
    [SerializeField] private Key m_followKey = Key.K;

    [Header("全停止")]
    [Tooltip("全振動の強制停止キー。")]
    [SerializeField] private Key m_stopAllKey = Key.M;

    /// <summary>ループ再生中の操作ハンドル。</summary>
    private CameraShakeHandle m_loopHandle;

    /// <summary>追従再生中の操作ハンドル。</summary>
    private CameraShakeHandle m_followHandle;

    private void Update()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null)
        {
            return;
        }

        // 各テストキーの押下判定
        if (m_singleKey != Key.None && keyboard[m_singleKey].wasPressedThisFrame)
        {
            PlaySingle();
        }

        if (m_loopToggleKey != Key.None && keyboard[m_loopToggleKey].wasPressedThisFrame)
        {
            ToggleLoop();
        }

        if (m_followKey != Key.None && keyboard[m_followKey].wasPressedThisFrame)
        {
            ToggleFollow();
        }

        if (m_stopAllKey != Key.None && keyboard[m_stopAllKey].wasPressedThisFrame)
        {
            StopAll();
        }
    }

    private void OnGUI()
    {
        GUILayout.BeginArea(new Rect(20, 20, 340, 240), GUI.skin.box);
        GUILayout.Label("<b>Camera Shake Tester</b>");

        // 単発再生ボタン
        GUI.enabled = m_singlePreset != null;
        if (GUILayout.Button($"単発再生 [{m_singleKey}] : {(m_singlePreset ? m_singlePreset.name : "未設定")}"))
        {
            PlaySingle();
        }

        // ループ再生・停止ボタン
        GUI.enabled = m_loopPreset != null;
        bool isLooping = m_loopHandle != null && m_loopHandle.IsPlaying;
        string loopLabel = isLooping ? $"ループ個別停止 [{m_loopToggleKey}]" : $"ループ開始 [{m_loopToggleKey}]";
        if (GUILayout.Button(loopLabel))
        {
            ToggleLoop();
        }

        // 3D追従再生・停止ボタン
        GUI.enabled = m_followPreset != null && m_followTarget != null;
        bool isFollowing = m_followHandle != null && m_followHandle.IsPlaying;
        string followLabel = isFollowing ? $"追従振動停止 [{m_followKey}]" : $"追従振動開始 [{m_followKey}]";
        if (GUILayout.Button(followLabel))
        {
            ToggleFollow();
        }

        // 全停止ボタン
        GUI.enabled = true;
        GUILayout.Space(8);
        if (GUILayout.Button($"<b>全振動を強制停止 [{m_stopAllKey}]</b>", GUILayout.Height(28)))
        {
            StopAll();
        }

        GUILayout.EndArea();
    }

    /// <summary>
    /// 単発プリセットを 2D 再生します。
    /// </summary>
    private void PlaySingle()
    {
        if (m_singlePreset == null || CameraShakeManager.Instance == null)
        {
            return;
        }

        CameraShakeManager.Instance.Play2D(m_singlePreset);
    }

    /// <summary>
    /// ループ振動の開始と個別停止を切り替えます。
    /// </summary>
    private void ToggleLoop()
    {
        if (m_loopHandle != null && m_loopHandle.IsPlaying)
        {
            // ループ中の振動だけをピンポイント停止
            m_loopHandle.Stop();
            m_loopHandle = null;
        }
        else if (m_loopPreset != null && CameraShakeManager.Instance != null)
        {
            m_loopHandle = CameraShakeManager.Instance.Play2D(m_loopPreset, loopOverride: true);
        }
    }

    /// <summary>
    /// 3D 追従振動の開始と個別停止を切り替えます。
    /// </summary>
    private void ToggleFollow()
    {
        if (m_followHandle != null && m_followHandle.IsPlaying)
        {
            m_followHandle.Stop();
            m_followHandle = null;
        }
        else if (m_followPreset != null && m_followTarget != null && CameraShakeManager.Instance != null)
        {
            m_followHandle = CameraShakeManager.Instance.Play3DFollowing(m_followPreset, m_followTarget);
        }
    }

    /// <summary>
    /// すべての振動を停止し、ハンドルをクリアします。
    /// </summary>
    private void StopAll()
    {
        m_loopHandle = null;
        m_followHandle = null;
        CameraShakeManager.Instance?.StopAll();
    }
#endif
}
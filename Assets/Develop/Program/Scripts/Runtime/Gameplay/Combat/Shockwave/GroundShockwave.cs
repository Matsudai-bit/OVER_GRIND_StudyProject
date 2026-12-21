using System;
using UnityEngine;

/// <summary>リング状の分割Convex判定とエフェクトの寿命を所有する独立した衝撃波。</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Rigidbody))]
public sealed class GroundShockwave : MonoBehaviour
{
    [SerializeField] private GroundShockwaveParameterAsset m_parameters;
    [SerializeField, Tooltip("任意。判定とは独立したVFX用の子Transform")]
    private Transform m_visual;
    [SerializeField, Min(0.01f), Tooltip("VFXの原寸に対応する半径")]
    private float m_visualReferenceRadius = 1f;
    [SerializeField, Tooltip("終端で停止する任意のParticleSystem群")]
    private ParticleSystem[] m_particles = Array.Empty<ParticleSystem>();

    private AttackHitbox[] m_hitboxes;
    private Mesh m_segmentMesh;
    private Vector3 m_visualScale;
    private float m_tailElapsed;
    private bool m_started;
    private bool m_terminalStep;
    private bool m_tail;
    public float Radius { get; private set; }
    public bool IsCompleted { get; private set; }
    public bool IsExpanding => m_started && !m_tail && !IsCompleted;
    /// <summary>拡大中の半径を通知します。VFX Graphなどの外部接続用です。</summary>
    public event Action<float> RadiusChanged;
    /// <summary>判定終了とエフェクト余韻開始を通知します。</summary>
    public event Action ExpansionFinished;

    /// <summary>Prefab設定を確認します。</summary>
    public bool TryValidate(out string error)
    {
        error = "GroundShockwave Parametersが未設定、またはRootスケールが1ではありません。";
        return m_parameters != null && transform.localScale == Vector3.one &&
            (m_visual == null || (m_visual != transform && m_visual.IsChildOf(transform))) && m_parameters.TryValidate(out error);
    }

    /// <summary>独立オブジェクトとして判定を生成し、拡大を開始します。</summary>
    public bool TryBegin()
    {
        if (m_started || !isActiveAndEnabled) return false;
        if (!TryValidate(out string error))
        {
            Debug.LogError("[GroundShockwave] " + error, this);
            return false;
        }
        var body = GetComponent<Rigidbody>();
        body.isKinematic = true;
        body.useGravity = false;
        m_segmentMesh = CreateSegmentMesh();
        m_hitboxes = new AttackHitbox[m_parameters.SegmentCount];
        m_visualScale = m_visual != null ? m_visual.localScale : Vector3.one;
        for (int i = 0; i < m_hitboxes.Length; ++i)
        {
            var child = new GameObject($"RingSegment_{i:00}");
            child.layer = m_parameters.HitboxLayer;
            child.transform.SetParent(transform, false);
            var collider = child.AddComponent<MeshCollider>();
            collider.convex = true;
            collider.sharedMesh = m_segmentMesh;
            collider.isTrigger = true;
            var hitbox = child.AddComponent<AttackHitbox>();
            hitbox.SetTargetLayers(m_parameters.TargetLayers);
            hitbox.SetAttackCenter(transform);
            hitbox.SetDamageData(new AttackDamageData(m_parameters.Damage, m_parameters.AttackIdentifier));
            m_hitboxes[i] = hitbox;
        }
        Radius = m_parameters.StartRadius;
        UpdateRing();
        foreach (var hitbox in m_hitboxes) hitbox.EnableContinuousHitbox();
        m_started = true;
        return true;
    }

    /// <summary>物理更新で判定を拡大し、既存の連続攻撃受付経路を使用します。</summary>
    private void FixedUpdate()
    {
        if (!m_started || IsCompleted) return;
        if (m_tail)
        {
            m_tailElapsed += Time.fixedDeltaTime;
            if (m_tailElapsed >= m_parameters.EffectTailSeconds) Complete();
            return;
        }
        // 波側では再ヒット間隔・対象別履歴を持たず、Playerの無敵時間に委ねます。
        foreach (var hitbox in m_hitboxes) hitbox.ApplyContinuousDamage();
        if (m_terminalStep)
        {
            foreach (var hitbox in m_hitboxes) hitbox.DisableHitbox();
            m_tail = true;
            foreach (var particle in m_particles ?? Array.Empty<ParticleSystem>())
                if (particle != null) particle.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            ExpansionFinished?.Invoke();
            if (m_parameters.EffectTailSeconds <= 0f) Complete();
            return;
        }
        Radius = Mathf.Min(m_parameters.MaxRadius, Radius + m_parameters.Speed * Time.fixedDeltaTime);
        UpdateRing();
        // 最終半径も1物理ステップ判定を残します。
        m_terminalStep = Radius >= m_parameters.MaxRadius;
    }

    /// <summary>1種類のConvexメッシュを分割再利用し、再cookせずリングを変形します。</summary>
    private void UpdateRing()
    {
        float halfAngle = Mathf.PI / m_hitboxes.Length;
        float outer = Radius;
        float inner = Radius - m_parameters.Width;
        float center = (outer + inner) * 0.5f * Mathf.Cos(halfAngle);
        float depth = m_parameters.Width * Mathf.Cos(halfAngle);
        float width = 2f * outer * Mathf.Sin(halfAngle);
        for (int i = 0; i < m_hitboxes.Length; ++i)
        {
            float angle = 360f * i / m_hitboxes.Length;
            Quaternion rotation = Quaternion.Euler(0f, angle, 0f);
            var segment = m_hitboxes[i].transform;
            segment.localPosition = rotation * Vector3.forward * center + Vector3.up * (m_parameters.Height * 0.5f);
            segment.localRotation = rotation;
            segment.localScale = new Vector3(width, m_parameters.Height, depth);
        }
        if (m_visual != null)
        {
            float ratio = Radius / Mathf.Max(0.01f, m_visualReferenceRadius);
            m_visual.localScale = Vector3.Scale(m_visualScale, new Vector3(ratio, 1f, ratio));
        }
        RadiusChanged?.Invoke(Radius);
    }

    /// <summary>リングの一部となる凸台形柱を生成します。最大半径基準の近似形状です。</summary>
    private Mesh CreateSegmentMesh()
    {
        float innerHalfWidth = 0.5f * (m_parameters.MaxRadius - m_parameters.Width) / m_parameters.MaxRadius;
        var mesh = new Mesh { name = "GroundShockwaveConvexSegment" };
        mesh.vertices = new[]
        {
            new Vector3(-innerHalfWidth,-0.5f,-0.5f), new Vector3(innerHalfWidth,-0.5f,-0.5f),
            new Vector3(0.5f,-0.5f,0.5f), new Vector3(-0.5f,-0.5f,0.5f),
            new Vector3(-innerHalfWidth,0.5f,-0.5f), new Vector3(innerHalfWidth,0.5f,-0.5f),
            new Vector3(0.5f,0.5f,0.5f), new Vector3(-0.5f,0.5f,0.5f)
        };
        mesh.triangles = new[] { 0,1,2,0,2,3, 4,6,5,4,7,6, 0,4,5,0,5,1,
            1,5,6,1,6,2, 2,6,7,2,7,3, 3,7,4,3,4,0 };
        mesh.RecalculateBounds();
        return mesh;
    }

    private void Complete()
    {
        IsCompleted = true;
        Destroy(gameObject);
    }

    private void OnDestroy()
    {
        if (m_segmentMesh != null) Destroy(m_segmentMesh);
    }
}

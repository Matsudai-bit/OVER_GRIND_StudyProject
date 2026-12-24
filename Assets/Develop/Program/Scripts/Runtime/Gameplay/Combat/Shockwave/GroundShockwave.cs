using System;
using UnityEngine;

/// <summary>リング状の分割Convex判定とエフェクトの寿命を所有する独立した衝撃波。</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Rigidbody))]
public sealed class GroundShockwave : MonoBehaviour
{
    // 波の拡大・判定パラメータアセット。
    [SerializeField] private GroundShockwaveParameterAsset m_parameters;
    // リング判定と独立したVFX用Transform。
    [SerializeField, Tooltip("任意。判定とは独立したVFX用の子Transform")]
    private Transform m_visual;
    // VFXの基準半径。
    [SerializeField, Min(0.01f), Tooltip("VFXの原寸に対応する半径")]
    private float m_visualReferenceRadius = 1f;
    // 判定終了時に放出を停止するParticleSystem。
    [SerializeField, Tooltip("終端で停止する任意のParticleSystem群")]
    private ParticleSystem[] m_particles = Array.Empty<ParticleSystem>();

    // 波を構成する分割判定。
    private AttackHitbox[] m_hitboxes;
    // 分割判定で共有するランタイム凸メッシュ。
    private Mesh m_segmentMesh;
    // 判定の姿勢を描画担当に渡す参照配列。
    private Transform[] m_segments;
    // 判定と独立した表示担当。
    private GroundShockwaveVisualController m_visualController;
    // 判定終了後の経過秒数。
    private float m_tailElapsed;
    // 波が開始済みか。
    private bool m_started;
    // 最終半径の判定を1物理ステップ残すためのフラグ。
    private bool m_terminalStep;
    // VFXの余韻待機中か。
    private bool m_tail;
    /// <summary>波に設定された攻撃・形状パラメータ。</summary>
    public GroundShockwaveParameterAsset Parameters => m_parameters;
    /// <summary>現在拡大・余韻中に使用している表示方式。フォールバック後の実際の方式です。</summary>
    public GroundShockwaveVisualMode ActiveVisualMode => m_visualController != null
        ? m_visualController.ActiveMode : GroundShockwaveVisualMode.DIRECT_PREFAB;
    /// <summary>現在の波の外周半径。</summary>
    public float Radius { get; private set; }
    /// <summary>現在の処理が完了したか。</summary>
    public bool IsCompleted { get; private set; }
    /// <summary>波が拡大処理中か。</summary>
    public bool IsExpanding => m_started && !m_tail && !IsCompleted;
    /// <summary>拡大中の半径を通知します。VFX Graphなどの外部接続用です。</summary>
    public event Action<float> RadiusChanged;
    /// <summary>判定終了とエフェクト余韻開始を通知します。</summary>
    public event Action ExpansionFinished;

    /// <summary>波の必須物理・攻撃設定を確認します。表示不備は別途検証します。</summary>
    /// <param name="error">設定不備の詳細を返す出力先。</param>
    /// <returns>true：波Prefabとパラメータが有効です。false：設定不備があります。</returns>
    public bool TryValidate(out string error)
    {
        // Prefabの必須参照と形状の基準姿勢を個別に検証します。
        if (m_parameters == null)
        {
            error = "GroundShockwave Parametersが未設定です。";
            return false;
        }

        if (transform.localScale != Vector3.one)
        {
            error = $"GroundShockwave RootのLocal Scaleが(1, 1, 1)ではありません: {transform.localScale}";
            return false;
        }

        // 独立した設定Assetの形状・攻撃条件を確認します。
        return m_parameters.TryValidate(out error);
    }

    /// <summary>直接制御するPrefabの表示参照のみを確認します。</summary>
    /// <param name="error">表示不備の理由。</param>
    /// <returns>true：直接制御可能。false：生成メッシュへの切替が必要。</returns>
    public bool TryValidateDirectVisual(out string error)
    {
        if (m_visual == null)
        {
            error = "GroundShockwave Visualが未設定です。";
            return false;
        }

        if (m_visual == transform || !m_visual.IsChildOf(transform))
        {
            error = $"GroundShockwave VisualはRootとは異なる子Transformを指定してください: {m_visual.name}";
            return false;
        }

        // Prefab Assetでも有効性を検証できるようactiveSelfを階層ごとに確認します。
        for (Transform child = m_visual; child != transform; child = child.parent)
        {
            if (!child.gameObject.activeSelf)
            {
                error = $"GroundShockwave Visualの階層が無効です: {child.name}";
                return false;
            }
        }

        if (float.IsNaN(m_visualReferenceRadius) || float.IsInfinity(m_visualReferenceRadius) || m_visualReferenceRadius <= 0f)
        {
            error = $"Visual Reference Radiusが不正です: {m_visualReferenceRadius}";
            return false;
        }

        error = string.Empty;
        return true;
    }

    /// <summary>独立オブジェクトとして判定を生成し、拡大を開始します。</summary>
    /// <returns>true：リング生成と拡大開始に成功しました。false：開始済み、無効状態または設定不備です。</returns>
    public bool TryBegin() => TryBegin(m_parameters, GroundShockwaveVisualMode.DIRECT_PREFAB, null, null, EffectId.NONE);

    /// <summary>波の判定を開始し、指定方式で表示します。表示不備では攻撃を中止しません。</summary>
    /// <param name="parameters">実際に使用する攻撃・形状設定。</param>
    /// <param name="mode">要求された表示方式。</param>
    /// <param name="material">メッシュ表示用の任意Material。</param>
    /// <param name="emitter">既存エフェクト基盤の発生元。</param>
    /// <param name="id">既存基盤のエフェクトID。</param>
    /// <returns>true：波の判定開始成功。false：開始済み、無効状態または必須設定不備。</returns>
    public bool TryBegin(GroundShockwaveParameterAsset parameters, GroundShockwaveVisualMode mode,
        Material material, EffectEmitter emitter, EffectId id)
    {
        // 重複生成と物理設定の不備を防ぎます。
        if (m_started || !isActiveAndEnabled) return false;
        m_parameters = parameters;
        if (!TryValidate(out string error))
        {
            Debug.LogError("[GroundShockwave] " + error, this);
            return false;
        }

        // 独立したTrigger用の物理ルートと共有メッシュを準備します。
        var body = GetComponent<Rigidbody>();
        body.isKinematic = true;
        body.useGravity = false;
        m_segmentMesh = CreateSegmentMesh();
        m_hitboxes = new AttackHitbox[m_parameters.SegmentCount];
        m_segments = new Transform[m_hitboxes.Length];

        // 分割された各リング判定に共通メッシュと攻撃情報を割り当てます。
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
            m_segments[i] = child.transform;
        }

        // 開始半径に判定を配置した後、連続ヒット受付を開始します。
        Radius = m_parameters.StartRadius;
        m_visualController = new GroundShockwaveVisualController(this, m_visual, m_visualReferenceRadius,
            m_particles, m_segmentMesh, m_segments, material);
        m_visualController.Begin(mode, emitter, id);
        UpdateRing();
        foreach (var hitbox in m_hitboxes) hitbox.EnableContinuousHitbox();
        m_started = true;
        return true;
    }

    /// <summary>物理更新で判定を拡大し、既存の連続攻撃受付経路を使用します。</summary>
    private void FixedUpdate()
    {
        // 開始済みで未完了の波だけ更新し、余韻中は寿命だけを監視します。
        if (!m_started || IsCompleted) return;
        if (m_tail)
        {
            m_tailElapsed += Time.fixedDeltaTime;
            if (m_tailElapsed >= m_parameters.EffectTailSeconds) Complete();
            return;
        }

        // 波側では再ヒット間隔・対象別履歴を持たず、Playerの無敵時間に委ねます。
        foreach (var hitbox in m_hitboxes) hitbox.ApplyContinuousDamage();

        // 最終半径の判定を停止し、エフェクト余韻へ移行します。
        if (m_terminalStep)
        {
            foreach (var hitbox in m_hitboxes) hitbox.DisableHitbox();
            m_tail = true;
            m_visualController?.FinishExpansion();
            ExpansionFinished?.Invoke();
            if (m_parameters.EffectTailSeconds <= 0f) Complete();
            return;
        }

        // 物理ステップごとに半径を拡大し、リング形状を更新します。
        Radius = Mathf.Min(m_parameters.MaxRadius, Radius + m_parameters.Speed * Time.fixedDeltaTime);
        UpdateRing();

        // 最終半径も1物理ステップ判定を残します。
        m_terminalStep = Radius >= m_parameters.MaxRadius;
    }

    /// <summary>1種類のConvexメッシュを分割再利用し、再cookせずリングを変形します。</summary>
    private void UpdateRing()
    {
        // 現在半径と分割角から各凸判定の寸法と中心距離を算出します。
        float halfAngle = Mathf.PI / m_hitboxes.Length;
        float outer = Radius;
        float inner = Radius - m_parameters.Width;
        float center = (outer + inner) * 0.5f * Mathf.Cos(halfAngle);
        float depth = m_parameters.Width * Mathf.Cos(halfAngle);
        float width = 2f * outer * Mathf.Sin(halfAngle);

        // 各分割判定を円周へ配置し、メッシュを再生成せずTransformで拡大します。
        for (int i = 0; i < m_hitboxes.Length; ++i)
        {
            float angle = 360f * i / m_hitboxes.Length;
            Quaternion rotation = Quaternion.Euler(0f, angle, 0f);
            var segment = m_hitboxes[i].transform;
            segment.localPosition = rotation * Vector3.forward * center + Vector3.up * (m_parameters.Height * 0.5f);
            segment.localRotation = rotation;
            segment.localScale = new Vector3(width, m_parameters.Height, depth);
        }

        // 判定とは独立して視覚表現の半径を同期し、外部のVFXにも通知します。
        m_visualController?.Sync(Radius);
        RadiusChanged?.Invoke(Radius);
    }

    /// <summary>リングの一部となる凸台形柱を生成します。最大半径基準の近似形状です。</summary>
    /// <returns>最大半径基準で生成した分割リング用の凸台形柱メッシュ。</returns>
    private Mesh CreateSegmentMesh()
    {
        // 最大半径を基準に台形柱の頂点と面を定義します。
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

        // 生成したメッシュの境界を更新して返します。
        mesh.RecalculateBounds();
        return mesh;
    }

    /// <summary>波の完了を通知できる状態にしてオブジェクトを破棄します。</summary>
    private void Complete()
    {
        IsCompleted = true;
        m_visualController?.Dispose();
        m_visualController = null;
        Destroy(gameObject);
    }

    /// <summary>ランタイム生成した分割リングメッシュを破棄します。</summary>
    private void OnDestroy()
    {
        m_visualController?.Dispose();
        m_visualController = null;
        if (m_segmentMesh != null) Destroy(m_segmentMesh);
    }
}

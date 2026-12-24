using CameraShakeSystem;
using System;
using UnityEngine;

/// <summary>
/// オブジェクトのHPを管理し、被弾・死亡時に CameraShakeManager 経由でカメラ振動を実行します。
/// </summary>
[DisallowMultipleComponent]
public sealed class Health : MonoBehaviour, IDamageable
{
    // HPの最小値
    private const int MIN_HEALTH = 0;

    // 最大HP
    [SerializeField, Min(1), Header("最大HP")]
    private int m_maxHealth = 100;

    // 現在のHP
    [SerializeField, Header("現在のHP")]
    private int m_currentHealth;

    [SerializeField, Header("HPパラメータ")]
    private HealthValueParameterAsset m_healthValueParameterAsset;

    [Header("Camera Shake Settings")]
    [SerializeField, Tooltip("trueの場合はこのオブジェクトの位置から3D距離減衰付きで揺らします")]
    private bool m_use3DShake = true;


    // 初期化が完了しているか
    private bool m_isInitialized;

    /// <summary>
    /// HPが変更されたときに通知します。
    /// </summary>
    public event Action<int, int> HealthChanged;

    /// <summary>
    /// HPが0になったときに通知します。
    /// </summary>
    public event Action Died;

    /// <summary>
    /// 現在のHPを取得します。
    /// </summary>
    public int CurrentHealth => m_currentHealth;

    /// <summary>
    /// 最大HPを取得します。
    /// </summary>
    public int MaxHealth => m_maxHealth;

    /// <summary>
    /// 初期化が完了しているか取得します。
    /// </summary>
    public bool IsInitialized => m_isInitialized;

    /// <summary>
    /// HPが0か取得します。
    /// </summary>
    public bool IsDead =>
        m_isInitialized &&
        m_currentHealth <= MIN_HEALTH;

    private void Awake()
    {
        InitializeHealth();
    }

    /// <summary>
    /// ダメージを受けます。
    /// </summary>
    /// <param name="damage">受けるダメージ量。</param>
    public void TakeDamage(int damage)
    {
        if (damage <= 0 || IsDead)
        {
            return;
        }

        int previousHealth = m_currentHealth;
        SetCurrentHealth(m_currentHealth - damage);
    }

    /// <summary>
    /// 攻撃情報からダメージ量を取得して適用します。
    /// </summary>
    /// <param name="damageData">受けるダメージと攻撃識別情報。</param>
    public void TakeDamage(AttackDamageData damageData)
    {
        TakeDamage(damageData.Damage);
    }

    /// <summary>
    /// HPを回復します。
    /// </summary>
    /// <param name="healAmount">回復するHP量。</param>
    public void Heal(int healAmount)
    {
        if (healAmount <= 0 || IsDead)
        {
            return;
        }

        SetCurrentHealth(m_currentHealth + healAmount);
    }

    /// <summary>
    /// 最大HPを変更します。
    /// </summary>
    /// <param name="maxHealth">変更後の最大HP。</param>
    /// <param name="restoreHealth">HPを最大まで回復するか。</param>
    public void SetMaxHealth(
        int maxHealth,
        bool restoreHealth)
    {
        if (maxHealth <= MIN_HEALTH)
        {
            Debug.LogWarning(
                $"{nameof(Health)}: 最大HPは1以上である必要があります。",
                this);

            return;
        }

        m_maxHealth = maxHealth;

        if (restoreHealth)
        {
            m_currentHealth = m_maxHealth;
        }
        else
        {
            m_currentHealth = Mathf.Clamp(
                m_currentHealth,
                MIN_HEALTH,
                m_maxHealth);
        }

        NotifyHealthChanged();
    }

    /// <summary>
    /// 現在のHPを指定した値へ設定します。
    /// </summary>
    /// <param name="health">設定するHP。</param>
    public void SetHealth(int health)
    {
        SetCurrentHealth(health);
    }

    /// <summary>
    /// HPを最大まで回復します。
    /// </summary>
    public void RestoreHealth()
    {
        SetCurrentHealth(m_maxHealth);
    }

    /// <summary>
    /// 死亡状態から復帰します。
    /// </summary>
    /// <param name="health">復帰後のHP。</param>
    public void Revive(int health)
    {
        if (!IsDead || health <= MIN_HEALTH)
        {
            return;
        }

        SetCurrentHealth(health);
    }

    /// <summary>
    /// HPを初期化します。
    /// </summary>
    private void InitializeHealth()
    {
        if (m_healthValueParameterAsset)
        {
            m_maxHealth = m_healthValueParameterAsset.HpValue;
        }

        m_currentHealth = m_maxHealth;
        m_isInitialized = true;

        NotifyHealthChanged();
    }

    /// <summary>
    /// 現在のHPを変更します。
    /// </summary>
    /// <param name="health">変更後のHP。</param>
    private void SetCurrentHealth(int health)
    {
        int clampedHealth = Mathf.Clamp(
            health,
            MIN_HEALTH,
            m_maxHealth);

        if (m_currentHealth == clampedHealth)
        {
            return;
        }

        bool wasAlive = !IsDead;

        m_currentHealth = clampedHealth;

        NotifyHealthChanged();

        if (wasAlive && IsDead)
        {
            Died?.Invoke();
        }
    }

    /// <summary>
    /// 指定されたプリセットのカメラ振動を再生します。
    /// </summary>
    private void PlayShake(CameraShakePreset preset)
    {
        if (preset == null || CameraShakeManager.Instance == null)
        {
            return;
        }

        if (m_use3DShake)
        {
            CameraShakeManager.Instance.Play3DAtPosition(preset, transform.position);
        }
        else
        {
            CameraShakeManager.Instance.Play2D(preset);
        }
    }

    /// <summary>
    /// HP変更を通知します。
    /// </summary>
    private void NotifyHealthChanged()
    {
        HealthChanged?.Invoke(
            m_currentHealth,
            m_maxHealth);
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        m_maxHealth = Mathf.Max(1, m_maxHealth);
    }
#endif
}
using UnityEngine;

/// <summary>
/// インゲームのUI全体を統括し、ModelとViewを連携させるクラスです。
/// </summary>
public class InGameUiPresenter : MonoBehaviour
{
    [Header("Models & Status Provider")]

    /// <summary>HPのデータを管理するモデル</summary>
    [SerializeField] private Health m_healthModel;

    /// <summary>タイマーのデータを管理するモデル</summary>
    [SerializeField] private TimerUiModel m_timerModel;

    /// <summary>速度のデータを管理するモデル</summary>
    [SerializeField] private SpeedPlaceModel m_speedModel;

    /// <summary>Vゲージのデータを管理するモデル</summary>
    [SerializeField] private VGaugePlaceModel m_vGaugeModel;

    /// <summary>プレイヤーの現在状態（ブースト・歩行など）を提供するコンポーネント</summary>
    [SerializeField] private PlayerStatusProvider m_statusProvider;

    [Header("Views")]

    /// <summary>HPを表示するビュー</summary>
    [SerializeField] private HpDisplayView m_hpView;

    /// <summary>タイマーを表示するビュー</summary>
    [SerializeField] private TimerDisplayView m_timerView;

    /// <summary>速度とゲージを表示するビュー</summary>
    [SerializeField] private SpeedDisplayView m_vehicleView;

    /// <summary>
    /// 初期化処理を行い、Viewに初期のHPや車両ステータスを設定します。
    /// </summary>
    private void Start()
    {
        // Healthモデルの初期状態をViewに反映
        if (m_healthModel != null && m_hpView != null)
        {
            m_hpView.Initialize(m_healthModel.MaxHealth);
            m_hpView.UpdateHpDisplay(m_healthModel.CurrentHealth, m_healthModel.MaxHealth);
        }

        // 速度モデルの初期状態をViewに反映
        if (m_speedModel != null)
        {
            if (m_vehicleView != null) m_vehicleView.UpdateSpeed(m_speedModel.Speed);
            if (m_hpView != null) m_hpView.UpdateSpeed(m_speedModel.Speed);
        }

        // Vゲージモデルの初期状態をViewに反映
        if (m_vGaugeModel != null && m_vehicleView != null)
        {
            m_vehicleView.UpdateGauge(m_vGaugeModel.GaugeRate);
        }

        // ブースト状態の初期反映
        if (m_statusProvider != null && m_vehicleView != null)
        {
            bool isBoosting = m_statusProvider.CurrentStatus.HasCondition(PlayerConditionFlags.BOOSTING);
            m_vehicleView.SetBoosting(isBoosting);
        }
    }

    /// <summary>
    /// オブジェクトが有効になった際、各Model・Providerのイベントを購読します。
    /// </summary>
    private void OnEnable()
    {
        if (m_healthModel != null) m_healthModel.HealthChanged += HandleHpChanged;
        if (m_timerModel != null) m_timerModel.OnTimeChanged += HandleTimeChanged;
        if (m_speedModel != null) m_speedModel.OnSpeedChanged += HandleSpeedChanged;
        if (m_vGaugeModel != null) m_vGaugeModel.OnGaugeRateChanged += HandleGaugeChanged;
        if (m_statusProvider != null) m_statusProvider.ConditionChanged += HandleConditionChanged;
    }

    /// <summary>
    /// オブジェクトが無効になった際、各Model・Providerのイベント購読を解除します。
    /// </summary>
    private void OnDisable()
    {
        if (m_healthModel != null) m_healthModel.HealthChanged -= HandleHpChanged;
        if (m_timerModel != null) m_timerModel.OnTimeChanged -= HandleTimeChanged;
        if (m_speedModel != null) m_speedModel.OnSpeedChanged -= HandleSpeedChanged;
        if (m_vGaugeModel != null) m_vGaugeModel.OnGaugeRateChanged -= HandleGaugeChanged;
        if (m_statusProvider != null) m_statusProvider.ConditionChanged -= HandleConditionChanged;
    }

    /// <summary>
    /// HPの変更を受け取り、Viewの表示を更新します。
    /// </summary>
    private void HandleHpChanged(int currentHp, int maxHp)
    {
        if (m_hpView != null) m_hpView.UpdateHpDisplay((float)currentHp, (float)maxHp);
    }

    /// <summary>
    /// 経過時間の変更を受け取り、Viewの表示を更新します。
    /// </summary>
    private void HandleTimeChanged(float time)
    {
        if (m_timerView == null) return;

        int minutes = Mathf.FloorToInt(time / 60f);
        int seconds = Mathf.FloorToInt(time % 60f);
        int milliseconds = Mathf.FloorToInt((time * 100f) % 100f);
        minutes = Mathf.Clamp(minutes, 0, 99);

        m_timerView.SetTime(minutes, seconds, milliseconds);
    }

    /// <summary>
    /// 速度の変更を受け取り、Viewの表示を更新します。
    /// </summary>
    private void HandleSpeedChanged(float oldSpeed, float newSpeed)
    {
        if (m_vehicleView != null) m_vehicleView.UpdateSpeed(newSpeed);
        if (m_hpView != null) m_hpView.UpdateSpeed(newSpeed);
    }

    /// <summary>
    /// ゲージの変更を受け取り、Viewの表示を更新します。
    /// </summary>
    private void HandleGaugeChanged(float currentGauge)
    {
        if (m_vehicleView != null) m_vehicleView.UpdateGauge(currentGauge);
    }

    /// <summary>
    /// プレイヤーの状態フラグ変化を受け取り、ブースト中のみ速度数字を赤くします。
    /// </summary>
    private void HandleConditionChanged(PlayerConditionFlags condition, bool isEnabled)
    {
        if (condition == PlayerConditionFlags.BOOSTING && m_vehicleView != null)
        {
            m_vehicleView.SetBoosting(isEnabled);
        }
    }
}
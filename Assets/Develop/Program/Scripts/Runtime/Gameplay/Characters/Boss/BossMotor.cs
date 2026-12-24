using UnityEngine;

/// <summary>
/// ボスの物理移動と回転を実行します。
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Rigidbody))]
public sealed class BossMotor : MonoBehaviour
{
    // 回転完了判定の許容角度
    private const float ROTATION_ANGLE_THRESHOLD = 0.1f;

    // 移動に使用するRigidbody
    [SerializeField, Header("物理移動")]
    private Rigidbody m_rigidbody;

    // 通常移動の最高速度
    [SerializeField, Header("移動パラメータ"), Min(0.0f)]
    private float m_moveSpeed = 10.0f;

    // 通常移動の加速度
    [SerializeField, Min(0.0f)]
    private float m_acceleration = 10.0f;

    /// <summary>
    /// 通常移動の最高速度を取得します。
    /// </summary>
    public float MoveSpeed => m_moveSpeed;

    /// <summary>移動制御に使用するRigidbodyを取得します。</summary>
    public Rigidbody Body => m_rigidbody != null ? m_rigidbody : GetComponent<Rigidbody>();

    /// <summary>
    /// 初期化します。
    /// </summary>
    private void Awake()
    {
        if (m_rigidbody == null)
        {
            m_rigidbody = GetComponent<Rigidbody>();
        }
    }

    /// <summary>
    /// ボスを前方向へ移動します。
    /// </summary>
    /// <param name="deltaTime">物理フレームの経過時間。</param>
    public void MoveForward(float deltaTime)
    {
        MoveDirection(
            transform.forward,
            m_moveSpeed,
            m_acceleration,
            deltaTime);
    }

    /// <summary>
    /// 指定方向へ移動します。
    /// </summary>
    /// <param name="direction">移動方向。</param>
    /// <param name="targetSpeed">目標速度。</param>
    /// <param name="acceleration">加速度。</param>
    /// <param name="deltaTime">物理フレームの経過時間。</param>
    public void MoveDirection(
        Vector3 direction,
        float targetSpeed,
        float acceleration,
        float deltaTime)
    {
        // 必要な参照と処理条件を確認します。
        if (m_rigidbody == null)
        {
            return;
        }

        Vector3 horizontalDirection = new Vector3(
            direction.x,
            0.0f,
            direction.z);

        if (horizontalDirection.sqrMagnitude <= Mathf.Epsilon)
        {
            return;
        }

        horizontalDirection.Normalize();

        Vector3 targetVelocity =
            horizontalDirection *
            Mathf.Max(0.0f, targetSpeed);

        Vector3 currentHorizontalVelocity = new Vector3(
            m_rigidbody.linearVelocity.x,
            0.0f,
            m_rigidbody.linearVelocity.z);

        Vector3 newHorizontalVelocity =
            Vector3.MoveTowards(
                currentHorizontalVelocity,
                targetVelocity,
                Mathf.Max(0.0f, acceleration) *
                deltaTime);

        m_rigidbody.linearVelocity = new Vector3(
            newHorizontalVelocity.x,
            m_rigidbody.linearVelocity.y,
            newHorizontalVelocity.z);


    }

    /// <summary>
    /// 指定回転へ向けて回転します。
    /// </summary>
    /// <param name="targetRotation">目標回転。</param>
    /// <param name="rotateSpeed">1秒あたりの回転角度。</param>
    /// <param name="deltaTime">物理フレームの経過時間。</param>
    /// <returns>
    /// true：目標回転へ到達しました。
    /// false：回転中です。
    /// </returns>
    public bool RotateTowards(
        Quaternion targetRotation,
        float rotateSpeed,
        float deltaTime)
    {
        if (m_rigidbody == null)
        {
            return false;
        }

        float currentAngle = Quaternion.Angle(
            m_rigidbody.rotation,
            targetRotation);

        if (currentAngle <= ROTATION_ANGLE_THRESHOLD)
        {
            m_rigidbody.MoveRotation(targetRotation);
            return true;
        }

        Quaternion nextRotation =
            Quaternion.RotateTowards(
                m_rigidbody.rotation,
                targetRotation,
                Mathf.Max(0.0f, rotateSpeed) *
                deltaTime);

        m_rigidbody.MoveRotation(nextRotation);

        return Quaternion.Angle(
            nextRotation,
            targetRotation) <=
            ROTATION_ANGLE_THRESHOLD;
    }

    /// <summary>
    /// 水平方向の移動を停止します。
    /// </summary>
    public void StopHorizontalMovement()
    {
        if (m_rigidbody == null)
        {
            return;
        }

        m_rigidbody.linearVelocity = new Vector3(
            0.0f,
            m_rigidbody.linearVelocity.y,
            0.0f);
    }

    /// <summary>
    /// 指定位置へ物理移動します。
    /// </summary>
    /// <param name="targetPosition">移動先座標。</param>
    public void MovePosition(Vector3 targetPosition)
    {
        if (m_rigidbody == null)
        {
            return;
        }

        m_rigidbody.MovePosition(targetPosition);
    }

    /// <summary>
    /// 現在の水平移動速度を取得します。
    /// </summary>
    public float HorizontalSpeed
    {
        get
        {
            if (m_rigidbody == null)
            {
                return 0.0f;
            }

            Vector3 velocity =
                m_rigidbody.linearVelocity;

            return new Vector2(
                velocity.x,
                velocity.z).magnitude;
        }
    }

    /// <summary>
    /// 通常移動速度に倍率を掛けて前方へ移動します。
    /// </summary>
    /// <param name="speedRate">
    /// 通常移動速度に対する倍率。0.0～1.0。
    /// </param>
    public void MoveForwardWithSpeedRate(
        float speedRate)
    {
        if (m_rigidbody == null)
        {
            return;
        }

        Vector3 direction =
            transform.forward;

        direction.y = 0.0f;

        if (direction.sqrMagnitude <=
            Mathf.Epsilon)
        {
            return;
        }

        direction.Normalize();

        float speed =
            m_moveSpeed *
            Mathf.Clamp01(speedRate);

        Vector3 horizontalVelocity =
            direction * speed;

        m_rigidbody.linearVelocity =
            new Vector3(
                horizontalVelocity.x,
                m_rigidbody.linearVelocity.y,
                horizontalVelocity.z);
    }

    /// <summary>
    /// 指定回転へ物理的に移動します。
    /// </summary>
    /// <param name="rotation">適用する回転。</param>
    public void MoveRotation(
        Quaternion rotation)
    {
        if (m_rigidbody == null)
        {
            return;
        }

        m_rigidbody.MoveRotation(
            rotation);
    }

}

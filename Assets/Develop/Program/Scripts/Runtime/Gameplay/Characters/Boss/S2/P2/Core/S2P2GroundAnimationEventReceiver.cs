using System;
using UnityEngine;

/// <summary>Animatorと同じGameObjectでClipの攻撃イベントを受信します。</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Animator))]
public sealed class S2P2GroundAnimationEventReceiver : MonoBehaviour
{
    public event Action<AnimationEvent, bool> AttackEvent;

    /// <summary>intParameterの攻撃種類を有効化するイベント。</summary>
    /// <param name="animationEvent">Animatorから通知されたアニメーションイベント。</param>
    public void NotifyS2P2GroundAttackStart(AnimationEvent animationEvent) => Notify(animationEvent, true);

    /// <summary>intParameterの攻撃種類を無効化するイベント。</summary>
    /// <param name="animationEvent">Animatorから通知されたアニメーションイベント。</param>
    public void NotifyS2P2GroundAttackEnd(AnimationEvent animationEvent) => Notify(animationEvent, false);

    /// <summary>イベントの到達を記録してから購読先へ転送します。</summary>
    /// <param name="animationEvent">受信したイベント。</param>
    /// <param name="enable">攻撃判定を有効にする要求か。</param>
    private void Notify(AnimationEvent animationEvent, bool enable)
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        var owner = GetComponentInParent<BossController>();
        if (S2P2GroundActionLog.IsDetailEnabled(owner, S2P2GroundDiagnosticCategory.ATTACK_EVENT))
        {
            bool fromAnimator = animationEvent != null && animationEvent.isFiredByAnimator;
            S2P2GroundActionLog.Detail(owner, S2P2GroundDiagnosticCategory.ATTACK_EVENT, "AnimationEvent",
                $"受信: {(enable ? "Start" : "End")}, Type={animationEvent?.intParameter}, Subscriber={AttackEvent != null}, FromAnimator={fromAnimator}, " +
                $"StateHash={(fromAnimator ? animationEvent.animatorStateInfo.fullPathHash : 0)}, Time={(fromAnimator ? animationEvent.animatorStateInfo.normalizedTime : 0f):F3}");
        }
#endif
        // 既存の攻撃イベントの通知条件は変更しません。
        AttackEvent?.Invoke(animationEvent, enable);
    }
}

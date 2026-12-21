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
    public void NotifyS2P2GroundAttackStart(AnimationEvent animationEvent) => AttackEvent?.Invoke(animationEvent, true);

    /// <summary>intParameterの攻撃種類を無効化するイベント。</summary>
    /// <param name="animationEvent">Animatorから通知されたアニメーションイベント。</param>
    public void NotifyS2P2GroundAttackEnd(AnimationEvent animationEvent) => AttackEvent?.Invoke(animationEvent, false);
}

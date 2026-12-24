using System;
using UnityEngine;

namespace MotionCurves
{
    /// <summary>
    /// Triggerで要求した非ループStateの進捗を監視します。
    /// Animatorの遷移設定を尊重し、移動や攻撃の責務は持ちません。
    /// </summary>
    public sealed class AnimatorTriggerPlayback
    {
        /// <summary>要求したStateの監視結果。</summary>
        public enum Status
        {
            WAITING,
            PLAYING,
            COMPLETED,
            FAILED
        }

        // 再生時刻の比較で許容する誤差。
        private const float TIME_EPSILON = 0.00001f;
        // 再生完了となる正規化時刻。
        private const float END_TIME = 1f;

        // 監視対象のAnimatorとレイヤー。
        private Animator m_animator;
        private int m_layer;
        // 要求に使用したTrigger。
        private string m_trigger;
        // Stateの識別子（Tag、短い名前、旧フルパス）。
        private string m_identifier;
        // 要求前に同じStateが再生されていたか。
        private bool m_sourceMatches;
        // 要求前の再生時刻。
        private float m_sourceTime;
        // 要求前に同じStateへの遷移が既に進行していた場合の情報。
        private bool m_sourceWasNext;
        // 再生要求を発行したフレーム。
        private int m_requestFrame;
        // 新しいStateの再生を観測済みか。
        private bool m_entered;
        // 実際に再生中のStateのハッシュ。
        private int m_observedHash;
        // 前回観測した時刻。
        private float m_lastTime;
        // 任意の診断通知先と最後に観測した遷移。
        private Action<string> m_diagnostic;
        private int m_lastTransitionHash;
        private int m_lastCurrentHash;
        private int m_lastNextHash;
        private bool m_wasTransitioning;

        /// <summary>Animatorに指定型のパラメータがあるか検証します。</summary>
        /// <param name="animator">対象Animator。</param>
        /// <param name="name">パラメータ名。</param>
        /// <param name="type">必要なパラメータ型。</param>
        /// <returns>true：一致するパラメータがあります。false：ありません。</returns>
        public static bool HasParameter(Animator animator, string name, AnimatorControllerParameterType type)
        {
            // 無効な参照と空の名前を除外します。
            if (animator == null || animator.runtimeAnimatorController == null || string.IsNullOrWhiteSpace(name))
            {
                return false;
            }

            // 名前だけでなく型も照合します。
            foreach (AnimatorControllerParameter parameter in animator.parameters)
            {
                if (parameter.name == name && parameter.type == type)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>StateをTag、短い名前または旧フルパスで識別します。</summary>
        /// <param name="state">Animatorから取得したState情報。</param>
        /// <param name="identifier">監視用識別子。レイヤー内で一意に設定します。</param>
        /// <returns>true：対象Stateです。false：対象外です。</returns>
        public static bool MatchesState(AnimatorStateInfo state, string identifier)
        {
            if (string.IsNullOrWhiteSpace(identifier))
            {
                return false;
            }

            // フルパスは既存アセットの互換目的でのみ受け付けます。
            int hash = Animator.StringToHash(identifier);
            return state.tagHash == hash || state.shortNameHash == hash || state.fullPathHash == hash;
        }

        /// <summary>再生要求を発行して、新しいStateの開始を待ちます。</summary>
        /// <param name="animator">対象Animator。</param>
        /// <param name="layer">監視対象レイヤー。</param>
        /// <param name="trigger">開始または区間更新用Trigger。</param>
        /// <param name="identifier">再生されるStateの識別子。</param>
        /// <param name="error">要求できない理由。</param>
        /// <param name="diagnostic">任意の診断通知先。</param>
        /// <returns>true：要求しました。false：Animatorまたは設定が不正です。</returns>
        public bool TryBegin(Animator animator, int layer, string trigger, string identifier, out string error, Action<string> diagnostic = null)
        {
            Cancel();

            // Triggerとレイヤーの登録を先に確認します。
            if (animator == null || !animator.isActiveAndEnabled || layer < 0 || layer >= animator.layerCount ||
                !HasParameter(animator, trigger, AnimatorControllerParameterType.Trigger) ||
                string.IsNullOrWhiteSpace(identifier))
            {
                error = $"Animator Layer・Trigger ({trigger})・監視State ({identifier}) を確認してください。";
                return false;
            }

            // 同じStateの反復時に、終了済みの旧再生を新規再生と誤認しないよう記録します。
            AnimatorStateInfo source = animator.GetCurrentAnimatorStateInfo(layer);
            m_sourceWasNext = animator.IsInTransition(layer) &&
                MatchesState(animator.GetNextAnimatorStateInfo(layer), identifier);
            if (m_sourceWasNext)
            {
                source = animator.GetNextAnimatorStateInfo(layer);
            }

            m_animator = animator;
            m_layer = layer;
            m_trigger = trigger;
            m_identifier = identifier;
            m_sourceMatches = MatchesState(source, identifier);
            m_sourceTime = source.normalizedTime;
            m_requestFrame = Time.frameCount;
            m_diagnostic = diagnostic;

            // Animator Controller側の遷移を要求します。
            animator.ResetTrigger(trigger);
            m_diagnostic?.Invoke($"ResetTrigger({trigger}) before request: {DescribeAnimator(animator, layer)}");
            animator.SetTrigger(trigger);
            m_diagnostic?.Invoke($"SetTrigger({trigger}), Expected={identifier}, SourceMatches={m_sourceMatches}, SourceTime={m_sourceTime:F3}");
            error = string.Empty;
            return true;
        }

        /// <summary>ブレンド中の遷移先を含め、実際の再生時刻を取得します。</summary>
        /// <param name="normalizedTime">対象Stateの正規化時刻。</param>
        /// <param name="error">監視失敗の理由。</param>
        /// <returns>開始待ち・再生中・完了・失敗のいずれか。</returns>
        public Status Poll(out float normalizedTime, out string error)
        {
            normalizedTime = 0f;
            error = string.Empty;

            // Animatorの無効化やレイヤー変更を検出します。
            if (m_animator == null || !m_animator.isActiveAndEnabled ||
                m_animator.runtimeAnimatorController == null || m_layer >= m_animator.layerCount)
            {
                error = "監視中のAnimatorが無効になりました。";
                return Status.FAILED;
            }

            // 要求フレームの古いStateInfoは使用しません。
            if (Time.frameCount == m_requestFrame)
            {
                return Status.WAITING;
            }

            // 遷移開始後のブレンド中も、遷移先の時刻から曲線を同期します。
            bool inTransition = m_animator.IsInTransition(m_layer);
            AnimatorStateInfo state = inTransition
                ? m_animator.GetNextAnimatorStateInfo(m_layer)
                : m_animator.GetCurrentAnimatorStateInfo(m_layer);
            bool matches = MatchesState(state, m_identifier);
            TraceTransition(inTransition);

            if (!m_entered)
            {
                // 同じStateの場合は自己遷移の開始か、再生時刻のリセットを待ちます。
                if (!IsNewEntry(matches, inTransition && !m_sourceWasNext,
                    m_sourceMatches, state.normalizedTime, m_sourceTime))
                {
                    return Status.WAITING;
                }

                // 初めて観測した実Stateを記録します。
                m_entered = true;
                m_observedHash = state.fullPathHash;
                m_lastTime = 0f;
                m_animator.ResetTrigger(m_trigger);
                m_diagnostic?.Invoke($"State開始確認 / ResetTrigger({m_trigger}): {DescribeAnimator(m_animator, m_layer)}");
            }
            else if (!matches || state.fullPathHash != m_observedHash)
            {
                error = $"監視State ({m_identifier}) の途中で別Stateへ遷移しました。";
                return Status.FAILED;
            }

            // 区間は1周分の非ループClipです。勝手な反復や時刻逆行を検出します。
            normalizedTime = state.normalizedTime;
            if (state.loop || float.IsNaN(normalizedTime) || float.IsInfinity(normalizedTime) ||
                normalizedTime < 0f || normalizedTime < m_lastTime - TIME_EPSILON)
            {
                error = $"監視State ({m_identifier}) のLoop Time・再生時刻・自動遷移を確認してください。";
                return Status.FAILED;
            }

            // 遷移中に末端へ到達しても、ブレンド完了まで次の要求を待ちます。
            m_lastTime = normalizedTime;
            return !inTransition && normalizedTime >= END_TIME ? Status.COMPLETED : Status.PLAYING;
        }

        /// <summary>現在の再生要求に対応するアニメーションイベントか確認します。</summary>
        /// <param name="state">イベントを発行したState情報。</param>
        /// <returns>true：今回の区間からのイベントです。false：別区間または旧再生です。</returns>
        public bool AcceptsEvent(AnimatorStateInfo state)
        {
            if (m_animator == null || m_layer >= m_animator.layerCount ||
                !MatchesState(state, m_identifier) || state.loop ||
                float.IsNaN(state.normalizedTime) || float.IsInfinity(state.normalizedTime))
            {
                return false;
            }

            // 別レイヤーの同名Stateからのイベントを除外します。
            var current = m_animator.GetCurrentAnimatorStateInfo(m_layer);
            bool sameLayer = current.fullPathHash == state.fullPathHash ||
                (m_animator.IsInTransition(m_layer) &&
                m_animator.GetNextAnimatorStateInfo(m_layer).fullPathHash == state.fullPathHash);
            if (!sameLayer)
            {
                return false;
            }

            // 完了した旧クリップのブレンド残留イベントを除外します。
            if (state.normalizedTime >= END_TIME && m_sourceMatches)
            {
                return false;
            }

            // 自己遷移を要求しただけの状態では旧クリップのイベントを受理しません。
            if (!m_entered && m_sourceMatches && state.normalizedTime >= m_sourceTime - TIME_EPSILON)
            {
                return false;
            }

            // 遷移先の最初のフレームで発生したイベントも受理できます。
            return !m_entered || state.fullPathHash == m_observedHash;
        }

        /// <summary>要求後の観測が旧再生ではなく新しいStateの開始か判定します。</summary>
        /// <param name="matches">観測Stateが要求先と一致するか。</param>
        /// <param name="newTransition">新しく要求先へのTransitionが開始したか。</param>
        /// <param name="sourceMatches">要求前から対象Stateが再生されていたか。</param>
        /// <param name="time">観測した正規化時刻。</param>
        /// <param name="sourceTime">要求前の正規化時刻。</param>
        /// <returns>true：新しい開始を観測しました。false：開始を待つ必要があります。</returns>
        public static bool IsNewEntry(bool matches, bool newTransition, bool sourceMatches, float time, float sourceTime)
        {
            return matches && (newTransition || !sourceMatches || time < sourceTime - TIME_EPSILON);
        }

        /// <summary>Animatorの実状態と遷移情報を診断用に取得します。</summary>
        /// <param name="animator">対象Animator。</param>
        /// <param name="layer">監視レイヤー。</param>
        /// <returns>現State・次State・遷移情報。</returns>
        public static string DescribeAnimator(Animator animator, int layer)
        {
            if (animator == null || !animator.isActiveAndEnabled || animator.runtimeAnimatorController == null ||
                layer < 0 || layer >= animator.layerCount) return "Animator監視不可";

            // HashをEditor側で記録したStateの一覧と照合できます。
            var current = animator.GetCurrentAnimatorStateInfo(layer);
            string detail = $"Layer={layer}, CurrentHash={current.fullPathHash}, ShortHash={current.shortNameHash}, " +
                $"TagHash={current.tagHash}, Time={current.normalizedTime:F3}, Loop={current.loop}, " +
                $"Speed={animator.speed:F3}, UpdateMode={animator.updateMode}, Culling={animator.cullingMode}";
            if (animator.IsInTransition(layer))
            {
                var next = animator.GetNextAnimatorStateInfo(layer);
                var transition = animator.GetAnimatorTransitionInfo(layer);
                detail += $", NextHash={next.fullPathHash}, NextTagHash={next.tagHash}, NextTime={next.normalizedTime:F3}, " +
                    $"TransitionHash={transition.fullPathHash}, AnyState={transition.anyState}, " +
                    $"TransitionTime={transition.normalizedTime:F3}, Duration={transition.duration:F3}";
            }

            return detail;
        }

        /// <summary>遷移の開始・終了・変更だけを通知します。</summary>
        /// <param name="inTransition">遷移中か。</param>
        private void TraceTransition(bool inTransition)
        {
            if (m_diagnostic == null) return;

            int current = m_animator.GetCurrentAnimatorStateInfo(m_layer).fullPathHash;
            int next = inTransition ? m_animator.GetNextAnimatorStateInfo(m_layer).fullPathHash : 0;
            int hash = inTransition ? m_animator.GetAnimatorTransitionInfo(m_layer).fullPathHash : 0;
            if (current == m_lastCurrentHash && next == m_lastNextHash &&
                hash == m_lastTransitionHash && inTransition == m_wasTransitioning) return;

            // 毎フレームではなく変化時だけに限定します。
            m_lastCurrentHash = current;
            m_lastNextHash = next;
            m_lastTransitionHash = hash;
            m_wasTransitioning = inTransition;
            m_diagnostic.Invoke($"Animator遷移変化: {DescribeAnimator(m_animator, m_layer)}");
        }

        /// <summary>自分が発行した未消費のTriggerと監視情報を解除します。</summary>
        public void Cancel()
        {
            // 割り込み後に古いTriggerが発火しないよう解除します。
            if (m_animator != null && HasParameter(m_animator, m_trigger, AnimatorControllerParameterType.Trigger))
            {
                m_animator.ResetTrigger(m_trigger);
                m_diagnostic?.Invoke($"Cancel / ResetTrigger({m_trigger}): {DescribeAnimator(m_animator, m_layer)}");
            }

            // 再生の強制終了や姿勢の変更は呼び出し元に委ねます。
            m_animator = null;
            m_trigger = null;
            m_identifier = null;
            m_sourceMatches = false;
            m_sourceWasNext = false;
            m_entered = false;
            m_observedHash = 0;
            m_lastTime = 0f;
            m_diagnostic = null;
            m_lastTransitionHash = 0;
            m_lastCurrentHash = 0;
            m_lastNextHash = 0;
            m_wasTransitioning = false;
        }
    }
}

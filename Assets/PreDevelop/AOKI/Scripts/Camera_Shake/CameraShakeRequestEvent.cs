using System;
using UnityEngine;

namespace CameraShakeSystem
{
    /// <summary>
    /// イベント経由でカメラ振動を要求するためのアセットです。
    /// </summary>
    [CreateAssetMenu(fileName = "CameraShakeRequestEvent", menuName = "Camera Shake/Request Event")]
    public sealed class CameraShakeRequestEvent : ScriptableObject
    {
        /// <summary>振動要求が発行された際に通知されるイベント。</summary>
        public event Action<CameraShakeRequest> OnRequested;

        /// <summary>
        /// 振動リクエストを発行します。
        /// </summary>
        /// <param name="request">再生リクエスト情報。</param>
        public void Raise(CameraShakeRequest request)
        {
            OnRequested?.Invoke(request);
        }
    }
}
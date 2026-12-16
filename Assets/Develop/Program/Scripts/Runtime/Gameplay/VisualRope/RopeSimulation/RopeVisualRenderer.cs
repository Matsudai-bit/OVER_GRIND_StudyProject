// RopeVisualRenderer.cs
// Visual Rope / Unity 6.3

using UnityEngine;

/// <summary>ロープの中心線を描画するコンポーネントの共通基底です。</summary>
public abstract class RopeVisualRenderer : MonoBehaviour
{
    /// <summary>中心線座標からロープを描画します。</summary>
    /// <param name="positions">ワールド座標の中心線。呼び出し側が所有します。</param>
    /// <param name="radius">描画半径（m）。</param>
    public abstract void Draw(Vector3[] positions, float radius);

    /// <summary>描画を消去します。</summary>
    public abstract void Clear();
}

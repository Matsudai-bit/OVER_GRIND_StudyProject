/// <summary>
/// IK の解決モードを定義します。
/// </summary>
public enum IkSolveMode
{
    /// <summary>
    /// 先端の位置をターゲット位置へ追従させます。
    /// </summary>
    IK_MODE_POSITION,

    /// <summary>
    /// 先端の指定ローカル軸をターゲット位置へ向けます。
    /// </summary>
    IK_MODE_AIM
}
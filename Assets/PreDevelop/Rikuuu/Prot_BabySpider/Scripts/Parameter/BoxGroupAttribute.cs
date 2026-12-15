using System;

/// <summary>
/// 次のBoxGroupが現れるまでの項目をInspectorで1つの枠にまとめる。
/// </summary>
[AttributeUsage(AttributeTargets.Field)]
public class BoxGroupAttribute : Attribute
{
    // 枠のタイトル
    public readonly string GroupName;

    public BoxGroupAttribute(string groupName)
    {
        GroupName = groupName;
    }
}
using System;

/// <summary>P2地上行動の詳細診断カテゴリ。基本の行動ログとは独立します。</summary>
[Flags]
public enum S2P2GroundDiagnosticCategory
{
    NONE = 0,
    ANIMATOR = 1 << 0,
    IDLE = 1 << 1,
    FOOTPRINT = 1 << 2,
    MOTION = 1 << 3,
    ATTACK_EVENT = 1 << 4,
    SHOCKWAVE = 1 << 5,
    SETTINGS = 1 << 6,
    ALL = ANIMATOR | IDLE | FOOTPRINT | MOTION | ATTACK_EVENT | SHOCKWAVE | SETTINGS
}

using UnityEditor;
using UnityEngine;

/// <summary>PlayerとBossの実行時データウィンドウで共通の見た目を描画します。</summary>
public static class CharacterDebugLiveGui
{
    /// <summary>データの種類ごとの色です。</summary>
    public static readonly Color STATE_COLOR = new Color(0.31f, 0.55f, 0.88f);
    public static readonly Color MOVE_COLOR = new Color(0.16f, 0.66f, 0.65f);
    public static readonly Color CHARGE_COLOR = new Color(0.84f, 0.63f, 0.20f);
    public static readonly Color ATTACK_COLOR = new Color(0.87f, 0.42f, 0.25f);
    public static readonly Color HEALTH_COLOR = new Color(0.75f, 0.37f, 0.48f);
    public static readonly Color SOURCE_COLOR = new Color(0.48f, 0.54f, 0.62f);

    private static GUIStyle s_titleStyle;
    private static GUIStyle s_subtitleStyle;
    private static GUIStyle s_sectionStyle;
    private static GUIStyle s_nameStyle;
    private static GUIStyle s_valueStyle;
    private static GUIStyle s_statusStyle;

    /// <summary>ウィンドウの目的と使い方を最上部に表示します。</summary>
    public static void DrawHeader(string title, string subtitle, Color accent)
    {
        EnsureStyles();
        Rect rect = GUILayoutUtility.GetRect(0f, 59f, GUILayout.ExpandWidth(true));
        EditorGUI.DrawRect(rect, new Color(accent.r * 0.35f, accent.g * 0.35f, accent.b * 0.35f, 0.9f));
        EditorGUI.DrawRect(new Rect(rect.x, rect.y, 5f, rect.height), accent);
        GUI.Label(new Rect(rect.x + 13f, rect.y + 7f, rect.width - 22f, 26f), title, s_titleStyle);
        GUI.Label(new Rect(rect.x + 13f, rect.y + 33f, rect.width - 22f, 20f), subtitle, s_subtitleStyle);
        EditorGUILayout.Space(5f);
    }

    /// <summary>Play状態と対象の検出結果を色付きで表示します。</summary>
    public static void DrawStatus(string message, bool isLive, bool isWarning)
    {
        EnsureStyles();
        Color background = isWarning ? new Color(0.52f, 0.30f, 0.13f, 0.3f) :
            isLive ? new Color(0.15f, 0.49f, 0.30f, 0.27f) : new Color(0.31f, 0.39f, 0.51f, 0.25f);
        Rect rect = GUILayoutUtility.GetRect(0f, 27f, GUILayout.ExpandWidth(true));
        EditorGUI.DrawRect(rect, background);
        GUI.Label(new Rect(rect.x + 9f, rect.y + 3f, rect.width - 18f, 21f), message, s_statusStyle);
        EditorGUILayout.Space(4f);
    }

    /// <summary>状態・移動・攻撃などの区分見出しを描画します。</summary>
    public static void DrawSection(string title, Color accent)
    {
        EnsureStyles();
        EditorGUILayout.Space(6f);
        Rect rect = GUILayoutUtility.GetRect(0f, 26f, GUILayout.ExpandWidth(true));
        EditorGUI.DrawRect(rect, new Color(accent.r, accent.g, accent.b, 0.24f));
        EditorGUI.DrawRect(new Rect(rect.x, rect.y, 4f, rect.height), accent);
        GUI.Label(new Rect(rect.x + 10f, rect.y + 3f, rect.width - 16f, 20f), title, s_sectionStyle);
    }

    /// <summary>色付きの折りたたみ見出しを描画します。</summary>
    public static bool DrawFoldoutSection(bool expanded, string title, Color accent)
    {
        EditorGUILayout.Space(6f);
        Rect rect = GUILayoutUtility.GetRect(0f, 25f, GUILayout.ExpandWidth(true));
        EditorGUI.DrawRect(rect, new Color(accent.r, accent.g, accent.b, 0.2f));
        EditorGUI.DrawRect(new Rect(rect.x, rect.y, 4f, rect.height), accent);
        return EditorGUI.Foldout(new Rect(rect.x + 7f, rect.y + 3f, rect.width - 12f, 19f),
            expanded, title, true);
    }

    /// <summary>項目名と現在値を読みやすい一組として描画します。</summary>
    public static void DrawValue(string label, string value, string tooltip = null)
    {
        EnsureStyles();
        using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
        {
            GUILayout.Label(new GUIContent(label, tooltip), s_nameStyle, GUILayout.Width(178f));
            GUILayout.Label(value, s_valueStyle, GUILayout.ExpandWidth(true));
        }
    }

    /// <summary>Scriptやアセットの出所を目立ちすぎない文字で表示します。</summary>
    public static void DrawSource(string source)
    {
        GUILayout.Label(source, EditorStyles.wordWrappedMiniLabel);
    }

    /// <summary>表示に必要な文字スタイルを用意します。</summary>
    private static void EnsureStyles()
    {
        if (s_titleStyle != null) return;
        s_titleStyle = new GUIStyle(EditorStyles.boldLabel) { fontSize = 16 };
        s_titleStyle.normal.textColor = Color.white;
        s_subtitleStyle = new GUIStyle(EditorStyles.miniLabel);
        s_subtitleStyle.normal.textColor = new Color(0.88f, 0.92f, 1f);
        s_sectionStyle = new GUIStyle(EditorStyles.boldLabel);
        s_sectionStyle.normal.textColor = EditorGUIUtility.isProSkin ? Color.white : new Color(0.08f, 0.12f, 0.18f);
        s_nameStyle = new GUIStyle(EditorStyles.label) { wordWrap = true };
        s_valueStyle = new GUIStyle(EditorStyles.boldLabel) { wordWrap = true };
        s_valueStyle.normal.textColor = EditorGUIUtility.isProSkin
            ? new Color(0.58f, 0.95f, 0.73f) : new Color(0.08f, 0.39f, 0.22f);
        s_statusStyle = new GUIStyle(EditorStyles.label) { fontStyle = FontStyle.Bold };
    }
}

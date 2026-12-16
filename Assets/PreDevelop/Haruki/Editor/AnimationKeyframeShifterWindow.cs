using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Animationウィンドウで選択中のキーフレームを相対的に移動させるエディタ拡張ウィンドウ。
/// </summary>
public class AnimationKeyframeShifterWindow : EditorWindow
{
    /// <summary>
    /// ウィンドウのタイトル名。
    /// </summary>
    private const string WINDOW_TITLE = "Keyframe Shifter";

    /// <summary>
    /// メニューアイテムのパス。
    /// </summary>
    private const string MENU_ITEM_PATH = "Tools/Animation Keyframe Shifter";

    /// <summary>
    /// デフォルトの移動フレーム数。
    /// </summary>
    private const int DEFAULT_SHIFT_FRAMES = 1;

    /// <summary>
    /// デフォルトの移動秒数。
    /// </summary>
    private const float DEFAULT_SHIFT_SECONDS = 0.1f;

    /// <summary>
    /// 1秒あたりの最小フレームレート制限値。
    /// </summary>
    private const float MIN_FRAME_RATE = 1.0f;

    /// <summary>
    /// 時間比較時の許容誤差（およそ0.1ミリ秒）。
    /// </summary>
    private const float TIME_COMPARISON_TOLERANCE = 0.0001f;

    /// <summary>
    /// キーフレームの移動単位を表す列挙型。
    /// </summary>
    public enum ShiftUnitType
    {
        SHIFT_BY_FRAMES,
        SHIFT_BY_SECONDS
    }

    /// <summary>
    /// 現在の移動単位。
    /// </summary>
    private ShiftUnitType m_shiftUnit = ShiftUnitType.SHIFT_BY_FRAMES;

    /// <summary>
    /// 移動させるフレーム数。
    /// </summary>
    private int m_shiftFrames = DEFAULT_SHIFT_FRAMES;

    /// <summary>
    /// 移動させる秒数。
    /// </summary>
    private float m_shiftSeconds = DEFAULT_SHIFT_SECONDS;

    /// <summary>
    /// 選択されたキーフレームの情報を一時保持する構造体。
    /// </summary>
    private struct SelectedKeyframeData
    {
        /// <summary>
        /// 対象のアニメーションクリップ。
        /// </summary>
        public AnimationClip targetClip;

        /// <summary>
        /// 対象のカーブバインディング。
        /// </summary>
        public EditorCurveBinding curveBinding;

        /// <summary>
        /// 移動前のキーフレーム時間。
        /// </summary>
        public float originalTime;

        /// <summary>
        /// オブジェクト参照キーフレームかどうか。
        /// </summary>
        public bool isObjectReference;
    }

    /// <summary>
    /// メニューからウィンドウを開きます。
    /// </summary>
    [MenuItem(MENU_ITEM_PATH)]
    public static void OpenWindow()
    {
        AnimationKeyframeShifterWindow window = GetWindow<AnimationKeyframeShifterWindow>(WINDOW_TITLE);
        window.minSize = new Vector2(300.0f, 160.0f);
        window.Show();
    }

    /// <summary>
    /// エディタウィンドウのGUIを描画します。
    /// </summary>
    private void OnGUI()
    {
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("キーフレーム相対移動設定", EditorStyles.boldLabel);
        EditorGUILayout.Space();

        // 移動単位の選択UIを描画
        m_shiftUnit = (ShiftUnitType)EditorGUILayout.EnumPopup("移動単位", m_shiftUnit);

        // 選択された単位に応じた入力フィールドを描画
        if (m_shiftUnit == ShiftUnitType.SHIFT_BY_FRAMES)
        {
            m_shiftFrames = EditorGUILayout.IntField("移動フレーム数", m_shiftFrames);
        }
        else
        {
            m_shiftSeconds = EditorGUILayout.FloatField("移動秒数", m_shiftSeconds);
        }

        EditorGUILayout.Space();

        // 実行ボタンの描画
        if (GUILayout.Button("選択したキーフレームをずらす", GUILayout.Height(32.0f)))
        {
            ShiftSelectedKeyframes();
        }
    }

    /// <summary>
    /// Animationウィンドウで選択されているキーフレームを移動させます。
    /// </summary>
    private void ShiftSelectedKeyframes()
    {
        // 開いているAnimationWindowのインスタンスを取得
        EditorWindow animWindow = GetOpenAnimationWindow();
        if (animWindow == null)
        {
            EditorUtility.DisplayDialog("エラー", "Animationウィンドウが開かれていません。", "OK");
            return;
        }

        // 内部のAnimationWindowStateを取得
        object animWindowState = GetAnimationWindowState(animWindow);
        if (animWindowState == null)
        {
            EditorUtility.DisplayDialog("エラー", "Animationウィンドウの状態を取得できませんでした。", "OK");
            return;
        }

        // 現在アクティブなAnimationClipを取得
        AnimationClip activeClip = GetActiveAnimationClip(animWindowState);
        if (activeClip == null)
        {
            EditorUtility.DisplayDialog("エラー", "編集中のAnimationClipが見つかりません。", "OK");
            return;
        }

        // 選択中のキーフレーム一覧を抽出
        List<SelectedKeyframeData> selectedKeys = ExtractSelectedKeyframes(animWindowState, activeClip);
        if (selectedKeys.Count == 0)
        {
            EditorUtility.DisplayDialog("確認", "選択されているキーフレームがありません。\nAnimationウィンドウ上でキーフレームを選択してください。", "OK");
            return;
        }

        // 移動時間（秒）を算出
        float timeOffset = CalculateTimeOffset(activeClip.frameRate);
        if (Mathf.Approximately(timeOffset, 0.0f))
        {
            return;
        }

        // キーフレームの移動処理と再選択処理を実行
        ApplyKeyframeShift(selectedKeys, timeOffset, animWindowState);

        // Animationウィンドウの表示を更新
        animWindow.Repaint();
    }

    /// <summary>
    /// 現在開いているAnimationWindowのインスタンスを取得します。
    /// </summary>
    /// <returns>AnimationWindowのインスタンス。見つからない場合はnull。</returns>
    private EditorWindow GetOpenAnimationWindow()
    {
        Type animWindowType = Type.GetType("UnityEditor.AnimationWindow,UnityEditor");
        if (animWindowType == null)
        {
            return null;
        }

        UnityEngine.Object[] windows = Resources.FindObjectsOfTypeAll(animWindowType);
        if (windows != null && windows.Length > 0)
        {
            return windows[0] as EditorWindow;
        }

        return null;
    }

    /// <summary>
    /// AnimationWindowから内部のAnimationWindowStateオブジェクトを取得します。
    /// </summary>
    /// <param name="animWindow">対象のAnimationWindow。</param>
    /// <returns>AnimationWindowStateオブジェクト。失敗時はnull。</returns>
    private object GetAnimationWindowState(EditorWindow animWindow)
    {
        BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        // AnimationWindowからAnimEditorを取得
        PropertyInfo animEditorProp = animWindow.GetType().GetProperty("animEditor", flags);
        object animEditor = null;

        if (animEditorProp != null)
        {
            animEditor = animEditorProp.GetValue(animWindow, null);
        }
        else
        {
            FieldInfo animEditorField = animWindow.GetType().GetField("m_AnimEditor", flags);
            if (animEditorField != null)
            {
                animEditor = animEditorField.GetValue(animWindow);
            }
        }

        if (animEditor == null)
        {
            return null;
        }

        // AnimEditorからAnimationWindowStateを取得
        PropertyInfo stateProp = animEditor.GetType().GetProperty("state", flags);
        if (stateProp != null)
        {
            return stateProp.GetValue(animEditor, null);
        }

        FieldInfo stateField = animEditor.GetType().GetField("m_State", flags);
        if (stateField != null)
        {
            return stateField.GetValue(animEditor);
        }

        return null;
    }

    /// <summary>
    /// AnimationWindowStateから現在アクティブなAnimationClipを取得します。
    /// </summary>
    /// <param name="animWindowState">AnimationWindowStateオブジェクト。</param>
    /// <returns>現在アクティブなAnimationClip。</returns>
    private AnimationClip GetActiveAnimationClip(object animWindowState)
    {
        BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        PropertyInfo activeClipProp = animWindowState.GetType().GetProperty("activeAnimationClip", flags);
        if (activeClipProp != null)
        {
            return activeClipProp.GetValue(animWindowState, null) as AnimationClip;
        }

        return null;
    }

    /// <summary>
    /// AnimationWindowStateから選択されているキーフレームのデータを抽出します。
    /// </summary>
    /// <param name="animWindowState">AnimationWindowStateオブジェクト。</param>
    /// <param name="fallbackClip">キーからクリップが取得できない場合の予備クリップ。</param>
    /// <returns>選択されているキーフレーム情報のリスト。</returns>
    private List<SelectedKeyframeData> ExtractSelectedKeyframes(object animWindowState, AnimationClip fallbackClip)
    {
        List<SelectedKeyframeData> resultList = new List<SelectedKeyframeData>();
        BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        // selectedKeysプロパティから選択中のキー一覧を取得
        PropertyInfo selectedKeysProp = animWindowState.GetType().GetProperty("selectedKeys", flags);
        if (selectedKeysProp == null)
        {
            return resultList;
        }

        IEnumerable selectedKeysEnumerable = selectedKeysProp.GetValue(animWindowState, null) as IEnumerable;
        if (selectedKeysEnumerable == null)
        {
            return resultList;
        }

        // 各キーフレームからカーブ情報と時間を抽出
        foreach (object keyObj in selectedKeysEnumerable)
        {
            if (keyObj == null)
            {
                continue;
            }

            Type keyType = keyObj.GetType();
            PropertyInfo timeProp = keyType.GetProperty("time", flags);
            PropertyInfo curveProp = keyType.GetProperty("curve", flags);

            if (timeProp == null || curveProp == null)
            {
                continue;
            }

            float keyTime = (float)timeProp.GetValue(keyObj, null);
            object curveObj = curveProp.GetValue(keyObj, null);
            if (curveObj == null)
            {
                continue;
            }

            Type curveType = curveObj.GetType();
            PropertyInfo bindingProp = curveType.GetProperty("binding", flags);
            PropertyInfo clipProp = curveType.GetProperty("clip", flags);
            PropertyInfo isPptrProp = curveType.GetProperty("isPPtrCurve", flags);

            if (bindingProp == null)
            {
                continue;
            }

            EditorCurveBinding binding = (EditorCurveBinding)bindingProp.GetValue(curveObj, null);
            AnimationClip clip = (clipProp != null) ? (clipProp.GetValue(curveObj, null) as AnimationClip) : fallbackClip;
            if (clip == null)
            {
                clip = fallbackClip;
            }

            bool isObjectRef = (isPptrProp != null) && (bool)isPptrProp.GetValue(curveObj, null);

            SelectedKeyframeData data = new SelectedKeyframeData
            {
                targetClip = clip,
                curveBinding = binding,
                originalTime = keyTime,
                isObjectReference = isObjectRef
            };

            resultList.Add(data);
        }

        return resultList;
    }

    /// <summary>
    /// 設定された単位と値から移動時間（秒）を計算します。
    /// </summary>
    /// <param name="frameRate">対象クリップのフレームレート。</param>
    /// <returns>移動させる時間（秒）。</returns>
    private float CalculateTimeOffset(float frameRate)
    {
        if (m_shiftUnit == ShiftUnitType.SHIFT_BY_FRAMES)
        {
            float safeFrameRate = Mathf.Max(frameRate, MIN_FRAME_RATE);
            return m_shiftFrames / safeFrameRate;
        }

        return m_shiftSeconds;
    }

    /// <summary>
    /// 抽出されたキーフレームを指定時間分ずらし、クリップへ反映および再選択を行います。
    /// </summary>
    /// <param name="selectedKeys">選択されたキーフレームのリスト。</param>
    /// <param name="timeOffset">ずらす時間（秒）。</param>
    /// <param name="animWindowState">AnimationWindowStateオブジェクト。</param>
    private void ApplyKeyframeShift(List<SelectedKeyframeData> selectedKeys, float timeOffset, object animWindowState)
    {
        // カーブごとに選択されたキーの時間をグループ化するための辞書
        Dictionary<(AnimationClip, EditorCurveBinding, bool), List<float>> groupedKeys =
            new Dictionary<(AnimationClip, EditorCurveBinding, bool), List<float>>();

        // Undo登録用に対象クリップを収集
        HashSet<AnimationClip> affectedClips = new HashSet<AnimationClip>();

        foreach (SelectedKeyframeData keyData in selectedKeys)
        {
            affectedClips.Add(keyData.targetClip);
            var groupKey = (keyData.targetClip, keyData.curveBinding, keyData.isObjectReference);

            if (!groupedKeys.TryGetValue(groupKey, out List<float> timeList))
            {
                timeList = new List<float>();
                groupedKeys[groupKey] = timeList;
            }

            timeList.Add(keyData.originalTime);
        }

        // Undo履歴に登録
        foreach (AnimationClip clip in affectedClips)
        {
            Undo.RecordObject(clip, "Shift Selected Keyframes");
        }

        // 再選択用に移動後のキー情報を記録するリスト
        List<SelectedKeyframeData> shiftedKeyRecords = new List<SelectedKeyframeData>();

        // カーブ単位でキーフレームの時間を更新
        foreach (var pair in groupedKeys)
        {
            AnimationClip clip = pair.Key.Item1;
            EditorCurveBinding binding = pair.Key.Item2;
            bool isObjectRef = pair.Key.Item3;
            List<float> targetTimes = pair.Value;

            if (isObjectRef)
            {
                ShiftObjectReferenceCurve(clip, binding, targetTimes, timeOffset, shiftedKeyRecords);
            }
            else
            {
                ShiftFloatCurve(clip, binding, targetTimes, timeOffset, shiftedKeyRecords);
            }
        }

        // Animationウィンドウの内部キャッシュを更新し、移動後のキーフレームを再選択
        RefreshSelectionAfterShift(animWindowState, shiftedKeyRecords);
    }

    /// <summary>
    /// 通常のFloatカーブのキーフレームを移動させます。
    /// </summary>
    /// <param name="clip">対象のAnimationClip。</param>
    /// <param name="binding">対象のカーブバインディング。</param>
    /// <param name="targetTimes">移動対象となるキーの元時間のリスト。</param>
    /// <param name="timeOffset">移動させる時間（秒）。</param>
    /// <param name="shiftedRecords">移動後のキー情報を格納するリスト。</param>
    private void ShiftFloatCurve(
        AnimationClip clip,
        EditorCurveBinding binding,
        List<float> targetTimes,
        float timeOffset,
        List<SelectedKeyframeData> shiftedRecords)
    {
        AnimationCurve curve = AnimationUtility.GetEditorCurve(clip, binding);
        if (curve == null)
        {
            return;
        }

        Keyframe[] keys = curve.keys;
        for (int i = 0; i < keys.Length; i++)
        {
            if (IsTimeInTargetList(keys[i].time, targetTimes))
            {
                // 0秒未満にならないように移動後の時間を制限
                float newTime = Mathf.Max(0.0f, keys[i].time + timeOffset);
                keys[i].time = newTime;

                shiftedRecords.Add(new SelectedKeyframeData
                {
                    targetClip = clip,
                    curveBinding = binding,
                    originalTime = newTime,
                    isObjectReference = false
                });
            }
        }

        curve.keys = keys;
        AnimationUtility.SetEditorCurve(clip, binding, curve);
    }

    /// <summary>
    /// Spriteなどのオブジェクト参照カーブのキーフレームを移動させます。
    /// </summary>
    /// <param name="clip">対象のAnimationClip。</param>
    /// <param name="binding">対象のカーブバインディング。</param>
    /// <param name="targetTimes">移動対象となるキーの元時間のリスト。</param>
    /// <param name="timeOffset">移動させる時間（秒）。</param>
    /// <param name="shiftedRecords">移動後のキー情報を格納するリスト。</param>
    private void ShiftObjectReferenceCurve(
        AnimationClip clip,
        EditorCurveBinding binding,
        List<float> targetTimes,
        float timeOffset,
        List<SelectedKeyframeData> shiftedRecords)
    {
        ObjectReferenceKeyframe[] keys = AnimationUtility.GetObjectReferenceCurve(clip, binding);
        if (keys == null)
        {
            return;
        }

        for (int i = 0; i < keys.Length; i++)
        {
            if (IsTimeInTargetList(keys[i].time, targetTimes))
            {
                // 0秒未満にならないように移動後の時間を制限
                float newTime = Mathf.Max(0.0f, keys[i].time + timeOffset);
                keys[i].time = newTime;

                shiftedRecords.Add(new SelectedKeyframeData
                {
                    targetClip = clip,
                    curveBinding = binding,
                    originalTime = newTime,
                    isObjectReference = true
                });
            }
        }

        // オブジェクト参照キーフレームは時間順にソートしてから適用
        Array.Sort(keys, (a, b) => a.time.CompareTo(b.time));
        AnimationUtility.SetObjectReferenceCurve(clip, binding, keys);
    }

    /// <summary>
    /// 指定した時間が対象時間リストに含まれているかを判定します。
    /// </summary>
    /// <param name="time">判定する時間。</param>
    /// <param name="targetTimes">対象時間のリスト。</param>
    /// <returns>
    /// true：リストに含まれています。
    /// false：リストに含まれていません。
    /// </returns>
    private bool IsTimeInTargetList(float time, List<float> targetTimes)
    {
        for (int i = 0; i < targetTimes.Count; i++)
        {
            if (Mathf.Abs(time - targetTimes[i]) <= TIME_COMPARISON_TOLERANCE)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// キー移動後にAnimationWindowのキャッシュを更新し、移動したキーを再選択状態にします。
    /// </summary>
    /// <param name="animWindowState">AnimationWindowStateオブジェクト。</param>
    /// <param name="shiftedRecords">移動後のキー情報リスト。</param>
    private void RefreshSelectionAfterShift(object animWindowState, List<SelectedKeyframeData> shiftedRecords)
    {
        Type stateType = animWindowState.GetType();
        BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        // AnimationWindowのカーブキャッシュを再構築させる
        MethodInfo forceRefreshMethod = stateType.GetMethod("ForceRefresh", flags);
        if (forceRefreshMethod != null)
        {
            forceRefreshMethod.Invoke(animWindowState, null);
        }

        // 現在の選択を一度クリア
        MethodInfo clearSelectionsMethod = stateType.GetMethod("ClearKeySelections", flags);
        if (clearSelectionsMethod != null)
        {
            clearSelectionsMethod.Invoke(animWindowState, null);
        }

        // 全カーブを取得して移動後の時間に一致するキーを再選択
        PropertyInfo allCurvesProp = stateType.GetProperty("allCurves", flags);
        MethodInfo selectKeyMethod = stateType.GetMethod("SelectKey", flags);

        if (allCurvesProp == null || selectKeyMethod == null)
        {
            return;
        }

        IEnumerable allCurves = allCurvesProp.GetValue(animWindowState, null) as IEnumerable;
        if (allCurves == null)
        {
            return;
        }

        foreach (object curveObj in allCurves)
        {
            if (curveObj == null)
            {
                continue;
            }

            Type curveType = curveObj.GetType();
            PropertyInfo bindingProp = curveType.GetProperty("binding", flags);
            PropertyInfo keysProp = curveType.GetProperty("m_Keys", flags) ?? curveType.GetProperty("keys", flags);
            FieldInfo keysField = curveType.GetField("m_Keys", flags);

            if (bindingProp == null)
            {
                continue;
            }

            EditorCurveBinding curveBinding = (EditorCurveBinding)bindingProp.GetValue(curveObj, null);
            IEnumerable curveKeys = null;

            if (keysProp != null)
            {
                curveKeys = keysProp.GetValue(curveObj, null) as IEnumerable;
            }
            else if (keysField != null)
            {
                curveKeys = keysField.GetValue(curveObj) as IEnumerable;
            }

            if (curveKeys == null)
            {
                continue;
            }

            // カーブ内の各キーを走査し、移動後の記録と一致すれば選択状態にする
            foreach (object keyObj in curveKeys)
            {
                if (keyObj == null)
                {
                    continue;
                }

                PropertyInfo timeProp = keyObj.GetType().GetProperty("time", flags);
                if (timeProp == null)
                {
                    continue;
                }

                float keyTime = (float)timeProp.GetValue(keyObj, null);
                if (IsKeyMatchingShiftedRecord(curveBinding, keyTime, shiftedRecords))
                {
                    selectKeyMethod.Invoke(animWindowState, new object[] { keyObj });
                }
            }
        }
    }

    /// <summary>
    /// 指定されたバインディングと時間が、移動後のキー記録と一致するか判定します。
    /// </summary>
    /// <param name="binding">判定するカーブバインディング。</param>
    /// <param name="time">判定するキーの時間。</param>
    /// <param name="shiftedRecords">移動後のキー情報リスト。</param>
    /// <returns>
    /// true：移動後のキーと一致します。
    /// false：移動後のキーと一致しません。
    /// </returns>
    private bool IsKeyMatchingShiftedRecord(
        EditorCurveBinding binding,
        float time,
        List<SelectedKeyframeData> shiftedRecords)
    {
        for (int i = 0; i < shiftedRecords.Count; i++)
        {
            if (shiftedRecords[i].curveBinding.Equals(binding) &&
                Mathf.Abs(shiftedRecords[i].originalTime - time) <= TIME_COMPARISON_TOLERANCE)
            {
                return true;
            }
        }

        return false;
    }
}
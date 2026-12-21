#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 作成したハイトマップとサイズ設定から、ボクセル砂山オブジェクト（MarchingCubesMountain）を生成する静的クラス。
/// </summary>
public static class SandHeightmapVoxelConverter
{
    /// <summary>
    /// ボクセルオブジェクト変換時のパラメータ構造体。
    /// </summary>
    public struct VoxelConvertOptions
    {
        /// <summary>砂山のXZサイズ(m)。</summary>
        public Vector2 m_areaSizeXZ;
        /// <summary>砂山の最大高さ(m)。</summary>
        public float m_maxHeight;
        /// <summary>1mあたりのボクセル密度。</summary>
        public float m_voxelDensity;
        /// <summary>安息角(度)。</summary>
        public float m_reposeAngle;
        /// <summary>生成する砂山へ割り当てるマテリアル（未設定時は元オブジェクトから引き継ぎ）。</summary>
        public Material m_sandMaterial;
        /// <summary>SandEffects コンポーネントも同時に追加するかどうか。</summary>
        public bool m_addSandEffects;
        /// <summary>変換後に元の編集用オブジェクトを非表示にするかどうか。</summary>
        public bool m_hideSourceObject;
        /// <summary>書き出すハイトマップPNGおよびオブジェクトの基準名。</summary>
        public string m_exportFileName;
    }

    // ---- 定数 ----
    private const string MOUNTAIN_COMPONENT_NAME = "MarchingCubesMountain";
    private const string EFFECTS_COMPONENT_NAME = "SandEffects";
    private const string SHAPE_TYPE_HEIGHTMAP_NAME = "HEIGHTMAP_TEXTURE";
    private const float MIN_VOXEL_DENSITY = 1.0f;
    private const float MAX_VOXEL_DENSITY = 20.0f;

    /// <summary>
    /// プロジェクト内に MarchingCubesMountain コンポーネントが存在するか確認します。
    /// </summary>
    /// <returns>
    /// true：変換先のコンポーネントが利用可能です。
    /// false：プロジェクト内に MarchingCubesMountain が見つかりません。
    /// </returns>
    public static bool IsVoxelComponentAvailable()
    {
        return FindMonoBehaviourTypeByName(MOUNTAIN_COMPONENT_NAME) != null;
    }

    /// <summary>
    /// ハイトマップPNGの保存先をユーザーに選択させた上で、同形状・同サイズのボクセル砂山オブジェクトを生成します。
    /// </summary>
    /// <param name="data">変換元のハイトマップデータ。</param>
    /// <param name="sourceObject">シーン上の編集用オブジェクト（位置・回転・スケール・マテリアルの引き継ぎ元）。</param>
    /// <param name="options">変換オプション。</param>
    /// <returns>生成されたボクセル砂山 GameObject。キャンセルや失敗時は null。</returns>
    public static GameObject ConvertToVoxelObject(
        SandHeightmapCanvasData data,
        GameObject sourceObject,
        VoxelConvertOptions options)
    {
        if (data == null)
        {
            return null;
        }

        Type mountainType = FindMonoBehaviourTypeByName(MOUNTAIN_COMPONENT_NAME);
        if (mountainType == null)
        {
            EditorUtility.DisplayDialog(
                "変換先コンポーネントが見つかりません",
                $"プロジェクト内に {MOUNTAIN_COMPONENT_NAME} スクリプトが見つかりませんでした。",
                "OK"
            );
            return null;
        }

        // 1. ハイトマップPNGの保存先をユーザーに選択させて書き出す
        if (!SandHeightmapExporter.ExportHeightmapPng(data, options.m_exportFileName, out Texture2D exportedTexture))
        {
            return null;
        }

        // 2. 元オブジェクトの位置・回転・スケールを反映した最終サイズを算出（Scaleは1,1,1へ正規化）
        Vector3 spawnPos = Vector3.zero;
        Quaternion spawnRot = Quaternion.identity;
        Vector2 finalSizeXZ = new Vector2(Mathf.Max(1f, options.m_areaSizeXZ.x), Mathf.Max(1f, options.m_areaSizeXZ.y));
        float finalMaxHeight = Mathf.Max(0.1f, options.m_maxHeight);

        if (sourceObject != null)
        {
            Transform srcTransform = sourceObject.transform;
            spawnPos = srcTransform.position;
            spawnRot = srcTransform.rotation;

            Vector3 lossyScale = srcTransform.lossyScale;
            finalSizeXZ = new Vector2(
                Mathf.Max(1f, finalSizeXZ.x * Mathf.Abs(lossyScale.x)),
                Mathf.Max(1f, finalSizeXZ.y * Mathf.Abs(lossyScale.z))
            );
            finalMaxHeight = Mathf.Max(0.1f, finalMaxHeight * Mathf.Abs(lossyScale.y));
        }
        else if (SceneView.lastActiveSceneView != null)
        {
            Vector3 pivot = SceneView.lastActiveSceneView.pivot;
            spawnPos = new Vector3(pivot.x, 0f, pivot.z);
        }

        // 3. ボクセル砂山 GameObject を生成
        string baseName = string.IsNullOrWhiteSpace(options.m_exportFileName) ? "SandMountain" : options.m_exportFileName;
        GameObject voxelObject = new GameObject(baseName + "_Voxel");
        Undo.RegisterCreatedObjectUndo(voxelObject, "Convert To Voxel Sand Mountain");

        voxelObject.transform.position = spawnPos;
        voxelObject.transform.rotation = spawnRot;
        voxelObject.transform.localScale = Vector3.one;

        Component mountainComp = Undo.AddComponent(voxelObject, mountainType);
        if (mountainComp == null)
        {
            Undo.DestroyObjectImmediate(voxelObject);
            return null;
        }

        // 4. SerializedObject 経由で MarchingCubesMountain へ形状・サイズ設定を適用
        ApplyMountainProperties(
            mountainComp,
            finalSizeXZ,
            Mathf.Clamp(options.m_voxelDensity, MIN_VOXEL_DENSITY, MAX_VOXEL_DENSITY),
            finalMaxHeight,
            options.m_reposeAngle,
            exportedTexture
        );

        // 5. マテリアルを割り当て
        AssignSandMaterial(voxelObject, sourceObject, options.m_sandMaterial);

        // 6. 必要に応じて SandEffects を追加
        if (options.m_addSandEffects)
        {
            Type effectsType = FindMonoBehaviourTypeByName(EFFECTS_COMPONENT_NAME);
            if (effectsType != null)
            {
                Undo.AddComponent(voxelObject, effectsType);
            }
        }

        // 7. 元の編集用オブジェクトを非表示にする（再編集できるよう削除せず残す）
        if (options.m_hideSourceObject && sourceObject != null)
        {
            Undo.RecordObject(sourceObject, "Hide Sand Heightmap Source Canvas");
            sourceObject.SetActive(false);
        }

        // プレビューメッシュを即座に更新させる
        mountainComp.SendMessage("OnValidate", SendMessageOptions.DontRequireReceiver);
        EditorUtility.SetDirty(voxelObject);
        Selection.activeGameObject = voxelObject;
        SceneView.RepaintAll();

        Debug.Log($"[SandHeightmapCreator] ボクセル砂山オブジェクトを生成しました: {voxelObject.name} "
                  + $"({finalSizeXZ.x:F1}m x {finalSizeXZ.y:F1}m, 高さ {finalMaxHeight:F1}m)");
        return voxelObject;
    }

    // ---- 内部処理 ----
    /// <summary>
    /// SerializedObject を使用して MarchingCubesMountain のシリアライズ項目を設定します。
    /// </summary>
    private static void ApplyMountainProperties(
        Component mountainComponent,
        Vector2 scaleXZ,
        float voxelDensity,
        float mountainHeight,
        float reposeAngle,
        Texture2D heightmapTexture)
    {
        SerializedObject so = new SerializedObject(mountainComponent);

        SetVector2Property(so, "m_scaleXZ", scaleXZ);
        SetFloatProperty(so, "m_voxelDensity", voxelDensity);
        SetFloatProperty(so, "m_mountainHeight", mountainHeight);
        SetFloatProperty(so, "m_reposeAngle", reposeAngle);
        SetObjectProperty(so, "m_initialHeightmap", heightmapTexture);
        SetBoolProperty(so, "m_showEditorPreview", true);

        SerializedProperty shapeProp = so.FindProperty("m_initShapeType");
        if (shapeProp != null && shapeProp.propertyType == SerializedPropertyType.Enum)
        {
            int targetIndex = FindEnumIndex(shapeProp, SHAPE_TYPE_HEIGHTMAP_NAME);
            if (targetIndex >= 0)
            {
                shapeProp.enumValueIndex = targetIndex;
            }
        }

        so.ApplyModifiedPropertiesWithoutUndo();
    }

    /// <summary>
    /// 生成したボクセルオブジェクトの MeshRenderer へマテリアルを割り当てます。
    /// </summary>
    private static void AssignSandMaterial(GameObject voxelObject, GameObject sourceObject, Material specifiedMaterial)
    {
        MeshRenderer targetRenderer = voxelObject.GetComponent<MeshRenderer>();
        if (targetRenderer == null)
        {
            return;
        }

        if (specifiedMaterial != null)
        {
            targetRenderer.sharedMaterial = specifiedMaterial;
            return;
        }

        // 指定がない場合は元オブジェクトに割り当てられたアセットマテリアルを引き継ぐ
        if (sourceObject != null)
        {
            MeshRenderer sourceRenderer = sourceObject.GetComponent<MeshRenderer>();
            if (sourceRenderer != null && sourceRenderer.sharedMaterial != null && EditorUtility.IsPersistent(sourceRenderer.sharedMaterial))
            {
                targetRenderer.sharedMaterial = sourceRenderer.sharedMaterial;
            }
        }
    }

    /// <summary>
    /// TypeCache からクラス名に一致する MonoBehaviour 型を検索します。
    /// </summary>
    private static Type FindMonoBehaviourTypeByName(string typeName)
    {
        var types = TypeCache.GetTypesDerivedFrom<MonoBehaviour>();
        for (int i = 0; i < types.Count; i++)
        {
            if (types[i].Name == typeName)
            {
                return types[i];
            }
        }

        return null;
    }

    /// <summary>
    /// SerializedProperty の Enum 定義から指定名に一致するインデックスを検索します。
    /// </summary>
    private static int FindEnumIndex(SerializedProperty enumProperty, string enumName)
    {
        string[] names = enumProperty.enumNames;
        for (int i = 0; i < names.Length; i++)
        {
            if (names[i] == enumName)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>Vector2 プロパティを安全に設定します。</summary>
    private static void SetVector2Property(SerializedObject so, string propName, Vector2 value)
    {
        SerializedProperty prop = so.FindProperty(propName);
        if (prop != null)
        {
            prop.vector2Value = value;
        }
    }

    /// <summary>float プロパティを安全に設定します。</summary>
    private static void SetFloatProperty(SerializedObject so, string propName, float value)
    {
        SerializedProperty prop = so.FindProperty(propName);
        if (prop != null)
        {
            prop.floatValue = value;
        }
    }

    /// <summary>bool プロパティを安全に設定します。</summary>
    private static void SetBoolProperty(SerializedObject so, string propName, bool value)
    {
        SerializedProperty prop = so.FindProperty(propName);
        if (prop != null)
        {
            prop.boolValue = value;
        }
    }

    /// <summary>Object 参照プロパティを安全に設定します。</summary>
    private static void SetObjectProperty(SerializedObject so, string propName, UnityEngine.Object value)
    {
        SerializedProperty prop = so.FindProperty(propName);
        if (prop != null)
        {
            prop.objectReferenceValue = value;
        }
    }
}
#endif
#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// ハイトマップの PNG 書き出し（TextureImporter 自動設定含む）および既存テクスチャの読み込みを行う静的クラス。
/// </summary>
public static class SandHeightmapExporter
{
    /// <summary>
    /// ハイトマップデータをグレースケール PNG としてプロジェクト内に保存します。
    /// </summary>
    /// <param name="data">書き出すハイトマップデータ。</param>
    /// <param name="defaultFileName">保存ダイアログの初期ファイル名。</param>
    /// <returns>
    /// true：保存に成功しました。
    /// false：キャンセルまたはエラーにより保存されませんでした。
    /// </returns>
    public static bool ExportHeightmapPng(SandHeightmapCanvasData data, string defaultFileName)
    {
        return ExportHeightmapPng(data, defaultFileName, out _);
    }

    /// <summary>
    /// ハイトマップデータをグレースケール PNG としてプロジェクト内に保存し、
    /// インポート済み Texture2D アセットを返します。
    /// </summary>
    /// <param name="data">書き出すハイトマップデータ。</param>
    /// <param name="defaultFileName">保存ダイアログの初期ファイル名。</param>
    /// <param name="exportedTexture">書き出してインポートされた Texture2D アセット。</param>
    /// <returns>
    /// true：保存とインポートに成功しました。
    /// false：キャンセルまたはエラーにより保存されませんでした。
    /// </returns>
    public static bool ExportHeightmapPng(SandHeightmapCanvasData data, string defaultFileName, out Texture2D exportedTexture)
    {
        exportedTexture = null;

        if (data == null)
        {
            return false;
        }

        string safeName = string.IsNullOrWhiteSpace(defaultFileName) ? "SandHeightmap" : defaultFileName;
        string assetPath = EditorUtility.SaveFilePanelInProject(
            "ハイトマップをPNG保存",
            safeName,
            "png",
            "ハイトマップテクスチャの保存先を指定してください。"
        );

        if (string.IsNullOrEmpty(assetPath))
        {
            return false;
        }

        int res = data.Resolution;
        Texture2D exportTex = new Texture2D(res, res, TextureFormat.RGBA32, false, true);
        Color32[] pixels = new Color32[res * res];

        for (int y = 0; y < res; y++)
        {
            for (int x = 0; x < res; x++)
            {
                byte value = (byte)Mathf.RoundToInt(Mathf.Clamp01(data.GetHeight(x, y)) * 255f);
                pixels[y * res + x] = new Color32(value, value, value, 255);
            }
        }

        exportTex.SetPixels32(pixels);
        exportTex.Apply(false);

        byte[] pngBytes = exportTex.EncodeToPNG();
        Object.DestroyImmediate(exportTex);

        File.WriteAllBytes(assetPath, pngBytes);
        AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);

        // ハイトマップ用途に最適な TextureImporter 設定を自動適用
        TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
        if (importer != null)
        {
            importer.textureType = TextureImporterType.Default;
            importer.isReadable = true;
            importer.sRGBTexture = false;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.mipmapEnabled = false;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();
        }

        exportedTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        if (exportedTexture != null)
        {
            EditorGUIUtility.PingObject(exportedTexture);
        }

        Debug.Log($"[SandHeightmapCreator] ハイトマップを書き出しました: {assetPath} ({res}x{res})");
        return exportedTexture != null;
    }

    /// <summary>
    /// 既存の Texture2D を読み込み、ハイトマップデータへ展開します（Read/Write 無効テクスチャにも対応）。
    /// </summary>
    /// <param name="sourceTexture">読み込み元のテクスチャ。</param>
    /// <param name="targetData">反映先のハイトマップデータ。</param>
    /// <returns>
    /// true：読み込みに成功しました。
    /// false：テクスチャが無効です。
    /// </returns>
    public static bool ImportHeightmapTexture(Texture2D sourceTexture, SandHeightmapCanvasData targetData)
    {
        if (sourceTexture == null || targetData == null)
        {
            return false;
        }

        int width = sourceTexture.width;
        int height = sourceTexture.height;
        Color32[] pixels;

        if (sourceTexture.isReadable)
        {
            pixels = sourceTexture.GetPixels32();
        }
        else
        {
            RenderTexture prevActive = RenderTexture.active;
            RenderTexture tempRt = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            Graphics.Blit(sourceTexture, tempRt);

            RenderTexture.active = tempRt;
            Texture2D readableCopy = new Texture2D(width, height, TextureFormat.RGBA32, false, true);
            readableCopy.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            readableCopy.Apply(false);

            pixels = readableCopy.GetPixels32();

            RenderTexture.active = prevActive;
            RenderTexture.ReleaseTemporary(tempRt);
            Object.DestroyImmediate(readableCopy);
        }

        targetData.RecordUndoSnapshot();
        targetData.LoadFromPixels(pixels, width, height);
        return true;
    }
}
#endif
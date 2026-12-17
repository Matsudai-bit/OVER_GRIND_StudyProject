using UnityEditor;
using UnityEngine;

namespace MotionCurves.EditorTools
{
    /// <summary>Motion Curve Editorのツール内マニュアルを表示します。</summary>
    public static class MotionCurveEditorManual
    {
        public static void Draw()
        {
            EditorGUILayout.LabelField("Motion Curve Editor", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("アニメーションの動きに合わせて、外部の移動・回転の6軸を調整します。ボス・敵・ギミックに共通利用できます。\n元Clip、Prefab、Sceneは変更しません。", MessageType.Info);
            Section("基本操作",
                "1. 新規、既存Asset、またはMaya JSONから編集中データを作成。",
                "2. プレビュー用のモデルルートとGeneric Clipを設定。",
                "3. 移動/回転の目標差分を入力（元データを使う場合は基準量を適用）。",
                "4. 再生・一時停止・シーク・コマ送りで確認。",
                "5. 軸を選択し、カーブをクリックしてUnity標準Curve Editorで直接編集。キー編集欄も使用可能。",
                "6. 新規Asset保存、または既存Assetへ適用。編集中データの取消も可能。");
            Section("時間単位",
                "正規化：0〜1。秒：0〜基準秒数。フレーム：0〜基準秒数×FPS（区間先頭が0）。",
                "切替時はキー時刻と接線を変換するため、曲線形状を保持します。",
                "Clip時間を採用するボタンは基準秒数/FPSを更新します。実行時はAnimatorの時刻を使用します。");
            Section("Y値と評価方式",
                "進行度：始端→終端の差が1でなくても再正規化し、指定目標へ到着。",
                "往復変位：途中の上下・左右・回転などを基準振幅×倍率で維持し、端点の追加ドリフトを抑制。",
                "Y=-1〜2は推奨範囲です。範囲外は切り捨てません。「均一縮尺」で形状を保ったまま調整できます。",
                "極端に急な接線、同一時刻キー、進行度の端点差0は不正設定として確認。");
            Section("プレビュー操作",
                "左ドラッグ：視点回転。ホイール：拡大縮小。追従：現在位置を中心に表示。",
                "水色：移動軌跡。白点：現在位置。緑線：前方。グリッド：地面基準。",
                "モデルなしでも軌跡は表示。GenericのTransform/BlendShapeのみサンプルします。",
                "プレビュー専用階層にはゲーム処理、コライダー、Animation Event、Audio等をコピーしません。");
            Section("JSONと座標系",
                "Mayaのローカル移動・回転をサンプル化します。移動はm、回転は度へ変換。",
                "インポート前にXYZの対応軸と符号を指定してください。初期値は同じ軸・同じ符号です。",
                "Unityの回転はQuaternion.Eulerによる相対Euler入力です。Mayaの回転順/FBX軸変換は自動推測しません。");
            Section("エラー・注意事項",
                "赤い警告は保存やプレビューを禁止する入力不備。黄色い警告は確認事項です。",
                "プレビューClipのRoot位置と回転は外部カーブで置き換えます。Humanoid/最適化された隠しボーンは対象外。",
                "実際の当たり判定やNavMesh、足IK、RootMotionとの混在、AnimatorのBlend Treeはこのツールでは検証しません。",
                "編集内容は作業コピーでUndo/Redoが可能です。保存前に既存Assetを変更しません。");
        }

        private static void Section(string title, params string[] lines)
        {
            EditorGUILayout.Space(8f);
            EditorGUILayout.LabelField(title, EditorStyles.boldLabel);
            foreach (string line in lines)
                EditorGUILayout.LabelField("・" + line, EditorStyles.wordWrappedLabel);
        }
    }
}

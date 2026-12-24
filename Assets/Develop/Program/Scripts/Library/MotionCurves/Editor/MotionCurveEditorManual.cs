using OverGrind.EditorUI;
using Tone = OverGrind.EditorUI.EditorUi.Tone;

namespace MotionCurves.EditorTools
{
    /// <summary>Motion Curve Editorの統一配色による操作マニュアルです。</summary>
    public static class MotionCurveEditorManual
    {
        /// <summary>目的と操作、各項目の意味、注意事項をカード別に表示します。</summary>
        public static void Draw()
        {
            // 現在の設定と操作用コントロールを描画します。
            EditorUi.Title("操作マニュアル", "アニメーションに合わせて、外部移動と回転の6軸を調整します。元のClip、Prefab、Sceneは変更しません。");
            EditorUi.ManualSection("基本操作 · 1〜6", Tone.BASIC,
                "1. 新規データ、既存Asset、またはMaya読込タブから作業コピーを用意します。",
                "2. モデルルートとGeneric AnimationClipを指定します。Clip選択中は実際の長さ/FPSを使用します。",
                "3. 移動・回転グループとX/Y/Zを選びます。目標変位 / 往復倍率でゲーム内の目標差分を設定できます。",
                "4. フレームまたは秒に切り替え、再生しながらキーをドラッグ・編集します。",
                "5. 検証タブで設定エラーや推奨範囲を確認します。",
                "6. 新規Asset保存、または既存Assetへ適用。変更取消で作業コピーを破棄できます。");
            EditorUi.ManualSection("時間単位 · カーブ横軸・再生ヘッド", Tone.REFERENCE,
                "フレーム: 0〜Clip長×FPS、秒: 0〜Clip長、正規化: 0〜1。例: 60FPS、2秒のClipは0〜120f。",
                "Clip未選択時はAsset基準時間とFPSを表示・再生基準として使います。",
                "選択Clipの時間/FPSをAssetに反映するボタンを押すまでは、保存用の基準時間は変更されません。",
                "グラフの空白クリック、スライダー、現在フレーム/現在時間入力、前後1fでシーク可能です。",
                "フレームモードではフレームスナップのON/OFFを切り替えられます。OFFまたは秒モードでサブフレームを設定できます。");
            EditorUi.ManualSection("カーブ編集 · 各軸とY値", Tone.DETAIL,
                "移動/回転グループを選択し、X（赤）、Y（緑）、Z（青）で区別します。",
                "グラフ内のキーをドラッグして時刻・Y値を編集。再生中は現在の再生位置を維持し、停止中は選択キーへ移動します。",
                "端点の時刻は固定。隣接キーを越える時刻は設定できません。Yだけ変更したときは既存の時刻を維持します。",
                "キー編集欄で時刻とYの数値入力、キー追加/削除が可能。接線・補間・表示範囲外の値はUnity標準の詳細カーブ欄で編集します。",
                "進行度: 到達差分を再正規化。往復変位: 途中の揺れを基準振幅×倍率で保持。",
                "推奨Y値は-1〜2。範囲外は警告のみ。詳細操作の均一縮尺は形状を保ちます。");
            EditorUi.ManualSection("プレビュー操作", Tone.REFERENCE,
                "再生、一時停止、停止/先頭、前後1f。再生倍率やループを切り替えられます。",
                "左ドラッグ: 視点回転。ホイール: ズーム。追従: 現在位置を中心に表示。",
                "水色の軌跡、白の現在位置、緑の前方線、グリッドは地面基準です。",
                "モデルなしでも軌跡確認可。Generic Transform/BlendShapeのみのサンプルでゲーム処理は実行しません。");
            EditorUi.ManualSection("Maya JSON · インポート", Tone.DETAIL,
                "Maya読込タブで移動・回転の各軸に対応するMaya軸と符号を指定します。同じ元軸の重複は禁止です。",
                "移動はm、回転は度へ換算。Mayaの回転順・FBX座標変換は自動推測しません。",
                "作業コピーを保存するとUnityのMotionCurveAssetになります。");
            EditorUi.ManualSection("検証 / トラブルシューティング", Tone.WARNING,
                "赤のエラーは設定の修正が必要です。保存とプレビューが制限されます。黄色の警告は確認事項です。",
                "ClipのRoot位置・回転は外部カーブで置換。Humanoid/最適化された隠しボーンは対象外です。",
                "実際の衝突、NavMesh、足IK、RootMotionとの混在、Blend Treeは別途検証してください。",
                "保存前は元Assetを変更しません。既存Assetへの反映、初期化・削除には確認を行い、Undo/Redoを利用できます。");
        }
    }
}

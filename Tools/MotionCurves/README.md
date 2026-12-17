# Motion Curve Unity 6 — 導入・運用マニュアル

対象: Unity 6000.3.17f1 / Maya Python 3。OVER GRIND ボス2のP2第2段階として作成した汎用機構です。既存のボス基盤、他キャラクター、演出用移動にも使用可能です。

第1段階の導入・State構築手順は [P2_Foundation.md](../../Docs/Boss2/P2_Foundation.md) を参照してください。

## 1. 導入

1. このブランチをチェックアウトし、Unityプロジェクトを開きます。
2. Unity用ソースは Assets/Develop/Program/Scripts/Library/MotionCurves に配置済みです。第1段階の基盤とは別の機能で、置換は不要です。MayaとTestsは本フォルダ（Assets外）に配置しています。
3. Unityでコンパイルを確認し、Tools > Animation > Motion Curve Checks を実行します。
4. Tools > Animation > Motion Curve Editor を開きます。
5. Mayaへの導入は Maya/MayaMotionCurveJsonFormat.md を参照してください。

## 2. 構成と責務

| ファイル | 役割 |
|---|---|
| Runtime/MotionCurveAsset.cs | ScriptableObject。6軸、区間時間、FPS、基準量 |
| Runtime/MotionCurveAxis.cs / MotionCurveAxisMode.cs | 1軸のイージング・往復変位評価 |
| Runtime/MotionCurveEvaluator.cs | 開始姿勢と目標差分からワールド姿勢を算出 |
| Runtime/MotionCurvePlayback.cs / MotionCurvePlaybackStatus.cs | 区間再生管理、Animator時刻取得、終端サンプル、物理提出、割り込み |
| Editor/MotionCurveEditor.cs | 編集画面、作業コピー、キー編集、保存 |
| Editor/MotionCurveVisualPreview.cs | 独立3Dプレビュー、モデル/Clipのサンプル、軌跡/視点 |
| Editor/MotionCurveEditorUtility.cs | 時間単位変換、均一縮尺、端点補完、コピー |
| Editor/MotionCurveJsonImporter.cs / MotionCurveImportAxis.cs | Maya JSONの検証、軸・単位変換 |
| Editor/MotionCurveEditorManual.cs | ツール内マニュアル |
| Editor/MotionCurveTimelineEditor.cs | 時間目盛り、インラインキー編集、シーク、フレームスナップ |
| Editor/MotionCurveAssetEditor.cs | 保存済みAssetの6軸概要と専用Editorへの導線 |
| Library/EditorUI/Editor/EditorUi.cs | 汎用テーマ対応UI（カード・状態色・ボタン） |
| Library/EditorUI/Editor/EditorCheckReportEditor.cs | 検証結果の一覧・再実行・マニュアル |
| Editor/MotionCurveCheckEditor.cs | Editorから実行する評価・再生・変換の簡易チェック |
| Maya/MayaMotionCurveExporter.py | Maya UI、正規化・JSON書き出し |
| Maya/MayaMotionCurveJsonFormat.md | データ交換仕様 |
| Maya/MayaMotionCurveExample.json | 6軸の有効なサンプル |
| Tests/test_maya_normalization.py | Maya無しで実行できるPythonテスト |

RuntimeはボスのState、GameObject、CharacterController、特定の物理コンポーネントに依存せず、独自のUpdateも持ちません。EditorはEditorフォルダに隔離しています。外部ライブラリ不要です。

## 3. Editorでの調整

### 新規作成 / 既存編集 / Mayaからの読込

- 「新規データ」または保存先のMotionCurveAssetを選択します。
- Maya使用時は移動・回転の対応軸と符号を別々に設定し、「Maya JSON読込」から開きます。試用には同梱のMayaMotionCurveExample.jsonを使えます。
- Clip選択中は実際のClipの長さとFPSでグラフ・シーク・再生・コマ送りを統一します。未選択時はAsset基準時間とFPSを使用します。基準時間をAssetに保存する場合は「選択Clipの時間 / FPSをAssetに反映」を押します。
- モデルルート（PrefabまたはSceneオブジェクト）、Generic AnimationClipを割り当てます。
- 目標移動量・目標回転角（相対）を入力。Mayaの元の動きを試す場合は「元データの基準移動 / 回転量を適用」。

### 動きながら調整

- 再生、一時停止、シーク、前後1フレームで確認します。モデルなしでも移動軌跡を確認できます。
- 移動/回転グループ、X/Y/Z（赤/緑/青）を選択。大きなグラフのキーを直接ドラッグして横軸時刻とY値を調整できます。空白クリックで再生位置をシークし、停止中のキー選択ではその時刻へ移動します。再生中のキードラッグは再生を維持します。端点時刻固定・キーの順序維持。
- 詳細カーブ欄はUnity標準カーブ編集UI（接線・補間・範囲外Y値の編集）。キー数値欄で時刻/Y値と追加・削除を調整できます。
- 編集中に再生・停止・確認を繰り返し、接地中の足が流れる区間はルートの移動進行度を合わせ込みます。
- 視点は左ドラッグで回転、ホイールで拡大縮小。「追従」を切り替えて全軌跡または現在位置を確認します。
- 時間表示は正規化、秒、フレームの3方式。区間先頭は0です。Clip選択時はClipの実時間。切替時は表示用のキー時刻と接線を変換し、保存するカーブは正規化時刻のままです。
- フレームスナップのON/OFF、現在フレーム(f)・現在時間(s)の直接入力、1f前後ボタンに対応。サブフレームはスナップOFFまたは秒モードで調整できます。
- 推奨Y値は -1～2。警告が出てもクリップによる切り捨ては行いません。「均一縮尺」でカーブの相対形状を保持して範囲に収めます。
- 軸モード/基準量と往復変位倍率を調整できます。Editorの目標量と倍率はプレビュー入力であり、ゲーム側のパラメータは別途設定してください。

### 保存

下部の「新規Asset保存」または「既存Assetへ適用」。編集は作業コピーで行い、既存Assetへの適用時は確認します。保存前の変更を破棄できます。作業コピーのUndo/Redo、未保存のままウィンドウを閉じる際の確認、アセンブリリロード時の作業復元を実装しています。元のClip、Prefab、Sceneに対する保存操作はありません。

### Inspector・検証

ProjectでMotionCurveAssetを選ぶと基準時間/FPSと移動・回転6軸を正規化/秒/フレームで確認できます。「Motion Curve Editorで開く」から作業コピーを調整します。Inspectorは二重編集防止のため読み取り専用です。Editorの検証タブで各軸の妥当性・推奨Y範囲を確認し、Motion Curve Checksを専用結果ウィンドウから再実行できます。

## 4. ゲーム側のパラメータ

| パラメータ | 型・単位 | 説明 |
|---|---|---|
| motionCurve | MotionCurveAsset | アニメーション区間ごとに指定する6軸カーブ |
| localTranslation | Vector3 / m | 開始姿勢からの到達移動量 |
| localEuler | Vector3 / deg | 開始姿勢からの到達回転角 |
| positionExcursionScale | Vector3 | 各軸の往復変位倍率。初期値(1,1,1) |
| rotationExcursionScale | Vector3 | 各軸の往復回転倍率。初期値(1,1,1) |
| beginTime / endTime | float | 実際のAnimator Stateの累積normalizedTime。単発0～1、2周目1～2など |
| expectedFullPathHash | int | 再生対象Animator Stateのフルパスハッシュ |
| layer | int | Animatorの対象レイヤー |

パラメータを保持する既存の各State ParamにMotionCurveAsset参照を追加して使用します。本段階ではBoss2固有State/Paramクラスをまだ変更していません。移動のないStateには組み込む必要はありません。

### 座標・評価

毎フレームの加算は行わず、毎回、区間開始のワールド座標と回転から絶対姿勢を算出します。

    t = clamp01((animatorNormalizedTime - beginTime) / (endTime - beginTime))
    position = start.position + start.rotation * localCurveTranslation(t)
    rotation = start.rotation * Quaternion.Euler(localCurveEuler(t))

各軸の進行度は (curve(t)-curve(0))/(curve(1)-curve(0))。途中の逆動作やオーバーシュートも評価し、終端では必ず目標差分を返します。往復型は、曲線から端点を結ぶ線を除いた残差×基準振幅×倍率に、目標差分の線形進行を加算します。

アセットの基準時間・FPSは編集画面用です。Runtimeでは実際のアニメーション再生時刻を使用し、速度変更の二重管理を避けます。

### ボス基盤への接続例（Stateの部分例）

前段階の BossActionStateBase<TState> と BossMotor のAPIを利用できます。以下はState内部の処理の例です。m_motor、m_body、m_animator、m_curve、m_animationHash、m_worldTarget、m_targetRotation、m_coolTime等は、当該Stateの実装で解決する変数です。新しいStateの完成コードではありません。

```csharp
using MotionCurves;
using UnityEngine;

// State内で所有・再利用する。
private readonly MotionCurvePlayback m_playback = new MotionCurvePlayback();

// 対象のアニメーションに入ったことを確認した時点で呼ぶ。
// 開始の通知には既存のAnimation Event等を使用する。
private bool BeginMotion()
{
    var start = new Pose(m_body.position, m_body.rotation);
    var translation = MotionCurveEvaluator.GetLocalTranslation(start, m_worldTarget);
    var euler = MotionCurveEvaluator.GetLocalEuler(start, m_targetRotation);

    return m_playback.TryStart(
        m_curve, start, translation, euler,
        0f, 1f, Vector3.one, Vector3.one, out string error);
}

// StateのUpdateActionで、再生開始済みの場合のみ呼ぶ。
private void UpdateMotion()
{
    var status = m_playback.SampleAnimator(m_animator, 0, m_animationHash);
    if (status == MotionCurvePlaybackStatus.STATE_LOST)
    {
        FailAction();
        return;
    }

    // 既存のアニメーション終了通知と、必要な物理到達確認を併用する。
    if (m_animationCompleted && m_playback.IsEndPoseSubmitted && HasReachedTarget())
        CompleteAction(m_coolTime);
}

// UpdatePhysicsAction
protected override void UpdatePhysicsAction()
{
    if (!m_playback.TryGetPendingPose(out Pose pose)) return;
    m_motor.MovePosition(pose.position);
    m_motor.MoveRotation(pose.rotation);
    m_playback.MarkPoseSubmitted();
}

// StopAction（正常終了・のけ反り・ダウン等の共通後処理）
protected override void StopAction()
{
    m_playback.Cancel();
    m_motor.StopHorizontalMovement();
}
```

- 実際の開始姿勢は物理Bodyから取得してください。World TargetはState開始時に決めて保持可能です。
- m_animationHash は Animator.StringToHash("Base Layer.対象State名") などの実際のフルパス。BossAnimationController.CurrentAnimatorからAnimatorを取得できます。
- 再生開始はトリガー発行直後ではなく、対象Stateが評価された時点で行います。同じStateへ再入する場合は、開始イベント等で新しい再生であることを区別してください。
- 通常終了はアニメーション完了と終端姿勢提出を待ちます。アニメーション遷移が先に起きると最終サンプルが取得できないため、正常な区間終了のイベントでSampleNormalizedTime(endTime)を呼ぶ構成や、終端が観測できるAnimator設定を使用してください。割り込み時には呼びません。
- IsEndPoseSubmittedはあくまでもモーターへの提出確認です。実際の接触・到達・物理反映は次の物理更新等で別途判定してください。到達不可能時の対処は当該Stateの責務です。
- 一時停止やAnimator速度変更は実際のnormalizedTimeに追従します。逆再生は非対応（進行中に時刻が戻るとSTATE_LOST）。
- アニメーションRoot Motionと外部移動の二重適用を避けてください。モデルのルート位置/回転カーブを除いたIn-place Clipと外部Bodyを組み合わせる運用を推奨します。
- 360度以上の旋回を明示する場合はGetLocalEulerによる最短表現ではなく、意図したEuler角を直接与えてください。
- ボス2の引き抜きなど、移動機構が不要と確認済みのStateには適用しません。

Animatorに依存しない用途では、MotionCurveEvaluator.Evaluateへ正規化時間を直接渡せます。Animator以外の再生機構ではMotionCurvePlayback.SampleNormalizedTimeで連携可能です。

## 5. 確認手順

| 手順 | 期待結果 |
|---|---|
| Motion Curve Checks | 評価・往復・縮尺・時間変換・最後の物理提出・割り込み・JSONのチェック成功 |
| サンプルJSONを読み込み | XYZ6軸を読み込み、基準量と形状を表示 |
| 元データの基準量を適用 | 元変位の軸・符号・単位とプレビューが一致 |
| フレーム/秒/正規化を切替 | Clipの実尺で目盛り・キー時刻・再生位置が対応し、同一の時間位置で同一の動き |
| 60FPS・2秒Clipを選択 | 120fまたは2sの表示、30f=0.5s。Asset基準時間は反映ボタンを押すまで不変 |
| グラフ内キーをドラッグ | 位置・Y値が更新され、実モデルにも追従。端点時刻と前後キーの順序は維持 |
| フレームスナップを切替 | ONでは時刻が整数フレームに合い、OFFではサブフレームが設定可能 |
| キーのYだけ変更 | 元のサブフレーム時刻は変わらない |
| Light/Dark Theme | カテゴリ・X/Y/Z・警告・成功の識別、文字と背景の視認性を確認 |
| 再生中にキー変更 | 更新後の曲線で移動軌跡・姿勢を確認可能 |
| 保存・取消、Undo/Redo | 途中編集で元Assetが変更されない |
| プレビュー終了・リロード | Scene/Prefab/Clipを汚さず、表示用オブジェクトを破棄 |
| ボス側：低/高Animator速度 | アニメーションと移動の進行が揃う |
| ボス側：通常終了 | 終端姿勢を提出後、アニメーションが完了して次Stateへ |
| ボス側：割り込み | その時点から割り込み処理へ（終点に瞬間移動しない） |

Pythonテスト: リポジトリの Tools/MotionCurves で `python -m unittest discover -s Tests -v`。

## 6. 対象外・留意点

- 本版のプレビューはGenericリグの可視階層向けで、モデル1体と1Clipを全区間サンプルします。部分Clipは区間に合わせたClipを指定してください。Humanoid、最適化で隠されたTransform、Animator Controllerの複数Clipブレンド、IK、Timeline、ゲームの衝突やVFXは対象外です。
- 独立プレビューはTransformとMeshRenderer/SkinnedMeshRendererを再構成し、モデルのTransform/BlendShape曲線をサンプルします。ゲームスクリプトやAnimation Eventを実行しない設計です。プレビューとインゲームの見た目の完全一致は保証しません。
- 足滑りはルート変位の量、足の接地時刻、実際の目標距離、再生速度、物理制御で変化します。ツールはアニメーションに沿った変位曲線の調整を可能にしますが、足IKや自動接地補正ではありません。
- Mayaの回転順や親階層、FBX座標変換、回転の分解結果は、個別の素材で確認してください。複雑なリグは適切なモーション用ルートを用意しBakeしてください。
- 本作成環境にはUnity Editor/Mayaが無いため、実アプリ上のC#コンパイル、Editor操作、Maya UI、実機での足滑り確認は未検証です。Pythonの数値・ファイル処理テストとソースの静的確認を行いました。
- 本版は独立追加モジュールです。Scene/Prefab/Animator Assetおよび既存ソースは変更していません。

## 7. 公式API参考

- [Unity AnimationClip.SampleAnimation](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/AnimationClip.SampleAnimation.html)
- [Unity AnimatorStateInfo.normalizedTime](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/AnimatorStateInfo-normalizedTime.html)
- [Unity Quaternion.Euler](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/Quaternion.Euler.html)
- [Maya getAttr](https://help.autodesk.com/cloudhelp/2026/ENU/Maya-Tech-Docs/CommandsPython/getAttr.html)

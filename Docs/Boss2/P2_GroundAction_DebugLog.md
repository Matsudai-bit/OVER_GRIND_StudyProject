# ボス2 P2 地上行動デバッグログ

対象：Unity 6000.3.17f1 / Stage2_Boss2_CodingConvention_Refactor

Idle → 旋回 → 接近 → 踏みつけの各StateとAnimator区間を、Consoleの時系列で調査するための機能です。移動・攻撃・割り込みの条件やAnimator配線は変更していません。

## 1. 設定と確認方法

1. 使用中の `S2P2BossGroundParameters` を選択します。
2. 「共通」タブ →「地上行動ログ」→「状態・中止理由を表示」をONにします（初期値ON）。
3. Unity Consoleの検索欄に `S2P2 GroundTrace` と入力し、Log / Warningを両方表示します。
4. CollapseをOFFにしてPlay Modeで問題を再現します。Frame番号が同じ場合も出力順で追跡してください。
5. 失敗した試行の開始から最初の警告、Graphの最終結果までを確認します。

ログ形式：`[S2P2 GroundTrace] [ボス名#InstanceID] [Frame=番号] [出力元] 内容`。
通常の進行はLog、失敗・中止・要求拒否はWarningです。設定参照が未取得で診断ON/OFFを確認できない場合はログを表示します。通常Buildでは追加ログ呼び出しが除外され、既存エラー・警告（詳細化したNavMesh理由を含む）は残ります。

### 直前の実行をファイルで出力する

1. 「共通」タブ →「地上行動ログ」→「状態・中止理由を表示」をONのままにします。
2. Play Modeで踏みつけが発生しない問題を再現し、**Play Modeを停止**します。
3. 同じ欄の「直前のログを出力 (.txt)」を押します。
4. 保存先を選択し、生成された `S2P2_GroundTrace_*.txt` を共有してください。

- 保持単位は直近1回のPlay Mode全体です。同じ実行内のIdle、旋回、接近、踏みつけの複数試行と終了時のログを含みます。
- 既存の `[S2P2 ...]` ログおよびS2P2・ボス共通基盤・MotionCurvesに関連する警告／エラー／例外を収集します。Consoleの検索、Collapse、Clearとは独立しています。警告以上のスタックトレースも記録します。
- ファイル保存はボタン操作で保存先を選んだときだけ行います。**次回Play開始時に前回分を破棄**します。自動的にログファイルを増やすことはありません。
- EditorのSessionStateでドメインリロードをまたいで一時保持します。Unity Editorを終了すると保持分は失われます。出力済みファイルは残ります。
- 上限は10,000件または200万文字（先に達した方）。超過時は古いログから省略し、件数を明記します。1件が16,384文字を超える場合は末尾を省略します。
- 対象ログ0件でも実行情報を出力できます。Play Mode中や未実行時は出力できません。ファイルはUTF-8 BOM付きのテキストです。
- 記録・出力はEditor専用です。既存のランタイムログや攻撃・移動処理は変更していません。

## 2. 記録内容

| 出力元 | 記録する情報 |
| --- | --- |
| Graph/Idle・Idle | Idle要求の参照不備、待機開始・完了、待機秒数 |
| Graph/Select | 地上行動の選択・保留、前回行動、各候補のReady、乱数 |
| Graph/Stomp | シーケンス開始、旋回・接近・踏みつけの要求、成功・失敗・Graph停止 |
| Coordinator | 実State、チケット状態、要求拒否、優先要求・強制Idle・PhaseRoot無効化によるキャンセル、実行保留と再開 |
| S2P2BossTurnState | 旋回方向、残角度、許容角度、反復回数、補正後の回転量 |
| S2P2BossStompApproachState | 弱点破壊数、水平距離と閾値、符号付き角度と閾値、区間、反復回数、ENDへの移行理由 |
| S2P2BossStompState | 踏みつけ開始条件、選択脚、波の発生点、着地イベントと波の発生・終了、復帰条件 |
| Motion | Trigger、ActionPhase、期待State/Tag、実Clip名（先頭Clip）、Stateハッシュ、正規化時刻、Loop Time、物理終端差、安全性NGの予測姿勢と経路の失敗箇所 |
| Attack | 攻撃設定不足、イベント受付対象外、Hitbox有効化結果 |

状態・監視結果が変わった時点と区間末端のみ記録します。毎Updateの距離や時刻を連続表示する機能ではありません。Graph選択等が再実行される場合は、試行ごとにログが出ます。Stateの「完了条件成立」と「停止処理」は成功確定ではありません。最終結果はCoordinatorのチケット状態とGraph/Stompの結果を参照してください。

## 3. 調査例

以下は表示形式の説明用サンプルであり、実行結果ではありません。

```text
[S2P2 GroundTrace] ... [S2P2BossStompApproachState] 区間終了: LOOP, 距離=13.20/10.00m, 角度=12.00° (許容±45.00°), 反復=3/20
[S2P2 GroundTrace] ... [S2P2BossStompApproachState] ENDへ移行: 理由=次のLOOPの事前検証NG: ... Sample=5/16, NormalizedTime=0.313 ...
[S2P2 GroundTrace] ... [Motion] 区間要求: Phase=END, Trigger=ActionAdvance, 監視State/Tag=...
[S2P2 GroundTrace] ... [S2P2BossStompApproachState] 接近中止: END完了後に踏みつけ条件を満たさない, 距離=12.50/10.00m ...
[S2P2 GroundTrace] ... [Coordinator] 要求=S2P2BossStompApproachState: RUNNING -> FAILED ...
[S2P2 GroundTrace] ... [Graph/Stomp] 中止: State要求終了: S2P2BossStompApproachState / FAILED
```

| 状況 | 確認する内容 |
| --- | --- |
| WAITINGが続いた後に異常時上限 | Trigger名・実際の遷移条件・ActionPhase・監視State/Tag・Layer |
| PLAYING直後に監視失敗 | ClipのLoop Time、勝手な遷移、同じStateの意図しない再開始 |
| Animator終端到達後に異常時上限 | 終端提出済みか、位置・回転誤差と許容値、Rigidbody |
| 事前検証NG | 失敗Sample番号、NormalizedTime、位置・回転、NavMesh投影・Raycastの失敗理由 |
| END完了後の条件不成立 | END末端の距離・角度と閾値 |
| State要求拒否・キャンセル | CoordinatorのAvailable・Pending・Active・各制御状態、割り込み内容 |
| 着地イベント未受信 | Attackの受付対象外ログ、実Clip、EventのintParameter、AttackIdentifier |

NavMeshの占有範囲検証で失敗した場合、既存のBossNavigationの結果は真偽値なので失敗姿勢までは特定できますが、どの頂点が範囲外かまでは特定できません。頂点間経路検証の失敗時はCorner番号とNavMesh投影・Raycastの情報を表示します。

## 4. Play Mode確認項目

- 正常：Idle → Turn → Approach → Stompのチケット成功と各区間の完了が出る。
- 距離・角度：開始時の省略、ENDへ移行する理由、END後に攻撃できない理由が出る。
- Animator：誤ったTrigger、監視State/Tag、Layer、Loop Time等の原因と監視情報が出る。
- NavMesh：予測失敗時のSample番号と姿勢を予測線と照合できる。
- 割り込み：弱点のけ反り、外部強制Idle、PhaseRoot無効化で要求キャンセル理由が出る。
- イベント：着地未受信、Hitbox設定不備、波の初期化失敗が区別できる。
- ログOFF：追加のGroundTraceは抑制され、既存のエラー・警告は残る。

- ファイル出力：Playを停止してInspectorから保存し、内容とスタックトレースを確認する。
- 最新実行のみ：2回Playして2回目のログだけが出力されることを確認する。
- Play Mode設定：Domain Reload ON/OFFの両方でPlay停止後にファイル出力できることを確認する。
- 保存キャンセル：保存ダイアログをキャンセルしても記録が残ることを確認する。

今回の変更は静的確認まで。Unity Editorでのコンパイル・実際のログ出力は未確認です。

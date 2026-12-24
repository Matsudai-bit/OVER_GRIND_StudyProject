# ボス2 P2 地上行動デバッグログ

対象：Unity 6000.3.17f1 / Stage2_Boss2_CodingConvention_Refactor

Idle → 旋回 → 接近 → 踏みつけの各StateとAnimator区間を、Consoleまたは直近実行のファイルで調査するための機能です。移動・攻撃・割り込みの条件やAnimator配線は変更していません。

## 1. 設定と確認方法

1. 使用中の `S2P2BossGroundParameters` を選択します。
2. 「共通」タブ →「地上行動ログ」で必要な診断と出力先を設定します（初期値は全診断・Console・記録ON）。
3. Console出力をONにした場合、Unity Consoleの検索欄に `S2P2 GroundTrace` と入力し、Log / Warningを両方表示します。
4. CollapseをOFFにしてPlay Modeで問題を再現します。Frame番号が同じ場合も出力順で追跡してください。
5. 失敗した試行の開始から最初の警告、Graphの最終結果までを確認します。

ログ形式：`[S2P2 GroundTrace] [ボス名#InstanceID] [Frame=番号] [出力元] 内容`。
通常の進行はLog、失敗・中止・要求拒否はWarningです。設定参照が未取得で診断ON/OFFを確認できない場合はログを表示します。通常Buildでは追加ログ呼び出しが除外され、既存エラー・警告（詳細化したNavMesh理由を含む）は残ります。

### 設定項目

| 項目 | 内容 |
| --- | --- |
| 診断機能を有効にする | 追加のGroundTrace診断のマスター。OFFでは詳細診断と基本ログの出力・記録を停止します。 |
| Consoleへ出力 | ONでUnity Consoleに表示。OFFでも記録は独立して行えます。 |
| 直近の実行ログを記録 | ONで最新Play Modeの診断をメモリに保持。OFFでは該当ボスの診断を記録しません。 |
| 詳細診断カテゴリ | Animator / Idle / Footprint / Motion / Attack Event / Shockwave / Settings を複数選択できます。基本の行動ログは別枠です。 |

既存の必須エラー・警告はマスターOFFでもConsoleに残ります。設定が未取得の場合も基本診断はConsoleに残ります。複数ボスがあるシーンでは、記録ONのP2参照が存在する場合に限り、既存の関連警告・エラーも補完して保存します。予測線は従来の専用設定で別管理します。

### 直前の実行をファイルで出力する

1. 「共通」タブ →「地上行動ログ」→「診断機能を有効にする」と「直近の実行ログを記録」をONにします。Console出力はOFFでも記録できます。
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

追加の詳細診断（カテゴリで選択）：

| カテゴリ | 記録内容 |
| --- | --- |
| Animator | Trigger発行・解除の理由、ActionPhase設定、現在／次StateのHash・Tag・正規化時刻、TransitionHash・AnyState・Blend時刻・Duration、再生速度等 |
| Idle | Idle Triggerの発行・不要・解除、実Stateの一致状態、タイマー完了時のAnimator |
| Footprint | 占有範囲NGの頂点番号・ワールド座標・NavMesh投影位置・水平誤差と許容値、AgentType・AreaMask |
| Motion | 待機が長引く理由（実時間1秒間隔）、Watchdog、FixedTickの終端姿勢提出、区間停止時の状態 |
| Attack Event | 受信有無、購読の有無、StateHash、受付条件、Hitboxの有効化・解除・重複抑制 |
| Shockwave | 波パラメータの検証結果、要求／実際の表示方式、表示不備、選択された脚の発生地点、波生成結果、重複着地イベントの無視 |
| Settings | Play開始または対象シーンロード時に実参照・監視レイヤーのControllerのState名/Hash/Tag・全Transition・条件・HasExitTime・Duration・Override・必要Trigger/Stateの不足を記録 |

基本的には状態・監視結果が変わった時点と区間末端のみ記録します。毎Updateの距離や時刻を連続表示する機能ではありません。Graph選択等が再実行される場合は、試行ごとにログが出ます。Stateの「完了条件成立」と「停止処理」は成功確定ではありません。最終結果はCoordinatorのチケット状態とGraph/Stompの結果を参照してください。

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

FootprintカテゴリをONにすると、占有範囲検証で最初に失敗したCorner番号と投影情報が出ます。判定式・許容値・NavMesh検索条件そのものは変更しません。頂点間経路検証の既存ログも残ります。

### Animator Controllerの確認

Settingsには監視レイヤー内の各StateのフルパスとHash、それぞれの遷移元・先、条件が記録されます。実行時のCurrentHash / NextHashと照合してください。AnyStateがないこと自体は不具合ではありません。通常のState間遷移で必要Trigger・ActionPhase条件が到達可能なら動作できます。条件なしの遷移やHas Exit TimeがONの遷移は自動遷移の候補として精査してください。実行時TransitionHashの完全な名称照合や到達可能性の証明は行いません。

### 踏みつけ衝撃波の確認

P2 References Inspectorの「踏みつけ波発生地点 · 必須」にFL・FRの両方を登録します。Ground Referencesで波パラメータAsset（旧Prefabからの引継ぎも可能）と表示方式を設定します。必須の形状・攻撃設定不備のみ踏みつけを中止します。PrefabやVisualが未設定、EffectEmitterの再生に失敗・早期終了した場合は `[GroundShockwave]` の警告を記録し、生成メッシュへ切り替えます。

Shockwaveログの `Requested` と `Actual` を比較すると、着地時の表示切替を確認できます。Settingsの波設定スナップショットには表示方式・Asset・Prefab・EffectId・Emitter・Materialが出力されます。拡大途中の切替は警告とGround Referencesの実行中表示で確認できます。方式の設定は [P2_GroundShockwave_Visual_Setup.md](P2_GroundShockwave_Visual_Setup.md) を参照してください。

## 4. Play Mode確認項目

- 正常：Idle → Turn → Approach → Stompのチケット成功と各区間の完了が出る。
- 距離・角度：開始時の省略、ENDへ移行する理由、END後に攻撃できない理由が出る。
- Animator：誤ったTrigger、監視State/Tag、Layer、Loop Time等の原因と監視情報が出る。
- NavMesh：予測失敗時のSample番号と姿勢を予測線と照合できる。
- 割り込み：弱点のけ反り、外部強制Idle、PhaseRoot無効化で要求キャンセル理由が出る。
- イベント：着地未受信、Hitbox設定不備、波の初期化失敗が区別できる。
- 診断OFF：追加のGroundTraceは抑制され、既存のエラー・警告は残る。
- Console OFF / 記録ON：ConsoleにGroundTraceを表示せず、保存ファイルには記録する。
- Console ON / 記録OFF：Consoleには出るが直近ファイルには該当診断が残らない。
- カテゴリOFF：他の診断は保持し、該当カテゴリの追加詳細のみ抑制する。

- ファイル出力：Playを停止してInspectorから保存し、内容とスタックトレースを確認する。
- 最新実行のみ：2回Playして2回目のログだけが出力されることを確認する。
- Play Mode設定：Domain Reload ON/OFFの両方でPlay停止後にファイル出力できることを確認する。
- 保存キャンセル：保存ダイアログをキャンセルしても記録が残ることを確認する。

今回の変更は静的確認まで。Unity Editorでのコンパイル・実際のログ出力は未確認です。


## Origin・Footprint許容誤差の診断

Play開始スナップショットにOriginの名前・座標、FootprintTolerance・FootprintSampleDistance（実効値）を追加しました。Footprintカテゴリでは拒否頂点番号、投影点、水平距離と設定した許容誤差、探索距離を確認できます。経路Raycast失敗地点はScene Viewで赤い円・立ち上がり線を表示できます（Ground Parametersの共通タブで表示を個別に切替）。従来の直近1回のPlay Mode記録・ファイル出力はそのままです。

# OVER GRIND / Boss2 Phase2 基盤実装 第1段階

対象 Unity 6000.3.17f1 / Stage2_Root  
参照コミット：515d1f5ceaf6581fd9da3b21fbd06a51bb774641（2026-12-16）

今回の実装はP2の基盤とIdle・脚別Recoilの接続までです。
既存ファイルの上書きは不要です。ボス1の変更はありません。

## 1. 実装済みの範囲

| 機構 | ファイル・責務 |
| --- | --- |
| State共通処理 | BossActionStateBase：開始・終了・一度だけの後始末・クールタイム登録後にSUCCEEDED |
| 状態変更要求 | S2P2BossInterruptCoordinator / S2P2BossStateTicket / S2P2BossRequestPolicy：NORMAL < RECOIL < DOWN < PHASE_COMPLETION |
| 破壊進捗 | S2P2BossWeakCableObjective：4本の既存BossBreakablePart.Brokenの監視、脚ID・破壊本数、最終リアクション後にObjective達成 |
| 参照 | S2P2BossReferences / WallSlot / WireSlot / WeakCableSlot：Inspectorで世界座標とボーン追従点を明示、IDによる検索 |
| パラメータ | S2P2BossDecisionParameterAsset / S2P2BossStateParameterAsset / S2P2BossAnimationParameterAsset：用途別分離 |
| 意思決定 | S2P2BossDecision：地上40:60、壁後80:20、連続踏みつけ禁止、壁の順次抽選40%→65%→突進、フォールバック、左右踏みつけ選択 |
| 状態 | S2P2BossIdleState、S2P2BossRecoilState：固有Stateによる待機・のけ反り |
| Graph接続 | RunS2P2BossIdleAction：開始済みStateインスタンスをチケットで監視して結果を返す |
| 汎用抽選 | ShuffleBag<T>：使い切りまで要素位置の重複なし。射出順、通電順ごとに別インスタンス |
| チェック | S2P2FoundationCheckEditor：意思決定・優先度比較・一巡抽選のロジックチェック |

未実装：地上方向転換・移動／踏みつけの動作、壁張り付き、太・細ワイヤー、電撃波、ダウンと立ち上がり本体、突進、飛び降り、子蜘蛛射出、攻撃IDのイベント拡張、音・エフェクト接続、Maya→Unity移動カーブのランタイム・ツール（第2段階で追加予定）。P2全体が動作する完成版ではありません。

## 2. 導入

1. このブランチをチェックアウトし、Unityプロジェクトを開きます。第1段階では既存ソースの上書きは行っていません。
2. Unityでインポートとコンパイルを確認します。新規スクリプト・フォルダーの.metaは同梱済みです。
3. BossControllerと既存のBossPhaseController、BossAnimationController、BossMotor、BossNavigation、BossStateCoolTimeManager、AttackHitboxRegistryなどを従来通り構築します。
4. Phase2Rootの同じGameObjectに S2P2BossReferences、S2P2BossWeakCableObjective、S2P2BossInterruptCoordinator を追加します。
5. BossPhaseControllerのPHASE_2のPhaseRootにPhase2Rootを、ObjectiveにS2P2BossWeakCableObjectiveを、PhaseReferencesに既存BossPhaseReferencesを設定します。初期フェーズをPHASE_2に設定します。未作成の攻撃設定Providerについて現行基盤が警告を出すことがあります。
6. WeakCableSlotsにFL、FR、RL、RRを1回ずつ割り当て、各々に既存BossBreakablePartを1つ設定します。重複登録不可です。
7. ワイヤーID、壁地点IDは脚IDと独立しています。ステージ側TransformはBossRoot配下に置かないでください。
8. ProjectウィンドウのCreate > Game > Boss > S2 > P2 から Decision Parameters、State Parameters、Animation Parameters のAssetをそれぞれ作成し、S2P2BossReferencesに設定します。
9. InterruptCoordinatorのOwnerとObjectiveを設定します。任意のGameplayControl参照を設定するとIsControlEnabledがtrueの間だけ要求を実行します（フロー接続済みの場合に使用）。
10. S2P2BossReferencesのコンテキストメニュー「P2 参照を検証」で、参照の不足を確認します。後段の攻撃用Transformが未配置の場合は未設定警告が出ます。
11. PHASE_2のAnimatorをBossAnimationControllerに設定します。次のセクションの暫定Animator接続を作ってからPlayModeを開始してください。

### Inspectorの使い方（Editor UI改善版）

- Decision Parameters: 地上選択と壁の条件付き確率を百分率で編集し、全候補が使える場合の実効確率を色付きバーで表示します。クールタイムは秒単位です。
- State Parameters: 待機・方向転換（次工程）・ダウン（次工程）・安全用タイムアウトを別カードで表示。
- Animation Parameters: 任意の検証用Animator Controllerを指定すると、選択Layer内のフルパス候補を選択でき、存在チェックを表示します。検証用ControllerはAssetの追加パラメータではありません。
- S2P2BossReferences: 必須パラメータ・個別の弱点ケーブル・壁地点・ワイヤー・後続工程の演出地点を分類。ID・弱点部位の重複や参照不足を表示。配列の4要素化とID振り直しは明示操作・確認後のみ行います。
- Tools > OVER GRIND > Boss2 > P2 > Run Foundation Checks: 専用結果ウィンドウで項目別の成功・失敗を確認します。
- Light/Dark Themeに合わせた共通Editor UIを使用。ゲーム側のSerializedField名、既定値、ランタイム処理は変更していません。

## 3. Animator接続

Animation Parametersで以下のフルパスを設定します（初期名は仮称、既存Controllerに合わせ変更可）。

| クリップ | 初期Stateパス |
| --- | --- |
| Idle | Base Layer.S2P2_Idle |
| 左前のけ反り | Base Layer.S2P2_Recoil_FL |
| 右前のけ反り | Base Layer.S2P2_Recoil_FR |
| 左後のけ反り | Base Layer.S2P2_Recoil_RL |
| 右後のけ反り | Base Layer.S2P2_Recoil_RR |

- IdleはLoop Timeを有効、RecoilはLoop Timeを必ず無効にします。
- Recoilの4StateはStateの末端をコードから確認するため、自動Exit TimeでIdleへ戻す遷移を設定しないでください。正常終了後、Graphの次のIdle/後続Stateが次のアニメーションを開始します。
- Recoilは既存CurrentAnimatorに対しAnimator.Play(fullPathHash, layer, 0)で専用クリップを先頭から再生します。切断数による速度変更はまだ実装しません。
- Recoil安全タイムアウト（初期10秒）は設定ミスや永続待機への保険です。正常時にアニメーションを短縮するためのパラメータではありません。
- Idle素材未設定時は警告してタイマーのみ進行します。Recoil素材欠損は失敗扱い。最後のRecoilが失敗した場合はエラーログを出しP2完了を安全に通知するフォールバックを設けています。

## 4. Behavior Graphの最小検証

P2のBehaviorGraphAgentのGraphに「Run S2P2 Boss Idle」を追加し、ControllerObjectへBossControllerを設定します。Idleの終了後に再評価するループ（失敗時も適切に再評価）に接続してください。まだ通常攻撃ノードはありません。

通常ノードは次のように逐一チケットを作ります。Graphは実際に開始した新Stateが終了するまで待つこと。

```csharp
coordinator.TryRequestNormal<S2P2BossIdleState>(out var ticket);
```

- 完了判定：ticket.Status == SUCCEEDED
- 失敗扱い：ticket.IsFinished && ticket.Status != SUCCEEDED
- 受付不能（例：特殊状態中）はfalseです。Graphは待機して再評価する構築とします。
- 新しいStateは必ず調停器を介して要求してください。StateMachineへ直接ChangeStateを送らないこと。既存StateMachineは遅延予約が1件しか持てないためです。
- Stateのコンストラクタが受け取る引数は既存StateMachineのActivator.CreateInstanceに合う必要があります。
- DefaultExecutionOrder(-1000)で調停器UpdateをBossController.Updateより前に実行します。既存プロジェクトがScript Execution Orderを手動設定している場合はこの順序を確認してください。

## 5. ダウンと位相完了の接続契約（次段階）

細ワイヤー全切断時にDown/StandUpを一続きとして実行するStateを実装し、IS2P2BossPhaseCompletionHoldを実装します。

```csharp
// 後段のDown実装時のみ使用する例（Down型は本段階で未実装）。
// coordinator.TryRequestDown<S2P2BossDownState>(out var ticket, wallSlotId);
```

HoldForPhaseCompletionでは、その瞬間の地点と姿勢を維持し、移動・物理・アニメーションの進行を止め、通常の立ち上がりや重力復元を行わないようにします。
Objective完了が既存BossPhaseController.PhaseCompletionRequestedに繋がります。
P2からP3のカットシーンはここには置いていません。

- 1〜3本目：通常は該当脚のRecoil（同フレーム複数は最後の有効要求）。
- Down中：1〜3本目は進捗のみ集計。4本目で姿勢保持して完了。
- Down開始前に4本目が切断された場合：最後のRecoilを優先し、そのアニメーションの終了後にObjective完了。
- PhaseRootを一時的なポーズのために無効化しないでください。現在は一戦闘中のフェーズルートを単一ライフサイクルとして扱っています。
- 既存BossGameplayControlのForceIdleStateは直接StateMachineを書き換えます。一時停止／カットシーンのようにDownの姿勢保持や所有権を壊す直接変更の完全な対策は次段階課題。P2完了待機中は外部ForceIdleを混在させないでください。
- 弱点の破壊判定はBossBreakablePart.Brokenを使用します。現行のDestroyPart()はBrokenイベントを発生させないため、スクリプトで非表示にするだけではケーブル破壊として集計されません。

## 6. パラメータ初期値

| 項目 | 初期値 |
| --- | --- |
| Idle | 0.5s |
| Turn tolerance（片側） | 45° |
| Turn per loop | 40° |
| Down（落下完了～） | 5s |
| 地上踏みつけ | 40% |
| 壁行動後の踏みつけ | 80% |
| 子蜘蛛順次抽選 | 40% |
| 後続通電抽選 | 65% |
| 各攻撃のCooldown | 0秒（最終数値未確定：仮設定） |
| Recoil安全用Watchdog | 10秒（仮の安全装置） |

行動選択関数は確率と外部の使用可否を取るだけです。Graphが直近の確定行動履歴と既存CooldownManagerによる可否を渡すのは次段階になります。全壁行動利用可能時の実効確率は40% / 39% / 21%。
突進が利用不可で、子蜘蛛と通電が両方利用可能なのに両抽選から漏れた場合は、40:39の相対ウェイト（調整確率に追従）でフォールバックを決めます。方針未指定だったためこの暫定方式を採用。

## 7. 検証手順

### Editorチェック

Tools > OVER GRIND > Boss2 > P2 > Run Foundation Checks を実行します。

意思決定の境界値、連続踏みつけ禁止、壁行動の順次抽選、優先度比較、ShuffleBagの一巡重複禁止を確認します。シーンやAssetを変更しません。テスト用ScriptableObjectは破棄されます。

### PlayMode確認（この環境では未実行）

| ケース | 期待 |
| --- | --- |
| IdleのGraphノード開始直後 | 予約直後の過去StateのSUCCEEDEDを参照せずRunning |
| Idle 0.5秒後 | 新しいStateのTicketがSUCCEEDED |
| ケーブル1本目を破壊 | 壊れた脚のRecoilを先頭から再生 |
| 同フレームに2本破壊 | BrokenCountが2増え、最後のRecoilを再生 |
| Recoil中に新たな切断 | 旧RecoilのTicketがCANCELLEDとなり、新規のRecoilを先頭から再生 |
| ケーブル4本目を破壊（非Down時） | 最終Recoilを優先。正常なClip末端でObjective.Completedを1度だけ通知 |
| Down中の追加破壊 | 後段のDownState実装後、Recoil抑止と4本目の姿勢引き継ぎを確認 |
| RecoilのAnimator未設定 | エラーログ、失敗。最終Recoilのみ完了安全経路 |
| 弱点部位重複設定 | 初期化エラー。誤った進捗を取らない |
| 同一Stateの再実行 | 旧Stateインスタンスの成功を誤読しない |
| 正常完了の攻撃State（後段） | 所有処理の終了・Cooldown登録後に成功通知 |
| ボス1 | 既存ファイルを変更していないこと、既存Graph/Stateが従来通り動作すること |

## 8. 残っている実装と進め方

次の実装順は確定設計の通りです。まず共通MotionCurveランタイム・Maya正規化JSON・Unityプレビュー編集ツールを作り、方向転換と弱点数別の移動アニメーションへ適用する予定です。その後、各攻撃・ワイヤー・波・子蜘蛛発射につなげます。

現環境にはUnity、C#コンパイラがないため、ソースは既存APIとの静的照合・ファイル検査のみ実施しています。Editorチェックコードは同梱ですがUnity上での実行は未検証です。既存ランタイムソースの変更、Scene/Prefab/Animator Asset作成は行っていません。

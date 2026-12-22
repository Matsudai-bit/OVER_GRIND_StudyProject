# OVER GRIND / Boss2 Phase2 基盤実装（順番1・2とBossRoot補完）

対象 Unity 6000.3.17f1 / Stage2_Root  
参照コミット：515d1f5ceaf6581fd9da3b21fbd06a51bb774641（2026-12-16）

P2の基盤・Idle・脚別Recoil、Motion Curve共通ツール、およびBossRootの攻撃・フェーズ接続の補完までを収録しています。
ボス1のScene/Prefab/Assetを変更せず、既存共通APIの互換性を維持します。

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

未実装：地上方向転換・移動／踏みつけの動作、壁張り付き、太・細ワイヤー、電撃波、ダウンと立ち上がり本体、突進、飛び降り、子蜘蛛射出、攻撃IDのイベント拡張、音・エフェクト接続。P2全体が動作する完成版ではありません。

## 2. 導入

1. このブランチをチェックアウトし、Unityプロジェクトを開きます。順番1・2とBossRoot補完のコミットが含まれていることを確認してください。
2. Unityでインポートとコンパイルを確認します。新規スクリプト・フォルダーの.metaは同梱済みです。
3. BossControllerと既存のBossPhaseController、BossAnimationController、BossMotor、BossNavigation、BossStateCoolTimeManager、AttackHitboxRegistryなどを従来通り構築します。
4. Phase2Rootの同じGameObjectに S2P2BossReferences、S2P2BossWeakCableObjective、S2P2BossInterruptCoordinator を追加します。
5. BossPhaseControllerのPHASE_2のPhaseRootにPhase2Rootを、ObjectiveにS2P2BossWeakCableObjectiveを、PhaseReferencesに既存BossPhaseReferencesを設定します。初期フェーズをPHASE_2に設定します。攻撃設定は後述のBossRoot補完を参照してください。まだ攻撃素材を配置していない場合はProvider未指定の警告が出ます。
6. WeakCableSlotsにFL、FR、RL、RRを1回ずつ割り当て、各々に既存BossBreakablePartを1つ設定します。重複登録不可です。
7. ワイヤーID、壁地点IDは脚IDと独立しています。ステージ側TransformはBossRoot配下に置かないでください。
8. ProjectウィンドウのCreate > Game > Boss > S2 > P2 から Decision Parameters、State Parameters、Animation Parameters のAssetをそれぞれ作成し、S2P2BossReferencesに設定します。
9. InterruptCoordinatorのOwnerとObjectiveを設定します。任意のGameplayControl参照を設定するとIsControlEnabledがtrueの間だけ要求を実行します（フロー接続済みの場合に使用）。
10. S2P2BossReferencesのコンテキストメニュー「P2 参照を検証」で、参照の不足を確認します。後段の攻撃用Transformが未配置の場合は未設定警告が出ます。
11. PHASE_2のAnimatorをBossAnimationControllerに設定します。次のセクションの暫定Animator接続を作ってからPlayModeを開始してください。

### Inspectorの使い方（Editor UI改善版）

- Decision Parameters: 地上選択と壁の条件付き確率を百分率で編集し、全候補が使える場合の実効確率を色付きバーで表示します。クールタイムは秒単位です。
- State Parameters: 待機・方向転換（次工程）・ダウン（次工程）・安全用タイムアウトを別カードで表示。
- Animation Parameters: 任意の検証用Animator Controllerを指定すると、Triggerと選択Layer内の一意なState名/Tag候補を選択でき、存在チェックを表示します。検証用ControllerはAssetの追加パラメータではありません。
- S2P2BossReferences: 必須パラメータ・個別の弱点ケーブル・壁地点・ワイヤー・後続工程の演出地点を分類。ID・弱点部位の重複や参照不足を表示。配列の4要素化とID振り直しは明示操作・確認後のみ行います。
- Tools > OVER GRIND > Boss2 > P2 > Run Foundation Checks: 専用結果ウィンドウで項目別の成功・失敗を確認します。
- Light/Dark Themeに合わせた共通Editor UIを使用。ゲーム側のSerializedField名、既定値、ランタイム処理は変更していません。

## 3. Animator接続

Animation Parametersでは、再生要求のTrigger名と、実再生を確認するState名またはTagを別々に設定します。監視名は対象Layer内で一意にしてください（旧フルパスも監視用の互換設定として使用できます）。

| 行動 | Trigger（初期推奨名） | 監視State名の例 |
| --- | --- | --- |
| Idle | Idle | S2P2_Idle |
| 左前のけ反り | Recoil_FL | S2P2_Recoil_FL |
| 右前のけ反り | Recoil_FR | S2P2_Recoil_FR |
| 左後のけ反り | Recoil_RL | S2P2_Recoil_RL |
| 右後のけ反り | Recoil_RR | S2P2_Recoil_RR |

- Any Stateから待機/各のけ反りへのTransitionを作り、該当Triggerを条件にします。Has Exit Time OFF、遷移先オフセット0。のけ反りは途中割り込み可能にするため必要なTransitionのInterruption Source等を設定します。
- IdleはLoop Time ON、RecoilはLoop Time OFF。Recoilは実際のクリップ末端を監視するため、自動Exit TimeでIdleへ先行遷移させないでください。正常終了後、Graphの後続Stateが次のTriggerを発行します。
- Idleは待機タイマーのまま。現在Idleが再生中なら再要求しません。Triggerがない場合は警告してタイマーのみ進行します。
- Recoil安全タイムアウト（初期10秒）は設定ミスや永続待機への保険です。正常時のアニメーション時間を短縮するためのパラメータではありません。
- Recoil素材欠損は失敗扱い。最後のRecoilが失敗した場合はエラーログを出してP2完了を安全に通知するフォールバックを維持します。
- 地上行動のTriggerと区間遷移設定は [P2_AnimatorTrigger_Setup.md](P2_AnimatorTrigger_Setup.md) を参照してください。

## 4. Behavior Graphの最小検証

P2のBehaviorGraphAgentのGraphに「Run S2P2 Boss Idle」を追加し、ControllerObjectへBossControllerを設定します。Idleの終了後に再評価するループ（失敗時も適切に再評価）に接続してください。通常攻撃ノードは工程3の地上行動手順を参照してください。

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
- BossRootにS2BossPhaseTransitionHandlerを置くことで、強制IdleをP2専用処理へ委譲し、完了待機中にはStateを上書きしません。直接StateMachine変更や外部からTransformを書き換える処理は引き続き避けてください。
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

次は実装済みの[Motion Curveランタイム・Maya正規化JSON・Unityプレビュー編集ツール](../../Tools/MotionCurves/README.md)を方向転換と弱点数別の移動アニメーションへ適用する予定です。その後、各攻撃・ワイヤー・波・子蜘蛛発射につなげます。

現環境にはUnity、C#コンパイラがないため、ソースは既存APIとの静的照合・ファイル検査のみ実施しています。Editorチェックコードは同梱ですがUnity上での実行は未検証です。BossRoot補完では共通ランタイムソースを一部変更していますが、Scene/Prefab/Animator Asset作成は行っていません。


## 9. BossRoot基盤の補完と攻撃設定

### コンポーネント構成

- BossRoot：既存共通コンポーネントに `S2BossAttackDamageController`、`S2BossPhaseTransitionHandler` を追加する。S1専用DamageController/TransitionHandlerは割り当てない。新規BossRootを組む際には抽象型のRequireComponentがあるため、具体的なS2 DamageControllerを先に追加する。
- Phase2Root：既存のP2 References、Objective、Coordinatorに加え、`S2P2BossAttackSettings`、`S2BossPhaseAttackSettingsProvider`、`S2P2BossPhaseParameterProvider` を追加する。
- BossControllerのAttackDamageControllerにはS2の具体型を指定する。Providerの参照も同じBossRootのController/Registryへ接続する。BossPhaseControllerのPHASE_2にS2のProviderを設定する。
- S2P2BossPhaseParameterProviderは既存P2 Referencesを参照してAssetを登録する。Assetの二重管理は行わない。将来は `owner.PhaseParameters.TryGet<S2P2BossStateParameterAsset>(out var asset)` でも取得可能。既存S1のコンストラクタ・ChargeAttack/SequentialChargeAttackは互換維持。
- Scene/Prefab/Animator/既存Assetは変更していない。攻撃判定を配置していない段階ではProviderを未割当のまま検証してよい。未設定の警告は正常な攻撃テストが可能になった時点で解消する。

### P2完了時の保持

全弱点破壊後にCoordinatorが最後のRecoil又はDown姿勢引き継ぎを完了してからObjectiveが通知する。
S2BossPhaseTransitionHandlerはその通知を受け、StateMachineのUpdate/FixedUpdateを止め、対象Behavior GraphのAgentを停止、本体Hitboxを無効化し、Animator速度を0、移動RigidbodyをFreezeAllにする。状態のOnExitやPhaseRootの無効化は行わない。完了したワールド座標/回転はHeldPosition/HeldRotationで取得できる。CompletionHeldイベントは将来のカットシーン用。
P3への自動遷移、カットシーン、Down State自体は未実装。解除は後続処理が明示的に行うか、PhaseChangedでP2以外になったときに元のAnimator速度・物理制約を復元する（保持前の速度・制約を復元するが、物理の速度は再付与しない。Down Stateが既に別の制約を設定した場合の復元方針はその実装時に接続する）。
絶対位置を書き換える外部処理やKinematic RigidbodyのMovePosition等までは禁止しないため、引き継ぎ中に外部から姿勢を上書きしないこと。

### 本体攻撃の登録方法

1. Create > Game > Attack > Attack Identifier で攻撃IDを作成する。
2. Create > Game > Parameters > Boss > S2 Boss Attack Damage Parameter でフェーズ専用Assetを作成する。
3. Attack Settingsに攻撃種類とIDを割り当てる。ボス2では攻撃設定側のTrigger名は任意。再生要求はAnimation/Ground ParametersのTrigger、攻撃開始/終了時刻はAnimation Eventに従う。
4. ダメージAssetで各AttackIdentifierにHitbox ID・ダメージ量を登録する。
5. Phase Attack Settings ProviderのHitbox対応に実際のAttackHitboxを登録する（1IDに複数判定可）。Hitboxは専用子GameObjectへ配置し、BossRoot本体やPhaseRootに登録しない。既存AttackHitbox.DisableHitboxは自身のGameObjectを無効化するため。
6. 攻撃設定に同じAttackIdentifierと使用Hitbox IDを設定する。ボス2ではグループのID集合とダメージ設定のID集合が一致する必要がある。負数・重複・未設定・別BossRootへの参照は拒否する。
7. 概要タブで対応表・エラーを確認する。ダメージ値はここで仕様確定しない。新規行の初期値0は調整が必要。

本段階の候補ID：FOOT_FL/FR/RL/RR・FANG・BODY。P2の攻撃種類候補：TURN_FOOT_FL/FR/RL/RR、STOMP_FL/FR、CHARGE。攻撃Stateおよび素材の具体的な接続は次工程で確認する。独立する電撃波・子蜘蛛は本体Registryに含めない。

後続の攻撃StateはAnimationEvent受信時に `TryGetAttackIdentifier` でIDを取得し、`BossController.TryEnableAttackHitboxes(id)` で有効化する。終了イベントは既存RegistryのDisableHitboxesに接続する。S2の既存EnableAttackHitboxes呼出も設定失敗時は有効化しない。ボス1は従来の挙動を維持する。AnimationEventのPayload拡張、攻撃State、実物リング判定、子蜘蛛は今回追加しない。

### Editorの操作

- BossAttackSettings：検索、攻撃別カード、ID/Trigger、任意のAnimator Controllerから実際のTrigger候補選択。S1はTrigger必須、S2は任意。
- BossPhaseAttackSettingsProvider：概要（攻撃・Hitbox・ダメージの照合と検証）、ダメージ設定（共有Assetの直接編集）、Hitbox対応、攻撃設定、参照設定、マニュアル。参照取得は明示ボタンで未設定のみ埋める。
- AttackDamageParameterAsset：既存Editorを改修し、検索、攻撃・Hitbox別カード、並べ替え（上下矢印）、検証、マニュアルを追加。ダメージは非負整数。削除前確認、SerializedPropertyによるUndo/Prefab Override対応。Play Mode中の設定編集は無効。検証用Controllerや検索は保存しない。
- 検証は読み取り専用で、実行時ApplyDamageSettings/ClearDamageSettingsをEditorから実行しない。S1ではダメージとグループの不一致を警告とし、既存ランタイム動作を変えない。
- 全Inspectorは同じEditorUiのテーマ配色を使用。追加の外部ライブラリ不要。

### 動作確認

Tools > OVER GRIND > Boss2 > P2 > Run Root Attack Checks で、型別パラメータ、S1/S2のTrigger契約、正常な攻撃グループ生成、重複/ダメージ欠落の拒否を検証する。既存Asset・Sceneには保存しない。
実機では別途、S1のPrefabで強制Idleと攻撃判定の動作、P2の4本目破壊時の最終リアクション終了・Down保持・位置/姿勢維持・Graph停止・再度の強制Idle拒否、攻撃設定Inspectorの両テーマ/狭い幅/Undo、Animation Eventでの判定開始・停止を確認する。
現時点ではUnity実機コンパイルやPlay Modeテストは未実施。

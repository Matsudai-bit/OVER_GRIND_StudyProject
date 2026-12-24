# ボス2 P2 工程3 — 地上行動の設定手順

対象 Unity 6000.3.17f1 / Stage2_Boss2_CodingConvention_Refactor。工程1・2、BossRoot/攻撃設定の手順書 `P2_Foundation.md` とは別資料です。既存Scene、Prefab、Animator Controller、Behavior Graphは上書きしません。Trigger移行に合わせ既存設定AssetにTrigger名を追加しています。

## 1. 完成時の流れ

```text
Idle → 地上行動選択
       ├─ Turn → StompApproach → Stomp → Idle
       ├─ WallAttach（工程4で実装）
       └─ Idle（利用可能行動なし・波の残留中）
```

通常終了ではクリップを途中で切らず、物理移動は実際のAnimator正規化時刻に従います。区間の終了姿勢をRigidbodyへ反映し、到達後に次へ進みます。弱点のけ反り・P2完了等の上位割り込みでは現在姿勢のまま中断できます。発生済みの独立衝撃波は残ります。

## 2. Phase2Root / BossRoot

| 配置先 | 追加・確認対象 | 内容 |
| --- | --- | --- |
| Phase2Root | S2P2BossGroundReferences **追加** | 地上行動Asset・波Prefab・Event Receiver。履歴表示あり |
| Phase2Root | S2P2BossReferences | 既存のState/Decision/Animation Parameters、弱点4本、StompWaveOriginFL/FR |
| Phase2Root | BossPhaseReferences | Player Transform、NavMeshSurface、NavMeshFootprint、GroundCollider |
| Phase2Root | S2P2BossWeakCableObjective / InterruptCoordinator | 工程1の登録をそのまま使用 |
| Phase2Root | S2P2BossAttackSettings / S2BossPhaseAttackSettingsProvider | 既存の攻撃ID・本体Hitbox・ダメージ設定 |
| BossRoot | BossController / BossMotor / BossNavigation / BossStateCoolTimeManager | 既存共通基盤を使用 |
| 実際のAnimatorと同じGameObject | S2P2GroundAnimationEventReceiver **追加** | Animation Clip EventをState側セッションへ中継 |

- `S2P2_StompWaveOrigin_FL` / `S2P2_StompWaveOrigin_FR` は足の接地点に配置。波は発生時のワールド位置に固定・水平に拡大します。
- NavMeshは該当フェーズのSurfaceをBakeし、FootprintのBoxColliderの底面が床に合うよう設定。予測曲線上の底面の4頂点と頂点間の移動経路を検証します。動的障害物やNavMesh内部の小さな穴を完全に検出する方式ではありません。
- Animatorは Apply Root Motion をOFF、Culling ModeはAlways Animate推奨。その他のAnimator制御から同じ区間を強制上書きしないでください。BossMotorのRigidbodyと移動階層の設定を確認します。

## 3. ScriptableObject：地上行動

Project右クリック → Create > Game > Boss > S2 > P2 > Ground Parameters。例: `SO_S2P2_BossGroundParameters`。GroundReferencesの地上行動パラメータに登録します。

| タブ | 設定 | 初期値/説明 |
| --- | --- | --- |
| 共通 | PhaseのInt名 | ActionPhase（既存命名に合わせ変更可） |
| 共通 | 区間更新Trigger | ActionAdvance（物理終端確認後に発行） |
| 共通 | 区間の異常時上限 | 30秒。正常時の待機時間ではない |
| 共通 | NavMesh予測分割数 | 16 |
| 共通 | 位置・回転終端許容誤差 | 0.05m / 0.5° |
| 共通 | 予測線を表示 / 表示時間 / Footprintも表示 | ON / 5秒 / ON |
| 旋回 | 最大反復回数 / 最大縮小率 | 12 / 50%。基本回転量・正面許容角は既存StateParametersの40°/45° |
| 接近 | 攻撃可能距離 / 最大反復回数 | 仮10m（Root→Player水平距離）/ 20回 |
| 接近 | 弱点数0〜3別の開始・反復・終了 | 各3区間、速度倍率1.0 |
| 踏みつけ | FL/FR別の開始・反復・終了 | 各3区間、速度倍率1.0 |

### Animatorの区間

Animatorに上記の名前のInt（ActionPhase）と区間更新Trigger（ActionAdvance）を作成してください。各行動の開始区間に固有のTriggerを設定します。各区間の監視State名またはTagは再生確認にのみ使用します。Layer Indexは既存AnimationParametersの設定を使用します。設定例と既存テストAnimatorからの移行手順は [P2_AnimatorTrigger_Setup.md](P2_AnimatorTrigger_Setup.md) にまとめています。

| 行動 | 開始 (0) | 反復 (1) | 終了 (2) |
| --- | --- | --- | --- |
| 左/右旋回（各） | 100f | 120f | なし |
| 接近・破壊0本 | 90f | 30f | 60f |
| 接近・破壊1本 | 120f | 45f | 60f |
| 接近・破壊2本 | 120f | 60f | 90f |
| 接近・破壊3本 | 150f | 75f | 90f |
| 左/右踏みつけ（各） | 180f | 90f | 120f |

フレーム数は承認済み依頼書の制作指示値であり、ランタイムでは固定秒数やフレーム数として使用しません。通常区間は **Loop Time OFF**（反復区間も含む）にします。プログラムは実再生開始後のnormalizedTimeと物理終端を監視し、1周の末端で次のPhaseを設定してActionAdvanceを要求します。Animatorの遷移条件にはActionAdvanceとActionPhaseの両方を設定してください。自動Exit、Has Exit TimeはOFF（末端はコードで確認済みのため）。同じ反復Stateへの自己遷移では遷移先オフセット0にして先頭から再生します。移動区間のブレンド時間はまず0から調整してください。

### 各区間のMotionCurve

- MotionCurveEditor（Tools > Animation > Motion Curve Editor）で実クリップを設定し、フレーム/秒の表示切替とモデルプレビューでXYZの位置・回転曲線を調整します。
- 地上行動Assetの各区間にMotionCurveAsset、移動XYZ（m）、回転XYZ（度）、往復変位倍率を設定。進捗曲線0→1が実際の区間変位に対応します。
- 「Maya / 曲線の参照変位を反映」でアセットのReferenceTranslation / ReferenceEulerを初期値としてコピーできます（Undo可）。モデルスケール、軸、単位は必ず確認してください。
- 旋回LoopのみY回転量はStateParametersの基本回転角×方向と残角の補正で上書きします。補正の最低角を最大縮小率で調整します。曲線はYの回転進捗を決めます。
- 接近は4種類それぞれの歩幅・停止距離を設定。全破壊（4本）時は接近を開始しません。Loopの移動量をプレイヤーとの距離によって途中縮小することはしません。安全NGまたは攻撃可能距離に達したらクリップ末端からEndを再生。End後の距離/向きが不足する場合は踏みつけを実行せず、Graphが再評価します。
- 踏みつけでRootが静止する区間は曲線を空欄、移動/回転量を0にできます。曲線を設定すれば旋回・移動と同様に安全確認します。
- 足滑り軽減は移動クリップの実歩幅・実曲線、再生速度、Root Motion OFF、現物の調整に依存します。自動IKや足の接地補正は今回の機能ではありません。

### 地上行動ログ（Play中）

「共通」→「地上行動ログ」→「診断機能を有効にする」をONにし、必要に応じて「Consoleへ出力」「直近の実行ログを記録」「詳細診断カテゴリ」を設定します。Console出力ONの場合はConsoleで `S2P2 GroundTrace` を検索します。Idle・旋回・接近・踏みつけの区間進行、要求拒否・割り込み・AnimatorやNavMeshの失敗理由を時系列で確認できます。初期値はすべてONです。Console出力をOFFにしても記録ONなら保存できます。Play Mode停止後は同じ欄の「直前のログを出力 (.txt)」で直近1回の実行分だけを保存できます（次回Playで保持分を置換、自動保存なし）。ログの読み方と調査手順は [P2_GroundAction_DebugLog.md](P2_GroundAction_DebugLog.md) を参照してください。

### 移動予測デバッグ（Play中）

1. Ground Parametersの「共通」タブ →「移動予測デバッグ」で「予測線を表示」をONにします。
2. Play ModeでSceneビューのGizmosをONにします。Gameビューで確認する場合もGizmosをONにします。
3. 旋回・接近・MotionCurveを使用する踏みつけの各区間について、開始姿勢から予定終端までを予測分割数に従って表示します。Footprint表示をONにすると、底面4頂点の移動経路と開始・終端・失敗位置の枠も表示します。

| 色 | 意味 |
| --- | --- |
| 水色 | 現在の開始姿勢 |
| 緑 | NavMeshの事前検証に通過した経路（アニメーション再生成功を保証するものではない） |
| 赤（×） | 最初に拒否された姿勢と、その直前からの経路 |
| 黄 | 最初の拒否位置より後の予定経路（NavMesh未検証） |

移動・旋回が拒否されても、再試行したときは毎回設定された秒数だけ描画します。停止区間への切り替え前の反復可否確認でもNGの経路を表示します。通過した反復可否確認は実行時の表示と重複させません。再生途中の安全性NGでも、拒否された物理移動を赤で表示します。区間設定不備で曲線そのものを検証できない場合は、可能なら設定変位を赤い直線で示します（曲線の予測ではありません）。姿勢の参照を取得できない場合や距離条件等で移動を試行していない場合、曲線のない静止区間は表示されません。

既存の安全判定・State遷移・再試行の条件は変更しません。通常の製品Buildでは予測線を表示しません。表示はUnityのデバッグ線で、ゲーム内演出用ではありません。表示時間中は過去の試行の線も残ります。

## 4. アニメーションイベント・ダメージ

`S2P2GroundAnimationEventReceiver` の次のメソッドをAnimation Eventに設定します。

| Function | intParameter | 設定時点 |
| --- | --- | --- |
| NotifyS2P2GroundAttackStart | 下表のID | 足が接地して攻撃判定を開始するフレーム |
| NotifyS2P2GroundAttackEnd | 同じID | 判定を終了するフレーム |

| int | S2P2BossAttackType | 用途 |
| --- | --- | --- |
| 0 | TURN_FOOT_FL | 左前脚の着地 |
| 1 | TURN_FOOT_FR | 右前脚の着地 |
| 2 | TURN_FOOT_RL | 左後脚の着地 |
| 3 | TURN_FOOT_RR | 右後脚の着地 |
| 4 | STOMP_FL | 左踏みつけ |
| 5 | STOMP_FR | 右踏みつけ |

旋回/接近は0〜3を必要な区間で設定。専用踏みつけStartには対応脚の4または5を設定してください。踏みつけStartの最初の有効なAttackStartイベントで足裏判定を有効化し、同じ瞬間に波を一度発生させます。Loop/Endには波発生イベントを置かないでください。区間終了・のけ反り時には本体判定だけを解除します。AttackEndは必ず指定し、通常終了の直前フレームより前で判定終了するよう調整してください。

既存の `S2P2BossAttackSettings` に種類→AttackIdentifier、`S2BossPhaseAttackSettingsProvider` に攻撃ID→Hitbox Group→ダメージの対応を登録します。攻撃設定が成立しない場合、当たり判定と波を開始しません。従来のS1アニメーションイベントは変更しません。

## 5. 独立衝撃波Prefab

1. Create > Game > Combat > Ground Shockwave Parameters で `SO_S2P2_StompWaveParameters` を作成。
2. スケール(1,1,1)の空GameObject `PF_GroundShockwave_Stomp` にGroundShockwaveを追加（Rigidbodyは自動追加）。RootはActive、Rigidbodyはkinematic、重力OFF。
3. ParametersにAssetを設定。Prefab化し、GroundReferencesの踏みつけ波Prefabに登録。
4. VFXを用意できたらPrefabの子に配置し、任意のVisualに登録。VisualはRadiusに応じXZスケールする簡易接続です。Visual Reference Radiusは元VFXの半径。VFX Graph等で別制御する場合は `Radius` / `RadiusChanged` / `ExpansionFinished` を使用。ParticleSystemの発生終了はParticles配列を登録して制御できます。
5. AttackIdentifierとプレイヤーHurtboxのLayer、判定自身のLayer、ダメージを指定。Layer Collision Matrixが衝突を許可していることも確認。ダメージ初期値0はわざと未設定扱いです。
6. Prefabには手動のリングColliderを置く必要なし。ランタイムに台形柱Convex MeshColliderを分割生成し、最大半径の形状を基に位置とスケールのみ変化させます。中央は中空で、分割数が少ない場合や小半径では形状が近似になります。1波ごとにメッシュを生成し、波完了時に破棄します（プールは後工程で検討）。

| 項目 | 仮初期値 |
| --- | --- |
| 開始外半径 / 最大外半径 | 1m / 20m |
| リング幅 / 高さ | 0.8m / 1m |
| 拡大速度 | 10m/s |
| Convex分割数 | 32 |
| 余韻 | 1s |
| Damage / AttackIdentifier / TargetLayers | 要設定 |

波は最大半径を1物理ステップ保持した後に判定を止め、VFX余韻の後に消滅します。踏みつけStateはこの消滅を待ち、再生中の反復クリップ末端からEndへ移ります。波側の対象別無敵時間や再ヒット履歴は作っていません。既存AttackHitboxの連続判定経由でPlayerの無敵処理を使います。分割境界の重複判定、波速度がFixedUpdate間隔に対して大きいときのすり抜けをPlay Modeで確認。設定値は仮値のため実ステージの寸法に合わせて調整してください。壁による遮蔽・複数波の通電・音声ハンドル/実VFX素材の接続は工程5で扱います。

## 6. Behavior Graph

既存のP2 Graphに新規ノードを追加してください（Graph自体は今回編集していません）。

| ノード | Blackboard |
| --- | --- |
| Run S2P2 Boss Idle（既存） | ControllerObject |
| Select S2P2 Boss Ground Action | ControllerObject, WallAvailable (bool), ShouldStomp (bool), ShouldAttach (bool) |
| Run S2P2 Boss Ground Stomp | ControllerObject, AllowRepeatedStompForTesting (bool) |

本番構成: Idle → Select → ShouldStompがtrueならGround Stomp、ShouldAttachなら工程4の壁張り付きへ、どちらもfalseならIdleの再評価。Selectorは初回40%、壁後80%、踏みつけ連続禁止、クールタイム・利用可能条件を既存Decisionで判定します。工程3ではWallAvailableをfalseにしてください。本番条件では壁行動未実装のため一度踏みつけた後はIdleが続くことが正常です。

工程3の繰り返し確認**専用**: Idle → Run S2P2 Boss Ground Stomp → Idle の反復でAllowRepeatedStompForTestingをtrueにすると、工程4未接続でも連続禁止のみを一時解除します（クールタイム・波終了の条件は維持されます）。本番ではfalseに戻し、Selectノードと接続します。

Ground Stompノードは調停器のチケットでTurn / StompApproach / Stompを順に要求します。上位割り込みが起きた場合は失敗としてGraphに返し、次の踏みつけを勝手に再予約しません。

## 7. Play Mode確認表

| 確認項目 | 期待結果 |
| --- | --- |
| 前・左・右・真後ろのPlayer | 必要な旋回だけ再生。区間末端で完了 |
| 弱点0〜3本で接近 | 本数別の専用Clip、曲線、速度倍率を使用 |
| 足接地イベント / 判定終了イベント | 対応IDだけ有効化・解除 |
| Playerが動く / NavMesh境界 | 途中で通常停止せず、次の区間を安全検証。到達できない場合は再評価 |
| FL/FRへのPlayer相対位置 | 専用踏みつけを選択、同値の場合は交互 |
| 波拡大 / 余韻 / Loop末端 | 完了までStompLoop、波消滅後の区間末端でEnd |
| 波発生直後に弱点切断 | 本体のみのけ反り。波は独立して継続 |
| 複数分割に同時接触 | Player無敵時間が再ヒットを管理していること |
| 不正なTrigger/監視State/Curve/攻撃ID | 失敗として復帰し、判定が残らないこと |

Tools > OVER GRIND > Boss2 > P2 > Run Ground Action Checks でシーンを変更しないデータ契約チェックを実行できます。既存のFoundation Checks / Root Attack Checks、Tools > Animation > Motion Curve Checks も併せて実施してください。Editor内チェックはPlay Modeの動作・実クリップのイベント検証を代替しません。

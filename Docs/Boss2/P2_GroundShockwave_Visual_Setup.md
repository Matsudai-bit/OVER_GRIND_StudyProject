# P2 踏みつけ衝撃波の表示方式・設定手順

## 1. 表示方式の選択

Phase2Rootの `S2P2BossGroundReferences` →「踏みつけ波 · 表示方式」で選択します。

| 表示方式 | 波Prefab | 波パラメータAsset | 用途 |
| --- | --- | --- | --- |
| 生成メッシュ（Prefab不要） | 不要 | 必須 | 素材待ち・当たり判定の確認 |
| Prefab（直接制御・半径同期） | 使用 | 必須（Prefabからも取得可能） | 波の半径に合わせてVisualを拡大 |
| Prefab（既存EffectEmitter） | 独立波Prefabは不要 | 必須 | 既存EffectCatalogのParticleSystem素材を再生 |

旧設定は「Prefab（直接制御）」のまま保持します。波パラメータAssetを直接登録した場合は、そのAssetがPrefab内の設定より優先されます。どちらも未設定なら必須設定エラーです。

## 2. 生成メッシュで確認する（最短設定）

1. 既存の GroundShockwave Parameters Asset を参照するか、Create > Game > Combat > Ground Shockwave Parameters から作成します。
2. 波パラメータAssetに開始半径・最大半径・リング幅・高さ・拡大速度・Convex分割数・余韻秒数・Damage・AttackIdentifier・Target Layers・Hitbox Layerを設定します。
3. Phase2RootのGround Referencesを選択し、波パラメータAssetと「生成メッシュ（Prefab不要）」を設定します。
4. Materialは任意です。空欄なら内蔵の橙色Unlitを使用します。カスタムMaterialは不透明のUnlitを推奨します。
5. P2 ReferencesのStompWaveOriginFL / FRを両方設定し、踏みつけをPlay Modeで実行します。

波の生成時に独立したGameObject、Rigidbody、分割Convex MeshCollider、AttackHitboxを生成します。描画は各Colliderと同じ頂点・ローカルTRSを利用した1つのMeshRendererです。頂点配列と三角形は一度確保し、再生中は描画メッシュの頂点・法線・境界を更新します。判定用MeshColliderの形状や判定条件は変更しません。メッシュは判定終了と同時に非表示になります。余韻秒数は他の方式と同じ値で待ちます。

## 3. Prefab直接制御

1. RootのLocal Scale=(1, 1, 1)のGameObjectにGroundShockwaveを追加し、Prefab化します。
2. 波PrefabにParametersを指定するか、Ground Referencesで波パラメータを直接指定します。
3. PrefabのVisualにはRootと異なる有効な子Transformを登録し、Visual Reference Radiusを素材の原寸半径に合わせます。XZ方向のみ実半径と同期します。
4. 終端で放出停止するParticleSystemをParticles欄に登録します。VFX Graph等の専用制御はGroundShockwaveのRadius / RadiusChanged / ExpansionFinishedを利用できます。
5. Ground Referencesで「Prefab（直接制御・半径同期）」を選択し、波Prefabを登録します。

Prefabに手動リングColliderは不要です。Materialはフォールバック時に使います。

## 4. 既存エフェクトフレームワーク（推奨：素材自身で拡大する場合）

`EffectEmitter.PlayAt()` を使用します。既存のEffectService、EffectPool、EffectInstance、EffectHandleは変更していません。

1. エフェクトPrefabを既存仕様に合わせ、Rootと同じGameObjectにParticleSystemとEffectInstanceを配置します。
2. EffectDefinitionを作成し、Prefabと `S2P2_BOSS_STOMP_WAVE`（新規EffectId、112）を登録します。必要に応じて別のEffectIdも指定できます。
3. シーンのEffectServiceが使用するEffectCatalogにEffectDefinitionを追加し、プロジェクト既定の事前生成手順と同時再生上限も設定します。
4. BossPhaseReferencesのEffectEmitterを設定し、EffectServiceと接続します。
5. Ground Referencesの「Prefab（既存EffectEmitter）」を選択してEffectIdを指定します。
6. 素材の拡大速度は波と合わせます。拡大時間の目安は `(MaxRadius - StartRadius) / Speed` 秒です。拡大中にエフェクトが終了しないよう設定してください。

既存EffectHandleには半径・スケールを更新するAPIがないため、**この方式ではエフェクト自身で拡大を表現する必要があります**。ゲーム側の半径を完全に反映したい場合はPrefab直接制御または生成メッシュを使用してください。

最大半径で放出を自然停止（GRACEFUL）し、波のEffectTailSeconds経過時は残存粒子を即時停止します。波の寿命はエフェクト素材の再生時間には依存せず、のけ反り時も独立して継続します。

## 5. フォールバック・診断

- Prefab未指定、Rootスケール不正、Visual未指定・不正、EffectEmitter / EffectId不足、ID未登録、プール不足、拡大中にEffectHandleが終了した場合は警告を出し、生成メッシュで波を表示します。
- 生成メッシュのMaterialが未設定またはShaderがサポートされない場合は内蔵Shaderを使用します。
- 波パラメータAssetそのものやDamage・Layerなどの必須設定が無効なら攻撃を開始しません。
- 内蔵Shaderまで利用できない例外的な環境では描画エラーを出します（攻撃進行を維持する方針）。カメラのCulling Maskや、任意Materialの透明度・Shaderなどの描画条件も確認してください。
- Ground References Inspectorでは実行中の実際の表示方式を表示します。Shockwave診断カテゴリとSettingsを有効化すると、要求／実際の表示方式と設定結果が直前の実行ログに記録されます。

## 6. 動作確認

| ケース | 期待結果 |
| --- | --- |
| 生成メッシュ、Prefab/Materialなし、波Assetあり | 内蔵Unlitで表示、波と当たり判定が同期 |
| 生成メッシュ、カスタムMaterialあり | 指定Materialで波を表示 |
| 旧Prefab設定のみ（Visualあり） | 従来の半径同期表示 |
| Visualなし、パラメータは有効 | 生成メッシュへ切替、攻撃継続 |
| 既存EffectIdの登録あり | PlayAtで再生、最大半径で自然停止、余韻後に片付け |
| 既存EffectId未登録またはプール不足 | 生成メッシュへ切替、攻撃継続 |
| エフェクトが途中で自然終了 | 生成メッシュに切替、半径・寿命をリセットしない |
| 波Asset未設定または攻撃設定不正 | 踏みつけ開始拒否、警告 |
| のけ反り割込み | 波と表示は独立して継続 |
| 最大半径到達、余韻経過 | 判定停止後に波・描画Mesh・自前Material・再生Handleを解放 |

Unity Editorでコンパイル・Play Mode・Playerビルドを実際に実行する確認は必要です。

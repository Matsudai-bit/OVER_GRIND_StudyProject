# ボス2 P2 実装順序・進捗

この表は工程3のTrigger・ActionPhase方式への変更時点の進捗です。コードの実装状況とUnityの設定/実機検証を分けて管理します。既存の基盤設定手順（P2_Foundation.md）と新規地上行動設定手順（P2_GroundActions_Setup.md）は別資料です。

| 順番 | 内容 | コード | Unity設定・検証 |
| --- | --- | --- | --- |
| 1 | 共通接続、References、State/Decision Parameters、Idle、優先度/割り込み、弱点Objective、Recoil、抽選基盤 | 実装済 | 設定途中・要検証 |
| 2 | MotionCurve汎用基盤、Maya JSON、フレーム/秒編集、プレビュー | 実装済 | 実アニメーション素材で要調整 |
| 2補足 | S2専用BossRoot、ダメージController、PhaseTransitionHandler、AttackSettings、各Inspector | 実装済 | 既存シーン設定途中 |
| **3** | **地上行動：Turn、StompApproach、Stomp、行動選択、Animation Event、独立波の基本リング判定、Inspector** | **実装済・Trigger方式へ改修** | **Scene/Prefab/Animator/Graph接続・Play Mode確認待ち** |
| 4 | 壁張り付き、太ワイヤー、壁4地点、旋回と引き寄せ | 未着手 | 未接続 |
| 5 | 細ワイヤー4本、通電パルス、順序プリセット、一巡抽選、波の遮蔽/壁衝突、VFX/音声接続 | 独立波の共通部分のみ工程3で先行 | 未接続 |
| 6 | ダウン落下、立ち上がり、ダウン時P2完了姿勢保持（Recoil・Objective基盤は工程1済） | 未着手 | 未接続 |
| 7 | 突進、引き抜き、飛び降り、代替着地点 | 未着手 | 未接続 |
| 8 | 子蜘蛛射出の共通契約、種類/個数プリセット・着地・警告/時間切れ爆発 | 未着手（子蜘蛛本体は対象外） | 未接続 |
| 9 | デバッグ・統合・調整・負荷検証 | 未着手（各工程の簡易Editorチェックあり） | 未検証 |
| 後回し | カットシーン | 未着手 | 未接続 |

## 工程3の追加範囲

- Trigger・ActionPhaseで遷移し、実際のクリップ末端と物理終端に同期するMotionCurve Runner。監視クラスはボスに依存しない。
- 方向転換、弱点数別接近、前脚別踏みつけのState。
- 足接地のAnimation Event、共通AttackSettingsとクールタイム、割り込み調停器への接続。
- 独立した分割Convex MeshColliderリング、VFXの半径・完了待ち。壁遮蔽と通電は工程5まで未実装。
- 地上行動・波・参照のInspectorとデータ契約チェック。
- Behavior Graph接続ノードと設定書。Trigger移行時も既存シーン・Prefab・Animator Controller・アニメーション素材・Graphアセットは変更しない。設定AssetのTrigger初期値のみ追加。詳しくは [P2_AnimatorTrigger_Setup.md](P2_AnimatorTrigger_Setup.md)。

次工程は **4：壁張り付きと太ワイヤー**。各工程のUnity設定と検証は平行作業として継続できるが、現物の設定・動作検証完了をコード実装完了と混同しないこと。工程3で新設した距離、波形状・速度、異常時上限等の初期値は仮調整値であり、依頼書のアニメーション時間を秒数に固定してはいない。

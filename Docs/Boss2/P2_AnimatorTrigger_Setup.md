# ボス2 P2 — Trigger・ActionPhase方式への設定変更

対象: Unity 6000.3.17f1 / Stage2_Boss2_CodingConvention_Refactor

## 1. 変更後の責務

- BehaviorGraph / InterruptCoordinator / BossState: 次の行動、割り込み、完了の判断
- Animator Controller: Trigger・Int条件に従ったアニメーション遷移とブレンド
- AnimatorTriggerPlayback（Library/MotionCurves/Runtime）: 新しいStateの再生開始、正規化時刻、終了、想定外の離脱を監視。UpdateやBoss依存を持たない
- S2P2GroundMotionRunner: 実再生時刻に同期した移動・旋回、NavMesh検証、Rigidbody終端確認
- S2P2GroundAttackSession: 現在の区間から発生したAnimationEventの受付とHitbox所有管理

再生要求と監視識別子を分離しました。監視名は一意のState名（短い名前）またはTag。旧フルパスも監視に限って使用でき、既存のシリアライズ済み参照を維持します。Animator.Playで対象Stateへ飛ばす処理は削除しました。

## 2. 追加・確認するAnimatorパラメータ

既存の `Animator_Boss_S2_P2` は作業中のため変更していません。AnimatorのParametersで以下を設定します。名前はInspector側で変更可能です。

| 型 | 名前 | 用途 |
| --- | --- | --- |
| Int | ActionPhase | 0=開始 / 1=反復 / 2=終了 |
| Trigger | ActionAdvance | 区間末端の進行許可（開始→反復→終了、反復→反復） |
| Trigger | Idle | 待機 |
| Trigger | Stomp_FL / Stomp_FR | 左/右踏みつけ。既存Triggerを使用 |
| Trigger | Turn_L / Turn_R | 左/右旋回 |
| Trigger | Approach_0 / Approach_1 / Approach_2 / Approach_3 | 弱点破壊本数別の接近 |
| Trigger | Recoil_FL / Recoil_FR / Recoil_RL / Recoil_RR | 脚別のけ反り |

区間更新Triggerは共通で、行動開始時には固有Triggerだけを発行します。Phaseの値だけを条件とすると、物理の終端確認前に次の周回に進む可能性があるため、ActionAdvanceを追加しています。

## 3. 踏みつけのAnimator配線例

```mermaid
flowchart TD
    A[Any State] -->|"Stomp_FL"| B[StompLeft / Start]
    B -->|"ActionAdvance & ActionPhase = 1"| C[StompLeft_Loop]
    B -->|"ActionAdvance & ActionPhase = 2"| D[StompLeft_End]
    C -->|"ActionAdvance & ActionPhase = 1"| C
    C -->|"ActionAdvance & ActionPhase = 2"| D
    D -->|"次行動のTrigger"| E[次行動]
```

| Transition | 設定 |
| --- | --- |
| Any State → Start | 固有の開始Trigger。Has Exit Time OFF。Transition Offset = 0 |
| Start → Loop | ActionAdvance **かつ** ActionPhase Equals 1 |
| Start → End | ActionAdvance **かつ** ActionPhase Equals 2（波が開始区間中に消滅した場合など） |
| Loop → Loop | ActionAdvance **かつ** ActionPhase Equals 1。自己遷移を許可しOffset = 0 |
| Loop → End | ActionAdvance **かつ** ActionPhase Equals 2 |
| End → 次行動 | 次行動の開始Triggerで遷移。無条件Exitを作らない |

区間遷移はHas Exit Time OFFにします。コードが現クリップのnormalizedTime >= 1、ブレンド終了、物理終端を確認してからActionAdvanceを発行するためです。Exit Timeの発火条件を重複設定すると、後から発行したTriggerで遷移できない場合があります。

**全区間のLoop TimeはOFF**。反復Stateは1周ごとに自己遷移で再生します。これにより1周ごとに移動・旋回の安全確認、角度補正、波の終了判定を実行します。移動カーブは遷移先Clipの実進捗に従いますが、ブレンドで見た目の接地が変わることがあるため、移動区間はTransition Duration = 0から調整することを推奨します。非移動区間のブレンドは実素材で調整してください。のけ反りへの割り込みを許可するInterruption Sourceも確認してください。

旋回はStartとLoopのみで、完了後は次行動のTriggerへ移ります。接近はStart/Loop/Endを使用します。同じ行動の左右・弱点数ごとのTransitionは別々に接続します。Idleのみ通常のLoop Time ONです。

## 4. ScriptableObject設定

### S2P2BossAnimationParameters

- Idle Trigger = Idle、監視State = 実際の待機State名/Tag
- 各脚のRecoil Triggerと監視State名/Tag
- Layer Index = 実際のAnimator Layer

### S2P2BossGroundParameters

共通タブでActionPhase、ActionAdvanceを指定します。旋回・接近・踏みつけタブでは開始区間に固有Trigger、開始/反復/終了の各区間に監視State名/Tagを指定します。MotionCurve・速度・変位などは従来の設定を維持します。

現在のブランチのテスト素材では、左踏みつけの開始Trigger/監視Stateは Stomp_FL / StompLeft、右は Stomp_FR / StompRight です。既存設定Assetにこの値を反映済みです。ただし、現在のテストAnimatorは左右の仮Startしか持たず、自動Exitも残っています。上表どおりLoop/End、ActionAdvance、IdleのTransitionを設定し、自動Exitを削除してください。仮アニメーションだけでは製品仕様の3区間を完了できません。旋回・接近のクリップとカーブも必要に応じて設定してください。

両AssetのInspectorで検証用Controllerを選ぶとTrigger・一意なState名/Tag候補が表示されます（検証対象は保存しません）。候補の存在チェックは遷移経路・Clipイベントの正しさまでは保証しません。

## 5. BehaviorGraphの確認

既存の Idle → Run ground stomp のノード構成は変更不要です。Repeatはテスト時に使用可能、repeat testは連続攻撃禁止の解除のみです。踏みつけの安全・波・クールタイムなどの条件はそのまま維持します。

| 状況 | 期待結果 |
| --- | --- |
| 開始Triggerが発行されたが遷移しない | カーブを進めず監視待ち。上限後は警告してFailure |
| 開始→反復→自己遷移 | 旧Stateの末端を誤認せず、新しい実再生時刻からカーブ進行 |
| Loop中に波が消滅 | 現在のLoopと物理終端まで待ってEnd |
| 途中のけ反り | 未消費Triggerと曲線を解除、現在姿勢を維持。独立波は継続 |
| 想定外の自動遷移・Loop Time ON | 警告して失敗し、残留Hitboxを解除 |
| 反復自己遷移 | 旧クリップのイベントで新しいHitboxを起動しない |
| 開始待機中 / ブレンド中 | 実再生開始前は移動せず、遷移先のnormalizedTimeで同期 |

Tools > OVER GRIND > Boss2 > P2 > Run Ground Action Checks のTrigger契約チェックも実施してください。今回の環境にはUnity Editorがないため、実際のAnimator遷移・Event・物理同期のPlay Mode検証は未実施です。

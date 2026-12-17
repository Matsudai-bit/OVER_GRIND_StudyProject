# Mayaアニメーションカーブ XYZ JSON 出力形式

Version 1 / OVER GRIND Motion Curve（他プロジェクトでも利用可能）

## 1. 目的

MayaのTransformまたはJointのローカル移動・回転のXYZを、Unityで独立して編集できる6本のイージングカーブに変換するためのデータ交換形式です。元のアニメーションを置き換えるものではありません。

- X軸（時間）: 区間開始0、終端1。元のフレーム番号とFPSも保存。
- Y軸（値）: 無次元の変位進行度／往復変位。推奨範囲 -1.0 ～ 2.0。空間上のY軸とは異なります。
- 元の値、符号、移動量、回転量を失わないように保持します。
- UTF-8のJSON、拡張子 .json。NaN / Infinity は禁止。

## 2. 最上位構造

| キー | 型 | 意味 |
|---|---|---|
| schemaVersion | int | 1（必須） |
| kind | string | "mayaMotionCurve"（必須） |
| sourceNode | string | Mayaの出力元ノード名（長いDAGパス推奨） |
| timeUnit | string | Mayaの時間単位。film、ntsc、60fps等 |
| linearUnit | string | Mayaの距離単位（cm、m等） |
| angularUnit | string | Mayaの回転単位（deg、rad等） |
| upAxis | string | y または z |
| rotateOrder | string | xyz / yzx / zxy / xzy / yxz / zyx |
| metersPerLinearUnit | number | 距離をUnityのm相当に変換する係数（正の値） |
| degreesPerAngularUnit | number | 角度を度へ変換する係数（正の値） |
| frameRate | number | FPS（小数可、正の値） |
| startFrame | number | 開始フレーム |
| endFrame | number | 終了フレーム（開始より大きい） |
| durationSeconds | number | (endFrame - startFrame) / frameRate |
| sampleStepFrames | number | サンプリングの基本フレーム間隔（小数可、正の値） |
| channels | array | 下記6チャンネルを1つずつ格納 |

チャンネル名は translateX、translateY、translateZ、rotateX、rotateY、rotateZ の6種。重複や欠損は禁止します。順序は任意ですが、書き出しツールではこの順序です。

## 3. チャンネルとサンプル構造

| キー | 型 | 意味 |
|---|---|---|
| attribute | string | 上記のチャンネル名 |
| interpolation | string | "linearSampled"（サンプル間の線形補間） |
| sourceKeyFrames | number[] | 出力範囲内にある元キーフレーム時刻（補助情報） |
| normalization | object | 正規化情報 |
| samples | array | 2～12,000件の時間昇順サンプル |

各サンプル:

| キー | 型 | 意味 |
|---|---|---|
| frame | number | Mayaのフレーム番号（元タイムライン） |
| time | number | (frame - startFrame) / (endFrame - startFrame) |
| rawValue | number | サンプリングされた元のローカル値（MayaのUI単位） |
| value | number | 正規化済みのY値 |

全軸についてtime=0、time=1の両端点を必ず含みます。同一時刻の重複は禁止です。ツールは基本サンプル間隔と6軸すべての元キーの時刻を合わせてサンプリングします。

## 4. 正規化の仕様

定義：v(t) = 元の値、s = v(0)、e = v(1)、d = e - s、a = max(|v(t) - s|)。浮動小数誤差を吸収する判定閾値は 1e-8 × max(1, a) です。

| normalization 内のキー | 意味 |
|---|---|
| mode | progress / excursion / constant |
| sourceStart | s |
| sourceEnd | e |
| referenceAmount | progressなら符号付きd、excursionならa、constantなら0 |
| canonicalMin / canonicalMax | 縮尺調整前の正規化値の最小／最大 |
| rangeExceeded | 初期正規化が推奨範囲を超える場合 true |
| rangePolicy | keep（形状保持・範囲警告）/ scale（均一縮尺） |
| valueDivisor | 縮尺除数、1以上 |

### 4.1 progress：通常のイージング

終点が始点と異なる軸。

    canonical(t) = (v(t) - s) / d

例: 100cm → 130cm → 200cm は 0 → 0.3 → 1。100cm → 70cm → 0cm でも 0 → 0.3 → 1 となり、d=-100cmで方向を保持します。逆方向への予備動作があれば負値、行き過ぎがあれば1より大きい値になります。

### 4.2 excursion：往復変位

始点・終点が同じで、途中の値が変化する軸。

    canonical(t) = (v(t) - s) / a

例: 0cm → 8cm → 0cm は、0 → 1 → 0、referenceAmount=8cm。上下動や左右の揺れをゼロに消さないために分けます。Unityでは基準量と倍率を用いて評価し、始点・終点の微小誤差は線形残差除去で補正します。

### 4.3 constant：変化なし

全サンプルが始点とほぼ同じ場合、canonical=0、referenceAmount=0。Unityへ読み込んだ際は参考移動量が0の線形進行度カーブへ置換します。後から任意の目標量を設定しても利用可能です。

### 4.4 -1.0 ～ 2.0への調整

切り捨ては行いません。keepならD=1。scaleなら以下の一様な縮尺を適用します。

    D = max(1, canonicalMax / 2, canonicalMin / -1)
    value(t) = canonical(t) / D

progressの終点はscaleを行うと1/Dになる場合があります。Unityの評価式は端点差で再正規化するため、元の時間と変位の関係を保ちます。excursionはUnity側の基準振幅にDを掛けて補償します。

progress / excursion の元サンプルは理論上次式で復元できます（丸め誤差を除く）。

    rawValue = sourceStart + value * valueDivisor * referenceAmount

元rawValueも各サンプルに保存します。推奨範囲は編集を容易にするためのもので、実際の変位を制限する上限ではありません。

## 5. 記述例

以下は1チャンネルの抜粋です。この抜粋単体はインポート不可。全6軸を含む実際のサンプルは同梱の MayaMotionCurveExample.json を使用してください。

```json
{
  "attribute": "translateZ",
  "interpolation": "linearSampled",
  "sourceKeyFrames": [100, 130, 160],
  "normalization": {
    "mode": "progress",
    "sourceStart": 0,
    "sourceEnd": 100,
    "referenceAmount": 100,
    "canonicalMin": 0,
    "canonicalMax": 1,
    "rangeExceeded": false,
    "rangePolicy": "keep",
    "valueDivisor": 1
  },
  "samples": [
    {"frame": 100, "time": 0, "rawValue": 0, "value": 0},
    {"frame": 130, "time": 0.5, "rawValue": 30, "value": 0.3},
    {"frame": 160, "time": 1, "rawValue": 100, "value": 1}
  ]
}
```

60 FPS、100～160fなら、区間の長さは1秒。Unityの距離変換係数が0.01の場合、基準移動量は +1m です。

## 6. Unity側の軸・単位の変換

Unityの移動XYZおよび回転XYZは別々に、Mayaの±X、±Y、±Zを1回ずつ対応付けます。同じ元軸を2回使用することはできません。初期設定は同じ軸・同じ符号です。この設定が正しいとは限りません（FBXの座標変換、リグ、モデルの向きに依存します）。

進行度のカーブ形状はそのまま、基準量に符号と単位変換を適用します。Unityの位置はm、回転は度として使用します。Mayaの回転順、Joint Orient、親階層の変換を一般的に自動変換するデータ形式ではありません。三軸複合回転はUnityの開始姿勢基準の相対Euler角との違いを確認してください。

## 7. 出力ツールの使用方法

1. Maya（Python 3版）でモーションを保持するTransformまたはJointを選択します。
2. Script EditorのPythonタブで、スクリプトを置いたフォルダを指定して実行します。

```python
import sys
sys.path.insert(0, r"C:\Tools\MotionCurve\Maya")
import MayaMotionCurveExporter as exporter
exporter.show()
```

3. 「選択を使用」、開始・終了フレーム、サンプル間隔（通常1f、速い動きは0.25f等）、Y範囲外の扱いを指定。
4. 「JSONを書き出す」で保存。
5. Unityの Tools > Animation > Motion Curve Editor で軸対応を指定し、JSONを読み込みます。

UIを介さずプログラムから利用する例:

```python
data = exporter.export_data("|MotionRoot", 100, 160, step=0.25, scale_to_range=True)
exporter.write_json(r"C:\Temp\Turn.json", data)  # 既存ファイルは上書きしない
```

元のGraph Editorのキーやシーンは変更しません。Mayaのカーブ接線そのものではなく評価値を記録する方式です。接線の厳密な再現やフレーム間の急激な動作は保証しません。動的な拘束・シミュレーション・時刻依存の評価は事前Bakeを推奨します。

## 8. 参考API

- Autodesk Maya Python command getAttr: https://help.autodesk.com/cloudhelp/2026/ENU/Maya-Tech-Docs/CommandsPython/getAttr.html
- Unity AnimationCurve: https://docs.unity3d.com/6000.0/Documentation/ScriptReference/AnimationCurve.html

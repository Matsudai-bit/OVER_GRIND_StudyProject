using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MotionCurves.EditorTools
{
    /// <summary>独立したPreviewScene相当の描画領域に、見た目だけのモデルを生成してプレビューします。</summary>
    public sealed class MotionCurveVisualPreview : IDisposable
    {
        // 移動軌跡の評価分割数。
        private const int PATH_STEPS = 80;
        // プレビューカメラの画角。
        private const float CAMERA_FOV = 35f;
        // モデル寸法を取得できない場合の基準半径。
        private const float DEFAULT_RADIUS = 1f;
        // 複製するTransformの安全上限。
        private const int MAX_TRANSFORMS = 4096;
        // Unityのプレビュー領域（元のシーン・Prefabには触れない）
        private PreviewRenderUtility m_utility;
        // 外部カーブで移動・回転させるプレビュールート。
        private GameObject m_motionRoot;
        // 描画・アニメーション評価用の複製モデル。
        private GameObject m_model;
        // プレビュー専用の複製Clip。
        private AnimationClip m_sampleClip;
        // 元のアニメーションClipの秒数。
        private float m_sourceClipLength;
        // 元モデルのルートスケールとレンダリング範囲
        private Vector3 m_modelScale = Vector3.one;
        // プレビュー用モデルの描画半径。
        private float m_modelRadius = DEFAULT_RADIUS;
        // プレビュー用モデルの高さ。
        private float m_modelHeight;
        // 軌跡と現在姿勢
        private readonly Vector3[] m_path = new Vector3[PATH_STEPS + 1];
        // 移動軌跡全体を囲む範囲。
        private Bounds m_pathBounds;
        // 外部カーブから評価した現在姿勢。
        private Pose m_pose = new Pose(Vector3.zero, Quaternion.identity);
        // カメラ設定
        private float m_yaw = 28f;
        // カメラの上下回転角。
        private float m_pitch = 20f;
        // カメラ距離の倍率。
        private float m_zoom = 1f;
        // カメラ回転のドラッグ操作中か。
        private bool m_dragging;
        // 直近のプレビュー警告。
        private string m_warning = string.Empty;

        /// <summary>モデルまたはClipの制約に関する警告。</summary>
        public string Warning => m_warning;
        /// <summary>現在描画しているワールド姿勢。</summary>
        public Pose CurrentPose => m_pose;

        /// <summary>プレビューリソースを初期化します。</summary>
        public MotionCurveVisualPreview()
        {
            // 元シーンから独立したプレビュー描画環境を構築します。
            m_utility = new PreviewRenderUtility();
            m_utility.camera.fieldOfView = CAMERA_FOV;
            m_utility.camera.clearFlags = CameraClearFlags.SolidColor;
            m_utility.camera.backgroundColor = new Color(0.12f, 0.14f, 0.17f);
            m_utility.lights[0].intensity = 1.3f;
            m_utility.lights[0].transform.rotation = Quaternion.Euler(42f, 35f, 0f);
            m_utility.lights[1].intensity = 0.75f;
            m_utility.ambientColor = new Color(0.42f, 0.42f, 0.42f);

            // カーブの移動・回転を適用する専用ルートを登録します。
            m_motionRoot = EditorUtility.CreateGameObjectWithHideFlags("MotionPreviewRoot", HideFlags.HideAndDontSave);
            m_utility.AddSingleGO(m_motionRoot);
        }

        /// <summary>安全なプレビュー用モデルとフィルター済みClipを作成します。</summary>
        /// <param name="modelSource">モデル / Prefab / Scene上のルート。</param>
        /// <param name="clip">表示するGeneric AnimationClip。</param>
        public void SetSource(GameObject modelSource, AnimationClip clip)
        {
            // 以前のモデル・Clipを解放し、初期の描画範囲に戻します。
            m_warning = string.Empty;
            ClearModel();
            if (m_sampleClip != null) Object.DestroyImmediate(m_sampleClip);
            m_model = null;
            m_sampleClip = null;
            m_sourceClipLength = 0f;
            m_modelRadius = DEFAULT_RADIUS;
            m_modelHeight = 0f;
            m_motionRoot.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

            // 元のシーンを変更せず、プレビュー用のTransformとRendererだけを複製します。
            try
            {
                if (modelSource != null)
                {
                    var transforms = new Dictionary<Transform, Transform>();
                    m_model = CloneTransforms(modelSource.transform, m_motionRoot.transform, transforms).gameObject;
                    m_modelScale = modelSource.transform.localScale;
                    m_model.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                    m_model.transform.localScale = m_modelScale;
                    m_model.SetActive(true);
                    CopyRenderers(transforms);
                    MeasureModel();
                }
                if (clip != null) PrepareClip(clip);
            }
            catch (Exception exception)
            {
                ClearModel();
                if (m_sampleClip != null) Object.DestroyImmediate(m_sampleClip);
                m_model = null;
                m_sampleClip = null;
                m_warning = "モデルプレビュー作成失敗: " + exception.Message;
            }
        }

        /// <summary>カーブ変更時のみ、軌跡と表示カメラの基準を再計算します。</summary>
        /// <param name="asset">評価・表示対象のMotionCurveアセット。</param>
        /// <param name="targetPosition">開始姿勢基準の目標ローカル移動量。</param>
        /// <param name="targetEuler">開始姿勢基準の目標ローカル回転量（度）。</param>
        /// <param name="positionScale">位置の往復変位に適用するXYZ倍率。</param>
        /// <param name="rotationScale">回転の往復変位に適用するXYZ倍率。</param>
        public void UpdatePath(MotionCurveAsset asset, Vector3 targetPosition, Vector3 targetEuler,
            Vector3 positionScale, Vector3 rotationScale)
        {
            // 以降の処理に必要な値を計算します。
            var start = new Pose(Vector3.zero, Quaternion.identity);
            m_pathBounds = new Bounds(Vector3.zero, Vector3.zero);
            for (int index = 0; index <= PATH_STEPS; ++index)
            {
                Pose pose = MotionCurveEvaluator.Evaluate(asset, start, targetPosition, targetEuler,
                    positionScale, rotationScale, (float)index / PATH_STEPS);
                m_path[index] = MotionCurveEvaluator.IsFinite(pose.position) ? pose.position : Vector3.zero;
                m_pathBounds.Encapsulate(m_path[index]);
            }
        }

        /// <summary>カーブとClipを同じ進行度でサンプリングします。</summary>
        /// <param name="asset">評価・表示対象のMotionCurveアセット。</param>
        /// <param name="targetPosition">開始姿勢基準の目標ローカル移動量。</param>
        /// <param name="targetEuler">開始姿勢基準の目標ローカル回転量（度）。</param>
        /// <param name="positionScale">位置の往復変位に適用するXYZ倍率。</param>
        /// <param name="rotationScale">回転の往復変位に適用するXYZ倍率。</param>
        /// <param name="progress">正規化済みの再生進行度（0〜1）。</param>
        public void Sample(MotionCurveAsset asset, Vector3 targetPosition, Vector3 targetEuler,
            Vector3 positionScale, Vector3 rotationScale, float progress)
        {
            // 共通のMotionCurve評価器から現在姿勢を求め、有限値であるか確認します。
            m_pose = MotionCurveEvaluator.Evaluate(asset, new Pose(Vector3.zero, Quaternion.identity),
                targetPosition, targetEuler, positionScale, rotationScale, progress);
            if (!MotionCurveEvaluator.IsFinite(m_pose.position) ||
                !MotionCurveAxis.IsFinite(m_pose.rotation.x) || !MotionCurveAxis.IsFinite(m_pose.rotation.y) ||
                !MotionCurveAxis.IsFinite(m_pose.rotation.z) || !MotionCurveAxis.IsFinite(m_pose.rotation.w))
            {
                m_warning = "評価した姿勢が数値範囲外です。カーブと目標値を確認してください。";
                return;
            }

            // 指定時刻のClipを複製モデルに適用します。
            if (m_model != null && m_sampleClip != null)
            {
                float sampleTime = Mathf.Clamp01(progress) * m_sourceClipLength;

                // Clipの内部Root移動を取り除き、外部の移動・回転カーブのみを使用。
                m_sampleClip.SampleAnimation(m_model, Mathf.Min(sampleTime, m_sampleClip.length));
                m_model.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                m_model.transform.localScale = m_modelScale;
            }

            // 外部の移動・回転曲線でプレビュールートの姿勢を更新します。
            m_motionRoot.transform.SetPositionAndRotation(m_pose.position, m_pose.rotation);
        }

        /// <summary>専用プレビューを描画し、ドラッグとホイールでカメラを操作します。</summary>
        /// <param name="rect">プレビューまたは入力を受け付ける描画領域。</param>
        /// <param name="follow">プレビューカメラを対象姿勢に追従させるか。</param>
        /// <param name="showGrid">基準グリッドを表示するか。</param>
        /// <param name="showPath">軌跡を表示するか。</param>
        public void Draw(Rect rect, bool follow, bool showGrid, bool showPath)
        {
            // 描画領域の有効性とカメラ操作を処理し、Repaint時だけ描画します。
            if (rect.width < 10f || rect.height < 10f || m_utility == null) return;
            HandleCameraInput(rect);
            if (Event.current.type != EventType.Repaint) return;

            // モデル寸法と軌跡の範囲からカメラの注視点・距離を求めます。
            float radius = Mathf.Max(m_modelRadius, m_pathBounds.extents.magnitude) + m_modelRadius;
            Vector3 center = (follow ? m_pose.position : m_pathBounds.center) + Vector3.up * m_modelHeight * 0.45f;
            float framing = follow ? Mathf.Max(DEFAULT_RADIUS, m_modelRadius * 1.4f) : radius;
            float distance = Mathf.Max(0.1f, framing * 3.5f * m_zoom);
            Quaternion cameraRotation = Quaternion.Euler(m_pitch, m_yaw, 0f);

            // 計算した構図と描画領域のアスペクト比をカメラへ反映します。
            var camera = m_utility.camera;
            camera.transform.SetPositionAndRotation(center - cameraRotation * Vector3.forward * distance, cameraRotation);
            camera.nearClipPlane = Mathf.Max(0.001f, distance * 0.001f);
            camera.farClipPlane = Mathf.Max(100f, distance * 8f + radius * 4f);
            camera.fieldOfView = CAMERA_FOV;
            camera.aspect = rect.width / rect.height;

            // プレビューをレンダリングし、軌跡やグリッドを重ねます。描画失敗時は領域を解放します。
            bool opened = false;
            try
            {
                m_utility.BeginPreview(rect, GUIStyle.none);
                opened = true;
                m_utility.Render(true, false);
                Texture texture = m_utility.EndPreview();
                opened = false;
                if (texture != null) GUI.DrawTexture(rect, texture, ScaleMode.StretchToFill, false);
                DrawOverlay(rect, camera, showGrid, showPath, radius);
            }
            catch (Exception exception)
            {
                if (opened) m_utility.EndPreview();
                m_warning = "プレビュー描画失敗: " + exception.Message;
                EditorGUI.DrawRect(rect, new Color(0.14f, 0.15f, 0.17f));
                GUI.Label(rect, "プレビュー描画に失敗しました。", EditorStyles.centeredGreyMiniLabel);
            }
        }

        /// <summary>カメラ向きとズームを初期化します。</summary>
        public void ResetCamera()
        {
            m_yaw = 28f;
            m_pitch = 20f;
            m_zoom = 1f;
        }

        /// <summary>プレビュー領域と一時AnimationClipを解放します。</summary>
        public void Dispose()
        {
            // 必要な参照と処理条件を確認します。
            if (m_sampleClip != null) Object.DestroyImmediate(m_sampleClip);
            m_sampleClip = null;
            if (m_utility != null) m_utility.Cleanup();
            m_utility = null;
            m_motionRoot = null;
            m_model = null;
        }

        /// <summary>途中生成に失敗した子も含め、見た目の複製を破棄します。</summary>
        private void ClearModel()
        {
            // 必要な参照と処理条件を確認します。
            if (m_motionRoot != null)
            {
                for (int index = m_motionRoot.transform.childCount - 1; index >= 0; --index)
                    Object.DestroyImmediate(m_motionRoot.transform.GetChild(index).gameObject);
            }
            m_model = null;
        }

        /// <summary>Transformだけの階層を複製します。MonoBehaviourを生成しません。</summary>
        /// <param name="source">複製元のモデルTransform。</param>
        /// <param name="parent">複製先Transformの親。</param>
        /// <param name="map">元Transformからプレビュー複製への対応表。</param>
        /// <param name="depth">複製する階層の深さ。</param>
        /// <returns>複製した階層のルートTransform。</returns>
        private Transform CloneTransforms(Transform source, Transform parent, Dictionary<Transform, Transform> map, int depth = 0)
        {
            // 必要な参照と処理条件を確認します。
            if (map.Count >= MAX_TRANSFORMS || depth >= 256)
                throw new InvalidOperationException("モデル階層が大きすぎます。モデルだけのルートを選択してください。");
            GameObject copy = EditorUtility.CreateGameObjectWithHideFlags(source.name, HideFlags.HideAndDontSave);
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(copy, m_motionRoot.scene);

            // すぐに専用シーン所属の親へ移します。
            var target = copy.transform;
            target.SetParent(parent, false);
            target.localPosition = source.localPosition;
            target.localRotation = source.localRotation;
            target.localScale = source.localScale;
            copy.SetActive(source.gameObject.activeSelf);
            map.Add(source, target);
            foreach (Transform child in source) CloneTransforms(child, target, map, depth + 1);

            // 処理結果を呼び出し元へ返します。
            return target;
        }

        /// <summary>MeshRenderer/SkinnedMeshRendererのみを複製し、ボーン参照を専用階層へ変換します。</summary>
        /// <param name="map">元Transformからプレビュー複製への対応表。</param>
        private void CopyRenderers(Dictionary<Transform, Transform> map)
        {
            foreach (var pair in map)
            {
                Transform source = pair.Key;
                GameObject target = pair.Value.gameObject;

                // 静的メッシュの描画参照だけを複製します。
                var meshFilter = source.GetComponent<MeshFilter>();
                var meshRenderer = source.GetComponent<MeshRenderer>();
                if (meshFilter != null && meshRenderer != null && meshFilter.sharedMesh != null)
                {
                    target.AddComponent<MeshFilter>().sharedMesh = meshFilter.sharedMesh;
                    var renderer = target.AddComponent<MeshRenderer>();
                    renderer.sharedMaterials = meshRenderer.sharedMaterials;
                    renderer.enabled = meshRenderer.enabled;
                }

                // スキニングに必要なメッシュ・マテリアル・描画設定を複製します。
                var skin = source.GetComponent<SkinnedMeshRenderer>();
                if (skin == null || skin.sharedMesh == null) continue;
                var copySkin = target.AddComponent<SkinnedMeshRenderer>();
                copySkin.sharedMesh = skin.sharedMesh;
                copySkin.sharedMaterials = skin.sharedMaterials;
                copySkin.enabled = skin.enabled;
                copySkin.updateWhenOffscreen = true;
                copySkin.localBounds = skin.localBounds;

                // 元ボーンの参照をプレビュー側の複製Transformへ対応付けます。
                if (skin.rootBone != null && map.TryGetValue(skin.rootBone, out var rootBone))
                    copySkin.rootBone = rootBone;
                var sourceBones = skin.bones;
                var targetBones = new Transform[sourceBones.Length];
                for (int index = 0; index < sourceBones.Length; ++index)
                {
                    if (sourceBones[index] != null &&
                        map.TryGetValue(sourceBones[index], out var bone))
                        targetBones[index] = bone;
                    else if (sourceBones[index] != null)
                        m_warning = "一部のボーンが選択ルートの外部にあります。上位ルートを指定してください。";
                }
                copySkin.bones = targetBones;

                // 初期のBlendShape値もコピーします。
                for (int index = 0; index < skin.sharedMesh.blendShapeCount; ++index)
                    copySkin.SetBlendShapeWeight(index, skin.GetBlendShapeWeight(index));
            }
        }

        /// <summary>元Clipから安全なTransform・BlendShapeカーブのみを読み出します。</summary>
        /// <param name="clip">サンプル再生するAnimationClip。</param>
        private void PrepareClip(AnimationClip clip)
        {
            if (clip.humanMotion)
            {
                m_warning = "Humanoid筋肉カーブの再生は対象外です。Generic Clipを使用してください。軌跡は確認できます。";
                return;
            }
            m_sourceClipLength = clip.length;
            m_sampleClip = new AnimationClip { hideFlags = HideFlags.HideAndDontSave, frameRate = clip.frameRate,
                wrapMode = WrapMode.ClampForever };
            int supported = 0;
            foreach (var binding in AnimationUtility.GetCurveBindings(clip))
            {
                // 共有Material、Object参照、スクリプト、Animator RootMotionはサンプリングしない。
                bool transformCurve = binding.type == typeof(Transform);
                bool blendShape = binding.type == typeof(SkinnedMeshRenderer) &&
                    binding.propertyName.StartsWith("blendShape.", StringComparison.Ordinal);
                if (!transformCurve && !blendShape) continue;
                var curve = AnimationUtility.GetEditorCurve(clip, binding);
                if (curve == null) continue;
                AnimationUtility.SetEditorCurve(m_sampleClip, binding, curve);
                supported++;
            }
            if (supported == 0)
                m_warning = "対応するTransform/BlendShapeカーブが見つかりません。Genericのボーン階層・Clipを確認してください。";
        }

        /// <summary>複製RendererのBoundsから表示範囲を求めます。</summary>
        private void MeasureModel()
        {
            // 処理対象の参照を取得します。
            var renderers = m_model.GetComponentsInChildren<Renderer>(true);

            // 必要な参照と処理条件を確認します。
            if (renderers.Length == 0)
            {
                m_warning = "MeshRenderer / SkinnedMeshRendererが見つかりません。";
                return;
            }
            Bounds bounds = renderers[0].bounds;
            for (int index = 1; index < renderers.Length; ++index) bounds.Encapsulate(renderers[index].bounds);
            m_modelRadius = Mathf.Max(0.05f, bounds.extents.magnitude + bounds.center.magnitude * 0.25f);
            m_modelHeight = bounds.size.y;
        }

        /// <summary>プレビュー上のマウス入力に応じて視点を操作します。</summary>
        /// <param name="rect">プレビューまたは入力を受け付ける描画領域。</param>
        private void HandleCameraInput(Rect rect)
        {
            // 左クリックでカメラ回転のドラッグ開始・終了を管理します。
            Event input = Event.current;
            if (input.type == EventType.MouseDown && input.button == 0 && rect.Contains(input.mousePosition))
            {
                m_dragging = true;
                input.Use();
            }
            if (input.type == EventType.MouseUp) m_dragging = false;

            // ドラッグ移動量を上下・左右の回転に変換します。
            if (input.type == EventType.MouseDrag && m_dragging)
            {
                m_yaw += input.delta.x * 0.6f;
                m_pitch = Mathf.Clamp(m_pitch + input.delta.y * 0.5f, -75f, 80f);
                GUI.changed = true;
                input.Use();
            }

            // ホイール操作でカメラ距離を調整します。
            if (input.type == EventType.ScrollWheel && rect.Contains(input.mousePosition))
            {
                m_zoom = Mathf.Clamp(m_zoom * Mathf.Exp(input.delta.y * 0.06f), 0.08f, 6f);
                GUI.changed = true;
                input.Use();
            }
        }

        /// <summary>投影した軌跡、地面基準、現在位置と方向を描画します。</summary>
        /// <param name="rect">プレビューまたは入力を受け付ける描画領域。</param>
        /// <param name="camera">プレビューの投影に用いるカメラ。</param>
        /// <param name="showGrid">基準グリッドを表示するか。</param>
        /// <param name="showPath">軌跡を表示するか。</param>
        /// <param name="radius">描画範囲の基準半径。</param>
        private void DrawOverlay(Rect rect, Camera camera, bool showGrid, bool showPath, float radius)
        {
            // 現在の設定と操作用コントロールを描画します。
            GUI.BeginGroup(rect);
            Handles.BeginGUI();
            Color originalColor = Handles.color;
            try
            {
                Vector2 size = rect.size;
                if (showGrid)
                {
                    float step = Mathf.Pow(10f, Mathf.Floor(Mathf.Log10(Mathf.Max(1f, radius)))) * 0.5f;
                    float extent = step * 10f;
                    var gridCenter = m_pathBounds.center;
                    gridCenter.y = 0f;
                    Handles.color = new Color(0.62f, 0.68f, 0.75f, 0.25f);
                    for (int index = -10; index <= 10; ++index)
                    {
                        float offset = index * step;
                        DrawLine(camera, size, gridCenter + new Vector3(offset, 0f, -extent),
                            gridCenter + new Vector3(offset, 0f, extent), 1f);
                        DrawLine(camera, size, gridCenter + new Vector3(-extent, 0f, offset),
                            gridCenter + new Vector3(extent, 0f, offset), 1f);
                    }
                }
                if (showPath)
                {
                    Handles.color = new Color(0.21f, 0.85f, 0.95f, 0.9f);
                    for (int index = 1; index < m_path.Length; ++index)
                        DrawLine(camera, size, m_path[index - 1], m_path[index], 2f);
                }
                if (Project(camera, size, m_pose.position, out Vector3 point))
                {
                    Handles.color = Color.white;
                    Handles.DrawSolidDisc(point, Vector3.forward, 4f);
                    float length = Mathf.Max(0.3f, m_modelRadius * 0.7f);
                    Handles.color = new Color(0.35f, 0.9f, 0.45f, 1f);
                    DrawLine(camera, size, m_pose.position, m_pose.position + m_pose.rotation * Vector3.forward * length, 3f);
                }
            }
            finally
            {
                Handles.color = originalColor;
                Handles.EndGUI();
                GUI.EndGroup();
            }
        }

        /// <summary>ワールド座標をプレビュー内の描画座標に変換します。</summary>
        /// <param name="camera">プレビューの投影に用いるカメラ。</param>
        /// <param name="size">プレビューの描画サイズ。</param>
        /// <param name="position">投影するワールド座標。</param>
        /// <param name="point">変換したプレビュー内の座標。</param>
        /// <returns>true：カメラ前方の有限な座標へ投影できました。false：描画できない位置です。</returns>
        private static bool Project(Camera camera, Vector2 size, Vector3 position, out Vector3 point)
        {
            Vector3 viewport = camera.WorldToViewportPoint(position);
            point = new Vector3(viewport.x * size.x, (1f - viewport.y) * size.y, 0f);
            return viewport.z > camera.nearClipPlane && MotionCurveEvaluator.IsFinite(point);
        }

        /// <summary>カメラ前方にある2点をプレビュー上で線として描画します。</summary>
        /// <param name="camera">プレビューの投影に用いるカメラ。</param>
        /// <param name="size">プレビューの描画サイズ。</param>
        /// <param name="start">線分のワールド始点。</param>
        /// <param name="end">線分のワールド終点。</param>
        /// <param name="width">線の描画幅（ピクセル）。</param>
        private static void DrawLine(Camera camera, Vector2 size, Vector3 start, Vector3 end, float width)
        {
            if (Project(camera, size, start, out Vector3 a) && Project(camera, size, end, out Vector3 b))
                Handles.DrawAAPolyLine(width, a, b);
        }
    }
}

using GIS.Models;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace GIS.GUI {
    public class VectorLayerManagerWindow : EditorWindow {
        private Vector2 _scrollPosition = Vector2.zero;
        private VectorDataManager _vectorDataManager;
        private VectorLoader _vectorLoader;

        private int _selectedVectorLayerIndex = -1;
        private bool _showVectorLayerProperties = false;
        private bool _showVectorLayerList = true;

        private string _newVectorLayerPath = "";
        private string _searchFilter = "";

        [MenuItem("GIS Tools/Vector Manager")]
        public static void ShowWindow() {
            GetWindow<VectorLayerManagerWindow>("Vector Manager");
        }

        private void OnEnable() {
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;

            if (!Application.isPlaying) {
                return;
            }

            LoadVectorDataFromTarget();
        }

        private void LoadVectorDataFromTarget() {
            Planet planet = FindFirstObjectByType<Planet>();
            if (planet == null) {
                Debug.LogError("Planet object not found in scene!");
                return;
            }

            FieldInfo fieldInfo = typeof(Planet).GetField("_dataManager", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (fieldInfo == null) {
                Debug.LogError("Planet object doesn't have a Data Manager!");
                return;
            }

            DataManager dataManager = fieldInfo.GetValue(planet) as DataManager;
            _vectorDataManager = dataManager.VectorDataManager;
            if (_vectorDataManager == null) {
                Debug.LogError("Planet object doesn't have a Vector Data Manager!");
                return;
            }

            _vectorLoader = dataManager.VectorLoader;
            if (_vectorLoader == null) {
                Debug.LogError("Planet object doesn't have a Vector Loader!");
                return;
            }

            _vectorDataManager.VectorLayerAdded += OnVectorLayerAdded;
            _vectorDataManager.VectorLayerRemoved += OnVectorLayerRemoved;
            _vectorDataManager.VectorLayersCleared += OnVectorLayersCleared;
            _vectorDataManager.VectorLayersSwapped += OnVectorLayersSwapped;
            _vectorDataManager.VectorLayerChanged += OnVectorLayerChanged;
        }

        private void OnDisable() {
            EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;

            if (_vectorDataManager != null) {
                _vectorDataManager.VectorLayerAdded -= OnVectorLayerAdded;
                _vectorDataManager.VectorLayerRemoved -= OnVectorLayerRemoved;
                _vectorDataManager.VectorLayersCleared -= OnVectorLayersCleared;
                _vectorDataManager.VectorLayersSwapped -= OnVectorLayersSwapped;
                _vectorDataManager.VectorLayerChanged -= OnVectorLayerChanged;
            }
        }

        private void OnVectorLayerAdded(VectorLayer layer) {
            _selectedVectorLayerIndex = _vectorDataManager.VectorLayers.Count - 1;
        }

        private void OnVectorLayerRemoved(VectorLayer layer) {
            if (_selectedVectorLayerIndex >= _vectorDataManager.VectorLayers.Count) {
                _selectedVectorLayerIndex = _vectorDataManager.VectorLayers.Count - 1;
            }
            _selectedVectorLayerIndex = Mathf.Max(-1, _selectedVectorLayerIndex);
        }

        private void OnVectorLayersCleared() {
            _selectedVectorLayerIndex = -1;
        }

        private void OnVectorLayersSwapped(int idx1, int idx2) {
            if (_selectedVectorLayerIndex == idx1) _selectedVectorLayerIndex = idx2;
            else if (_selectedVectorLayerIndex == idx2) _selectedVectorLayerIndex = idx1;
        }

        private void OnVectorLayerChanged(VectorLayer layer, string property) {
            Repaint();
        }

        private void OnGUI() {
            EditorGUILayout.LabelField("Vector Data Manager", EditorStyles.boldLabel);

            if (!Application.isPlaying) {
                EditorGUILayout.HelpBox("This feature only works in play mode.", MessageType.Error);
                return;
            }

            if (_vectorDataManager == null) {
                EditorGUILayout.HelpBox("Initializing...", MessageType.Info);
                return;
            }

            _searchFilter = EditorGUILayout.TextField("Search Layers:", _searchFilter);
            EditorGUILayout.Space();

            _scrollPosition = EditorGUILayout.BeginScrollView(_scrollPosition);

            DrawVectorLayersSection();

            EditorGUILayout.Space();
            EditorGUILayout.Separator();
            EditorGUILayout.Space();

            DrawGlobalActionsSection();

            EditorGUILayout.EndScrollView();
        }

        #region Vector Layers UI

        private void DrawVectorLayersSection() {
            _showVectorLayerList = EditorGUILayout.Foldout(_showVectorLayerList, "Vector Layers", true, EditorStyles.foldout);

            if (_showVectorLayerList) {
                EditorGUILayout.BeginVertical("box");

                EditorGUILayout.LabelField("Create New Vector Layer", EditorStyles.miniBoldLabel);
                EditorGUILayout.BeginHorizontal();
                _newVectorLayerPath = EditorGUILayout.TextField("File Path:", _newVectorLayerPath);
                if (GUILayout.Button("Browse", GUILayout.Width(70))) {
                    string path = EditorUtility.OpenFilePanel("Select Vector Data", "", "shp,geojson,json,kml");
                    if (!string.IsNullOrEmpty(path)) {
                        _newVectorLayerPath = path;
                    }
                }
                EditorGUILayout.EndHorizontal();

                if (GUILayout.Button("Create New Vector Layer", GUILayout.Height(30))) {
                    _vectorLoader.createNewVectorLayer();

                    if (_vectorDataManager.VectorLayers.Count > 0) {
                        _selectedVectorLayerIndex = _vectorDataManager.VectorLayers.Count - 1;
                        var newLayer = _vectorDataManager.VectorLayers[_selectedVectorLayerIndex];
                        _vectorLoader.setActiveVectorLayer(newLayer);
                        if (!string.IsNullOrEmpty(_newVectorLayerPath)) {
                            _vectorLoader.setActiveVectorLayerAbsoluteFilePath(_newVectorLayerPath);
                            _newVectorLayerPath = "";
                        }
                    }
                }

                EditorGUILayout.Space();
                EditorGUILayout.LabelField("Layers List", EditorStyles.miniBoldLabel);

                if (_vectorDataManager.VectorLayers.Count == 0) {
                    EditorGUILayout.HelpBox("No vector layers created yet.", MessageType.Info);
                } else {
                    DrawVectorLayersList();
                }

                if (_selectedVectorLayerIndex >= 0 && _selectedVectorLayerIndex < _vectorDataManager.VectorLayers.Count) {
                    EditorGUILayout.Space();
                    _showVectorLayerProperties = EditorGUILayout.Foldout(_showVectorLayerProperties, "Layer Properties", true);
                    if (_showVectorLayerProperties) {
                        DrawVectorLayerProperties(_vectorDataManager.VectorLayers[_selectedVectorLayerIndex], _selectedVectorLayerIndex);
                    }
                }

                EditorGUILayout.EndVertical();
            }
        }

        private void DrawVectorLayersList() {
            for (int i = 0; i < _vectorDataManager.VectorLayers.Count; i++) {
                var layer = _vectorDataManager.VectorLayers[i];

                if (!string.IsNullOrEmpty(_searchFilter) && (string.IsNullOrEmpty(layer.name) || !layer.name.ToLower().Contains(_searchFilter.ToLower()))) {
                    continue;
                }

                EditorGUILayout.BeginHorizontal("box");

                UnityEngine.GUI.backgroundColor = _selectedVectorLayerIndex == i ? Color.cyan : Color.white;
                if (GUILayout.Button($"Vector Layer {i}", EditorStyles.toolbarButton, GUILayout.Height(25))) {
                    _selectedVectorLayerIndex = i;
                    _vectorLoader.setActiveVectorLayer(layer);
                }
                UnityEngine.GUI.backgroundColor = Color.white;

                if (i > 0 && GUILayout.Button("▲", GUILayout.Width(25), GUILayout.Height(25))) {
                    _vectorDataManager.SwapVectorLayers(i, i - 1);
                    _selectedVectorLayerIndex = i - 1;
                }

                if (i < _vectorDataManager.VectorLayers.Count - 1 && GUILayout.Button("▼", GUILayout.Width(25), GUILayout.Height(25))) {
                    _vectorDataManager.SwapVectorLayers(i, i + 1);
                    _selectedVectorLayerIndex = i + 1;
                }

                bool removed = false;
                if (GUILayout.Button("✕", GUILayout.Width(25), GUILayout.Height(25))) {
                    _vectorDataManager.RemoveVectorLayer(layer);
                    if (_selectedVectorLayerIndex >= _vectorDataManager.VectorLayers.Count) {
                        _selectedVectorLayerIndex = _vectorDataManager.VectorLayers.Count - 1;
                    }
                    _selectedVectorLayerIndex = Mathf.Max(-1, _selectedVectorLayerIndex);
                    removed = true;
                }

                EditorGUILayout.EndHorizontal();
                if (removed) {
                    return;
                }

                if (!string.IsNullOrEmpty(layer.name)) {
                    EditorGUILayout.LabelField($"  Name: {layer.name}", EditorStyles.miniLabel);
                }
            }
        }

        private void DrawVectorLayerProperties(VectorLayer layer, int index) {
            EditorGUILayout.BeginVertical("box");

            string layerName = EditorGUILayout.TextField("Layer Name:", layer.name ?? "");
            if (layerName != layer.name) {
                layer.name = layerName;
                _vectorLoader.setActiveVectorLayerName(layerName);
            }

            string filePath = EditorGUILayout.TextField("File Path:", layer.absoluteFilePath ?? "");
            EditorGUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Browse", GUILayout.Width(70))) {
                string path = EditorUtility.OpenFilePanel("Select Vector Data", "", "shp,geojson,json,kml");
                if (!string.IsNullOrEmpty(path)) {
                    filePath = path;
                }
            }
            EditorGUILayout.EndHorizontal();

            if (filePath != layer.absoluteFilePath) {
                layer.absoluteFilePath = filePath;
                _vectorLoader.setActiveVectorLayerAbsoluteFilePath(filePath);
            }

            Material mat = (Material)EditorGUILayout.ObjectField("Material:", layer.material, typeof(Material), false);
            if (mat != layer.material) {
                layer.material = mat;
                _vectorLoader.setActiveVectorLayerMaterial(mat);
            }

            GameObject pointPrefab = (GameObject)EditorGUILayout.ObjectField("Point Prefab:", layer.pointPrefab, typeof(GameObject), false);
            if (pointPrefab != layer.pointPrefab) {
                layer.pointPrefab = pointPrefab;
                _vectorLoader.setActiveVectorLayerPointPrefab(pointPrefab);
            }

            float scale = EditorGUILayout.FloatField("Scale:", layer.scale);
            if (scale != layer.scale) {
                layer.scale = scale;
                _vectorLoader.setActiveVectorLayerScale(scale);
            }

            float extrudeHeight = EditorGUILayout.FloatField("Surface offset:", layer.extrudeHeight);
            if (extrudeHeight != layer.extrudeHeight) {
                layer.extrudeHeight = extrudeHeight;
                _vectorLoader.setActiveVectorLayerExtrudeHeight(extrudeHeight);
            }

            int lineSubdivisionLevels = EditorGUILayout.IntSlider("Line Interpolation Level (0=none):", layer.lineSubdivisionLevels, 0, 10);
            if (lineSubdivisionLevels != layer.lineSubdivisionLevels) {
                layer.lineSubdivisionLevels = lineSubdivisionLevels;
                _vectorLoader.setActiveVectorLayerLineSubdivision(lineSubdivisionLevels);
            }

            EditorGUILayout.Space();

            int polygonSubdivisionLevels = EditorGUILayout.IntSlider("Polygon Interpolation Level (0=none):", layer.polygonSubdivisionLevels, 0, 10);
            if (polygonSubdivisionLevels != layer.polygonSubdivisionLevels) {
                layer.polygonSubdivisionLevels = polygonSubdivisionLevels;
                _vectorLoader.setActiveVectorLayerPolygonSubdivision(polygonSubdivisionLevels);
            }

            EditorGUILayout.Space();

            EditorGUILayout.LabelField("Load Status:", layer.isLoaded ? "Loaded" : "Not Loaded");
            if (layer.isLoaded && layer.envelope != null) {
                EditorGUILayout.LabelField($"Envelope Min: [{layer.envelope.MinX:F4}, {layer.envelope.MinY:F4}]");
                EditorGUILayout.LabelField($"Envelope Max: [{layer.envelope.MaxX:F4}, {layer.envelope.MaxY:F4}]");
            }

            if (GUILayout.Button("Reload Layer", GUILayout.Height(25))) {
                _vectorLoader.setActiveVectorLayer(layer);
                _vectorLoader.loadActiveVectorLayer();
            }

            EditorGUILayout.EndVertical();
        }

        #endregion

        #region Global Actions

        private void DrawGlobalActionsSection() {
            EditorGUILayout.LabelField("Global Actions", EditorStyles.boldLabel);

            if (GUILayout.Button("Clear All Vector Layers", GUILayout.Height(30))) {
                if (EditorUtility.DisplayDialog("Confirm", "Clear all vector layers?", "Yes", "No")) {
                    _vectorDataManager.ClearVectorLayers();
                    _selectedVectorLayerIndex = -1;
                    _vectorLoader.setActiveVectorLayer(null);
                    Debug.Log("All vector layers cleared.");
                }
            }

            EditorGUILayout.Space();

            EditorGUILayout.LabelField("Summary", EditorStyles.miniBoldLabel);
            EditorGUILayout.LabelField($"Total Vector Layers: {_vectorDataManager.VectorLayers.Count}");
        }

        private void OnPlayModeStateChanged(PlayModeStateChange state) {
            if (state == PlayModeStateChange.EnteredEditMode) {
                _vectorDataManager = null;
                _vectorLoader = null;
                _selectedVectorLayerIndex = -1;
                Repaint();
            } else if (state == PlayModeStateChange.EnteredPlayMode) {
                LoadVectorDataFromTarget();
                Repaint();
            }
        }

        #endregion
    }
}

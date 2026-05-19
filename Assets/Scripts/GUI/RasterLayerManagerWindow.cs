using GIS.Models;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace GIS.GUI {
    public class RasterLayerManagerWindow : EditorWindow {
        private Vector2 _scrollPosition = Vector2.zero;
        private RasterDataManager _rasterDataManager;
        private RasterLoader _rasterLoader;

        private int _selectedImageLayerIndex = -1;
        private int _selectedHeightLayerIndex = -1;
        private bool _showImageLayerProperties = false;
        private bool _showHeightLayerProperties = false;
        private bool _showImageLayerList = true;
        private bool _showHeightLayerList = true;

        private string _newImageLayerPath = "";
        private string _newHeightLayerPath = "";

        private string _searchFilter = "";

        [MenuItem("GIS Tools/Raster Manager")]
        public static void ShowWindow() {
            GetWindow<RasterLayerManagerWindow>("Raster Manager");
        }

        private void OnEnable() {
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
            if (!Application.isPlaying) {
                return;
            }

            LoadRasterDataFromTarget();
        }

        private void LoadRasterDataFromTarget() {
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
            _rasterDataManager = dataManager.RasterDataManager;
            if (_rasterDataManager == null) {
                Debug.LogError("Planet object doesn't have a Vector Data Manager!");
                return;
            }

            _rasterLoader = dataManager.RasterLoader;
            if (_rasterLoader == null) {
                Debug.LogError("Planet object doesn't have a Vector Loader!");
                return;
            }

            _rasterDataManager.ImageLayerAdded += OnImageLayerAdded;
            _rasterDataManager.HeightLayerAdded += OnHeightLayerAdded;
            _rasterDataManager.ImageLayerRemoved += OnImageLayerRemoved;
            _rasterDataManager.HeightLayerRemoved += OnHeightLayerRemoved;
            _rasterDataManager.ImageLayersCleared += OnImageLayersCleared;
            _rasterDataManager.HeightLayersCleared += OnHeightLayersCleared;
            _rasterDataManager.ImageLayersSwapped += OnImageLayersSwapped;
            _rasterDataManager.HeightLayersSwapped += OnHeightLayersSwapped;
            _rasterDataManager.ImageLayerChanged += OnImageLayerChanged;
            _rasterDataManager.HeightLayerChanged += OnHeightLayerChanged;
        }


        private void OnDisable() {
            EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;

            if (_rasterDataManager != null) {
                _rasterDataManager.ImageLayerAdded -= OnImageLayerAdded;
                _rasterDataManager.HeightLayerAdded -= OnHeightLayerAdded;
                _rasterDataManager.ImageLayerRemoved -= OnImageLayerRemoved;
                _rasterDataManager.HeightLayerRemoved -= OnHeightLayerRemoved;
                _rasterDataManager.ImageLayersCleared -= OnImageLayersCleared;
                _rasterDataManager.HeightLayersCleared -= OnHeightLayersCleared;
                _rasterDataManager.ImageLayersSwapped -= OnImageLayersSwapped;
                _rasterDataManager.HeightLayersSwapped -= OnHeightLayersSwapped;
                _rasterDataManager.ImageLayerChanged -= OnImageLayerChanged;
                _rasterDataManager.HeightLayerChanged -= OnHeightLayerChanged;
            }
        }

        private void OnImageLayerAdded(ImageLayer layer) {
            _selectedImageLayerIndex = _rasterDataManager.ImageLayers.Count - 1;
        }

        private void OnHeightLayerAdded(HeightLayer layer) {
            _selectedHeightLayerIndex = _rasterDataManager.HeightLayers.Count - 1;
        }

        private void OnImageLayerRemoved(ImageLayer layer) {
            if (_selectedImageLayerIndex >= _rasterDataManager.ImageLayers.Count) {
                _selectedImageLayerIndex = _rasterDataManager.ImageLayers.Count - 1;
            }
            _selectedImageLayerIndex = Mathf.Max(-1, _selectedImageLayerIndex);
        }

        private void OnHeightLayerRemoved(HeightLayer layer) {
            if (_selectedHeightLayerIndex >= _rasterDataManager.HeightLayers.Count) {
                _selectedHeightLayerIndex = _rasterDataManager.HeightLayers.Count - 1;
            }
            _selectedHeightLayerIndex = Mathf.Max(-1, _selectedHeightLayerIndex);
        }

        private void OnImageLayersCleared() {
            _selectedImageLayerIndex = -1;
        }

        private void OnHeightLayersCleared() {
            _selectedHeightLayerIndex = -1;
        }

        private void OnImageLayersSwapped(int idx1, int idx2) {
            if (_selectedImageLayerIndex == idx1) {
                _selectedImageLayerIndex = idx2;
            } else if (_selectedImageLayerIndex == idx2) {
                _selectedImageLayerIndex = idx1;
            }
        }

        private void OnHeightLayersSwapped(int idx1, int idx2) {
            if (_selectedHeightLayerIndex == idx1) {
                _selectedHeightLayerIndex = idx2;
            } else if (_selectedHeightLayerIndex == idx2) {
                _selectedHeightLayerIndex = idx1;
            }
        }

        private void OnImageLayerChanged(ImageLayer layer, string property) {
            Repaint();
        }

        private void OnHeightLayerChanged(HeightLayer layer, string property) {
            Repaint();
        }

        private void OnGUI() {
            EditorGUILayout.LabelField("Raster Data Manager", EditorStyles.boldLabel);
            EditorGUILayout.Space();

            if (!Application.isPlaying) {
                EditorGUILayout.HelpBox("This feature only works in play mode.", MessageType.Error);
                return;
            }

            if (_rasterDataManager == null) {
                EditorGUILayout.HelpBox("Initializing...", MessageType.Info);
                return;
            }

            _searchFilter = EditorGUILayout.TextField("Search Layers:", _searchFilter);
            EditorGUILayout.Space();

            _scrollPosition = EditorGUILayout.BeginScrollView(_scrollPosition);

            DrawImageLayersSection();

            EditorGUILayout.Space();
            EditorGUILayout.Separator();
            EditorGUILayout.Space();

            DrawHeightLayersSection();

            EditorGUILayout.Space();
            EditorGUILayout.Separator();
            EditorGUILayout.Space();

            DrawGlobalActionsSection();

            EditorGUILayout.EndScrollView();
        }

        #region Image Layers UI

        private void DrawImageLayersSection() {
            _showImageLayerList = EditorGUILayout.Foldout(_showImageLayerList, "Image Layers", true, EditorStyles.foldout);

            if (_showImageLayerList) {
                EditorGUILayout.BeginVertical("box");

                EditorGUILayout.LabelField("Create New Image Layer", EditorStyles.miniBoldLabel);
                EditorGUILayout.BeginHorizontal();
                _newImageLayerPath = EditorGUILayout.TextField("File Path:", _newImageLayerPath);
                if (GUILayout.Button("Browse", GUILayout.Width(70))) {
                    string path = EditorUtility.OpenFilePanel("Select Raster Image", "", "tif,tiff,jp2,jpg,png");
                    if (!string.IsNullOrEmpty(path)) {
                        _newImageLayerPath = path;
                    }
                }
                EditorGUILayout.EndHorizontal();

                if (GUILayout.Button("Create New Image Layer", GUILayout.Height(30))) {
                    _rasterLoader.createNewImageLayer();
                    if (_rasterDataManager.ImageLayers.Count > 0) {
                        _selectedImageLayerIndex = _rasterDataManager.ImageLayers.Count - 1;
                        _rasterLoader.setActiveImageLayer(_rasterDataManager.ImageLayers[_selectedImageLayerIndex]);
                        if (!string.IsNullOrEmpty(_newImageLayerPath)) {
                            _rasterLoader.setActiveImageLayerAbsoluteFilePath(_newImageLayerPath);
                            _newImageLayerPath = "";
                        }
                    }
                }

                EditorGUILayout.Space();
                EditorGUILayout.LabelField("Layers List", EditorStyles.miniBoldLabel);

                if (_rasterDataManager.ImageLayers.Count == 0) {
                    EditorGUILayout.HelpBox("No image layers created yet.", MessageType.Info);
                } else {
                    DrawImageLayersList();
                }

                if (_selectedImageLayerIndex >= 0 && _selectedImageLayerIndex < _rasterDataManager.ImageLayers.Count) {
                    EditorGUILayout.Space();
                    _showImageLayerProperties = EditorGUILayout.Foldout(_showImageLayerProperties, "Layer Properties", true);
                    if (_showImageLayerProperties) {
                        DrawImageLayerProperties(_rasterDataManager.ImageLayers[_selectedImageLayerIndex]);
                    }
                }

                EditorGUILayout.EndVertical();
            }
        }

        private void DrawImageLayersList() {
            for (int i = 0; i < _rasterDataManager.ImageLayers.Count; i++) {
                var layer = _rasterDataManager.ImageLayers[i];

                if (!string.IsNullOrEmpty(_searchFilter) && (string.IsNullOrEmpty(layer.name) || !layer.name.ToLower().Contains(_searchFilter.ToLower()))) {
                    continue;
                }

                EditorGUILayout.BeginHorizontal("box");

                UnityEngine.GUI.backgroundColor = _selectedImageLayerIndex == i ? Color.cyan : Color.white;
                if (GUILayout.Button($"Image Layer {i}", EditorStyles.toolbarButton, GUILayout.Height(25))) {
                    _selectedImageLayerIndex = i;
                    _rasterLoader.setActiveImageLayer(layer);
                }
                UnityEngine.GUI.backgroundColor = Color.white;

                if (i > 0 && GUILayout.Button("▲", GUILayout.Width(25), GUILayout.Height(25))) {
                    _rasterDataManager.SwapImageLayers(i, i - 1);
                    _selectedImageLayerIndex = i - 1;
                }

                if (i < _rasterDataManager.ImageLayers.Count - 1 && GUILayout.Button("▼", GUILayout.Width(25), GUILayout.Height(25))) {
                    _rasterDataManager.SwapImageLayers(i, i + 1);
                    _selectedImageLayerIndex = i + 1;
                }

                bool removed = false;
                if (GUILayout.Button("✕", GUILayout.Width(25), GUILayout.Height(25))) {
                    _rasterDataManager.RemoveImageLayer(layer);
                    if (_selectedImageLayerIndex >= _rasterDataManager.ImageLayers.Count) {
                        _selectedImageLayerIndex = _rasterDataManager.ImageLayers.Count - 1;
                    }
                    _selectedImageLayerIndex = Mathf.Max(-1, _selectedImageLayerIndex);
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

        private void DrawImageLayerProperties(ImageLayer layer) {
            EditorGUILayout.BeginVertical("box");

            string layerName = EditorGUILayout.TextField("Layer Name:", layer.name ?? "");
            if (layerName != layer.name) {
                _rasterLoader.setActiveImageLayerName(layerName);
            }

            string filePath = EditorGUILayout.TextField("File Path:", layer.absoluteFilePath ?? "");
            EditorGUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Browse", GUILayout.Width(70))) {
                string path = EditorUtility.OpenFilePanel("Select Raster Image", "", "tif,tiff,jp2,jpg,png");
                if (!string.IsNullOrEmpty(path)) {
                    filePath = path;
                }
            }
            EditorGUILayout.EndHorizontal();

            if (filePath != layer.absoluteFilePath) {
                _rasterLoader.setActiveImageLayerAbsoluteFilePath(filePath);
            }

            float opacity = EditorGUILayout.Slider("Opacity:", layer.opacity, 0f, 1f);
            if (opacity != layer.opacity) {
                _rasterLoader.setActiveImageLayerOpacity(opacity);
            }

            EditorGUILayout.LabelField("Load Status:", layer.isLoaded ? "Loaded" : "Not Loaded");

            if (layer.isLoaded && layer.HasTexture) {
                EditorGUILayout.LabelField($"Dimensions: {layer.mapWidth}x{layer.mapHeight}");
                EditorGUILayout.LabelField($"Bounds: Lat [{layer.min.Lat:F4}, {layer.max.Lat:F4}] Lon [{layer.min.Lon:F4}, {layer.max.Lon:F4}]");
                EditorGUILayout.LabelField($"Texture Chunks: {layer.textureChunks.Count}");
            }

            bool canLoad = !string.IsNullOrEmpty(layer.absoluteFilePath) && System.IO.File.Exists(layer.absoluteFilePath);
            EditorGUI.BeginDisabledGroup(!canLoad);
            if (GUILayout.Button(canLoad ? "Reload Layer" : "Reload Layer (no valid path)", GUILayout.Height(25))) {
                try {
                    _rasterLoader.setActiveImageLayer(layer);
                    _rasterLoader.loadActiveImageLayer();
                } catch (System.Exception ex) {
                    Debug.LogError($"[RasterLayerManager] Failed to load image layer '{layer.absoluteFilePath}': {ex.Message}");
                    EditorUtility.DisplayDialog("Load Error",
                        $"Could not load raster file:\n{layer.absoluteFilePath}\n\n{ex.Message}",
                        "OK");
                }
            }
            EditorGUI.EndDisabledGroup();

            EditorGUILayout.EndVertical();
        }

        #endregion

        #region Height Layers UI

        private void DrawHeightLayersSection() {
            _showHeightLayerList = EditorGUILayout.Foldout(_showHeightLayerList, "Height Layers", true, EditorStyles.foldout);

            if (_showHeightLayerList) {
                EditorGUILayout.BeginVertical("box");

                EditorGUILayout.LabelField("Create New Height Layer", EditorStyles.miniBoldLabel);
                EditorGUILayout.BeginHorizontal();
                _newHeightLayerPath = EditorGUILayout.TextField("File Path:", _newHeightLayerPath);
                if (GUILayout.Button("Browse", GUILayout.Width(70))) {
                    string path = EditorUtility.OpenFilePanel("Select Height Map", "", "tif,tiff,jp2,dem");
                    if (!string.IsNullOrEmpty(path)) {
                        _newHeightLayerPath = path;
                    }
                }
                EditorGUILayout.EndHorizontal();

                if (GUILayout.Button("Create New Height Layer", GUILayout.Height(30))) {
                    _rasterLoader.createNewHeightLayer();
                    if (_rasterDataManager.HeightLayers.Count > 0) {
                        _selectedHeightLayerIndex = _rasterDataManager.HeightLayers.Count - 1;
                        _rasterLoader.setActiveHeightLayer(_rasterDataManager.HeightLayers[_selectedHeightLayerIndex]);
                        if (!string.IsNullOrEmpty(_newHeightLayerPath)) {
                            _rasterLoader.setActiveHeightLayerAbsoluteFilePath(_newHeightLayerPath);
                            _newHeightLayerPath = "";
                        }
                    }
                }

                EditorGUILayout.Space();
                EditorGUILayout.LabelField("Layers List", EditorStyles.miniBoldLabel);

                if (_rasterDataManager.HeightLayers.Count == 0) {
                    EditorGUILayout.HelpBox("No height layers created yet.", MessageType.Info);
                } else {
                    DrawHeightLayersList();
                }

                if (_selectedHeightLayerIndex >= 0 && _selectedHeightLayerIndex < _rasterDataManager.HeightLayers.Count) {
                    EditorGUILayout.Space();
                    _showHeightLayerProperties = EditorGUILayout.Foldout(_showHeightLayerProperties, "Layer Properties", true);
                    if (_showHeightLayerProperties) {
                        DrawHeightLayerProperties(_rasterDataManager.HeightLayers[_selectedHeightLayerIndex], _selectedHeightLayerIndex);
                    }
                }

                EditorGUILayout.EndVertical();
            }
        }

        private void DrawHeightLayersList() {
            for (int i = 0; i < _rasterDataManager.HeightLayers.Count; i++) {
                var layer = _rasterDataManager.HeightLayers[i];

                if (!string.IsNullOrEmpty(_searchFilter) && (string.IsNullOrEmpty(layer.name) || !layer.name.ToLower().Contains(_searchFilter.ToLower()))) {
                    continue;
                }

                EditorGUILayout.BeginHorizontal("box");

                UnityEngine.GUI.backgroundColor = _selectedHeightLayerIndex == i ? Color.cyan : Color.white;
                if (GUILayout.Button($"Height Layer {i}", EditorStyles.toolbarButton, GUILayout.Height(25))) {
                    _selectedHeightLayerIndex = i;
                    _rasterLoader.setActiveHeightLayer(layer);
                }
                UnityEngine.GUI.backgroundColor = Color.white;

                if (i > 0 && GUILayout.Button("▲", GUILayout.Width(25), GUILayout.Height(25))) {
                    _rasterDataManager.SwapHeightLayers(i, i - 1);
                    _selectedHeightLayerIndex = i - 1;
                }

                if (i < _rasterDataManager.HeightLayers.Count - 1 && GUILayout.Button("▼", GUILayout.Width(25), GUILayout.Height(25))) {
                    _rasterDataManager.SwapHeightLayers(i, i + 1);
                    _selectedHeightLayerIndex = i + 1;
                }

                bool removed = false;
                if (GUILayout.Button("✕", GUILayout.Width(25), GUILayout.Height(25))) {
                    _rasterDataManager.RemoveHeightLayer(layer);
                    if (_selectedHeightLayerIndex >= _rasterDataManager.HeightLayers.Count) {
                        _selectedHeightLayerIndex = _rasterDataManager.HeightLayers.Count - 1;
                    }
                    _selectedHeightLayerIndex = Mathf.Max(-1, _selectedHeightLayerIndex);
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

        private void DrawHeightLayerProperties(HeightLayer layer, int index) {
            EditorGUILayout.BeginVertical("box");

            string layerName = EditorGUILayout.TextField("Layer Name:", layer.name ?? "");
            if (layerName != layer.name) {
                layer.name = layerName;
                _rasterLoader.setActiveHeightLayerName(layerName);
            }

            string filePath = EditorGUILayout.TextField("File Path:", layer.absoluteFilePath ?? "");
            EditorGUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Browse", GUILayout.Width(70))) {
                string path = EditorUtility.OpenFilePanel("Select Height Map", "", "tif,tiff,jp2,dem");
                if (!string.IsNullOrEmpty(path)) {
                    filePath = path;
                }
            }
            EditorGUILayout.EndHorizontal();

            if (filePath != layer.absoluteFilePath) {
                layer.absoluteFilePath = filePath;
                _rasterLoader.setActiveHeightLayerAbsoluteFilePath(filePath);
            }

            float multiplier = EditorGUILayout.FloatField("Height Multiplier:", layer.heightMultiplier);
            if (multiplier != layer.heightMultiplier) {
                layer.heightMultiplier = multiplier;
                _rasterLoader.setActiveHeightLayerMultiplier(multiplier);
            }

            EditorGUILayout.LabelField("Load Status:", layer.isLoaded ? "Loaded" : "Not Loaded");

            if (layer.isLoaded) {
                EditorGUILayout.LabelField($"Dimensions: {layer.mapWidth}x{layer.mapHeight}");
                EditorGUILayout.LabelField($"Height Range: Min {layer.heightMinimum:F2} - Max {layer.heightMaximum:F2}");
                EditorGUILayout.LabelField($"Has No Data: {layer.hasNoData}");
                if (layer.hasNoData) {
                    EditorGUILayout.LabelField($"No Data Value: {layer.noDataValue}");
                }
                EditorGUILayout.LabelField($"Bounds: Lat [{layer.min.Lat:F4}, {layer.max.Lat:F4}] Lon [{layer.min.Lon:F4}, {layer.max.Lon:F4}]");
            }

            bool canLoad = !string.IsNullOrEmpty(layer.absoluteFilePath) && System.IO.File.Exists(layer.absoluteFilePath);
            EditorGUI.BeginDisabledGroup(!canLoad);
            if (GUILayout.Button(canLoad ? "Reload changes" : "Reload changes (no valid path)", GUILayout.Height(25))) {
                try {
                    _rasterLoader.setActiveHeightLayer(layer);
                    _rasterLoader.loadActiveHeightLayer();
                } catch (System.Exception ex) {
                    Debug.LogError($"[RasterLayerManager] Failed to load height layer '{layer.absoluteFilePath}': {ex.Message}");
                    EditorUtility.DisplayDialog("Load Error",
                        $"Could not load height map file:\n{layer.absoluteFilePath}\n\n{ex.Message}",
                        "OK");
                }
            }
            EditorGUI.EndDisabledGroup();

            EditorGUILayout.EndVertical();
        }

        #endregion

        #region Global Actions

        private void DrawGlobalActionsSection() {
            EditorGUILayout.LabelField("Global Actions", EditorStyles.boldLabel);

            if (GUILayout.Button("Clear All Layers", GUILayout.Height(30))) {
                if (EditorUtility.DisplayDialog("Confirm", "Clear all image and height layers?", "Yes", "No")) {
                    _rasterDataManager.ClearImageLayers();
                    _rasterDataManager.ClearHeightLayers();
                    _selectedImageLayerIndex = -1;
                    _selectedHeightLayerIndex = -1;
                    _rasterLoader.clearActiveLayers();
                    Debug.Log("All layers cleared.");
                }
            }

            EditorGUILayout.Space();

            EditorGUILayout.LabelField("Summary", EditorStyles.miniBoldLabel);
            EditorGUILayout.LabelField($"Total Image Layers: {_rasterDataManager.ImageLayers.Count}");
            EditorGUILayout.LabelField($"Total Height Layers: {_rasterDataManager.HeightLayers.Count}");
            EditorGUILayout.LabelField($"Total Layers: {_rasterDataManager.ImageLayers.Count + _rasterDataManager.HeightLayers.Count}");
        }

        private void OnPlayModeStateChanged(PlayModeStateChange state) {
            if (state == PlayModeStateChange.EnteredEditMode) {
                _rasterDataManager = null;
                _rasterLoader = null;
                _selectedImageLayerIndex = -1;
                _selectedHeightLayerIndex = -1;
                Repaint();
            } else if (state == PlayModeStateChange.EnteredPlayMode) {
                LoadRasterDataFromTarget();
                Repaint();
            }
        }

        #endregion
    }
}

using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace GIS.GUI {
    public class SettingsWindow : EditorWindow {
        private Vector2 _scrollPosition = Vector2.zero;
        private Planet _planet;
        private Settings _settings;

        private bool _showPlanetSettings = true;
        private bool _showChunksSettings = true;
        private bool _showTextureSettings = true;
        private bool _showCameraSettings = true;
        private bool _showDebugSettings = true;

        [MenuItem("GIS Tools/Settings Manager")]
        public static void ShowWindow() {
            GetWindow<SettingsWindow>("Settings Manager");
        }

        private void OnEnable() {
            LoadSettingsTarget();
        }

        private void LoadSettingsTarget() {
            _planet = FindFirstObjectByType<Planet>();
            if (_planet != null) {
                FieldInfo fieldInfo = typeof(Planet).GetField("_settings", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                if (fieldInfo != null) {
                    _settings = fieldInfo.GetValue(_planet) as Settings;
                }
            }
        }

        private void OnGUI() {
            EditorGUILayout.LabelField("Global Settings Manager", EditorStyles.boldLabel);
            EditorGUILayout.Space();

            if (_planet == null || _settings == null) {
                EditorGUILayout.HelpBox("Planet object or Settings field not found in the current scene.", MessageType.Warning);
                if (GUILayout.Button("Retry Connection", GUILayout.Height(30))) {
                    LoadSettingsTarget();
                }
                return;
            }

            _scrollPosition = EditorGUILayout.BeginScrollView(_scrollPosition);

            EditorGUI.BeginChangeCheck();

            DrawPlanetSettingsSection();
            EditorGUILayout.Space();

            DrawChunksSettingsSection();
            EditorGUILayout.Space();

            DrawTextureSettingsSection();
            EditorGUILayout.Space();

            DrawCameraSettingsSection();
            EditorGUILayout.Space();

            DrawDebugSettingsSection();

            if (EditorGUI.EndChangeCheck()) {
                EditorUtility.SetDirty(_planet);
                _settings.NotifySettingsChanged();
            }

            EditorGUILayout.EndScrollView();
        }

        #region UI Sections

        private void DrawPlanetSettingsSection() {
            _showPlanetSettings = EditorGUILayout.Foldout(_showPlanetSettings, "Planet Settings", true, EditorStyles.foldout);
            if (_showPlanetSettings) {
                EditorGUILayout.BeginVertical("box");
                _settings.radius = EditorGUILayout.DoubleField(new GUIContent("Radius", "Radius of the planet is set in meters"), _settings.radius);
                _settings.baseZoomLevel = EditorGUILayout.IntField(new GUIContent("Base Zoom Level", "The Planet quality when it is zoomed out at maximum"), _settings.baseZoomLevel);
                EditorGUILayout.EndVertical();
            }
        }

        private void DrawChunksSettingsSection() {
            _showChunksSettings = EditorGUILayout.Foldout(_showChunksSettings, "Chunks Settings", true, EditorStyles.foldout);
            if (_showChunksSettings) {
                EditorGUILayout.BeginVertical("box");
                _settings.meshResolution = EditorGUILayout.IntField(new GUIContent("Mesh Resolution", "The number of vertices on the width/height of the chunk"), _settings.meshResolution);
                _settings.splitDistanceMultiplier = EditorGUILayout.FloatField(new GUIContent("Split Distance Multiplier", "The larger the number the earlier the split of chunks (the camera is further away)"), _settings.splitDistanceMultiplier);
                _settings.enableCulling = EditorGUILayout.Toggle(new GUIContent("Enable Culling", "Culling of each chunk that is not in view frustum or facing away from camera"), _settings.enableCulling);
                EditorGUILayout.EndVertical();
            }
        }

        private void DrawTextureSettingsSection() {
            _showTextureSettings = EditorGUILayout.Foldout(_showTextureSettings, "Download Settings", true, EditorStyles.foldout);
            if (_showTextureSettings) {
                Settings.DownloadSettings dl = _settings.download;
                EditorGUILayout.BeginVertical("box");

                EditorGUILayout.LabelField("Tile Source", EditorStyles.boldLabel);
                EditorGUILayout.LabelField("URL Template:", EditorStyles.miniLabel);
                dl.urlTemplate = EditorGUILayout.TextArea(dl.urlTemplate, GUILayout.Height(40));
                dl.textureTileSize = EditorGUILayout.IntField(new GUIContent("Texture Tile Size", "The size (in pixels) of one downloaded tile. Standard OSM tile size is 256."), dl.textureTileSize);
                dl.maximumConcurentDownloads = EditorGUILayout.IntField(new GUIContent("Max Concurrent Downloads", "Maximum number of textures that can be downloaded simultaneously. Depends on network speed."), dl.maximumConcurentDownloads);

                EditorGUILayout.Space();

                EditorGUILayout.LabelField("Authentication", EditorStyles.boldLabel);
                dl.apiKey = EditorGUILayout.TextField(new GUIContent("API Key", "API key for tile providers that require one. Leave empty for open providers like OSM."), dl.apiKey);
                dl.apiKeyMethod = (Models.ApiKeyMethod)EditorGUILayout.EnumPopup(new GUIContent("API Key Method", "How the API key is sent: QueryParameter (?apikey=...), BearerHeader (Authorization: Bearer ...), or CustomHeader (X-Api-Key: ...). Check your tile provider's documentation."), dl.apiKeyMethod);

                EditorGUILayout.Space();

                EditorGUILayout.LabelField("HTTP Identity", EditorStyles.boldLabel);
                dl.userAgent = EditorGUILayout.TextField(new GUIContent("User Agent", "Identifies your app to tile servers. Required by OSM fair-use policy."), dl.userAgent);
                dl.contactEmail = EditorGUILayout.TextField(new GUIContent("Contact Email", "Your contact email, appended to User-Agent. Required by some providers."), dl.contactEmail);

                EditorGUILayout.Space();

                _settings.maxZoom = EditorGUILayout.IntField(new GUIContent("Max Zoom", "The maximum depth that the chunks can split up to. Cannot exceed the tile provider's max zoom level."), _settings.maxZoom);
                _settings.backUpMaterial = (Material)EditorGUILayout.ObjectField(new GUIContent("Backup Material", "If the URL template is not valid, this material will be used."), _settings.backUpMaterial, typeof(Material), false);

                EditorGUILayout.EndVertical();
            }
        }

        private void DrawCameraSettingsSection() {
            _showCameraSettings = EditorGUILayout.Foldout(_showCameraSettings, "Camera Settings", true, EditorStyles.foldout);
            if (_showCameraSettings) {
                EditorGUILayout.BeginVertical("box");
                _settings.mainCamera = (Camera)EditorGUILayout.ObjectField(new GUIContent("Main Camera", "Camera that is controlling the splitting and merging of the tiles"), _settings.mainCamera, typeof(Camera), true);

                EditorGUILayout.Space();
                _settings.minZoomSpeed = EditorGUILayout.FloatField(new GUIContent("Min Zoom Speed", "Zoom speed when the camera is the closest to the planet"), _settings.minZoomSpeed);
                _settings.maxZoomSpeed = EditorGUILayout.FloatField(new GUIContent("Max Zoom Speed", "Zoom speed when the camera is the furthest from the planet"), _settings.maxZoomSpeed);

                EditorGUILayout.Space();
                _settings.minSensitivity = EditorGUILayout.FloatField(new GUIContent("Min Sensitivity", "Sensitivity when the camera is the closest to the planet"), _settings.minSensitivity);
                _settings.maxSensitivity = EditorGUILayout.FloatField(new GUIContent("Max Sensitivity", "Sensitivity when the camera is the furthest from the planet"), _settings.maxSensitivity);

                EditorGUILayout.Space();
                _settings.minAltitude = EditorGUILayout.FloatField(new GUIContent("Min Altitude", "Minimal distance that the camera is allowed to be to the planet"), _settings.minAltitude);
                EditorGUILayout.EndVertical();
            }
        }

        private void DrawDebugSettingsSection() {
            _showDebugSettings = EditorGUILayout.Foldout(_showDebugSettings, "Debug Settings", true, EditorStyles.foldout);
            if (_showDebugSettings) {
                EditorGUILayout.BeginVertical("box");
                _settings.debugMode = EditorGUILayout.Toggle("Debug Mode", _settings.debugMode);
                _settings.startWithCleanDatabase = EditorGUILayout.Toggle("Start With Clean Database", _settings.startWithCleanDatabase);
                EditorGUILayout.EndVertical();
            }
        }

        #endregion
    }
}

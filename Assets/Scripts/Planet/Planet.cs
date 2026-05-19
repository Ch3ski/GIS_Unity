using Unity.VisualScripting;
using UnityEngine;

/// @file Planet.cs
/// @brief Root MonoBehaviour that owns and bootstraps the entire GIS planet rendering system.

namespace GIS {
    /// @brief Central entry-point MonoBehaviour for the GIS globe.
    ///
    /// @details %Planet creates and wires together all subsystems in @c Awake:
    ///  - @ref TileTextureManager  — SQLite tile cache
    ///  - @ref DownloadManager     — prioritised async tile downloader
    ///  - @ref CullingEvaluator    — frustum and back-face culling
    ///  - @ref DataManager         — raster/vector layer management
    ///  - @ref VectorRenderManager — every-frame vector draw calls
    ///  - @ref ChunkManager        — quad-tree chunk lifecycle
    ///
    /// The planet's visual radius can differ from the real Earth radius; the ratio
    /// @ref RadiusRatio is used to scale elevation data accordingly.
    public class Planet : MonoBehaviour {
        /// @brief Inspector-editable settings shared across all subsystems.
        [field: SerializeField]
        private Settings _settings = new();

        private TileTextureManager _tileTextureManager = null;
        private DownloadManager _downloadManager = null;
        private CullingEvaluator _cullingEvaluator = null;
        private ChunkManager _chunkManager = null;
        private VectorRenderManager _vectorRenderManager = null;
        private DataManager _dataManager = null;

        /// @brief Default Unity material applied to chunks before their tile texture arrives.
        public Material Material { get; protected set; }

        /// @brief Real-world radius of Earth in metres used as the denominator for @ref RadiusRatio.
        protected double _realRadius = 6371000;

        /// @brief Ratio of the configured visual @c Settings.radius to the real Earth radius.
        /// @details Used to convert raw elevation values (in metres) into world-space offsets.
        public double RadiusRatio => _settings.radius / _realRadius;

        /// @brief Bootstraps all subsystems and optionally clears the tile cache.
        private void Awake() {
            _tileTextureManager = this.AddComponent<TileTextureManager>();
            _tileTextureManager.Init(_settings);

            _downloadManager = this.AddComponent<DownloadManager>();
            _downloadManager.Init(_tileTextureManager, _settings);

            _cullingEvaluator = this.AddComponent<CullingEvaluator>();
            _cullingEvaluator.Init(_settings.mainCamera);

            _dataManager = new DataManager();
            _vectorRenderManager = this.AddComponent<VectorRenderManager>();
            _vectorRenderManager.Init(_dataManager.VectorDataManager, _dataManager.RasterDataManager, _cullingEvaluator, this, _settings);

            _chunkManager = new ChunkManager(this, _cullingEvaluator, _downloadManager, _settings, _dataManager.RasterDataManager);

            Material = new Material(Shader.Find("Unlit/Texture"));
            if (_settings.startWithCleanDatabase) {
                _tileTextureManager.ClearCache();
            }
        }

        /// @brief Triggers initial root-chunk generation after all @c Awake calls have finished.
        private void Start() {
            GeneratePlanet();
        }

        /// @brief Instructs the @ref ChunkManager to build the base quad-tree chunks.
        private void GeneratePlanet() {
            _chunkManager.GenerateRootsChunks();
        }

        /// @brief Reloads all chunks after runtime settings have been changed.
        /// @details Call this from editor tooling or runtime UI whenever @ref Settings
        ///          fields that affect geometry or textures are modified.
        public void ApplyNewSettings() {
            _chunkManager.ReloadChunks();
        }

        /// @brief Closes the SQLite tile-cache connection before the application exits.
        private void OnApplicationQuit() {
            _tileTextureManager.Close();
        }
    }
}

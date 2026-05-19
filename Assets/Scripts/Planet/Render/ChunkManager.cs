using OSGeo.OSR;
using System.Collections.Generic;
using UnityEngine;

/// @file ChunkManager.cs
/// @brief Manages the lifecycle of root @ref Chunk objects and @ref OverlayChunk objects.

namespace GIS {
    /// @brief Creates, destroys, and reloads the top-level quad-tree chunks and overlay chunks
    ///        that make up the planet surface.
    ///
    /// @details On construction the manager subscribes to @ref RasterDataManager events so that
    ///          overlay chunks are automatically spawned or removed whenever image layers change,
    ///          and all root chunks are rebuilt whenever height layers change.
    public class ChunkManager {
        private readonly Planet _planet = null;
        private readonly CullingEvaluator _cullingEvaluator = null;
        private readonly DownloadManager _downloadManager = null;
        private readonly Settings _settings = null;
        private readonly RasterDataManager _rasterDataManager = null;

        /// @brief Root-level @ref Chunk objects (one per tile at the base zoom level).
        private readonly List<Chunk> _rootChunks = null;

        /// @brief @ref OverlayChunk objects (one per loaded @ref Models.ImageLayer).
        private readonly List<OverlayChunk> _overlayChunks = null;

        /// @brief Stores references and subscribes to raster data events.
        /// @param planet              The owning @ref Planet MonoBehaviour.
        /// @param cullingEvaluator    Shared frustum/back-face culler.
        /// @param downloadManager     Shared tile download queue.
        /// @param settings            Shared planet settings.
        /// @param rasterDataManager   Source of image and height layer events.
        public ChunkManager(Planet planet, CullingEvaluator cullingEvaluator, DownloadManager downloadManager, Settings settings, RasterDataManager rasterDataManager) {
            _planet = planet;
            _cullingEvaluator = cullingEvaluator;
            _downloadManager = downloadManager;
            _settings = settings;
            _rasterDataManager = rasterDataManager;

            _rootChunks = new List<Chunk>();
            _overlayChunks = new List<OverlayChunk>();

            SpatialReference srcRef = new("");
            srcRef.ImportFromEPSG(3857);
            srcRef.SetAxisMappingStrategy(AxisMappingStrategy.OAMS_TRADITIONAL_GIS_ORDER);

            SpatialReference dstRef = new("");
            dstRef.ImportFromEPSG(4326);
            dstRef.SetAxisMappingStrategy(AxisMappingStrategy.OAMS_TRADITIONAL_GIS_ORDER);

            _rasterDataManager.ImageLayerAdded += OnImageLayerAdded;
            _rasterDataManager.HeightLayerAdded += ReloadChunks;

            _rasterDataManager.ImageLayerRemoved += OnImageLayerRemoved;
            _rasterDataManager.HeightLayerRemoved += ReloadChunks;

            _rasterDataManager.ImageLayersCleared += OnImageLayersCleared;
            _rasterDataManager.HeightLayersCleared += () => ReloadChunks();

            _rasterDataManager.ImageLayerChanged += OnImageLayerChanged;
            _rasterDataManager.HeightLayerChanged += (layer, _) => ReloadChunks(layer);
        }

        /// @brief Reloads all root and overlay chunks, optionally restricted to those overlapping a layer.
        /// @param mapLayer If non-null, only chunks that overlap this layer are reloaded.
        ///                 Pass @c null to reload every chunk unconditionally.
        public void ReloadChunks(Models.MapLayer mapLayer = null) {
            foreach (Chunk root in _rootChunks) {
                if (root != null) {
                    root.Reload(mapLayer);
                }
            }

            foreach (OverlayChunk chunk in _overlayChunks) {
                if (chunk != null) {
                    chunk.Reload(mapLayer);
                }
            }

            if (_settings.debugMode) {
                Debug.Log("All root chunks are reloaded");
            }
        }

        /// @brief Destroys any existing root chunks and generates a fresh set at the base zoom level.
        /// @details The number of root chunks is @c 2^baseZoomLevel × 2^baseZoomLevel.
        public void GenerateRootsChunks() {
            DestroyAllRootChunks();
            if (_settings.debugMode) {
                Debug.Log("Creating the base chunks at zoom level: " + _settings.baseZoomLevel);
            }

            int tileCount = (int)Mathf.Pow(2, _settings.baseZoomLevel);
            for (int x = 0; x < tileCount; ++x) {
                for (int y = 0; y < tileCount; ++y) {
                    CreateRootChunk(x, y, _settings.baseZoomLevel);
                }
            }
        }

        /// @brief Instantiates a single root @ref Chunk at the given tile coordinates.
        /// @param x Tile column index.
        /// @param y Tile row index.
        /// @param z Zoom level of the root chunk.
        private void CreateRootChunk(int x, int y, int z) {
            GameObject chunkObj = new($"RootChunk_Z:{z}_X:{x}_Y:{y}");
            chunkObj.transform.parent = _planet.transform;
            chunkObj.transform.localPosition = Vector3.zero;

            Chunk chunk = chunkObj.AddComponent<Chunk>();
            Models.TileMetaData metaData = new() {
                zoom = z,
                tileX = x,
                tileY = y
            };

            chunk.Initialzed(_settings, metaData, _rasterDataManager, _cullingEvaluator, _downloadManager, _planet);
            _rootChunks.Add(chunk);

            MeshRenderer meshRenderer = chunk.GetComponent<MeshRenderer>();
            meshRenderer.sharedMaterial = _planet.Material;

            chunk.GenerateTileMesh();
        }

        /// @brief Destroys all root @ref Chunk GameObjects and clears the internal list.
        public void DestroyAllRootChunks() {
            if (_rootChunks == null || _rootChunks.Count == 0) {
                return;
            }

            foreach (Chunk chunk in _rootChunks) {
                if (chunk != null) {
                    GameObject.Destroy(chunk);
                }
            }
            _rootChunks.Clear();
            if (_settings.debugMode) {
                Debug.Log("All root chunks destroyed");
            }
        }

        /// @brief Creates an @ref OverlayChunks for the given image layer.
        /// @details No-ops if @p layer is not yet loaded or has no textures.
        /// @param layer The image layer for which to create an overlay.
        public void AddOverlayChunks(Models.ImageLayer layer) {
            if (layer == null) {
                Debug.LogWarning("AddOverlayChunk: layer is null.");
                return;
            }

            if (!layer.isLoaded || !layer.HasTexture) {
                Debug.LogWarning($"AddOverlayChunk: layer '{layer.name}' is not loaded yet — skipping.");
                return;
            }

            int overlapCount = _rasterDataManager.GetOverlapCount(layer);
            foreach (Models.TextureChunk textureChunk in layer.textureChunks) {
                GameObject chunkObj = new($"OverlayChunk_{layer.name}_{textureChunk.originX}_{textureChunk.originY}");
                chunkObj.transform.parent = _planet.transform;
                chunkObj.transform.localPosition = Vector3.zero;

                OverlayChunk chunk = chunkObj.AddComponent<OverlayChunk>();
                chunk.Init(_settings, _rasterDataManager, _cullingEvaluator, _planet, layer, textureChunk, overlapCount);

                _overlayChunks.Add(chunk);
            }

            if (_settings.debugMode) {
                Debug.Log($"Overlay chunk created for layer '{layer.name}'");
            }
        }

        /// @brief Destroys the @ref OverlayChunks associated with @p layer.
        /// @param layer The image layer whose overlays should be removed.
        public void RemoveOverlayChunks(Models.ImageLayer layer) {
            List<OverlayChunk> targets = FindOverlayChunks(layer);
            foreach (OverlayChunk target in targets) {
                _overlayChunks.Remove(target);
                GameObject.Destroy(target.gameObject);
            }

            if (_settings.debugMode) {
                Debug.Log($"Overlay chunk removed for layer '{layer.name}'");
            }
        }

        /// @brief Destroys all @ref OverlayChunk GameObjects and clears the internal list.
        public void DestroyAllOverlayChunks() {
            if (_overlayChunks == null || _overlayChunks.Count == 0) {
                return;
            }

            foreach (OverlayChunk chunk in _overlayChunks) {
                if (chunk != null) {
                    GameObject.Destroy(chunk.gameObject);
                }
            }
            _overlayChunks.Clear();
            if (_settings.debugMode) {
                Debug.Log("All overlay chunks destroyed");
            }
        }

        // ─── Event handlers ───────────────────────────────────────────────────────

        /// @brief Handles @ref RasterDataManager.ImageLayerAdded; creates an overlays if ready.
        private void OnImageLayerAdded(Models.ImageLayer layer) {
            if (layer.isLoaded && layer.HasTexture) {
                AddOverlayChunks(layer);
            }
        }

        /// @brief Handles @ref RasterDataManager.ImageLayerRemoved; removes the matching overlay.
        private void OnImageLayerRemoved(Models.ImageLayer layer) {
            RemoveOverlayChunks(layer);
        }

        /// @brief Handles @ref RasterDataManager.ImageLayersCleared; destroys all overlays.
        private void OnImageLayersCleared() {
            DestroyAllOverlayChunks();
        }

        /// @brief Handles @ref RasterDataManager.ImageLayerChanged for relevant property changes.
        /// @param layer    The image layer that changed.
        /// @param property Name of the changed property ("loaded", "opacity", or "path").
        private void OnImageLayerChanged(Models.ImageLayer layer, string property) {
            switch (property) {
                case "loaded":
                    if (FindOverlayChunks(layer).Count == 0) {
                        AddOverlayChunks(layer);
                    }
                    break;

                case "opacity":
                    foreach (OverlayChunk chunk in FindOverlayChunks(layer)) {
                        chunk.UpdateOpacity(layer.opacity);
                    }
                    break;

                case "path":
                    RemoveOverlayChunks(layer);
                    break;
            }
        }

        /// @brief Finds the @ref OverlayChunks that corresponds to the given image layer.
        /// @param layer The image layer to search for.
        /// @return The matching @ref OverlayChunks, or @c null if none exists.
        private List<OverlayChunk> FindOverlayChunks(Models.ImageLayer layer) {
            List<OverlayChunk> result = new();

            foreach (OverlayChunk chunk in _overlayChunks) {
                if (chunk != null && chunk.Layer == layer) {
                    result.Add(chunk);
                }
            }
            return result;
        }
    }
}
/// @file DataManager.cs
/// @brief Top-level aggregator that wires together raster and vector loaders with their data managers.

namespace GIS {
    /// @brief Owns the raster and vector loaders and their corresponding data stores,
    ///        and connects them via events so that new layers are automatically registered.
    ///
    /// @details Instantiate one @c DataManager per @ref Planet.  The constructor creates and
    ///          connects:
    ///          - @ref RasterLoader  → @ref RasterDataManager  (image and height layers)
    ///          - @ref VectorLoader  → @ref VectorDataManager  (vector layers)
    ///
    ///          Additionally, any change to height layers triggers a mesh-dirty pass on all
    ///          overlapping vector layers so that their geometry is rebuilt against the new DEM.
    public class DataManager {
        /// @brief Loads raster files from disk using GDAL and fires events for new layers.
        public RasterLoader RasterLoader { get; private set; }

        /// @brief Maintains the collection of active image and height layers and fires change events.
        public RasterDataManager RasterDataManager { get; private set; }

        /// @brief Loads vector files from disk using OGR and fires events for new layers.
        public VectorLoader VectorLoader { get; private set; }

        /// @brief Maintains the collection of active vector layers and fires change events.
        public VectorDataManager VectorDataManager { get; private set; }

        /// @brief Creates all sub-systems and wires their event connections.
        public DataManager() {
            RasterDataManager = new RasterDataManager();
            RasterLoader = new RasterLoader();

            // Forward newly created and changed raster layers to the data manager.
            RasterLoader.NewImageLayerCreated += (newLayer) => RasterDataManager.AddImageLayer(newLayer);
            RasterLoader.ImageLayerChanged += (layer, prop) => RasterDataManager.NotifyImageLayerChanged(layer, prop);

            RasterLoader.NewHeightLayerCreated += (newLayer) => RasterDataManager.AddHeightLayer(newLayer);
            RasterLoader.HeightLayerChanged += (layer, prop) => RasterDataManager.NotifyHeightLayerChanged(layer, prop);

            // Whenever the DEM changes, mark affected vector meshes as dirty.
            RasterDataManager.HeightLayerAdded += (heightLayer) => OnHeightMapChanged(heightLayer);
            RasterDataManager.HeightLayerRemoved += (heightLayer) => OnHeightMapChanged(heightLayer);
            RasterDataManager.HeightLayerChanged += (heightLayer, _) => OnHeightMapChanged(heightLayer);
            RasterDataManager.HeightLayersCleared += () => OnHeightMapChanged();

            VectorDataManager = new VectorDataManager();
            VectorLoader = new VectorLoader();

            // Forward newly created and changed vector layers to the data manager.
            VectorLoader.NewVectorLayerCreated += (newLayer) => VectorDataManager.AddVectorLayer(newLayer);
            VectorLoader.VectorLayerChanged += (layer, prop) => VectorDataManager.NotifyVectorLayerChanged(layer, prop);
        }

        /// @brief Marks vector layers that spatially overlap the changed height layer as mesh-dirty.
        /// @details Passing @c null reloads all vector layers unconditionally (e.g. when the whole
        ///          DEM collection is cleared).
        /// @param heightLayer The height layer that changed, or @c null to reload everything.
        private void OnHeightMapChanged(Models.HeightLayer heightLayer = null) {
            VectorDataManager.reloadVectorLayers(heightLayer);
        }
    }
}

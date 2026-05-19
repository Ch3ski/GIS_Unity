using System.Collections.Generic;
using UnityEngine;

/// @file RasterDataManager.cs
/// @brief Manages the runtime collections of image and height raster layers and broadcasts change events.

namespace GIS {
    /// @brief Maintains ordered lists of @ref Models.ImageLayer and @ref Models.HeightLayer objects
    ///        and exposes events that other subsystems (e.g. @ref ChunkManager) listen to.
    ///
    /// @details All mutations go through the public methods of this class so that every change
    ///          is broadcast to subscribers automatically.  The layer lists are exposed as
    ///          read-only views to prevent external modification.
    public class RasterDataManager {
        private readonly List<Models.ImageLayer> _imageMapLayers = new();
        /// @brief Read-only view of all currently registered image layers.
        public IReadOnlyList<Models.ImageLayer> ImageLayers => _imageMapLayers;

        private readonly List<Models.HeightLayer> _heightMapLayers = new();
        /// @brief Read-only view of all currently registered height (DEM) layers.
        public IReadOnlyList<Models.HeightLayer> HeightLayers => _heightMapLayers;

        // ─── Events ──────────────────────────────────────────────────────────────

        /// @brief Fired after an image layer is added to the collection.
        public event System.Action<Models.ImageLayer> ImageLayerAdded;

        /// @brief Fired after a height layer is added to the collection.
        public event System.Action<Models.HeightLayer> HeightLayerAdded;

        /// @brief Fired after an image layer is removed from the collection.
        public event System.Action<Models.ImageLayer> ImageLayerRemoved;

        /// @brief Fired after a height layer is removed from the collection.
        public event System.Action<Models.HeightLayer> HeightLayerRemoved;

        /// @brief Fired after all image layers are cleared at once.
        public event System.Action ImageLayersCleared;

        /// @brief Fired after all height layers are cleared at once.
        public event System.Action HeightLayersCleared;

        /// @brief Fired after two image layers are swapped; arguments are the two swapped indices.
        public event System.Action<int, int> ImageLayersSwapped;

        /// @brief Fired after two height layers are swapped; arguments are the two swapped indices.
        public event System.Action<int, int> HeightLayersSwapped;

        /// @brief Fired when a property on an image layer changes; second argument is the property name.
        public event System.Action<Models.ImageLayer, string> ImageLayerChanged;

        /// @brief Fired when a property on a height layer changes; second argument is the property name.
        public event System.Action<Models.HeightLayer, string> HeightLayerChanged;

        // ─── Mutation helpers ────────────────────────────────────────────────────

        /// @brief Adds @p layer to the collection if not already present and fires @ref ImageLayerAdded.
        /// @param layer The image layer to register.
        public void AddImageLayer(Models.ImageLayer layer) {
            if (!_imageMapLayers.Contains(layer)) {
                _imageMapLayers.Add(layer);
                ImageLayerAdded?.Invoke(layer);
            }
        }

        /// @brief Adds @p layer to the collection if not already present and fires @ref HeightLayerAdded.
        /// @param layer The height layer to register.
        public void AddHeightLayer(Models.HeightLayer layer) {
            if (!_heightMapLayers.Contains(layer)) {
                _heightMapLayers.Add(layer);
                HeightLayerAdded?.Invoke(layer);
            }
        }

        /// @brief Removes @p layer from the collection and fires @ref ImageLayerRemoved.
        /// @param layer The image layer to unregister.
        public void RemoveImageLayer(Models.ImageLayer layer) {
            if (_imageMapLayers.Remove(layer)) {
                ImageLayerRemoved?.Invoke(layer);
            }
        }

        /// @brief Removes @p layer from the collection and fires @ref HeightLayerRemoved.
        /// @param layer The height layer to unregister.
        public void RemoveHeightLayer(Models.HeightLayer layer) {
            if (_heightMapLayers.Remove(layer)) {
                HeightLayerRemoved?.Invoke(layer);
            }
        }

        /// @brief Clears all image layers and fires @ref ImageLayersCleared.
        public void ClearImageLayers() {
            _imageMapLayers.Clear();
            ImageLayersCleared?.Invoke();
        }

        /// @brief Clears all height layers and fires @ref HeightLayersCleared.
        public void ClearHeightLayers() {
            _heightMapLayers.Clear();
            HeightLayersCleared?.Invoke();
        }

        /// @brief Swaps two image layers by index and fires @ref ImageLayersSwapped.
        /// @param index1 Zero-based index of the first layer.
        /// @param index2 Zero-based index of the second layer.
        public void SwapImageLayers(int index1, int index2) {
            if (index1 >= 0 && index1 < _imageMapLayers.Count && index2 >= 0 && index2 < _imageMapLayers.Count) {
                (_imageMapLayers[index1], _imageMapLayers[index2]) = (_imageMapLayers[index2], _imageMapLayers[index1]);
                ImageLayersSwapped?.Invoke(index1, index2);
            }
        }

        /// @brief Swaps two height layers by index and fires @ref HeightLayersSwapped.
        /// @param index1 Zero-based index of the first layer.
        /// @param index2 Zero-based index of the second layer.
        public void SwapHeightLayers(int index1, int index2) {
            if (index1 >= 0 && index1 < _heightMapLayers.Count && index2 >= 0 && index2 < _heightMapLayers.Count) {
                (_heightMapLayers[index1], _heightMapLayers[index2]) = (_heightMapLayers[index2], _heightMapLayers[index1]);
                HeightLayersSwapped?.Invoke(index1, index2);
            }
        }

        /// @brief Fires @ref ImageLayerChanged with the given layer and property name.
        /// @param layer    The image layer whose property changed.
        /// @param property Name of the changed property (e.g. @c "opacity", @c "path").
        public void NotifyImageLayerChanged(Models.ImageLayer layer, string property) {
            ImageLayerChanged?.Invoke(layer, property);
        }

        /// @brief Fires @ref HeightLayerChanged with the given layer and property name.
        /// @param layer    The height layer whose property changed.
        /// @param property Name of the changed property (e.g. @c "multiplier", @c "path").
        public void NotifyHeightLayerChanged(Models.HeightLayer layer, string property) {
            HeightLayerChanged?.Invoke(layer, property);
        }

        // ─── Spatial queries ─────────────────────────────────────────────────────

        /// @brief Counts how many registered image layers spatially overlap @p layer.
        /// @details Used by @ref ChunkManager to determine the render-queue offset (z-fighting prevention).
        /// @param layer The image layer to test against all others.
        /// @return Number of registered image layers (including @p layer itself) that overlap it.
        public int GetOverlapCount(Models.ImageLayer layer) {
            int overlapCount = 0;
            foreach (var otherLayer in _imageMapLayers) {
                if (Utils.Layer.DoLayersOverlap(layer, otherLayer)) {
                    ++overlapCount;
                }
            }
            return overlapCount;
        }

        /// @brief Samples the terrain elevation at a geographic coordinate.
        ///
        /// @details Iterates the registered height layers in order and returns the height value
        ///          from the first valid layer that contains @p point.  Returns 0 if no layer
        ///          covers the point.
        ///
        /// @param point Geographic coordinate to sample (WGS-84 degrees).
        /// @return Elevation in the layer's native units scaled by its @c heightMultiplier,
        ///         or @c 0 if the point is not covered by any loaded height layer.
        public float GlobalHeight(Models.MapPoint point) {
            foreach (Models.HeightLayer heightLayer in _heightMapLayers) {
                if (Utils.Layer.IsHeightMapLayerValid(heightLayer) &&
                    Utils.Layer.IsPointInLayer(heightLayer, point)) {

                    return SampleHeight(heightLayer, point);
                }
            }
            return 0;
        }

        /// @brief Bilinear (nearest-neighbour) sample of a single height layer at a geographic point.
        /// @param layer A valid, loaded height layer that is known to contain @p point.
        /// @param point Geographic coordinate to sample.
        /// @return Scaled elevation value in world units.
        private float SampleHeight(Models.HeightLayer layer, Models.MapPoint point) {
            double u = (point.Lon - layer.min.Lon) / (layer.max.Lon - layer.min.Lon);
            double v = (point.Lat - layer.max.Lat) / (layer.min.Lat - layer.max.Lat);

            int x = Mathf.Clamp((int)(u * (layer.mapWidth - 1)), 0, layer.mapWidth - 1);
            int y = Mathf.Clamp((int)(v * (layer.mapHeight - 1)), 0, layer.mapHeight - 1);

            float rawVal = layer.heightData[y * layer.mapWidth + x];
            if (layer.hasNoData && Mathf.Approximately(rawVal, (float)layer.noDataValue)) {
                return 0;
            }

            float heighMin = (float)layer.heightMinimum;
            float heightRange = (float)layer.heightMaximum - heighMin;
            float percetage = (rawVal - heighMin) / heightRange;
            return (heighMin + percetage * heightRange) * layer.heightMultiplier;
        }
    }
}

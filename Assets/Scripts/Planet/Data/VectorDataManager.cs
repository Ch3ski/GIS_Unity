using System.Collections.Generic;
using System.Linq;

/// @file VectorDataManager.cs
/// @brief Manages the runtime collection of vector layers and propagates change events.

namespace GIS {
    /// @brief Maintains an ordered list of @ref Models.VectorLayer objects and exposes
    ///        events so that rendering and UI subsystems can react to changes.
    ///
    /// @details All mutations are performed through this class so that every change
    ///          automatically triggers the appropriate event.
    public class VectorDataManager {
        private readonly List<Models.VectorLayer> _vectorLayers = new();

        /// @brief Read-only view of all currently registered vector layers.
        public IReadOnlyList<Models.VectorLayer> VectorLayers => _vectorLayers;

        // ─── Events ──────────────────────────────────────────────────────────────

        /// @brief Fired after a vector layer is added to the collection.
        public event System.Action<Models.VectorLayer> VectorLayerAdded;

        /// @brief Fired after a vector layer is removed from the collection.
        public event System.Action<Models.VectorLayer> VectorLayerRemoved;

        /// @brief Fired after all vector layers are cleared at once.
        public event System.Action VectorLayersCleared;

        /// @brief Fired after two vector layers are swapped; arguments are the two indices.
        public event System.Action<int, int> VectorLayersSwapped;

        /// @brief Fired when a property on a vector layer changes; second argument is the property name.
        public event System.Action<Models.VectorLayer, string> VectorLayerChanged;

        // ─── Mutation helpers ────────────────────────────────────────────────────

        /// @brief Adds @p layer to the collection if not already present and fires @ref VectorLayerAdded.
        /// @param layer The vector layer to register.
        public void AddVectorLayer(Models.VectorLayer layer) {
            if (!_vectorLayers.Contains(layer)) {
                _vectorLayers.Add(layer);
                VectorLayerAdded?.Invoke(layer);
            }
        }

        /// @brief Removes @p layer from the collection and fires @ref VectorLayerRemoved.
        /// @param layer The vector layer to unregister.
        public void RemoveVectorLayer(Models.VectorLayer layer) {
            if (_vectorLayers.Remove(layer)) {
                VectorLayerRemoved?.Invoke(layer);
            }
        }

        /// @brief Marks the baked meshes of vector layers affected by a DEM change as dirty.
        ///
        /// @details If @p newHeightLayer is @c null (or has no valid extents) every registered
        ///          vector layer is dirtied unconditionally.  Otherwise only layers whose envelope
        ///          overlaps the changed height layer are flagged, avoiding unnecessary rebuilds.
        ///
        /// @param newHeightLayer The height layer that was added, removed, or modified,
        ///                       or @c null to dirty all layers.
        public void reloadVectorLayers(Models.HeightLayer newHeightLayer) {
            if (newHeightLayer == null || newHeightLayer.min == null || newHeightLayer.max == null) {
                reloadAllVectorLayers();
                return;
            }

            foreach (Models.VectorLayer vectorLayer in VectorLayers) {
                if (vectorLayer.data == null || vectorLayer.envelope == null) {
                    continue;
                }

                if (!Utils.Layer.DoLayersOverlap(vectorLayer, newHeightLayer)) {
                    continue;
                }

                foreach (var dict in vectorLayer.data) {
                    foreach (var vectorDataLayer in dict.Values.ToList()) {
                        vectorDataLayer.meshDirty = true;
                    }
                }
            }
        }

        /// @brief Marks every sub-layer mesh in every vector layer as dirty.
        /// @details Called when the height layer collection is reset (no specific layer to test against).
        private void reloadAllVectorLayers() {
            foreach (Models.VectorLayer vectorLayer in VectorLayers) {
                if (vectorLayer.data == null) {
                    continue;
                }

                foreach (var dict in vectorLayer.data) {
                    foreach (var vectorDataLayer in dict.Values.ToList()) {
                        vectorDataLayer.meshDirty = true;
                    }
                }
            }
        }

        /// @brief Clears all vector layers and fires @ref VectorLayersCleared.
        public void ClearVectorLayers() {
            _vectorLayers.Clear();
            VectorLayersCleared?.Invoke();
        }

        /// @brief Swaps two vector layers by index and fires @ref VectorLayersSwapped.
        /// @param index1 Zero-based index of the first layer.
        /// @param index2 Zero-based index of the second layer.
        public void SwapVectorLayers(int index1, int index2) {
            if (index1 >= 0 && index1 < _vectorLayers.Count && index2 >= 0 && index2 < _vectorLayers.Count) {
                (_vectorLayers[index1], _vectorLayers[index2]) = (_vectorLayers[index2], _vectorLayers[index1]);
                VectorLayersSwapped?.Invoke(index1, index2);
            }
        }

        /// @brief Fires @ref VectorLayerChanged with the given layer and property name.
        /// @param layer    The vector layer whose property changed.
        /// @param property Name of the changed property (e.g. @c "opacity", @c "scale").
        public void NotifyVectorLayerChanged(Models.VectorLayer layer, string property) {
            VectorLayerChanged?.Invoke(layer, property);
        }
    }
}

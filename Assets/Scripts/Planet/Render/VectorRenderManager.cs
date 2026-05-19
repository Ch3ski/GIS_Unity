using GIS.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// @file VectorRenderManager.cs
/// @brief Every-frame renderer for point, line, and polygon vector layers.

namespace GIS {
    /// @brief MonoBehaviour that submits GPU draw calls for all loaded @ref Models.VectorLayer objects.
    ///
    /// @details Each @c Update the manager iterates every registered vector layer and,
    ///          for each of its sub-layers, calls the appropriate @c RenderXxxLayer method.
    ///          Meshes are rebuilt (via @ref MeshBuilder) only when @c meshDirty is @c true.
    ///          Frustum culling per dataset is delegated to @ref CullingEvaluator.
    public class VectorRenderManager : MonoBehaviour {
        private VectorDataManager _vectorDataManager;
        private RasterDataManager _rasterDataManager;
        private CullingEvaluator _cullingEvaluator;
        private Planet _planet;
        private Settings _settings;

        /// @brief Stores references to all required subsystems.
        /// @param vectorDataManager  Source of registered vector layers.
        /// @param rasterDataManager  Height data used when baking meshes.
        /// @param cullingEvaluator   Used to skip datasets outside the frustum.
        /// @param planet             Owning planet (provides transform and @ref Planet.RadiusRatio).
        /// @param settings           Shared settings (planet radius, main camera).
        public void Init(VectorDataManager vectorDataManager, RasterDataManager rasterDataManager, CullingEvaluator cullingEvaluator, Planet planet, Settings settings) {
            _vectorDataManager = vectorDataManager;
            _rasterDataManager = rasterDataManager;
            _cullingEvaluator = cullingEvaluator;
            _planet = planet;
            _settings = settings;
        }

        /// @brief Submits draw calls for all visible vector layers every frame.
        private void Update() {
            if (_vectorDataManager == null || _cullingEvaluator == null) {
                return;
            }

            foreach (var layer in _vectorDataManager.VectorLayers) {
                if (!layer.isLoaded || layer.material == null) {
                    continue;
                }

                foreach (Dictionary<RenderPrimitive, VectorDataLayer> dataLayer in layer.data) {
                    RenderLayer(layer, dataLayer);
                }
            }
        }

        /// @brief Dispatches rendering for each primitive type present in @p dataLayer.
        /// @param vectorLayer The parent @ref Models.VectorLayer (holds rendering parameters).
        /// @param dataLayer   Dictionary mapping @ref RenderPrimitive to a @ref VectorDataLayer.
        private void RenderLayer(VectorLayer vectorLayer, Dictionary<RenderPrimitive, VectorDataLayer> dataLayer) {
            if (dataLayer.TryGetValue(RenderPrimitive.Point, out var layer1)) {
                RenderPointLayer(layer1 as PointLayer, vectorLayer);
            }

            if (dataLayer.TryGetValue(RenderPrimitive.Line, out var layer2)) {
                RenderLineLayer(layer2 as LineLayer, vectorLayer);
            }

            if (dataLayer.TryGetValue(RenderPrimitive.Polygon, out var layer3)) {
                RenderPolygonLayer(layer3 as PolygonLayer, vectorLayer);
            }
        }

        /// @brief Renders point features using GPU instancing in batches of 1 023.
        ///
        /// @details If @c meshDirty is set, @ref MeshBuilder.BuildPointMatrices is called to
        ///          rebuild the instance matrix list before drawing.
        ///
        /// @param renderLayer  The @ref PointLayer containing point data and cached matrices.
        /// @param vectorLayer  The parent layer (material, prefab mesh, envelope for culling).
        private void RenderPointLayer(PointLayer renderLayer, VectorLayer vectorLayer) {
            if (renderLayer == null || vectorLayer == null || vectorLayer.pointPrefab == null) {
                return;
            }
            MeshFilter pointFilter = vectorLayer.pointPrefab.GetComponent<MeshFilter>();
            if (pointFilter == null || pointFilter.sharedMesh == null || vectorLayer.material == null) {
                return;
            }

            if (_cullingEvaluator.ShouldCullVectorDataSet(vectorLayer.envelope, _settings.radius)) {
                return;
            }

            if (renderLayer.meshDirty || renderLayer.matrices == null) {
                MeshBuilder.BuildPointMatrices(_rasterDataManager, vectorLayer, (float)_planet.RadiusRatio, _settings.radius, ref renderLayer);
                renderLayer.meshDirty = false;
            }

            Matrix4x4 planetMatrix = _planet.transform.localToWorldMatrix;
            const int batchSize = 1023;
            for (int i = 0; i < renderLayer.matrices.Count; i += batchSize) {
                int count = Math.Min(batchSize, renderLayer.matrices.Count - i);
                Matrix4x4[] batch = renderLayer.matrices.GetRange(i, count).ToArray();
                for (int j = 0; j < batch.Count(); ++j) {
                    batch[j] = planetMatrix * batch[j];
                }

                Graphics.DrawMeshInstanced(
                    pointFilter.sharedMesh,
                    0,
                    vectorLayer.material,
                    batch,
                    count,
                    null,
                    UnityEngine.Rendering.ShadowCastingMode.On,
                    true,
                    0,
                    _settings.mainCamera);
            }
        }

        /// @brief Renders line features as a single baked triangle-ribbon mesh.
        ///
        /// @details The mesh is rebuilt via @ref MeshBuilder.BuildLineMesh when @c meshDirty is set.
        ///          The old mesh is destroyed before the new one is created to avoid leaks.
        ///
        /// @param renderLayer  The @ref LineLayer containing baked mesh and raw points.
        /// @param vectorLayer  The parent layer (material, scale, subdivision level).
        private void RenderLineLayer(LineLayer renderLayer, VectorLayer vectorLayer) {
            if (renderLayer == null || vectorLayer == null || vectorLayer.material == null || renderLayer.points.Count < 2) {
                return;
            }

            if (_cullingEvaluator.ShouldCullVectorDataSet(vectorLayer.envelope, _settings.radius)) {
                return;
            }

            if (renderLayer.meshDirty || renderLayer.bakedMesh == null) {
                if (renderLayer.bakedMesh != null) {
                    Destroy(renderLayer.bakedMesh);
                }

                MeshBuilder.BuildLineMesh(_rasterDataManager, vectorLayer, (float)_planet.RadiusRatio, _settings.radius, _planet.transform, ref renderLayer);
                renderLayer.meshDirty = false;
            }

            Graphics.DrawMesh(renderLayer.bakedMesh, _planet.transform.localToWorldMatrix, vectorLayer.material, 0, _settings.mainCamera);
        }

        /// @brief Renders polygon features as a single baked tessellated mesh.
        ///
        /// @details The mesh is rebuilt via @ref MeshBuilder.BuildPolygonMesh when @c meshDirty is set.
        ///          The old mesh is destroyed before the new one is created to avoid leaks.
        ///
        /// @param renderLayer  The @ref PolygonLayer containing baked mesh and raw polygons.
        /// @param vectorLayer  The parent layer (material, extrude height, subdivision level).
        private void RenderPolygonLayer(PolygonLayer renderLayer, VectorLayer vectorLayer) {
            if (renderLayer == null || vectorLayer == null || vectorLayer.material == null || renderLayer.polygons.Count == 0) {
                return;
            }

            if (_cullingEvaluator.ShouldCullVectorDataSet(vectorLayer.envelope, _settings.radius)) {
                return;
            }

            if (renderLayer.meshDirty || renderLayer.bakedMesh == null) {
                if (renderLayer.bakedMesh != null) {
                    Destroy(renderLayer.bakedMesh);
                }

                MeshBuilder.BuildPolygonMesh(_rasterDataManager, vectorLayer, (float)_planet.RadiusRatio, _settings.radius, _planet.transform, ref renderLayer);
                renderLayer.meshDirty = false;
            }

            Graphics.DrawMesh(renderLayer.bakedMesh, _planet.transform.localToWorldMatrix, vectorLayer.material, 0, _settings.mainCamera);
        }
    }
}

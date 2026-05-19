using GIS.Utils;
using UnityEngine;

/// @file CullingEvaluator.cs
/// @brief Per-frame frustum and back-face culling helper for chunks and vector datasets.

namespace GIS {
    /// @brief MonoBehaviour that caches the camera frustum planes and exposes culling queries.
    ///
    /// @details The frustum planes are recalculated once per @c Update so that individual
    ///          @ref Chunk and @ref VectorRenderManager instances can call the culling methods
    ///          without redundant per-object calculations.
    public class CullingEvaluator : MonoBehaviour {
        /// @brief Cached frustum planes recomputed every frame from @ref _camera.
        private Plane[] _camPlanes = null;

        /// @brief The camera whose frustum is used for all visibility tests.
        public Camera _camera = null;

        /// @brief Stores the camera reference used for frustum extraction.
        /// @param camera The scene camera to track.
        public void Init(Camera camera) {
            _camera = camera;
        }

        /// @brief Recalculates the cached frustum planes from the tracked camera every frame.
        private void Update() {
            if (_camera != null) {
                _camPlanes = GeometryUtility.CalculateFrustumPlanes(_camera);
            }
        }

        /// @brief Determines whether a spherical chunk should be hidden this frame.
        ///
        /// @details A chunk is culled if either:
        ///  -# Its outward normal points away from the camera (back-face cull), or
        ///  -# Its AABB does not intersect the camera frustum.
        ///
        /// @param chunkNormal  Outward surface normal at the chunk's centre (world-space).
        /// @param chunkBounds  Axis-aligned bounding box of the chunk's mesh (world-space).
        /// @return @c true if the chunk should be hidden; @c false if it is potentially visible.
        public bool ShouldCullChunk(Vector3 chunkNormal, Bounds chunkBounds) {
            Vector3 lookDir = _camera.transform.TransformDirection(Vector3.forward);
            if (Vector3.Dot(lookDir, chunkNormal) > 0) {
                return true;
            }

            return !GeometryUtility.TestPlanesAABB(_camPlanes, chunkBounds);
        }

        /// @brief Determines whether an entire vector dataset should be skipped this frame.
        ///
        /// @details Constructs a conservative AABB from the dataset's geographic @p envelope
        ///          projected onto the sphere and tests it against the camera frustum.
        ///          A small padding of 5 % of the planet radius is added to avoid accidental
        ///          culling at the envelope boundary.
        ///
        /// @param envelope  WGS-84 bounding box of the vector dataset (in degrees).
        /// @param radius    Visual radius of the planet (world-space units).
        /// @return @c true if the dataset is outside the frustum and can be skipped;
        ///         @c false if it may be visible.
        public bool ShouldCullVectorDataSet(OSGeo.OGR.Envelope envelope, double radius) {
            if (envelope == null) {
                return true;
            }

            Vector3 minLatLonDir = Projection.LatLonToUnitDirection(envelope.MinY, envelope.MinX);
            Vector3 maxLatLonDir = Projection.LatLonToUnitDirection(envelope.MaxY, envelope.MaxX);
            Vector3 minWorldPos = minLatLonDir * (float)radius;
            Vector3 maxWorldPos = maxLatLonDir * (float)radius;

            Vector3 center = (minWorldPos + maxWorldPos) * 0.5f;
            Vector3 size = new(
                Mathf.Abs(maxWorldPos.x - minWorldPos.x),
                Mathf.Abs(maxWorldPos.y - minWorldPos.y),
                Mathf.Abs(maxWorldPos.z - minWorldPos.z)
            );

            // Add small offset so no accidental cull happend
            size += Vector3.one * (float)(radius * 0.05f);
            Bounds datasetBounds = new(center, size);
            return !GeometryUtility.TestPlanesAABB(_camPlanes, datasetBounds);
        }
    }
}

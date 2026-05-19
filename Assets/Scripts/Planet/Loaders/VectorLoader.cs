using GIS.Models;
using OSGeo.OGR;
using OSGeo.OSR;
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

/// @file VectorLoader.cs
/// @brief Loads vector data sources (SHP, GeoJSON, etc.) from disk using OGR and populates VectorLayer objects.

namespace GIS {
    using Ring = List<GeoPoint>;

    /// @brief Responsible for opening OGR-compatible vector data sources, transforming features
    ///        to WGS-84, and populating a @ref Models.VectorLayer with typed geometry data.
    ///
    /// @details Follows the same "active layer" pattern as @ref RasterLoader:
    ///          1. Call @ref createNewVectorLayer to allocate and register a new layer.
    ///          2. Configure it via the @c setActiveVectorLayerXxx methods.
    ///          3. Call @ref loadActiveVectorLayer to parse the file and build geometry lists.
    ///
    ///          Each OGR sub-layer is processed independently and contributes one dictionary
    ///          entry to @ref Models.VectorLayer.data, keyed by @ref RenderPrimitive.
    public class VectorLoader {
        /// @brief Fired when a brand-new @ref Models.VectorLayer has been allocated.
        public event Action<VectorLayer> NewVectorLayerCreated;

        /// @brief Fired when a property on the active vector layer changes.
        /// @details Second argument is the property name (e.g. @c "name", @c "path",
        ///          @c "material", @c "scale", @c "extrudeHeight", @c "loaded").
        public event Action<VectorLayer, string> VectorLayerChanged;

        private VectorLayer _activeVectorLayer = null;

        /// @brief Small radial offset (world units) applied to all vector features to prevent
        ///        z-fighting with the terrain mesh beneath them.
        private const float _terrainOffset = 0.002f;

        // ─── Layer management ─────────────────────────────────────────────────────

        /// @brief Allocates a new @ref Models.VectorLayer and makes it the active layer.
        /// @details Fires @ref NewVectorLayerCreated so that @ref VectorDataManager can register it.
        public void createNewVectorLayer() {
            _activeVectorLayer = new VectorLayer();
            NewVectorLayerCreated?.Invoke(_activeVectorLayer);
        }

        /// @brief Switches the active vector layer to an already-registered layer.
        /// @param layer The layer to make active.
        public void setActiveVectorLayer(VectorLayer layer) {
            _activeVectorLayer = layer;
        }

        /// @brief Sets the display name of the active vector layer.
        /// @param name New name; no-op if unchanged.
        public void setActiveVectorLayerName(string name) {
            if (_activeVectorLayer != null && _activeVectorLayer.name != name) {
                _activeVectorLayer.name = name;
                VectorLayerChanged?.Invoke(_activeVectorLayer, "name");
            }
        }

        /// @brief Sets the absolute file path of the active vector layer.
        /// @param path Full path to the OGR-compatible vector file.
        public void setActiveVectorLayerAbsoluteFilePath(string path) {
            if (_activeVectorLayer != null && _activeVectorLayer.absoluteFilePath != path) {
                _activeVectorLayer.absoluteFilePath = path;
                VectorLayerChanged?.Invoke(_activeVectorLayer, "path");
            }
        }

        /// @brief Sets the Unity material used to render all primitives in the active layer.
        /// @param mat The material to assign.
        public void setActiveVectorLayerMaterial(Material mat) {
            if (_activeVectorLayer != null && _activeVectorLayer.material != mat) {
                _activeVectorLayer.material = mat;
                VectorLayerChanged?.Invoke(_activeVectorLayer, "material");
            }
        }

        /// @brief Sets the point prefab used for GPU-instanced point feature rendering.
        /// @param prefab A GameObject with a @c MeshFilter component.
        public void setActiveVectorLayerPointPrefab(GameObject prefab) {
            if (_activeVectorLayer != null && _activeVectorLayer.pointPrefab != prefab) {
                _activeVectorLayer.pointPrefab = prefab;
                VectorLayerChanged?.Invoke(_activeVectorLayer, "pointPrefab");
            }
        }

        /// @brief Sets the uniform scale applied to point prefabs and line ribbon widths.
        /// @details Also marks all existing line meshes as dirty so they are rebuilt at
        ///          the new width on the next render frame.
        /// @param scale New scale value.
        public void setActiveVectorLayerScale(float scale) {
            if (_activeVectorLayer != null && _activeVectorLayer.scale != scale) {
                _activeVectorLayer.scale = scale;

                if (_activeVectorLayer.data != null) {
                    foreach (var dict in _activeVectorLayer.data) {
                        if (dict.TryGetValue(RenderPrimitive.Line, out var layer)) {
                            (layer as LineLayer).meshDirty = true;
                        }
                    }
                }

                VectorLayerChanged?.Invoke(_activeVectorLayer, "scale");
            }
        }

        /// @brief Sets the extrusion height (world units) that lifts features above the terrain.
        /// @param extrudeHeight Radial offset added on top of the planet radius and DEM height.
        public void setActiveVectorLayerExtrudeHeight(float extrudeHeight) {
            if (_activeVectorLayer != null && _activeVectorLayer.extrudeHeight != extrudeHeight) {
                _activeVectorLayer.extrudeHeight = extrudeHeight;
                VectorLayerChanged?.Invoke(_activeVectorLayer, "extrudeHeight");
            }
        }

        /// @brief Sets the spherical subdivision level for line features.
        /// @details Higher values insert more intermediate points per segment, producing smoother
        ///          great-circle arcs.  Marks all existing line meshes as dirty.
        /// @param subdivisionLevels Number of extra points per edge (0 = disabled).
        public void setActiveVectorLayerLineSubdivision(int subdivisionLevels) {
            if (_activeVectorLayer != null && _activeVectorLayer.lineSubdivisionLevels != subdivisionLevels) {
                _activeVectorLayer.lineSubdivisionLevels = subdivisionLevels;

                if (_activeVectorLayer.data != null) {
                    foreach (var dict in _activeVectorLayer.data) {
                        if (dict.TryGetValue(RenderPrimitive.Line, out var layer)) {
                            (layer as LineLayer).meshDirty = true;
                        }
                    }
                }

                VectorLayerChanged?.Invoke(_activeVectorLayer, "lineSubdivision");
            }
        }

        /// @brief Sets the spherical subdivision level for polygon ring edges.
        /// @details Marks all existing polygon meshes as dirty so they are retessellated.
        /// @param subdivisionLevels Number of extra points per ring edge (0 = disabled).
        public void setActiveVectorLayerPolygonSubdivision(int subdivisionLevels) {
            if (_activeVectorLayer != null && _activeVectorLayer.polygonSubdivisionLevels != subdivisionLevels) {
                _activeVectorLayer.polygonSubdivisionLevels = subdivisionLevels;

                if (_activeVectorLayer.data != null) {
                    foreach (var dict in _activeVectorLayer.data) {
                        if (dict.TryGetValue(RenderPrimitive.Polygon, out var layer)) {
                            (layer as PolygonLayer).meshDirty = true;
                        }
                    }
                }

                VectorLayerChanged?.Invoke(_activeVectorLayer, "polygonSubdivision");
            }
        }

        /// @brief Reads and processes the active vector layer from disk.
        /// @details Calls @ref ProcessLayer and then fires @ref VectorLayerChanged with @c "loaded".
        public void loadActiveVectorLayer() {
            if (!Utils.Layer.IsLayerValid(_activeVectorLayer)) {
                return;
            }

            _activeVectorLayer.isLoaded = false;
            ProcessLayer();

            _activeVectorLayer.isLoaded = true;
            VectorLayerChanged?.Invoke(_activeVectorLayer, "loaded");
        }

        // ─── Internal loading pipeline ────────────────────────────────────────────

        /// @brief Opens the data source, iterates OGR sub-layers, and populates the active layer's data.
        private void ProcessLayer() {
            if (!File.Exists(_activeVectorLayer.absoluteFilePath)) {
                Debug.LogError($"Vector Map not found: {_activeVectorLayer.absoluteFilePath}");
                return;
            }

            DataSource dataSource = Ogr.Open(_activeVectorLayer.absoluteFilePath, 0); // 0 = ReadOnly
            if (dataSource == null) {
                Debug.LogError("OGR Can't open the datasource.");
                return;
            }

            if (_activeVectorLayer.data == null) {
                _activeVectorLayer.data = new();
            } else {
                _activeVectorLayer.data.Clear();
            }

            for (int iLayer = 0; iLayer < dataSource.GetLayerCount(); ++iLayer) {
                OSGeo.OGR.Layer ogrLayer = dataSource.GetLayerByIndex(iLayer);
                if (ogrLayer == null) {
                    continue;
                }

                Dictionary<RenderPrimitive, VectorDataLayer> dataLayers = ExtractFeaturesFromLayer(ogrLayer);
                if (dataLayers.Count != 0) {
                    _activeVectorLayer.data.Add(dataLayers);
                }

                ogrLayer.Dispose();
            }

            dataSource.Dispose();
            _activeVectorLayer.isLoaded = true;
        }

        /// @brief Iterates every feature in an OGR layer, transforms coordinates, and dispatches
        ///        each geometry to the appropriate @c ProcessXxxFeature method.
        /// @param layer The OGR layer to extract features from.
        /// @return A dictionary mapping each detected @ref RenderPrimitive to its @ref VectorDataLayer.
        private Dictionary<RenderPrimitive, VectorDataLayer> ExtractFeaturesFromLayer(OSGeo.OGR.Layer layer) {
            Envelope newLayerEnvelope = new();
            layer.GetExtent(newLayerEnvelope, force: 1);

            CoordinateTransformation transformation = Utils.Projection.SetupCoordinateTransformation(layer.GetSpatialRef());
            UpdateActiveLayerEnvelope(newLayerEnvelope, transformation);
            Dictionary<RenderPrimitive, VectorDataLayer> layerDataDict = new();

            Feature feature;
            while ((feature = layer.GetNextFeature()) != null) {
                Geometry geometry = feature.GetGeometryRef();
                if (geometry == null) {
                    continue;
                }

                if (transformation != null) {
                    geometry.Transform(transformation);
                }
                ExtractInfoFromGeometry(geometry, ref layerDataDict);

                feature.Dispose();
            }

            return layerDataDict;
        }

        /// @brief Classifies a geometry and routes it to the correct processing method.
        /// @param geometry     The OGR geometry to classify and process.
        /// @param layerDataDict The dictionary to which extracted data layers are added.
        /// @exception Exception Thrown if the geometry maps to an unsupported @ref RenderPrimitive.
        private void ExtractInfoFromGeometry(Geometry geometry, ref Dictionary<RenderPrimitive, VectorDataLayer> layerDataDict) {
            RenderPrimitive primitive = Utils.WKBGeometry.GetRenderPrimitive(geometry.GetGeometryType());
            switch (primitive) {
                case RenderPrimitive.Point:
                    ProcessPointFeature(geometry, ref layerDataDict);
                    return;

                case RenderPrimitive.Line:
                    ProcessLineFeature(geometry, ref layerDataDict);
                    return;

                case RenderPrimitive.Polygon:
                    ProcessPolygonFeature(geometry, ref layerDataDict);
                    return;

                default:
                    throw new Exception("Invalid render primitive for Geometry" + geometry.GetGeometryName());
            }
        }

        /// @brief Extracts point coordinates from a geometry and appends them to the active @ref PointLayer.
        /// @details Handles simple points (pointCount == 0) and multi-point geometries recursively.
        ///          OGR coordinate order is [Lon, Lat, Z]; the @c _terrainOffset is added to Z.
        /// @param geometry     The OGR point or multi-point geometry.
        /// @param layerDataDict The dictionary used to look up or create the @ref PointLayer.
        private void ProcessPointFeature(Geometry geometry, ref Dictionary<RenderPrimitive, VectorDataLayer> layerDataDict) {
            int pointCount = geometry.GetGeometryCount();

            if (pointCount == 0) {
                PointLayer pointLayer = (PointLayer)GetOrCreateDataLayer(RenderPrimitive.Point, ref layerDataDict);
                double[] pt = new double[3];
                geometry.GetPoint(0, pt);

                // OGR gives [0]=Lon, [1]=Lat, [2]=Z
                GeoPoint geoPoint = Utils.Projection.LatLonToGeoPoint(pt[1], pt[0], pt[2] + _terrainOffset);
                pointLayer.points.Add(geoPoint);

                pointLayer.meshDirty = true;
                return;
            }

            for (int i = 0; i < pointCount; ++i) {
                Geometry subGeometry = geometry.GetGeometryRef(i);
                if (subGeometry != null) {
                    ProcessPointFeature(subGeometry, ref layerDataDict);
                }
            }
        }

        /// @brief Extracts line segments from a geometry and appends start/end pairs to the active @ref LineLayer.
        /// @details Processes simple line-strings (lineCount == 0) and multi-line geometries recursively.
        ///          Each consecutive pair of vertices is stored as an independent segment pair.
        /// @param geometry     The OGR line-string or multi-line geometry.
        /// @param layerDataDict The dictionary used to look up or create the @ref LineLayer.
        private void ProcessLineFeature(Geometry geometry, ref Dictionary<RenderPrimitive, VectorDataLayer> layerDataDict) {
            int lineCount = geometry.GetGeometryCount();
            int pointCount = geometry.GetPointCount();

            if (lineCount == 0 && pointCount >= 2) {
                LineLayer lineLayer = (LineLayer)GetOrCreateDataLayer(RenderPrimitive.Line, ref layerDataDict);

                for (int i = 0; i < pointCount - 1; ++i) {
                    double[] ptA = new double[3];
                    double[] ptB = new double[3];
                    geometry.GetPoint(i, ptA);
                    geometry.GetPoint(i + 1, ptB);

                    // OGR gives [0]=Lon, [1]=Lat, [2]=Z
                    GeoPoint pA = Utils.Projection.LatLonToGeoPoint(ptA[1], ptA[0], ptA[2] + _terrainOffset);
                    GeoPoint pB = Utils.Projection.LatLonToGeoPoint(ptB[1], ptB[0], ptB[2] + _terrainOffset);

                    lineLayer.points.Add(pA);
                    lineLayer.points.Add(pB);
                }

                lineLayer.meshDirty = true;
            }

            for (int i = 0; i < lineCount; ++i) {
                Geometry subGeometry = geometry.GetGeometryRef(i);
                if (subGeometry != null) {
                    ProcessLineFeature(subGeometry, ref layerDataDict);
                }
            }
        }

        /// @brief Extracts polygon rings from a geometry and appends a @ref Polygon to the active @ref PolygonLayer.
        /// @details Handles multi-polygon geometries recursively.  The first ring is treated as the
        ///          exterior boundary; subsequent rings are treated as holes.  Duplicate closing
        ///          vertices are removed, and rings with fewer than 3 points are discarded.
        /// @param geometry     The OGR polygon or multi-polygon geometry.
        /// @param layerDataDict The dictionary used to look up or create the @ref PolygonLayer.
        private void ProcessPolygonFeature(Geometry geometry, ref Dictionary<RenderPrimitive, VectorDataLayer> layerDataDict) {
            wkbGeometryType geometryType = geometry.GetGeometryType();
            if (Utils.WKBGeometry.IsMultiType(geometryType)) {
                for (int i = 0; i < geometry.GetGeometryCount(); ++i) {
                    Geometry childGeometry = geometry.GetGeometryRef(i);
                    if (childGeometry != null) {
                        ProcessPolygonFeature(childGeometry, ref layerDataDict);
                    }
                }
            }

            int ringCount = geometry.GetGeometryCount();
            if (ringCount == 0) {
                return;
            }

            PolygonLayer polygonLayer = (PolygonLayer)GetOrCreateDataLayer(RenderPrimitive.Polygon, ref layerDataDict);
            List<Ring> rings = new();

            for (int r = 0; r < ringCount; ++r) {
                Geometry ring = geometry.GetGeometryRef(r);
                if (ring == null) {
                    continue;
                }

                int pointCount = ring.GetPointCount();
                if (pointCount < 3) {
                    continue;
                }

                Ring ringPoints = new();
                for (int i = 0; i < pointCount; ++i) {
                    double[] pt = new double[3];
                    ring.GetPoint(i, pt);

                    // OGR gives [0]=Lon, [1]=Lat, [2]=Z
                    ringPoints.Add(Utils.Projection.LatLonToGeoPoint(pt[1], pt[0], pt[2] + _terrainOffset));
                }

                GeoPoint first = ringPoints[0];
                GeoPoint last = ringPoints[^1];
                if (first.direction == last.direction) {
                    ringPoints.RemoveAt(ringPoints.Count - 1);
                }

                if (ringPoints.Count >= 3) {
                    rings.Add(ringPoints);
                }
            }

            if (rings.Count > 0) {
                polygonLayer.polygons.Add(new Polygon { exteriorRing = rings[0], holes = rings.GetRange(1, rings.Count - 1) });
                polygonLayer.meshDirty = true;
            }
        }

        /// @brief Returns the existing @ref VectorDataLayer for @p primitive, or creates one if absent.
        /// @param primitive     The render primitive type to look up.
        /// @param data          The dictionary to search or modify.
        /// @return The existing or newly created @ref VectorDataLayer (cast to the concrete subtype).
        private VectorDataLayer GetOrCreateDataLayer(RenderPrimitive primitive, ref Dictionary<RenderPrimitive, VectorDataLayer> data) {
            if (data.ContainsKey(primitive)) {
                return data[primitive];
            }

            switch (primitive) {
                case RenderPrimitive.Point:
                    PointLayer pointLayer = new() {
                        points = new List<GeoPoint>(),
                        matrices = new List<Matrix4x4>()
                    };

                    data.Add(RenderPrimitive.Point, pointLayer);
                    return data[primitive];

                case RenderPrimitive.Line:
                    LineLayer lineLayer = new() {
                        points = new List<GeoPoint>()
                    };

                    data.Add(RenderPrimitive.Line, lineLayer);
                    return data[primitive];

                case RenderPrimitive.Polygon:
                    PolygonLayer polygonLayer = new() {
                        polygons = new List<Polygon>()
                    };

                    data.Add(RenderPrimitive.Polygon, polygonLayer);
                    return data[primitive];

                default:
                    return null;
            }
        }

        /// @brief Expands the active layer's WGS-84 bounding envelope to include @p newEnvelope.
        ///
        /// @details If @p transformation is non-null the envelope corners are projected to WGS-84
        ///          before the union is computed.  If the active layer has no envelope yet a new
        ///          one is created; otherwise the existing one is grown to contain both extents.
        ///
        /// @param newEnvelope    The envelope of the OGR sub-layer just processed (source CRS).
        /// @param transformation Optional coordinate transformation to WGS-84.
        private void UpdateActiveLayerEnvelope(Envelope newEnvelope, CoordinateTransformation transformation) {
            double[] minPoint = new double[] { newEnvelope.MinX, newEnvelope.MinY, 0 };
            double[] maxPoint = new double[] { newEnvelope.MaxX, newEnvelope.MaxY, 0 };

            if (transformation != null) {
                transformation.TransformPoint(minPoint);
                transformation.TransformPoint(maxPoint);
            }

            if (_activeVectorLayer.envelope == null) {
                _activeVectorLayer.envelope = new Envelope {
                    MinX = minPoint[0],
                    MinY = minPoint[1],
                    MaxX = maxPoint[0],
                    MaxY = maxPoint[1]
                };
                return;
            }

            _activeVectorLayer.envelope.MinX = Math.Min(_activeVectorLayer.envelope.MinX, minPoint[0]);
            _activeVectorLayer.envelope.MinY = Math.Min(_activeVectorLayer.envelope.MinY, minPoint[1]);
            _activeVectorLayer.envelope.MaxX = Math.Max(_activeVectorLayer.envelope.MaxX, maxPoint[0]);
            _activeVectorLayer.envelope.MaxY = Math.Max(_activeVectorLayer.envelope.MaxY, maxPoint[1]);
        }
    }
}

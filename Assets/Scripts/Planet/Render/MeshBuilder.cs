using GIS.Models;
using GIS.Utils;
using LibTessDotNet;
using System.Collections.Generic;
using UnityEngine;

/// @file MeshBuilder.cs
/// @brief Static helper class that builds Unity meshes from GIS vector geometry.

namespace GIS {
    /// @brief Provides static methods that convert parsed @ref Models.VectorDataLayer data
    ///        into Unity @c Mesh objects (or GPU instance matrices for points).
    ///
    /// @details All methods are stateless and work in local planet-space.  Spherical
    ///          subdivision (slerp) is applied when the corresponding layer setting is non-zero,
    ///          producing smoother arcs for lines and polygon edges.
    public static class MeshBuilder {

        /// @brief Rebuilds the GPU-instancing matrix list for a @ref PointLayer.
        ///
        /// @details For each @ref GeoPoint the method samples the DEM height, computes the
        ///          world-space position, and builds a TRS matrix whose rotation aligns the
        ///          prefab's @c Up axis with the sphere normal.
        ///
        /// @param rasterDataManager  Height data source used to sample terrain elevation.
        /// @param vectorLayer        Layer parameters (extrude height, scale).
        /// @param planetRation       @ref Planet.RadiusRatio used to scale DEM samples.
        /// @param radius             Visual radius of the planet (world units).
        /// @param renderLayer        The @ref PointLayer to update; matrices are cleared and rebuilt in-place.
        public static void BuildPointMatrices(RasterDataManager rasterDataManager, VectorLayer vectorLayer, float planetRation, double radius, ref PointLayer renderLayer) {
            renderLayer.matrices.Clear();

            foreach (GeoPoint geoPoint in renderLayer.points) {
                float rasterHeight = rasterDataManager.GlobalHeight(Projection.GetPointToMapPoint(geoPoint));
                Vector3 pos = Projection.GeoPointToWorldPos(geoPoint, radius + vectorLayer.extrudeHeight, rasterHeight * planetRation);
                Quaternion quaternion = new();
                quaternion.SetFromToRotation(Vector3.up, geoPoint.direction);

                renderLayer.matrices.Add(Matrix4x4.TRS(pos, quaternion, s: Vector3.one * vectorLayer.scale));
            }
        }

        /// @brief Builds a flat ribbon mesh for a @ref LineLayer.
        ///
        /// @details Each pair of adjacent @ref GeoPoint values is treated as a segment.
        ///          Optional spherical subdivision is applied before mesh generation.
        ///          The ribbon is oriented using the tangent-plane right vector (no twist on a sphere).
        ///
        /// @param rasterDataManager  Height data source.
        /// @param layer              Layer parameters (extrude height, scale, subdivision level).
        /// @param planetRatio        @ref Planet.RadiusRatio used to scale DEM samples.
        /// @param radius             Visual radius of the planet.
        /// @param planetTransform    Planet transform used to convert world positions to local space.
        /// @param renderLayer        The @ref LineLayer to update; @c bakedMesh is replaced.
        public static void BuildLineMesh(RasterDataManager rasterDataManager, VectorLayer layer, float planetRatio, double radius, Transform planetTransform, ref LineLayer renderLayer) {
            List<Vector3> verts = new();
            List<Vector2> uvs = new();
            List<int> tris = new();

            List<GeoPoint> pts = renderLayer.points;
            for (int i = 0; i + 1 < pts.Count; i += 2) {
                List<GeoPoint> segment = new() { pts[i], pts[i + 1] };
                if (layer.lineSubdivisionLevels > 0) {
                    segment = SubdivideGeoPoints(segment, layer.lineSubdivisionLevels);
                }

                for (int j = 0; j + 1 < segment.Count; ++j) {
                    float rasterHeightA = rasterDataManager.GlobalHeight(Projection.GetPointToMapPoint(segment[j]));
                    Vector3 a = planetTransform.InverseTransformPoint(
                        Projection.GeoPointToWorldPos(segment[j], radius + layer.extrudeHeight, rasterHeightA * planetRatio)
                    );

                    float rasterHeightB = rasterDataManager.GlobalHeight(Projection.GetPointToMapPoint(segment[j + 1]));
                    Vector3 b = planetTransform.InverseTransformPoint(
                        Projection.GeoPointToWorldPos(segment[j + 1], radius + layer.extrudeHeight, rasterHeightB * planetRatio)
                    );
                    Vector3 dir = (b - a).normalized;

                    // Tangent-plane right vector — no twist on a sphere
                    Vector3 radial = ((a + b) * 0.5f).normalized;
                    Vector3 right = Vector3.Cross(dir, radial).normalized;
                    Vector3 offset = right * (layer.scale * 0.5f);

                    int v = verts.Count;
                    verts.Add(a - offset);
                    verts.Add(a + offset);
                    verts.Add(b + offset);
                    verts.Add(b - offset);

                    uvs.Add(new Vector2(0, 0));
                    uvs.Add(new Vector2(0, 1));
                    uvs.Add(new Vector2(1, 1));
                    uvs.Add(new Vector2(1, 0));

                    tris.Add(v);
                    tris.Add(v + 1);
                    tris.Add(v + 2);

                    tris.Add(v);
                    tris.Add(v + 2);
                    tris.Add(v + 3);
                }
            }

            Mesh mesh = new() {
                indexFormat = UnityEngine.Rendering.IndexFormat.UInt32
            };
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            renderLayer.bakedMesh = mesh;
        }

        /// @brief Builds a tessellated triangle mesh for a @ref PolygonLayer.
        ///
        /// @details Uses LibTessDotNet with the EvenOdd winding rule to handle polygon holes.
        ///          Optional spherical subdivision is applied to each ring before tessellation.
        ///          Vertex normals point outward along the sphere surface.
        ///
        /// @param rasterDataManager  Height data source.
        /// @param layer              Layer parameters (extrude height, scale, subdivision level).
        /// @param planetRatio        @ref Planet.RadiusRatio used to scale DEM samples.
        /// @param radius             Visual radius of the planet.
        /// @param planetTransform    Planet transform for world-to-local conversion.
        /// @param renderLayer        The @ref PolygonLayer to update; @c bakedMesh is replaced.
        public static void BuildPolygonMesh(RasterDataManager rasterDataManager, VectorLayer layer, float planetRatio, double radius, Transform planetTransform, ref PolygonLayer renderLayer) {
            List<Vector3> verts = new();
            List<Vector3> normals = new();
            List<Vector2> uvs = new();
            List<int> tris = new();

            foreach (Polygon polygon in renderLayer.polygons) {
                if (polygon.exteriorRing.Count == 0) {
                    continue;
                }

                Tess tess = CreateTess(polygon, layer.polygonSubdivisionLevels);
                tess.Tessellate(WindingRule.EvenOdd, ElementType.Polygons, 3, GeoPointCombine);
                if (tess.ElementCount == 0) {
                    continue;
                }

                int baseVertex = verts.Count;
                for (int i = 0; i < tess.VertexCount; i++) {
                    GeoPoint geoPoint = (GeoPoint)tess.Vertices[i].Data;
                    float h = rasterDataManager.GlobalHeight(Projection.GetPointToMapPoint(geoPoint));
                    Vector3 worldPos = Projection.GeoPointToWorldPos(geoPoint, radius + layer.extrudeHeight, h * planetRatio);
                    (double lat, double lon) = Projection.GeoPointToLatLon(geoPoint);

                    Vector3 localPos = planetTransform.InverseTransformPoint(worldPos);
                    verts.Add(localPos);
                    normals.Add(localPos.normalized);
                    uvs.Add(new Vector2((float)(lon / 360.0 + 0.5), (float)(lat / 180.0 + 0.5)));
                }

                for (int i = 0; i < tess.ElementCount; i++) {
                    int i0 = tess.Elements[i * 3];
                    int i1 = tess.Elements[i * 3 + 1];
                    int i2 = tess.Elements[i * 3 + 2];

                    // LibTess uses -1 as a sentinel for missing vertices in degenerate polygons
                    if (i0 == -1 || i1 == -1 || i2 == -1) {
                        continue;
                    }

                    tris.Add(baseVertex + i0);
                    tris.Add(baseVertex + i1);
                    tris.Add(baseVertex + i2);
                }
            }

            Mesh mesh = new() {
                indexFormat = UnityEngine.Rendering.IndexFormat.UInt32
            };
            mesh.SetVertices(verts);
            mesh.SetNormals(normals);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();

            renderLayer.bakedMesh = mesh;
        }

        /// @brief LibTessDotNet vertex combine callback that interpolates @ref GeoPoint data.
        ///
        /// @details Called by the tessellator when it creates a new vertex by blending up to
        ///          four existing vertices.  The direction is slerp-normalised; the z-offset is
        ///          linearly interpolated.
        ///
        /// @param position  3D position of the new vertex (ignored; direction is authoritative).
        /// @param data      Up to four @ref GeoPoint objects to blend.
        /// @param weights   Barycentric weights corresponding to each element of @p data.
        /// @return A new @ref GeoPoint with blended direction and z-offset.
        private static object GeoPointCombine(Vec3 position, object[] data, float[] weights) {
            Vector3 dir = Vector3.zero;
            float zOffset = 0f;
            for (int i = 0; i < 4; ++i) {
                if (data[i] is GeoPoint gp) {
                    dir += gp.direction * weights[i];
                    zOffset += gp.zOffset * weights[i];
                }
            }
            return new GeoPoint { direction = dir.normalized, zOffset = zOffset };
        }

        /// @brief Creates and populates a LibTessDotNet @c Tess object from a @ref Polygon.
        ///
        /// @details Adds the exterior ring first, followed by each hole ring.  If @p subdivisionLevels
        ///          is greater than 0 the rings are spherically subdivided before being submitted.
        ///
        /// @param polygon           The polygon whose rings are added as contours.
        /// @param subdivisionLevels Number of intermediate points inserted per edge (0 = disabled).
        /// @return A configured @c Tess ready for @c Tessellate().
        private static Tess CreateTess(Polygon polygon, int subdivisionLevels) {
            Tess tess = new();

            List<List<GeoPoint>> allRings = new() { polygon.exteriorRing };
            allRings.AddRange(polygon.holes);

            foreach (List<GeoPoint> ring in allRings) {
                List<GeoPoint> processedRing = subdivisionLevels > 0 ? SubdivideGeoPoints(ring, subdivisionLevels) : ring;
                ContourVertex[] contour = new ContourVertex[processedRing.Count];

                for (int i = 0; i < processedRing.Count; ++i) {
                    (double lat, double lon) = Projection.GeoPointToLatLon(processedRing[i]);
                    contour[i] = new ContourVertex {
                        Position = new Vec3((float)lon, (float)lat, 0f),
                        Data = processedRing[i]
                    };
                }

                tess.AddContour(contour, ContourOrientation.Original);
            }

            return tess;
        }

        /// @brief Inserts @p subdivisionLevels intermediate @ref GeoPoint values between every pair of points.
        ///
        /// @details Intermediate points are produced by spherical linear interpolation (slerp) of
        ///          the direction vectors and linear interpolation of the z-offset.  The last point
        ///          is always included.
        ///
        /// @param points            Input point list (at least 2 elements).
        /// @param subdivisionLevels Number of extra points to insert per edge.
        /// @return A new list containing the original and inserted points.
        private static List<GeoPoint> SubdivideGeoPoints(List<GeoPoint> points, int subdivisionLevels) {
            if (subdivisionLevels <= 0 || points.Count < 2) {
                return new List<GeoPoint>(points);
            }

            List<GeoPoint> result = new();
            for (int i = 0; i < points.Count - 1; i++) {
                result.Add(points[i]);

                for (int j = 1; j <= subdivisionLevels; j++) {
                    float t = (float)j / (subdivisionLevels + 1);
                    GeoPoint interpolated = SlerpGeoPoints(points[i], points[i + 1], t);
                    result.Add(interpolated);
                }
            }

            result.Add(points[points.Count - 1]);

            return result;
        }

        /// @brief Spherically interpolates between two @ref GeoPoint values.
        /// @param a Start point.
        /// @param b End point.
        /// @param t Interpolation parameter in [0, 1].
        /// @return Interpolated @ref GeoPoint with slerped direction and lerped z-offset.
        private static GeoPoint SlerpGeoPoints(GeoPoint a, GeoPoint b, float t) {
            Vector3 dirA = a.direction;
            Vector3 dirB = b.direction;

            Vector3 interpolatedDir = Vector3.Slerp(dirA, dirB, t).normalized;
            float interpolatedZOffset = Mathf.Lerp(a.zOffset, b.zOffset, t);

            return new GeoPoint { direction = interpolatedDir, zOffset = interpolatedZOffset };
        }
    }
}

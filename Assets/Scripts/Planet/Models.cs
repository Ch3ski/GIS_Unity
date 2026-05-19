using SQLite;
using System.Collections.Generic;
using UnityEngine;

/// @file Models.cs
/// @brief Core data model definitions for the GIS planet rendering system.
/// @details Contains all shared data structures including tile records, map layers,
///          vector geometry, and geographic coordinate types used throughout the GIS namespace.

namespace GIS.Models {
    /// @brief Type alias for a ring (ordered list of geographic points forming a closed loop).
    using Ring = List<GeoPoint>;

    /// @brief SQLite-backed record representing a single cached map tile.
    /// @details Stores only tile coordinates and a relative path to the image file
    ///          on disk. The raw pixel bytes live in the file system under
    ///          Application.persistentDataPath/TileCache/, keeping the
    ///          database lightweight and queries fast.
    [Table("Tiles")]
    public class TileRecord {
        /// @brief Auto-incremented primary key.
        [PrimaryKey, AutoIncrement] public int id { get; set; }

        /// @brief Name of the tile provider (e.g. "google", "openstreetmap").
        [Indexed] public string provider { get; set; }

        /// @brief Map type identifier (e.g. "satellite", "road").
        [Indexed] public string mapType { get; set; }

        /// @brief Zoom level of this tile.
        [Indexed] public int zoom { get; set; }

        /// @brief Tile column index (X) in the Web Mercator grid.
        [Indexed] public int tileX { get; set; }

        /// @brief Tile row index (Y) in the Web Mercator grid.
        [Indexed] public int tileY { get; set; }

        /// @brief Local file system path where the tile image is stored.
        public string imagePath { get; set; }
    }

    /// @brief Lightweight metadata descriptor for a single Web Mercator tile.
    /// @details Used as a key when requesting, caching, or identifying tiles without
    ///          carrying the full image payload.
    public class TileMetaData {
        /// @brief Name of the tile provider.
        public string provider { get; set; }

        /// @brief Map type identifier (e.g. "satellite", "road").
        public string mapType { get; set; }

        /// @brief Zoom level of the tile.
        public int zoom { get; set; }

        /// @brief Tile column index (X).
        public int tileX { get; set; }

        /// @brief Tile row index (Y).
        public int tileY { get; set; }
    }

    /// @brief Abstract base class for all loadable GIS layers.
    /// @details Tracks a layer's display name, its absolute path on disk,
    ///          and whether it has been fully loaded into memory.
    public class Layer {
        /// @brief Human-readable name shown in the UI.
        public string name = null;

        /// @brief Absolute file-system path to the source data file.
        public string absoluteFilePath = null;

        /// @brief Whether the layer has been successfully loaded and is ready to render.
        public bool isLoaded = false;
    }

    /// @brief Base class for raster layers that cover a geographic bounding box.
    /// @details Extends @ref Layer with spatial extents and pixel dimensions.
    public class MapLayer : Layer {
        /// @brief South-west corner of the layer's geographic extent (min latitude, min longitude).
        public MapPoint min = null;

        /// @brief North-east corner of the layer's geographic extent (max latitude, max longitude).
        public MapPoint max = null;

        /// @brief Width of the raster data in pixels.
        public int mapWidth = -1;

        /// @brief Height of the raster data in pixels.
        public int mapHeight = -1;
    }

    /// @brief A sub-region of a raster image layer backed by its own Unity @c Texture2D.
    ///
    /// @details When a loaded @ref ImageLayer is too large to fit in a single GPU texture
    ///          (i.e. either dimension exceeds @c SystemInfo.maxTextureSize), the pixel data
    ///          is recursively split into power-of-two quadrants and each quadrant becomes one
    ///          @c TextureChunk.  For images that fit within the hardware limit a single chunk
    ///          covering the whole layer is used instead.
    ///
    ///          The @c originX / @c originY / @c width / @c height fields are expressed in the
    ///          full-layer pixel coordinate space (top-left origin, matching GDAL row order
    ///          before the vertical flip performed in @ref RasterLoader.SetupImageLayer).
    ///          @ref ChunkManager uses these offsets to compute the geographic sub-extent of
    ///          each chunk and position the corresponding @ref OverlayChunk on the globe.
    public class TextureChunk {
        /// @brief The GPU texture containing the pixel data for this sub-region.
        public Texture2D texture;

        /// @brief Horizontal pixel offset of this chunk's top-left corner within the full layer image.
        public int originX;

        /// @brief Vertical pixel offset of this chunk's top-left corner within the full layer image.
        public int originY;

        /// @brief Width of this chunk in pixels.
        public int width;

        /// @brief Height of this chunk in pixels.
        public int height;
    }

    /// @brief A raster layer containing RGBA image data (e.g. satellite imagery or a custom overlay).
    ///
    /// @details Extends @ref MapLayer with opacity control and a list of @ref TextureChunk objects.
    ///          Because the GPU imposes a maximum texture size (@c SystemInfo.maxTextureSize),
    ///          large images are split into multiple chunks during loading rather than stored as a
    ///          single @c Texture2D.  Each chunk covers a contiguous sub-rectangle of the full image
    ///          and receives its own @ref OverlayChunk in the scene.
    ///
    ///          Use @ref HasTexture to test whether the layer has been decoded and is ready to render.
    public class ImageLayer : MapLayer {
        /// @brief Opacity of this layer when blended on the globe (0 = fully transparent, 1 = fully opaque).
        public float opacity = -1.0f;

        /// @brief Sub-region textures that together cover the full image extent.
        ///
        /// @details Populated by @ref RasterLoader.SetupImageLayer after the GDAL dataset has been
        ///          decoded.  Contains exactly one element when the image fits within
        ///          @c SystemInfo.maxTextureSize, or multiple quadrant-aligned elements for larger
        ///          images.  @c null until the layer is loaded.
        ///
        /// @see TextureChunk
        public List<TextureChunk> textureChunks = null;

        /// @brief Returns @c true if the layer has been decoded and contains at least one texture chunk.
        /// @details A @c false result means either the layer has not been loaded yet or loading failed.
        public bool HasTexture => textureChunks != null && textureChunks.Count > 0;
    }

    /// @brief A raster layer containing per-pixel elevation values (digital elevation model).
    /// @details Extends @ref MapLayer with height scaling, min/max statistics, raw float data,
    ///          and optional NoData masking.
    public class HeightLayer : MapLayer {
        /// @brief Scale factor applied to raw elevation values before displacing geometry.
        public float heightMultiplier = -1.0f;

        /// @brief Minimum elevation value found in the dataset (metres, raw units).
        public double heightMinimum = double.MaxValue;

        /// @brief Maximum elevation value found in the dataset (metres, raw units).
        public double heightMaximum = double.MinValue;

        /// @brief Flat array of raw elevation samples (row-major, width × height).
        public float[] heightData = null;

        /// @brief Whether the dataset contains a special NoData sentinel value.
        public bool hasNoData = false;

        /// @brief The NoData sentinel value; pixels equal to this value are treated as sea-level (0).
        public double noDataValue = -1.0;
    }

    /// @brief A vector layer loaded from an OGR-compatible file (SHP, GeoJSON, etc.).
    /// @details Holds rendering parameters and the parsed geometry data split by
    ///          @ref RenderPrimitive type, indexed per OGR sub-layer.
    public class VectorLayer : Layer {
        /// @brief Geographic bounding box of all features in this layer (WGS-84 degrees).
        public OSGeo.OGR.Envelope envelope = null;

        /// @brief Unity material used to shade all primitives in this layer.
        public Material material = null;

        /// @brief Prefab used to instantiate point features via GPU instancing.
        public GameObject pointPrefab = null;

        /// @brief Uniform scale applied to point prefabs and line widths.
        public float scale = 1.0f;

        /// @brief Additional height offset (metres) applied when extruding features above the surface.
        public float extrudeHeight = 0.0f;

        /// @brief Spherical subdivision level for line segments (0 = disabled, higher = smoother curves).
        public int lineSubdivisionLevels = 0;

        /// @brief Spherical subdivision level for polygon rings (0 = disabled, higher = smoother curves).
        public int polygonSubdivisionLevels = 0;

        /// @brief Parsed geometry data.
        /// @details Each element in the outer list represents one OGR sub-layer (e.g. one SHP file
        ///          may contain a single sub-layer).  Each inner dictionary maps a @ref RenderPrimitive
        ///          to the corresponding @ref VectorDataLayer holding the baked geometry.
        public List<Dictionary<RenderPrimitive, VectorDataLayer>> data;
    }

    /// @brief Base class for a rendered sub-layer inside a @ref VectorLayer.
    /// @details Tracks a dirty flag; when true the GPU mesh or instance matrices
    ///          must be rebuilt before the next draw call.
    public class VectorDataLayer {
        /// @brief When true, the baked mesh or matrix list needs to be regenerated.
        public bool meshDirty = true;
    };

    /// @brief A single geographic point represented as a unit-sphere direction and a radial offset.
    /// @details Decouples the spherical direction from the altitude so the same point can be
    ///          reused at different extrusion heights.
    public struct GeoPoint {
        /// @brief Normalised direction vector on the unit sphere (points from planet centre outward).
        public Vector3 direction;

        /// @brief Additional radial offset (in world-space units) added on top of the base radius.
        public float zOffset;
    }

    /// @brief Vector data sub-layer holding GPU-instancing matrices for point features.
    public class PointLayer : VectorDataLayer {
        /// @brief Geographic positions of all point features.
        public List<GeoPoint> points = null;

        /// @brief Pre-computed TRS matrices used for GPU-instanced rendering.
        /// @details Rebuilt whenever @ref VectorDataLayer.meshDirty is true.
        public List<Matrix4x4> matrices = null;
    }

    /// @brief Vector data sub-layer holding a baked mesh for line features.
    public class LineLayer : VectorDataLayer {
        /// @brief Pairs of start/end @ref GeoPoint values representing individual line segments.
        public List<GeoPoint> points = null;

        /// @brief The baked Unity mesh ready for @c Graphics.DrawMesh.
        public Mesh bakedMesh = null;
    }

    /// @brief A single polygon with an exterior ring and optional interior holes.
    public class Polygon {
        /// @brief Ordered list of points forming the outer boundary of the polygon.
        public Ring exteriorRing = null;

        /// @brief Zero or more rings describing "holes" cut out of the polygon interior.
        public List<Ring> holes = null;
    }

    /// @brief Vector data sub-layer holding a baked mesh for polygon features.
    public class PolygonLayer : VectorDataLayer {
        /// @brief All polygon features (exterior ring + holes) belonging to this layer.
        public List<Polygon> polygons = null;

        /// @brief The baked Unity mesh ready for @c Graphics.DrawMesh.
        public Mesh bakedMesh = null;
    }

    /// @brief Classifies OGR geometry types into the rendering primitive used by this system.
    public enum RenderPrimitive {
        /// @brief Geometry contains a mix of primitive types (handled by recursive decomposition).
        Mixed = -1,

        /// @brief No renderable geometry was found.
        None = 0,

        /// @brief Point or multi-point geometry — rendered via GPU instancing.
        Point,

        /// @brief Line-string or multi-line geometry — rendered as a triangle-strip mesh.
        Line,

        /// @brief Polygon or multi-polygon geometry — rendered as a tessellated triangle mesh.
        Polygon,
    }

    /// @brief A geographic coordinate expressed as latitude and longitude in decimal degrees (WGS-84).
    public record MapPoint {
        /// @brief Latitude in decimal degrees (−90 south to +90 north).
        public double Lat { get; set; }

        /// @brief Longitude in decimal degrees (−180 west to +180 east).
        public double Lon { get; set; }
    }

    /// @brief Specifies the method used to transmit an API key in HTTP requests.
    public enum ApiKeyMethod {
        /// @brief The API key is appended as a query parameter in the URL (e.g. ?apikey=YOUR_API_KEY).
        QueryParameter,

        /// @brief The API key is sent in the Authorization HTTP header using the Bearer scheme (e.g. Authorization: Bearer YOUR_API_KEY).
        BearerHeader,

        /// @brief The API key is sent in a custom X-Api-Key HTTP header (e.g. X-Api-Key: YOUR_API_KEY).
        CustomHeader
    }
}

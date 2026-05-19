using System;
using System.Collections;

using UnityEngine;

/// @file Chunk.cs
/// @brief Adaptive quad-tree terrain chunk that splits and merges based on camera distance.

namespace GIS {
    /// @brief A single node in the planet's quad-tree level-of-detail system.
    ///
    /// @details Each @c Chunk covers one Web Mercator tile.  Every frame it compares the
    ///          camera distance against the ideal split distance; if the camera is close enough
    ///          the chunk creates four child chunks (one per sub-tile) and hides itself.
    ///          When the camera moves away again it destroys its children and re-enables its
    ///          own renderer (merge).
    ///
    ///          Chunks also prefetch child tile textures slightly before a split occurs to
    ///          reduce texture-pop artefacts.
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public class Chunk : MonoBehaviour {
        /// @brief Tile coordinates and provider info that uniquely identify this chunk's tile.
        public Models.TileMetaData MetaData { get; private set; } = null;

        protected CullingEvaluator _cullingEvaluator = null;
        protected RasterDataManager _rasterDataManager = null;
        protected DownloadManager _downloadManager = null;
        protected Planet _planet;
        protected Settings _settings = null;

        /// @brief World-space direction from the planet centre to the tile's geographic centre.
        private Vector3 _centerPoint = Vector3.zero;

        /// @brief Outward surface normal at this chunk's centre (unit vector).
        public Vector3 Normal => _centerPoint.normalized;

        /// @brief World-space AABB of this chunk's mesh renderer.
        public Bounds Bounds => GetComponent<MeshRenderer>().bounds;

        /// @brief Four child chunks created when this chunk splits, or @c null when unsplit.
        private Chunk[] _children = null;

        /// @brief Whether this chunk has currently been split into four children.
        private bool _isSplit = false;

        /// @brief Whether a prefetch request has already been issued for child tiles.
        private bool _prefetchRequested = false;

        #region Init

        /// @brief Full initialisation used when a chunk is created with a download manager.
        ///
        /// @details Calls @ref InitBaseFieldsOnly then additionally stores the download manager,
        ///          computes the tile centre, generates the mesh, and requests the tile texture.
        ///
        /// @param settings           Shared planet settings.
        /// @param metaData           Tile identifier (zoom, X, Y, provider, map type).
        /// @param rasterDataManager  Height data source for DEM-displaced mesh vertices.
        /// @param cullingEvaluator   Per-frame frustum and back-face culler.
        /// @param downloadManager    Tile texture download queue.
        /// @param planet             Owning planet.
        public void Initialzed(Settings settings, Models.TileMetaData metaData, RasterDataManager rasterDataManager, CullingEvaluator cullingEvaluator, DownloadManager downloadManager, Planet planet) {
            InitBaseFieldsOnly(settings, metaData, rasterDataManager, cullingEvaluator, planet);
            _downloadManager = downloadManager;

            int mapSize = (int)Mathf.Pow(2, MetaData.zoom);
            Models.MapPoint mapPoint = Utils.Projection.WebMercatorTileToMapPoint(MetaData.tileX + 0.5f, MetaData.tileY + 0.5f, mapSize);
            _centerPoint = MapPointToSpherePos(mapPoint);

            GenerateTileMesh();
            LoadMaterial();
        }

        /// @brief Stores shared references without triggering mesh/texture generation.
        /// @details Used by @ref OverlayChunk which performs its own geometry setup.
        /// @param settings           Shared planet settings.
        /// @param metaData           Tile identifier.
        /// @param rasterDataManager  Height data source.
        /// @param cullingEvaluator   Frustum culler.
        /// @param planet             Owning planet.
        protected void InitBaseFieldsOnly(Settings settings, Models.TileMetaData metaData, RasterDataManager rasterDataManager, CullingEvaluator cullingEvaluator, Planet planet) {
            _settings = settings;
            MetaData = metaData;
            _rasterDataManager = rasterDataManager;
            _cullingEvaluator = cullingEvaluator;
            _planet = planet;
        }

        #endregion

        #region Unity Lifecycle

        /// @brief Per-frame logic: culling toggle, prefetch, split, and merge.
        protected virtual void Update() {
            bool visible = !_cullingEvaluator.ShouldCullChunk(Normal, Bounds);
            if (_settings.enableCulling) {
                MeshRenderer meshRenderer = GetComponent<MeshRenderer>();

                if (!_isSplit && visible != meshRenderer.enabled) {
                    meshRenderer.enabled = visible;
                }
            }

            float idealDist = GetIdealSplitDistance() * _settings.splitDistanceMultiplier;
            float dist = Vector3.Distance(Camera.main.transform.position, transform.position + _centerPoint);
            bool shouldBeSplit = dist < idealDist;

            if (MetaData.zoom >= _settings.maxZoom) {
                shouldBeSplit = false;
            }

            if (!_isSplit && !_prefetchRequested && MetaData.zoom + 1 <= _settings.maxZoom && dist < (idealDist * 1.5f)) {
                PrefetchChildren();
            }

            if (visible && !_isSplit && shouldBeSplit) {
                Split();
            } else if (visible && _isSplit && !shouldBeSplit) {
                Merge();
            }
        }

        /// @brief Regenerates the mesh and texture for this chunk and propagates the reload to children.
        /// @param mapLayer If non-null, the reload is skipped for chunks that do not overlap the layer.
        public void Reload(Models.MapLayer mapLayer) {
            if (mapLayer != null && !Utils.Layer.DoesChunkLayerOverlap(this, mapLayer)) {
                // If the layer is set than the chunk and layer must overlap to be reloaded
                return;
            }

            GenerateTileMesh();
            LoadMaterial();

            foreach (Transform childTransform in transform) {
                Chunk child = childTransform.GetComponent<Chunk>();

                if (child != null) {
                    child.Reload(mapLayer);
                }
            }
        }

        #endregion

        #region Split & Merge Logic

        /// @brief Splits this chunk into four child chunks at the next zoom level.
        ///
        /// @details The current tile texture is split into four quadrants and handed to the
        ///          children as temporary placeholders while their own downloads complete.
        private void Split() {
            MeshRenderer meshRenderer = GetComponent<MeshRenderer>();
            Texture2D[] tempTexture = Utils.Texture.SplitTextureIntoFour((Texture2D)meshRenderer.material.mainTexture);

            _children = new Chunk[4];
            _children[0] = CreateChild(MetaData.tileX * 2, MetaData.tileY * 2, tempTexture?[0]);
            _children[1] = CreateChild(MetaData.tileX * 2 + 1, MetaData.tileY * 2, tempTexture?[1]);
            _children[2] = CreateChild(MetaData.tileX * 2, MetaData.tileY * 2 + 1, tempTexture?[2]);
            _children[3] = CreateChild(MetaData.tileX * 2 + 1, MetaData.tileY * 2 + 1, tempTexture?[3]);

            _isSplit = true;
            meshRenderer.enabled = false;
        }

        /// @brief Destroys the four child chunks and re-enables this chunk's renderer.
        private void Merge() {
            _isSplit = false;
            GetComponent<MeshRenderer>().enabled = true;

            if (_children != null) {
                foreach (Chunk child in _children) {
                    if (child != null) {
                        Destroy(child.gameObject);
                    }
                }
                _children = null;
            }
        }

        #endregion

        #region Child Generation

        /// @brief Fires off cache-only download requests for the four child tiles.
        ///
        /// @details Called slightly before the actual split (at 1.5× the ideal split distance)
        ///          to pre-warm the SQLite cache.  The @c onComplete callback is @c null because
        ///          only caching is needed — the actual texture will be applied after the split.
        private void PrefetchChildren() {
            _prefetchRequested = true;
            bool isVisible = !_cullingEvaluator.ShouldCullChunk(Normal, Bounds);
            int nextZoom = MetaData.zoom + 1;
            int[,] offsets = { { 0, 0 }, { 1, 0 }, { 0, 1 }, { 1, 1 } };

            for (int i = 0; i < 4; ++i) {
                int cx = MetaData.tileX * 2 + offsets[i, 0];
                int cy = MetaData.tileY * 2 + offsets[i, 1];

                Models.TileMetaData newTileMetaData = new() {
                    provider = MetaData.provider,
                    mapType = MetaData.mapType,
                    tileX = cx,
                    tileY = cy,
                    zoom = nextZoom
                };
                string url = Utils.URL.FillWithData(_settings.download.urlTemplate, newTileMetaData);

                Models.MapPoint mapPoint = Utils.Projection.WebMercatorTileToMapPoint(cx + 0.5f, cy + 0.5f, (int)Mathf.Pow(2, nextZoom));
                Vector3 childCenter = MapPointToSpherePos(mapPoint);

                _downloadManager.RequestTile(new DownloadManager.TileRequest {
                    metaData = newTileMetaData,
                    url = url,
                    isVisible = isVisible,
                    isPrefetch = true,
                    worldPosition = transform.position + childCenter,
                    onComplete = null, // want it cached in SQLite
                    onError = null
                });
            }
        }

        /// @brief Instantiates a child @ref Chunk at the given sub-tile coordinates.
        /// @param x           Tile column index at zoom+1.
        /// @param y           Tile row index at zoom+1.
        /// @param tempTexture Optional placeholder texture shown until the real one downloads.
        /// @return The newly created child chunk.
        protected Chunk CreateChild(int x, int y, Texture2D tempTexture) {
            GameObject go = new($"Chunk_{MetaData.zoom + 1}_{x}_{y}");
            go.transform.parent = this.transform;
            go.transform.localPosition = Vector3.zero;

            MeshRenderer childRenderer = go.AddComponent<MeshRenderer>();
            childRenderer.sharedMaterial = GetComponent<MeshRenderer>().sharedMaterial;
            if (tempTexture != null) {
                childRenderer.material.mainTexture = tempTexture;
            }
            Chunk childScript = go.AddComponent<Chunk>();
            Models.TileMetaData childMedaData = new() {
                provider = MetaData.provider,
                mapType = MetaData.mapType,
                zoom = MetaData.zoom + 1,
                tileX = x,
                tileY = y
            };

            childScript.Initialzed(_settings, childMedaData, _rasterDataManager, _cullingEvaluator, _downloadManager, _planet);
            return childScript;
        }

        #endregion

        #region Mesh Generation

        /// @brief Generates the quad mesh for this tile using its own @ref Models.TileMetaData.
        public void GenerateTileMesh() {
            // Revert the Y coordinates
            Vector2 bottomLeft = new(MetaData.tileX, MetaData.tileY + 1);
            Vector2 bottomRight = new(MetaData.tileX + 1, MetaData.tileY + 1);
            Vector2 topLeft = new(MetaData.tileX, MetaData.tileY);
            Vector2 topRight = new(MetaData.tileX + 1, MetaData.tileY);

            GenerateCustomTile(bottomLeft, bottomRight, topLeft, topRight, (int)Mathf.Pow(2, MetaData.zoom));
        }

        /// @brief Builds a sphere-projected grid mesh from four corner positions in tile space.
        ///
        /// @details Each vertex is mapped from 2D tile space through Web Mercator to a
        ///          geographic coordinate and then projected onto the sphere.  DEM height
        ///          is optionally applied when @c applyHeight is @c true inside
        ///          @ref MapPointToSpherePos.
        ///
        /// @param bottomLeft    Bottom-left tile coordinate (tile units, Y inverted).
        /// @param bottomRight   Bottom-right tile coordinate.
        /// @param topLeft       Top-left tile coordinate.
        /// @param topRight      Top-right tile coordinate.
        /// @param totalMapSize  Total number of tiles along one axis at this zoom level (2^zoom).
        /// @param tileOffset    Optional radial offset added to all vertices (used by OverlayChunk).
        protected void GenerateCustomTile(
            Vector2 bottomLeft, Vector2 bottomRight,
            Vector2 topLeft, Vector2 topRight,
            int totalMapSize, float tileOffset = 0) {

            Mesh mesh = new();
            int meshResolution = _settings.meshResolution;

            Vector3[] vertices = new Vector3[(meshResolution + 1) * (meshResolution + 1)];
            Vector2[] uvs = new Vector2[vertices.Length];
            int[] triangles = new int[meshResolution * meshResolution * 6];

            for (int y = 0, i = 0; y <= meshResolution; ++y) {
                for (int x = 0; x <= meshResolution; ++x, ++i) {
                    float xPct = (float)x / meshResolution;
                    float yPct = (float)y / meshResolution;

                    Vector2 bottomEdgePos = Vector2.Lerp(bottomLeft, bottomRight, xPct);
                    Vector2 topEdgePos = Vector2.Lerp(topLeft, topRight, xPct);
                    Vector2 worldPos = Vector2.Lerp(bottomEdgePos, topEdgePos, yPct);
                    Models.MapPoint mapPoint = Utils.Projection.WebMercatorTileToMapPoint(worldPos.x, worldPos.y, totalMapSize);
                    vertices[i] = MapPointToSpherePos(mapPoint, tileOffset, true);
                    uvs[i] = new Vector2(xPct, yPct);
                }
            }

            int ti = 0;
            for (int y = 0; y < meshResolution; ++y) {
                for (int x = 0; x < meshResolution; ++x) {
                    int val = (meshResolution + 1) * y + x;
                    triangles[ti] = val;
                    triangles[ti + 1] = val + meshResolution + 1;
                    triangles[ti + 2] = val + 1;
                    triangles[ti + 3] = val + 1;
                    triangles[ti + 4] = val + meshResolution + 1;
                    triangles[ti + 5] = val + meshResolution + 2;
                    ti += 6;
                }
            }

            Vector3[] normals = new Vector3[vertices.Length];
            for (int i = 0; i < normals.Length; ++i) {
                normals[i] = vertices[i].normalized;
            }

            mesh.vertices = vertices;
            mesh.uv = uvs;
            mesh.triangles = triangles;
            mesh.RecalculateBounds();
            GetComponent<MeshFilter>().mesh = mesh;
        }

        #endregion

        #region Material/Texture

        /// @brief Extracts the provider name and map type from the URL template and stores them in @ref MetaData.
        private void ParseUrlInfo() {
            Utils.URL.ExtractProviderAndTypeFromUrl(_settings.download.urlTemplate.ToLower(), out string provider, out string type);
            MetaData.provider = provider;
            MetaData.mapType = type;
        }

        /// @brief Applies the planet's default material and starts the tile texture download coroutine.
        private void LoadMaterial() {
            ParseUrlInfo();
            MeshRenderer meshRenderer = GetComponent<MeshRenderer>();

            if (meshRenderer.material.mainTexture == null) {
                meshRenderer.sharedMaterial = _planet.Material;
            }

            if (!Utils.URL.EmptyUrl(_settings.download.urlTemplate)) {
                StartCoroutine(ObtainTextureAsync());
            }
        }

        /// @brief Coroutine that enqueues a tile download and waits for the result before applying it.
        private IEnumerator ObtainTextureAsync() {
            string url = Utils.URL.FillWithData(_settings.download.urlTemplate, MetaData);
            bool isDone = false;

            _downloadManager.RequestTile(new DownloadManager.TileRequest {
                metaData = MetaData,
                url = url,
                isVisible = !_cullingEvaluator.ShouldCullChunk(Normal, Bounds),
                isPrefetch = false,
                worldPosition = transform.position + _centerPoint,
                onComplete = (texture) => {
                    if (this != null && texture != null) {
                        ApplyTexture(texture);
                    }
                    isDone = true;
                },
                onError = () => { isDone = true; }
            });

            while (!isDone) {
                yield return null;
            }
        }

        /// @brief Applies clamped, bilinear-filtered texture to this chunk's mesh renderer.
        /// @param texture The decoded tile texture to apply.
        protected void ApplyTexture(Texture2D texture) {
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.filterMode = FilterMode.Bilinear;
            GetComponent<MeshRenderer>().material.mainTexture = texture;
        }

        #endregion

        #region Distance & Transformation

        /// @brief Converts a geographic @ref Models.MapPoint to a world-space sphere position.
        ///
        /// @param mapPoint     The lat/lon coordinate to project.
        /// @param radiusOffset Additional radial offset added on top of the planet's radius.
        /// @param applyHeight  When @c true, samples the DEM and adds the scaled height.
        /// @return World-space position on (or above) the sphere surface.
        protected Vector3 MapPointToSpherePos(Models.MapPoint mapPoint, float radiusOffset = 0, bool applyHeight = false) {
            float latRad = (float)mapPoint.Lat * Mathf.Deg2Rad;
            float lonRad = (float)mapPoint.Lon * Mathf.Deg2Rad;

            float radius = (float)_settings.radius + radiusOffset;
            if (applyHeight && _rasterDataManager != null) {
                radius += _rasterDataManager.GlobalHeight(mapPoint) * (float)_planet.RadiusRatio;
            }

            Vector3 position = new(radius * Mathf.Cos(latRad) * Mathf.Cos(lonRad),
                                           radius * Mathf.Sin(latRad),
                                           radius * Mathf.Cos(latRad) * Mathf.Sin(lonRad));
            return _planet.transform.TransformPoint(position);
        }

        /// @brief Calculates the camera distance at which this chunk should split.
        ///
        /// @details Uses the screen-space criterion:
        ///          @f$ d = \frac{W_{\text{tile}} \cdot H_{\text{screen}}}{T_{\text{px}} \cdot 2\tan(\frac{FOV}{2})} @f$
        ///
        /// @return World-space distance threshold below which splitting is triggered.
        protected float GetIdealSplitDistance() {
            float worldSize = (float)(_settings.radius * 2 * Math.PI) / Mathf.Pow(2, MetaData.zoom);
            float screenHeight = Screen.height;
            int textureSize = _settings.download.textureTileSize;
            float fovRad = Camera.main.fieldOfView * Mathf.Deg2Rad;

            // Distance = (ObjectSize * ScreenHeight) / (TextureSize * 2 * tan(FOV/2))
            float frustumHeight = 2.0f * Mathf.Tan(fovRad * 0.5f);
            float idealDistance = (worldSize * screenHeight) / (textureSize * frustumHeight);

            return idealDistance;
        }

        #endregion

        #region Debugging

        /// @brief Draws Gizmos in the editor when @ref Settings.debugMode is enabled.
        /// @details Draws a red sphere at the chunk centre and a blue ray along the outward normal.
        ///          Only active when the chunk is not currently split.
        private void OnDrawGizmos() {
            if (_settings == null || !_settings.debugMode) {
                return;
            }

            if (_isSplit) {
                return;
            }

            int factor = _settings.maxZoom - MetaData.zoom;
            Gizmos.color = Color.red;
            Gizmos.DrawSphere(_centerPoint, 10f * factor);

            Gizmos.color = Color.blue;
            Gizmos.DrawRay(_centerPoint, Normal * 50f * factor);
        }

        #endregion
    }
}

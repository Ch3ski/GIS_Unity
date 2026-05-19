using UnityEngine;

/// @file OverlayChunk.cs
/// @brief A non-splitting chunk used to drape a raster image layer over the planet surface.

namespace GIS {
    /// @brief Specialisation of @ref Chunk that renders a single @ref Models.ImageLayer as a
    ///        transparent overlay mesh fitted to the layer's geographic bounding box.
    ///
    /// @details Unlike regular @ref Chunk instances, @c OverlayChunk objects never split or merge
    ///          (the @c Update method is intentionally suppressed).  One @c OverlayChunk is created
    ///          per loaded @ref Models.ImageLayer by @ref ChunkManager.
    ///
    ///          A small radial offset proportional to the overlap count is applied to each overlay
    ///          to prevent z-fighting when multiple image layers cover the same area.
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public class OverlayChunk : Chunk {
        /// @brief The source layer this overlay visualises.
        public Models.Layer Layer { get; private set; } = null;

        /// @brief Overrides the base @ref Chunk update loop to evaluate and apply visibility culling.
        /// @details Checks whether this chunk should be culled based on its normal and bounds,
        ///          then enables or disables the @ref MeshRenderer accordingly.
        ///          The base update is suppressed, preventing automatic splitting or merging.
        protected override void Update() {
            bool visible = !_cullingEvaluator.ShouldCullChunk(Normal, Bounds);
            if (_settings.enableCulling) {
                MeshRenderer meshRenderer = GetComponent<MeshRenderer>();

                if (visible != meshRenderer.enabled) {
                    meshRenderer.enabled = visible;
                }
            }
        }

        /// @brief Sets up the overlay mesh and transparent material for the given image layer.
        ///
        /// @param settings          Shared planet settings.
        /// @param rasterDataManager Height data source (passed to @ref Chunk.InitBaseFieldsOnly).
        /// @param cullingEvaluator  Frustum culler.
        /// @param planet            Owning planet.
        /// @param layer             The image layer whose geographic extents and dimensions are used.
        /// @param textureChunk      The specific sub-region of @p layer to render; supplies the
        ///                          @c Texture2D and the pixel-space origin and size used to derive
        ///                          the chunk's geographic bounding box.
        /// @param layerOverlapCount Number of image layers (including this one) that overlap
        ///                          in this area; used to compute the radial offset that avoids
        ///                          z-fighting with other overlays.
        public void Init(
            Settings settings,
            RasterDataManager rasterDataManager,
            CullingEvaluator cullingEvaluator,
            Planet planet,
            Models.ImageLayer layer,
            Models.TextureChunk textureChunk,
            int layerOverlapCount) {

            Layer = layer;
            Models.TileMetaData dummyMeta = new() {
                zoom = 0,
                tileX = 0,
                tileY = 0
            };
            InitBaseFieldsOnly(settings, dummyMeta, rasterDataManager, cullingEvaluator, planet);

            if (!GetComponent<MeshFilter>()) {
                gameObject.AddComponent<MeshFilter>();
            }
            if (!GetComponent<MeshRenderer>()) {
                gameObject.AddComponent<MeshRenderer>();
            }

            int fullW = layer.mapWidth;
            int fullH = layer.mapHeight;

            double lonMin = layer.min.Lon;
            double lonMax = layer.max.Lon;
            double latMin = layer.min.Lat;
            double latMax = layer.max.Lat;

            double xMinFrac = (double)textureChunk.originX / fullW;
            double xMaxFrac = (double)(textureChunk.originX + textureChunk.width) / fullW;
            double yMinFrac = (double)textureChunk.originY / fullH;
            double yMaxFrac = (double)(textureChunk.originY + textureChunk.height) / fullH;

            // Raster Y=0 is north (max lat), so invert the Y axis
            double chunkLonMin = lonMin + xMinFrac * (lonMax - lonMin);
            double chunkLonMax = lonMin + xMaxFrac * (lonMax - lonMin);
            double chunkLatMax = latMax - yMinFrac * (latMax - latMin);
            double chunkLatMin = latMax - yMaxFrac * (latMax - latMin);

            Vector2 topLeft = ToTileCoord((float)chunkLonMin, (float)chunkLatMax);
            Vector2 topRight = ToTileCoord((float)chunkLonMax, (float)chunkLatMax);
            Vector2 bottomLeft = ToTileCoord((float)chunkLonMin, (float)chunkLatMin);
            Vector2 bottomRight = ToTileCoord((float)chunkLonMax, (float)chunkLatMin);

            float radiusOffset = 0.0025f * (layerOverlapCount + 1);
            GenerateCustomTile(bottomLeft, bottomRight, topLeft, topRight, totalMapSize: 1, radiusOffset);
            ApplyTransparentMaterial(textureChunk.texture, layer.opacity);
        }

        /// @brief Converts a longitude/latitude pair (degrees) to normalised tile coordinates [0, 1].
        /// @param lonDeg Longitude in degrees (−180 to +180).
        /// @param lanDeg Latitude in degrees (−90 to +90).
        /// @return A @c Vector2 where X is the normalised tile column and Y is the normalised tile row.
        private Vector2 ToTileCoord(float lonDeg, float lanDeg) {
            return new Vector2(LonToTileX(lonDeg), LatToTileY(lanDeg));
        }

        /// @brief Converts a longitude to a normalised tile X coordinate in [0, 1].
        /// @param lonDeg Longitude in decimal degrees.
        /// @return Normalised tile column (0 = −180°, 1 = +180°).
        private float LonToTileX(float lonDeg) {
            return (lonDeg + 180f) / 360f;
        }

        /// @brief Converts a latitude to a normalised tile Y coordinate using the Web Mercator formula.
        /// @details Y = 0 corresponds to the north pole and Y = 1 to the south pole.
        /// @param lat Latitude in decimal degrees.
        /// @return Normalised tile row.
        private float LatToTileY(float lat) {
            float latRad = lat * Mathf.Deg2Rad;
            float n = Mathf.Tan(Mathf.PI / 4f + latRad / 2f);
            return (1f - Mathf.Log(n) / Mathf.PI) / 2f;
        }

        /// @brief Creates and assigns an alpha-blended transparent material for this overlay.
        ///
        /// @details Detects whether the project uses the Universal Render Pipeline (URP) or the
        ///          built-in render pipeline and sets the appropriate shader keywords and blend state.
        ///          Back-face rendering is enabled (@c _Cull = 0) so the overlay is visible from
        ///          inside the sphere during debugging.
        ///
        /// @param tex     The image texture to display.
        /// @param opacity Initial alpha value (0 = fully transparent, 1 = fully opaque).
        private void ApplyTransparentMaterial(Texture2D tex, float opacity) {
            MeshRenderer mr = GetComponent<MeshRenderer>();

            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            bool isURP = shader != null;
            if (!isURP) {
                shader = Shader.Find("Standard");
            }

            if (shader == null) {
                Debug.LogError("Could not find any valid shader!");
                return;
            }

            Material mat = new(shader) {
                mainTexture = tex
            };

            if (isURP) {
                mat.SetFloat("_Surface", 1f);                   // Transparent
                mat.SetFloat("_Blend", 0f);                     // Alpha blend
                mat.SetFloat("_AlphaClip", 0f);                 // No clip
                mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                mat.SetInt("_ZWrite", 0);
                mat.SetInt("_Cull", 0);                         // Render both sides
                mat.SetOverrideTag("RenderType", "Transparent");
                mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;

                mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.DisableKeyword("_ALPHATEST_ON");
                mat.EnableKeyword("_ALPHAPREMULTIPLY_OFF");
            } else {
                // Built-in pipeline
                mat.SetFloat("_Mode", 3f);                      // 3 = Transparent
                mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                mat.SetInt("_ZWrite", 0);
                mat.SetInt("_Cull", 0);
                mat.EnableKeyword("_ALPHABLEND_ON");
                mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            }

            mat.color = new Color(1f, 1f, 1f, opacity);
            mr.material = mat;
        }

        /// @brief Updates the alpha value of the overlay's material without rebuilding it.
        /// @param opacity New opacity value (0 = fully transparent, 1 = fully opaque).
        public void UpdateOpacity(float opacity) {
            MeshRenderer mr = GetComponent<MeshRenderer>();
            if (mr != null && mr.material != null) {
                Color c = mr.material.color;
                c.a = opacity;
                mr.material.color = c;
            }
        }
    }
}

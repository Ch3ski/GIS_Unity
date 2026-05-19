using System;
using UnityEngine;

/// @file Settings.cs
/// @brief Serializable settings container shared across all GIS subsystems.

namespace GIS {
    /// @brief Centralised, inspector-editable configuration for the GIS planet.
    ///
    /// @details An instance of this class is embedded inside @ref Planet and passed by
    ///          reference to every subsystem at initialisation time.  Call
    ///          @ref NotifySettingsChanged after modifying any field at runtime so that
    ///          listeners (e.g. the camera controller) can react immediately.
    [Serializable]
    public class Settings {

        /// @brief Fired whenever @ref NotifySettingsChanged is called.
        /// @details Subsystems subscribe to this event to react to runtime configuration changes.
        public Action OnSettingsChanged;

        /// @brief Broadcasts that one or more settings fields have been modified.
        /// @details Invoke this after any field change that should take immediate effect.
        public void NotifySettingsChanged() {
            OnSettingsChanged?.Invoke();
        }

        // ─── Planet ─────────────────────────────────────────────────────────────

        /// @brief Visual radius of the planet sphere in metres.
        /// @details Does not have to match the real Earth radius; use @ref Planet.RadiusRatio
        ///          to scale elevation data to the chosen visual size.
        [Header("Planet Settings")]
        [Tooltip("Radius of the planet is set in meters")]
        public double radius = 1f;

        /// @brief Zoom level used to generate the initial root chunks when the scene starts.
        /// @details Higher values create more root chunks and slightly improve initial detail,
        ///          at the cost of more objects in the scene.
        [Tooltip("The Planet quality when it is zoomed out at maximum")]
        public int baseZoomLevel = 1;

        // ─── Chunks ──────────────────────────────────────────────────────────────

        /// @brief Number of vertices along each edge of a single chunk mesh.
        /// @details The actual vertex count per chunk is @c (meshResolution+1)².
        ///          Larger values produce smoother spheres but increase GPU vertex load.
        [Header("Chunks Settings")]
        [Tooltip("The number of vertices on the width/height of the chunk")]
        public int meshResolution = 16;

        /// @brief Multiplier applied to the calculated ideal split distance.
        /// @details Values larger than 1 cause chunks to split earlier (camera further away),
        ///          and values smaller than 1 cause later splits (camera closer).
        [Tooltip("The Larger the number the earlier the split of chunks (The Camera is further away)")]
        public float splitDistanceMultiplier = 1f;

        /// @brief Whether back-face and frustum culling are applied to individual chunks.
        [Tooltip("Culling of each chunk that is not in view trustum or facing away from camera")]
        public bool enableCulling = true;

        // ─── Texture / Download ──────────────────────────────────────────────────
        [Serializable]
        public class DownloadSettings {
            [Header("Tile Source")]
            /// @brief URL template for fetching map tiles. Must use Web Mercator projection (EPSG:3857).
            /// @details Placeholders {z}, {x}, {y} are replaced at runtime with the tile's zoom level and coordinates.
            /// @example "https://a.tile.openstreetmap.org/{z}/{x}/{y}.png"
            [Tooltip("URL template for the base texture. Must use Web Mercator projection (EPSG:3857).")]
            public string urlTemplate = "https://a.tile.openstreetmap.org/{z}/{x}/{y}.png";

            /// @brief Pixel width/height of a single tile image returned by the provider.
            /// @details Standard OSM/Google tile size is 256 px.
            [Tooltip("The size (in pixels) of the one donwloaded tile from the url template; Standard OSM tile size is 256")]
            public int textureTileSize = 256;

            /// @brief Maximum number of tile downloads that may be in-flight simultaneously.
            /// @details Tune this based on network speed; higher values may saturate bandwidth on slow connections.
            [Tooltip("What is the maximum number of texture that can be download simultaneously (Depend on the speed of the network)")]
            public int maximumConcurentDownloads = 4;

            [Header("Authentication")]
            /// @brief API key for tile providers that require authentication.
            /// @details Leave empty for open providers such as OSM. Sent according to the chosen @ref apiKeyMethod.
            [Tooltip("API key for tile providers that require one. Leave empty for open providers like OSM.")]
            public string apiKey = "";

            [Header("ApiKey Method")]
            /// @brief Controls how the API key is attached to each tile request.
            /// @details See @ref Models.ApiKeyMethod for available transmission strategies.
            /// Check your tile provider's documentation for the expected method.
            [Tooltip("How the API key is sent: QueryParameter (?apikey=...), BearerHeader (Authorization: Bearer ...), or CustomHeader (X-Api-Key: ...). Check your tile provider's documentation.")]
            public Models.ApiKeyMethod apiKeyMethod = Models.ApiKeyMethod.QueryParameter;

            [Header("HTTP Identity")]
            /// @brief Identifies your application to tile servers via the HTTP User-Agent header.
            /// @details Required by the OSM fair-use policy. Format: "AppName/Version".
            [Tooltip("Identifies your app to tile servers. Required by OSM fair-use policy.")]
            public string userAgent = "GIS_UNITY/1.0";

            /// @brief Contact email appended to the User-Agent header in parentheses.
            /// @details Required by some tile providers for abuse-contact purposes.
            /// @example "GIS_UNITY/1.0 (contact@example.com)"
            [Tooltip("Your contact email, appended to User-Agent. Required by some providers.")]
            public string contactEmail = "";
        }

        [Header("Download Settings")]
        public DownloadSettings download = new();

        /// @brief Maximum quad-tree depth (and therefore maximum tile zoom level).
        /// @details Must not exceed the maximum zoom level supported by the tile provider.
        [Tooltip("The maximum depth that the chunks can split up to. (Can't be larger than the max zoom of texure provider)")]
        public int maxZoom = 8;

        /// @brief Fallback material rendered on a chunk when the URL template is empty or invalid.
        [Tooltip("If url teplate is not valid, this material will be used")]
        public Material backUpMaterial = null;

        // ─── Camera ──────────────────────────────────────────────────────────────

        /// @brief The camera whose position drives chunk splitting, merging, and culling decisions.
        [Header("Camera Settings")]
        [Tooltip("Camera that is controlling the splitting and merging of the tiles")]
        public Camera mainCamera = null;

        /// @brief Zoom (scroll) speed when the camera is at minimum altitude.
        [Tooltip("Zoom speed when the camera is the closest to the planet")]
        public float minZoomSpeed = 0.1f;

        /// @brief Zoom (scroll) speed when the camera is at maximum altitude.
        [Tooltip("Zoom speed when the camera is the furthest to the planet")]
        public float maxZoomSpeed = 500f;

        /// @brief Mouse drag sensitivity when the camera is at minimum altitude.
        [Tooltip("Sensitivity when the camera is the closest to the planet")]
        public float minSensitivity = 5e-06f;

        /// @brief Mouse drag sensitivity when the camera is at maximum altitude.
        [Tooltip("Sensitivity when the camera is the furthest to the planet")]
        public float maxSensitivity = 0.2f;

        /// @brief Closest allowed distance (world units) between the camera and the planet surface.
        [Tooltip("Minimal distance that the camera is allowed to be to the planet")]
        public float minAltitude = 0.5f;

        // ─── Debug ───────────────────────────────────────────────────────────────

        /// @brief Enables verbose logging and Gizmo visualisations for chunk normals/bounds.
        public bool debugMode = false;

        /// @brief When true, the SQLite tile cache is wiped on startup.
        public bool startWithCleanDatabase = false;
    };
}

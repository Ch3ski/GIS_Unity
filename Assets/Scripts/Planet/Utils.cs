using GIS.Models;
using OSGeo.OGR;
using OSGeo.OSR;
using System;
using System.Collections.Generic;
using UnityEngine;

/// @file Utils.cs
/// @brief Stateless utility classes for URL manipulation, texture splitting,
///        geographic projection, OGR geometry classification, and layer overlap testing.

namespace GIS.Utils {

    // ═══════════════════════════════════════════════════════════════════════════
    // URL
    // ═══════════════════════════════════════════════════════════════════════════

    /// @brief Helpers for building and parsing tile provider URLs.
    public static class URL {

        /// @brief Returns @c true if @p url is null, empty, or consists only of whitespace.
        /// @param url The URL string to test.
        public static bool EmptyUrl(string url) => string.IsNullOrEmpty(url) || string.IsNullOrWhiteSpace(url);

        /// @brief Substitutes @c {x}, @c {y}, and @c {z} placeholders in a URL template.
        /// @param urlTemplate URL template containing @c {x}, @c {y}, and @c {z} tokens.
        /// @param data        Tile metadata supplying the substitution values.
        /// @return The fully-expanded URL for the given tile.
        public static string FillWithData(string urlTemplate, TileMetaData data) {
            string dataURL = urlTemplate
                .Replace("{x}", data.tileX.ToString())
                .Replace("{y}", data.tileY.ToString())
                .Replace("{z}", data.zoom.ToString());

            return dataURL;
        }

        /// @brief Appends an API key as a query parameter to the given URL.
        /// @param url The base URL to append the API key to.
        /// @param apiKey The API key to append. If null or empty, the URL is returned unchanged.
        /// @return The URL with the API key appended as a query parameter, or the original URL if no API key is provided.
        /// @example
        /// BuildUrl("https://api.example.com/data", "abc123");
        /// // Returns: "https://api.example.com/data?apikey=abc123"
        public static string BuildUrl(string url, string apiKey) {
            if (!string.IsNullOrEmpty(apiKey)) {
                return $"{url}?apikey={apiKey}";
            }
            return url;
        }

        /// @brief Appends a contact email address to a User-Agent string.
        /// @param userAgent The base User-Agent string.
        /// @param contactEmail The contact email to append. If null or empty, the User-Agent is returned unchanged.
        /// @return The User-Agent string with the email appended in parentheses, or the original string if no email is provided.
        /// @example
        /// BuildUserAgent("MyApp/1.0", "contact@example.com");
        /// // Returns: "MyApp/1.0 (contact@example.com)"
        public static string BuildUserAgent(string userAgent, string contactEmail) {
            if (!string.IsNullOrEmpty(contactEmail)) {
                return $"{userAgent} ({contactEmail})";
            }
            return userAgent;
        }

        /// @brief Infers a provider name and map-type string from a tile provider URL.
        ///
        /// @details The provider is derived from the second-level domain (e.g. @c "google"
        ///          from @c mt1.google.com).  For Google URLs the @c lyrs query parameter is
        ///          inspected to determine the map type (@c "satellite", @c "road",
        ///          @c "terrain", @c "hybrid"); all other providers default to @c "standard".
        ///
        /// @param url          The tile URL to parse (lower-cased by convention).
        /// @param providerName [out] Inferred provider identifier.
        /// @param typeName     [out] Inferred map-type identifier.
        public static void ExtractProviderAndTypeFromUrl(string url, out string providerName, out string typeName) {
            try {
                Uri uri = new(url);
                string host = uri.Host.ToLower();
                string[] parts = host.Split('.');
                providerName = parts.Length > 1 ? parts[parts.Length - 2] : host;

                typeName = "standard";
                if (providerName == "google") {
                    string query = uri.Query;
                    if (query.Contains("lyrs=s")) {
                        typeName = "satellite";
                    } else if (query.Contains("lyrs=m")) {
                        typeName = "road";
                    } else if (query.Contains("lyrs=p")) {
                        typeName = "terrain";
                    } else if (query.Contains("lyrs=y")) {
                        typeName = "hybrid";
                    }
                }
            } catch {
                providerName = "unknown";
                typeName = "standard";
            }
        }
    }

    // ═══════════════════════════════════════════════════════════════════════════
    // Texture
    // ═══════════════════════════════════════════════════════════════════════════

    /// @brief Helpers for splitting Unity Texture2D objects.
    public static class Texture {

        /// @brief Splits a @c Texture2D into four equal quadrants (top-left, top-right,
        ///        bottom-left, bottom-right).
        ///
        /// @details The returned array maps to the four child tile positions:
        ///          index 0 = top-left, 1 = top-right, 2 = bottom-left, 3 = bottom-right.
        ///          The source texture's format and filter mode are preserved.
        ///
        /// @param source The texture to split; must be readable. Pass @c null to receive @c null.
        /// @return Array of four half-size textures, or @c null if @p source is @c null.
        public static Texture2D[] SplitTextureIntoFour(Texture2D source) {
            if (source == null) {
                return null;
            }

            int halfWidth = source.width / 2;
            int halfHeight = source.height / 2;
            Texture2D[] splitTextures = new Texture2D[4];

            for (int i = 0; i < 4; ++i) {
                splitTextures[i] = new Texture2D(halfWidth, halfHeight, source.format, false) {
                    filterMode = source.filterMode
                };
            }

            Color[] pixelsTL = source.GetPixels(0, halfHeight, halfWidth, halfHeight);
            splitTextures[0].SetPixels(pixelsTL);
            splitTextures[0].Apply();

            Color[] pixelsTR = source.GetPixels(halfWidth, halfHeight, halfWidth, halfHeight);
            splitTextures[1].SetPixels(pixelsTR);
            splitTextures[1].Apply();

            Color[] pixelsBL = source.GetPixels(0, 0, halfWidth, halfHeight);
            splitTextures[2].SetPixels(pixelsBL);
            splitTextures[2].Apply();

            Color[] pixelsBR = source.GetPixels(halfWidth, 0, halfWidth, halfHeight);
            splitTextures[3].SetPixels(pixelsBR);
            splitTextures[3].Apply();

            return splitTextures;
        }

        /// @brief Allocates a new RGBA32 @c Texture2D and fills it with the supplied pixel data.
        ///
        /// @details The texture is created without mipmaps, its wrap mode is set to
        ///          @c Clamp (to avoid edge bleeding at chunk boundaries), and @c Apply() is
        ///          called to upload the data to the GPU immediately.
        ///
        /// @param pixels Flat, bottom-to-top array of @c Color32 values (Unity convention).
        ///               Must contain exactly @p width × @p height elements.
        /// @param width  Width of the texture in pixels.
        /// @param height Height of the texture in pixels.
        /// @return A fully initialised, GPU-uploaded @c Texture2D.
        public static Texture2D BuildTexture(Color32[] pixels, int width, int height) {
            Texture2D texture = new(width, height, TextureFormat.RGBA32, false);
            texture.SetPixels32(pixels);
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.Apply();
            return texture;
        }
    }

    // ═══════════════════════════════════════════════════════════════════════════
    // Projection
    // ═══════════════════════════════════════════════════════════════════════════

    /// @brief Geographic and cartographic projection utilities.
    ///
    /// @details All methods are stateless and assume WGS-84 (EPSG:4326) as the target
    ///          geographic CRS unless otherwise stated.
    public static class Projection {

        /// @brief Converts a latitude/longitude pair to a unit-sphere direction vector.
        /// @param lat Latitude in decimal degrees (−90 to +90).
        /// @param lon Longitude in decimal degrees (−180 to +180).
        /// @return Normalised direction vector on the unit sphere.
        public static Vector3 LatLonToUnitDirection(double lat, double lon) {
            double latRad = lat * Mathf.Deg2Rad;
            double lonRad = lon * Mathf.Deg2Rad;

            double x = Math.Cos(latRad) * Math.Cos(lonRad);
            double z = Math.Cos(latRad) * Math.Sin(lonRad);
            double y = Math.Sin(latRad);

            return new Vector3((float)x, (float)y, (float)z);
        }

        /// @brief Creates a @ref GeoPoint from a latitude, longitude, and radial z-offset.
        /// @param lat     Latitude in decimal degrees.
        /// @param lon     Longitude in decimal degrees.
        /// @param zOffset Additional radial offset (world units) stored in the @ref GeoPoint.
        /// @return A @ref GeoPoint with the computed unit-sphere direction and the given z-offset.
        public static GeoPoint LatLonToGeoPoint(double lat, double lon, double zOffset) {
            Vector3 dir = LatLonToUnitDirection(lat, lon);
            return new GeoPoint { direction = dir, zOffset = (float)zOffset };
        }

        /// @brief Creates a @ref GeoPoint from a @ref MapPoint and a radial z-offset.
        /// @param mapPoint Geographic coordinate.
        /// @param zOffset  Additional radial offset (world units).
        /// @return The corresponding @ref GeoPoint.
        public static GeoPoint MapPointToGeoPoint(MapPoint mapPoint, double zOffset) {
            return LatLonToGeoPoint(mapPoint.Lat, mapPoint.Lon, zOffset);
        }

        /// @brief Converts a @ref GeoPoint back to a (latitude, longitude) tuple.
        /// @param geoPoint The point to convert.
        /// @return Tuple of (latitude in degrees, longitude in degrees).
        public static (double Lat, double Lon) GeoPointToLatLon(GeoPoint geoPoint) {
            double lat = Math.Asin(geoPoint.direction.y) * Mathf.Rad2Deg;
            double lon = Math.Atan2(geoPoint.direction.z, geoPoint.direction.x) * Mathf.Rad2Deg;
            return (lat, lon);
        }

        /// @brief Converts a @ref GeoPoint to a @ref MapPoint (lat/lon only, z-offset discarded).
        /// @param geoPoint The point to convert.
        /// @return The corresponding geographic coordinate.
        public static MapPoint GetPointToMapPoint(GeoPoint geoPoint) {
            (double lat, double lon) = GeoPointToLatLon(geoPoint);
            return new MapPoint { Lat = lat, Lon = lon };
        }

        /// @brief Converts a @ref GeoPoint to a world-space position at the given radius.
        /// @param geoPoint     The point to convert.
        /// @param radius       Base radial distance from the planet centre (world units).
        /// @param rasterHeight Additional elevation offset already scaled to world units.
        /// @return World-space position.
        public static Vector3 GeoPointToWorldPos(GeoPoint geoPoint, double radius, float rasterHeight) {
            return geoPoint.direction * ((float)radius + geoPoint.zOffset + rasterHeight);
        }

        /// @brief Converts a Web Mercator tile coordinate to a WGS-84 geographic point.
        ///
        /// @details Uses the standard inverse Mercator formula:
        ///          @f[ \text{lat} = \arctan\!\left(\sinh\!\left(\pi - \frac{2\pi \cdot t_y}{N}\right)\right) @f]
        ///          where @f$N@f$ is the total number of tiles along one axis (@c totalTiles).
        ///
        /// @param tx          Fractional tile column (e.g. @c tileX + 0.5 for the tile centre).
        /// @param ty          Fractional tile row (top-origin, Y increases southward).
        /// @param totalTiles  Total tile count along one axis at the current zoom (2^zoom).
        /// @return The corresponding WGS-84 @ref MapPoint.
        public static MapPoint WebMercatorTileToMapPoint(float tx, float ty, int totalTiles) {
            float lonDeg = (tx / totalTiles) * 360f - 180f;

            float n = Mathf.PI - 2f * Mathf.PI * ty / totalTiles;
            float latRad = Mathf.Atan(0.5f * (Mathf.Exp(n) - Mathf.Exp(-n)));
            float latDeg = latRad * Mathf.Rad2Deg;

            return new MapPoint { Lat = latDeg, Lon = lonDeg };
        }

        /// @brief Creates an OGR @c CoordinateTransformation from @p src to WGS-84 (EPSG:4326).
        ///
        /// @details If the EPSG authority code cannot be auto-identified, @ref GetEPSGCode is
        ///          used to look up a known code by projection name.
        ///
        /// @param src The source @c SpatialReference. May be @c null (returns @c null).
        /// @return A @c CoordinateTransformation to WGS-84, or @c null on failure.
        public static CoordinateTransformation SetupCoordinateTransformation(SpatialReference src) {
            if (src == null) {
                return null;
            }

            if (src.AutoIdentifyEPSG() != 0 && src.IsProjected() == 0 && src.IsGeographic() == 0) {
                int epsgCode = GetEPSGCode(src.GetName());
                if (epsgCode == -1) {
                    Debug.LogError("Invalid projection " + src.GetName());
                    return null;
                }

                src.ImportFromEPSG(epsgCode);
            }

            SpatialReference dst = new("");
            dst.ImportFromEPSG(4326); // WGS84 Lat/Lon
            dst.SetAxisMappingStrategy(AxisMappingStrategy.OAMS_TRADITIONAL_GIS_ORDER); // Lon/Lat order
            return new CoordinateTransformation(src, dst);
        }

        /// @brief Maps a well-known projection name string to its EPSG numeric code.
        ///
        /// @details Supports a broad range of datums and projected CRS names including WGS 84/72,
        ///          NAD83/27, ETRS89, GDA94/2020, OSGB 1936, RGF93, S-JTSK, SWEREF99, RT90,
        ///          Web Mercator, UTM zones (WGS84, NAD83, NAD27, ETRS89, GDA94), SWEREF99 TM,
        ///          British/Irish National Grid, RD New, Lambert 72/93, MGI, Gauss-Krüger,
        ///          ETRS89 LAEA/LCC, Albers (CONUS/Alaska), Hawaii State Plane, NZGD2000/49,
        ///          SAD 69, SIRGAS 2000, Pulkovo 1942, CGCS2000, Indian 1975, Tokyo,
        ///          JGD2000/2011, Israel ITM, Qatar National Grid, Hartebeesthoek94,
        ///          PT-TM06, and a generic Mercator fallback.
        ///          Returns -1 for unrecognised names.
        ///
        /// @param projectionName The @c SpatialReference name string (case-insensitive).
        /// @return The corresponding EPSG integer code, or -1 if not found.
        public static int GetEPSGCode(string projectionName) {
            if (string.IsNullOrEmpty(projectionName)) {
                return -1;
            }

            string p = projectionName.ToLowerInvariant();
            // WGS 84 — must come before more specific WGS checks
            if (p.Contains("wgs 84") || p.Contains("wgs84") || p.Contains("wgs_84")) {
                return 4326;
            }
            // WGS 72
            if (p.Contains("wgs 72") || p.Contains("wgs72") || p.Contains("wgs_72")) {
                return 4322;
            }
            // NAD 83
            if ((p.Contains("nad83") || p.Contains("nad_83") || p.Contains("north american datum 1983"))
                && !p.Contains("utm") && !p.Contains("state plane") && !p.Contains("albers")) {
                return 4269;
            }
            // NAD 27
            if ((p.Contains("nad27") || p.Contains("nad_27") || p.Contains("north american datum 1927"))
                && !p.Contains("utm") && !p.Contains("state plane")) {
                return 4267;
            }
            // ETRS89 geographic
            if ((p.Contains("etrs89") || p.Contains("etrs_89") || p.Contains("european terrestrial reference system 1989"))
                && !p.Contains("utm") && !p.Contains("laea") && !p.Contains("lcc")) {
                return 4258;
            }
            // GDA94 (Australia)
            if ((p.Contains("gda94") || p.Contains("gda_94") || p.Contains("geocentric datum of australia 1994"))
                && !p.Contains("utm")) {
                return 4283;
            }
            // GDA2020 (Australia)
            if ((p.Contains("gda2020") || p.Contains("gda_2020") || p.Contains("geocentric datum of australia 2020"))
                && !p.Contains("utm")) {
                return 7844;
            }
            // OSGB 1936 (British National Grid datum)
            if (p.Contains("osgb") && p.Contains("1936") && !p.Contains("national grid")) {
                return 4277;
            }
            // RGF93 (France geographic)
            if ((p.Contains("rgf93") || p.Contains("réseau géodésique français")) && !p.Contains("lambert")) {
                return 4171;
            }
            // S-JTSK / Krovak (Czech/Slovak)
            if (p.Contains("s-jtsk") || p.Contains("krovak")) {
                return 5514;
            }
            // SWEREF99 geographic (Sweden)
            if (p.Contains("sweref99") && !p.Contains("tm") && !p.Contains("transverse")) {
                return 4619;
            }
            // RT90 (Sweden old)
            if (p.Contains("rt90") && !p.Contains("2.5")) {
                return 4124;
            }

            // Web / Global Mercator
            if (p.Contains("pseudo mercator") || p.Contains("web mercator") ||
                p.Contains("webmercator") || p.Contains("google mercator") ||
                p.Contains("popular visualisation") || p.Contains("sphere mercator")) {
                return 3857;
            }

            // Names look like "WGS 84 / UTM zone 33N" or "UTM Zone 33N WGS84"
            if (p.Contains("utm")) {
                // Try to extract zone number + hemisphere
                var utmMatch = System.Text.RegularExpressions.Regex.Match(p, @"utm\s*zone\s*(\d{1,2})\s*([ns])");
                if (!utmMatch.Success) {
                    utmMatch = System.Text.RegularExpressions.Regex.Match(p, @"utm[_\s]*(\d{1,2})\s*([ns])");
                }

                if (utmMatch.Success && int.TryParse(utmMatch.Groups[1].Value, out int zone) && zone >= 1 && zone <= 60) {
                    bool north = utmMatch.Groups[2].Value == "n";

                    // WGS 84 UTM: 32601-32660 (N), 32701-32760 (S)
                    if (p.Contains("wgs") || (!p.Contains("nad") && !p.Contains("etrs") &&
                        !p.Contains("gda") && !p.Contains("sad"))) {
                        return (north ? 32600 : 32700) + zone;
                    }

                    // NAD 83 UTM: 26901-26923 (N, zones 1-23 only)
                    if ((p.Contains("nad83") || p.Contains("nad_83")) && north && zone <= 23) {
                        return 26900 + zone;
                    }

                    // NAD 27 UTM: 26701-26722 (N, zones 1-22 only)
                    if ((p.Contains("nad27") || p.Contains("nad_27")) && north && zone <= 22) {
                        return 26700 + zone;
                    }

                    // ETRS89 UTM: 25828-25838 (N only, zones 28-38)
                    if ((p.Contains("etrs") || p.Contains("etrs89")) && north && zone >= 28 && zone <= 38) {
                        return 25800 + zone;
                    }

                    // GDA94 UTM (MGA94): 28349-28356 (S, zones 49-56)
                    if ((p.Contains("gda94") || p.Contains("mga94")) && !north && zone >= 49 && zone <= 56) {
                        return 28300 + zone;
                    }
                }
            }

            // SWEREF99 TM (Sweden national)
            if (p.Contains("sweref99 tm") || p.Contains("sweref99tm") ||
                (p.Contains("sweref") && p.Contains("transverse mercator"))) {
                return 3006;
            }

            // British National Grid
            if (p.Contains("british national grid") || (p.Contains("osgb") && p.Contains("national grid"))) {
                return 27700;
            }

            // Irish Grid
            if (p.Contains("irish national grid") || p.Contains("irenet95")) {
                return 29903;
            }

            // RD New (Netherlands)
            if (p.Contains("rd new") || p.Contains("rijksdriehoeks") || p.Contains("amersfoort")) {
                return 28992;
            }

            // Lambert 72 (Belgium)
            if (p.Contains("belgian lambert 72") || (p.Contains("lambert") && p.Contains("72") && p.Contains("belg"))) {
                return 31370;
            }

            // Lambert 93 (France national)
            if (p.Contains("lambert-93") || p.Contains("lambert 93") ||
                (p.Contains("rgf93") && p.Contains("lambert"))) {
                return 2154;
            }

            // MGI / Austria GK Central  → 31287
            if (p.Contains("mgi") && p.Contains("austria") && p.Contains("central")) {
                return 31287;
            }
            // MGI / Balkans zone 5 (most commonly needed generic MGI code)
            if (p.Contains("mgi") && !p.Contains("austria")) {
                return 31275;
            }

            // Gauss-Krüger zones (Pulkovo 1942 / Germany)
            if (p.Contains("gauss") && p.Contains("zone 3") || (p.Contains("gk3") && p.Contains("dhdn"))) {
                return 31467;
            }
            if (p.Contains("gauss") && p.Contains("zone 4") || (p.Contains("gk4") && p.Contains("dhdn"))) {
                return 31468;
            }
            if (p.Contains("gauss") && p.Contains("zone 5") || (p.Contains("gk5") && p.Contains("dhdn"))) {
                return 31469;
            }

            // ETRS89 / LAEA Europe
            if (p.Contains("laea") && (p.Contains("etrs") || p.Contains("europe"))) {
                return 3035;
            }

            // ETRS89 / LCC Europe
            if ((p.Contains("lambert conformal conic") || p.Contains("lcc"))
                && (p.Contains("etrs") || p.Contains("europe"))) {
                return 3034;
            }

            // USA Contiguous Albers Equal Area (NAD83)
            if (p.Contains("albers") && p.Contains("nad83") && !p.Contains("alaska")) {
                return 5070;
            }

            // Alaska Albers Equal Area
            if (p.Contains("albers") && p.Contains("alaska")) {
                return 3338;
            }

            // Hawaii State Plane (HSPCS, zone 3 = most common)
            if (p.Contains("hawaii") && p.Contains("state plane")) {
                return 26963;
            }

            // NZGD2000 / NZTM2000 (New Zealand)
            if (p.Contains("nztm") || p.Contains("nzgd2000") || p.Contains("new zealand transverse mercator")) {
                return 2193;
            }

            // NZGD49 / NZ Map Grid (old New Zealand)
            if (p.Contains("nzgd49") || p.Contains("new zealand map grid")) {
                return 27200;
            }

            // SAD 69 (South America)
            if ((p.Contains("sad69") || p.Contains("sad_69") || p.Contains("south american datum 1969"))
                && !p.Contains("utm")) {
                return 4618;
            }

            // SIRGAS 2000 (South America geographic)
            if (p.Contains("sirgas 2000") && !p.Contains("utm")) {
                return 4674;
            }

            // Pulkovo 1942 geographic
            if ((p.Contains("pulkovo 1942") || p.Contains("pulkovo_1942")) && !p.Contains("gauss")) {
                return 4284;
            }

            // China Geodetic Coordinate System 2000
            if (p.Contains("cgcs2000") || p.Contains("china geodetic coordinate system 2000")) {
                return 4490;
            }

            // Indian 1975 (Thailand)
            if (p.Contains("indian 1975") || p.Contains("indian_1975")) {
                return 4240;
            }

            // Tokyo geographic
            if (p.Contains("tokyo") && !p.Contains("utm") && !p.Contains("jgd")) {
                return 4301;
            }

            // JGD2000 (Japan geographic)
            if ((p.Contains("jgd2000") || p.Contains("japanese geodetic datum 2000")) && !p.Contains("utm")) {
                return 4612;
            }

            // JGD2011 (Japan geographic)
            if ((p.Contains("jgd2011") || p.Contains("japanese geodetic datum 2011")) && !p.Contains("utm")) {
                return 6668;
            }

            // Israel / ITM
            if (p.Contains("israel tm grid") || (p.Contains("itm") && p.Contains("israel"))) {
                return 2039;
            }

            // Qatar National Grid
            if (p.Contains("qatar national grid") || (p.Contains("qatar") && p.Contains("grid"))) {
                return 28600;
            }

            // South African coordinate system
            if (p.Contains("hartebeesthoek94") || (p.Contains("lo") && p.Contains("south africa"))) {
                return 4148;
            }

            // Portugal (PT-TM06)
            if (p.Contains("pt-tm06") || (p.Contains("etrs89") && p.Contains("portugal"))) {
                return 3763;
            }

            // Mercator generic fallback
            if (p.Contains("mercator") && !p.Contains("transverse")) {
                return 3857;
            }

            return -1;
        }
    }

    // ═══════════════════════════════════════════════════════════════════════════
    // WKBGeometry
    // ═══════════════════════════════════════════════════════════════════════════

    /// @brief Maps OGR @c wkbGeometryType values to the @ref RenderPrimitive enum used by this system.
    public static class WKBGeometry {

        /// @brief Set of OGR geometry types that represent multi-part primitives.
        /// @details Used by @ref IsMultiType to decide whether to recurse into sub-geometries
        ///          during feature extraction in @ref VectorLoader.
        private static readonly HashSet<wkbGeometryType> multiTypes = new() {
            wkbGeometryType.wkbMultiPoint,
            wkbGeometryType.wkbMultiLineString,
            wkbGeometryType.wkbMultiPolygon,
            wkbGeometryType.wkbGeometryCollection,
            wkbGeometryType.wkbMultiCurve,
            wkbGeometryType.wkbMultiSurface,
            wkbGeometryType.wkbMultiPointM,
            wkbGeometryType.wkbMultiLineStringM,
            wkbGeometryType.wkbMultiPolygonM,
            wkbGeometryType.wkbGeometryCollectionM,
            wkbGeometryType.wkbMultiCurveM,
            wkbGeometryType.wkbMultiSurfaceM,
            wkbGeometryType.wkbMultiPointZM,
            wkbGeometryType.wkbMultiLineStringZM,
            wkbGeometryType.wkbMultiPolygonZM,
            wkbGeometryType.wkbGeometryCollectionZM,
            wkbGeometryType.wkbMultiCurveZM,
            wkbGeometryType.wkbMultiSurfaceZM,
            wkbGeometryType.wkbMultiPoint25D,
            wkbGeometryType.wkbMultiLineString25D,
            wkbGeometryType.wkbMultiPolygon25D,
            wkbGeometryType.wkbGeometryCollection25D
        };

        /// @brief Converts an OGR @c wkbGeometryType to the corresponding @ref RenderPrimitive.
        ///
        /// @details All point variants map to @ref RenderPrimitive.Point, all line/curve variants
        ///          map to @ref RenderPrimitive.Line, and all polygon/surface variants map to
        ///          @ref RenderPrimitive.Polygon.  Unknown or unsupported types return
        ///          @ref RenderPrimitive.None.
        ///
        /// @param wkbGeometryType The OGR geometry type to classify.
        /// @return The corresponding @ref RenderPrimitive.
        public static RenderPrimitive GetRenderPrimitive(wkbGeometryType wkbGeometryType) {
            switch (wkbGeometryType) {
                case wkbGeometryType.wkbPoint:
                case wkbGeometryType.wkbMultiPoint:
                case wkbGeometryType.wkbPointM:
                case wkbGeometryType.wkbPointZM:
                case wkbGeometryType.wkbPoint25D:
                case wkbGeometryType.wkbMultiPoint25D:
                    return RenderPrimitive.Point;

                case wkbGeometryType.wkbLineString:
                case wkbGeometryType.wkbMultiLineString:
                case wkbGeometryType.wkbCircularString:
                case wkbGeometryType.wkbCompoundCurve:
                case wkbGeometryType.wkbMultiCurve:
                case wkbGeometryType.wkbCurve:
                case wkbGeometryType.wkbLinearRing:
                case wkbGeometryType.wkbCircularStringZ:
                case wkbGeometryType.wkbCompoundCurveZ:
                case wkbGeometryType.wkbMultiCurveZ:
                case wkbGeometryType.wkbCurveZ:
                case wkbGeometryType.wkbCircularStringM:
                case wkbGeometryType.wkbCompoundCurveM:
                case wkbGeometryType.wkbMultiCurveM:
                case wkbGeometryType.wkbCurveM:
                case wkbGeometryType.wkbCircularStringZM:
                case wkbGeometryType.wkbCompoundCurveZM:
                case wkbGeometryType.wkbMultiCurveZM:
                case wkbGeometryType.wkbCurveZM:
                case wkbGeometryType.wkbLineStringM:
                case wkbGeometryType.wkbLineStringZM:
                case wkbGeometryType.wkbLineString25D:
                case wkbGeometryType.wkbMultiLineStringM:
                case wkbGeometryType.wkbMultiLineStringZM:
                case wkbGeometryType.wkbMultiLineString25D:
                    return RenderPrimitive.Line;

                case wkbGeometryType.wkbPolygon:
                case wkbGeometryType.wkbMultiPolygon:
                case wkbGeometryType.wkbCurvePolygon:
                case wkbGeometryType.wkbMultiSurface:
                case wkbGeometryType.wkbSurface:
                case wkbGeometryType.wkbPolyhedralSurface:
                case wkbGeometryType.wkbTIN:
                case wkbGeometryType.wkbTriangle:
                case wkbGeometryType.wkbCurvePolygonZ:
                case wkbGeometryType.wkbMultiSurfaceZ:
                case wkbGeometryType.wkbSurfaceZ:
                case wkbGeometryType.wkbPolyhedralSurfaceZ:
                case wkbGeometryType.wkbTINZ:
                case wkbGeometryType.wkbTriangleZ:
                case wkbGeometryType.wkbPolygonM:
                case wkbGeometryType.wkbMultiPolygonM:
                case wkbGeometryType.wkbCurvePolygonM:
                case wkbGeometryType.wkbMultiSurfaceM:
                case wkbGeometryType.wkbSurfaceM:
                case wkbGeometryType.wkbPolyhedralSurfaceM:
                case wkbGeometryType.wkbTINM:
                case wkbGeometryType.wkbTriangleM:
                case wkbGeometryType.wkbPolygonZM:
                case wkbGeometryType.wkbMultiPolygonZM:
                case wkbGeometryType.wkbCurvePolygonZM:
                case wkbGeometryType.wkbMultiSurfaceZM:
                case wkbGeometryType.wkbSurfaceZM:
                case wkbGeometryType.wkbPolyhedralSurfaceZM:
                case wkbGeometryType.wkbTINZM:
                case wkbGeometryType.wkbTriangleZM:
                case wkbGeometryType.wkbPolygon25D:
                case wkbGeometryType.wkbMultiPolygon25D:
                    return RenderPrimitive.Polygon;

                default:
                    return RenderPrimitive.None;
            }
        }

        /// @brief Returns @c true if @p wkbGeometryType is one of the recognised multi-part types.
        /// @param wkbGeometryType The OGR type to test.
        public static bool IsMultiType(wkbGeometryType wkbGeometryType) {
            return multiTypes.Contains(wkbGeometryType);
        }
    }

    // ═══════════════════════════════════════════════════════════════════════════
    // Layer
    // ═══════════════════════════════════════════════════════════════════════════

    /// @brief Spatial and validity helpers for @ref Models.Layer subclasses.
    public static class Layer {

        /// @brief Returns @c true if @p mapLayer has both a non-empty name and a non-empty file path.
        /// @param mapLayer The layer to validate.
        public static bool IsLayerValid(Models.Layer layer) {
            return layer != null &&
                   !string.IsNullOrEmpty(layer.name) &&
                   !string.IsNullOrEmpty(layer.absoluteFilePath);
        }

        /// @brief Returns @c true if @p imageMapLayer passes @ref IsMapLayerValid and has a valid opacity.
        /// @param imageMapLayer The image layer to validate.
        public static bool IsImageMapLayerValid(ImageLayer imageMapLayer) {
            return IsLayerValid(imageMapLayer) &&
                   imageMapLayer.opacity >= 0.0f && imageMapLayer.opacity <= 1.0f;
        }

        /// @brief Returns @c true if @p heightMapLayer passes @ref IsMapLayerValid and has a set multiplier.
        /// @param heightMapLayer The height layer to validate.
        public static bool IsHeightMapLayerValid(HeightLayer heightMapLayer) {
            return IsLayerValid(heightMapLayer) &&
                   heightMapLayer.heightMultiplier != -1.0f;
        }

        /// @brief Returns @c true if @p point lies within the geographic bounds of @p layer.
        /// @param layer The map layer whose extents are tested.
        /// @param point The geographic coordinate to test.
        public static bool IsPointInLayer(MapLayer layer, MapPoint point) {
            if (layer == null || layer.min == null || layer.max == null || point == null) {
                return false;
            }
            return point.Lon >= layer.min.Lon && point.Lon <= layer.max.Lon &&
                point.Lat >= layer.min.Lat && point.Lat <= layer.max.Lat;
        }

        /// @brief Returns @c true if two @ref MapLayer extents overlap and both are loaded.
        /// @param layer1 First map layer.
        /// @param layer2 Second map layer.
        public static bool DoLayersOverlap(MapLayer layer1, MapLayer layer2) {
            if (!layer1.isLoaded || !layer2.isLoaded) {
                return false;
            }

            return layer1.min.Lon <= layer2.max.Lon &&
                   layer1.max.Lon >= layer2.min.Lon &&
                   layer1.min.Lat <= layer2.max.Lat &&
                   layer1.max.Lat >= layer2.min.Lat;
        }

        /// @brief Returns @c true if a @ref MapLayer and a @ref VectorLayer spatially overlap.
        /// @param layer1 The map layer providing lat/lon extents.
        /// @param layer2 The vector layer providing an OGR envelope.
        public static bool DoLayersOverlap(MapLayer layer1, VectorLayer layer2) {
            if (!layer1.isLoaded || !layer2.isLoaded) {
                return false;
            }

            return layer1.min.Lon <= layer2.envelope.MaxX &&
                   layer1.max.Lon >= layer2.envelope.MinX &&
                   layer1.min.Lat <= layer2.envelope.MaxY &&
                   layer1.max.Lat >= layer2.envelope.MinY;
        }

        /// @brief Overload of @ref DoLayersOverlap(MapLayer,VectorLayer) with arguments swapped.
        public static bool DoLayersOverlap(VectorLayer layer1, MapLayer layer2) {
            return DoLayersOverlap(layer2, layer1);
        }

        /// @brief Returns @c true if a @ref Chunk and a @ref MapLayer geographically overlap.
        ///
        /// @details For @ref OverlayChunk instances the test is an identity check against the
        ///          chunk's source layer.  For regular @ref Chunk instances, all four tile corners
        ///          are projected to lat/lon and tested against the layer extents in both directions
        ///          to catch the case where the layer is fully contained inside the chunk.
        ///
        /// @param chunk The chunk to test.
        /// @param layer The map layer whose extents are used.
        public static bool DoesChunkLayerOverlap(Chunk chunk, MapLayer layer) {
            if (chunk == null || layer == null || !layer.isLoaded || layer.min == null || layer.max == null) {
                return false;
            }

            // OverlayChunk has dummy metadata but exposes its source layer directly —
            // if it IS the layer being tested, it always overlaps by definition.
            if (chunk is OverlayChunk overlayChunk) {
                return overlayChunk.Layer == layer;
            }

            // For regular chunks
            TileMetaData meta = chunk.MetaData;
            int totalTiles = (int)Mathf.Pow(2, meta.zoom);

            MapPoint[] corners = {
                Projection.WebMercatorTileToMapPoint(meta.tileX, meta.tileY, totalTiles),
                Projection.WebMercatorTileToMapPoint(meta.tileX + 1, meta.tileY, totalTiles),
                Projection.WebMercatorTileToMapPoint(meta.tileX, meta.tileY + 1, totalTiles),
                Projection.WebMercatorTileToMapPoint(meta.tileX + 1, meta.tileY + 1, totalTiles),
            };

            foreach (MapPoint corner in corners) {
                if (corner.Lon >= layer.min.Lon && corner.Lon <= layer.max.Lon &&
                    corner.Lat >= layer.min.Lat && corner.Lat <= layer.max.Lat) {

                    return true;
                }
            }

            double chunkMinLon = Math.Min(Math.Min(corners[0].Lon, corners[1].Lon), Math.Min(corners[2].Lon, corners[3].Lon));
            double chunkMaxLon = Math.Max(Math.Max(corners[0].Lon, corners[1].Lon), Math.Max(corners[2].Lon, corners[3].Lon));
            double chunkMinLat = Math.Min(Math.Min(corners[0].Lat, corners[1].Lat), Math.Min(corners[2].Lat, corners[3].Lat));
            double chunkMaxLat = Math.Max(Math.Max(corners[0].Lat, corners[1].Lat), Math.Max(corners[2].Lat, corners[3].Lat));

            MapPoint[] layerCorners = {
                new() { Lat = layer.min.Lat, Lon = layer.min.Lon },
                new() { Lat = layer.min.Lat, Lon = layer.max.Lon },
                new() { Lat = layer.max.Lat, Lon = layer.min.Lon },
                new() { Lat = layer.max.Lat, Lon = layer.max.Lon },
            };

            foreach (MapPoint layerCorner in layerCorners) {
                if (layerCorner.Lon >= chunkMinLon && layerCorner.Lon <= chunkMaxLon &&
                    layerCorner.Lat >= chunkMinLat && layerCorner.Lat <= chunkMaxLat) {

                    return true;
                }
            }

            return false;
        }

        /// @brief Overload of @ref DoesChunkLayerOverlap(Chunk,MapLayer) with arguments swapped.
        public static bool DoesChunkLayerOverlap(MapLayer layer, Chunk chunk) {
            return DoesChunkLayerOverlap(chunk, layer);
        }
    }
}

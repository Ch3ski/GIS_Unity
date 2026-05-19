using OSGeo.GDAL;
using OSGeo.OSR;
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

/// @file RasterLoader.cs
/// @brief Loads raster files (images and DEMs) from disk using GDAL and populates layer objects.

namespace GIS {
    /// @brief Responsible for opening raster data sources with GDAL, reprojecting them to
    ///        Web Mercator (EPSG:3857), and populating @ref Models.ImageLayer or
    ///        @ref Models.HeightLayer instances.
    ///
    /// @details The loader follows an "active layer" pattern: call one of the
    ///          @c createNewXxxLayer methods to allocate a new layer (which fires the
    ///          @c NewXxxLayerCreated event so the data manager can register it), then
    ///          configure it via the @c setActiveXxx methods, and finally call
    ///          @c loadActiveXxxLayer to actually read and decode the file.
    public class RasterLoader {
        /// @brief Fired when a brand-new @ref Models.ImageLayer has been allocated.
        public event Action<Models.ImageLayer> NewImageLayerCreated;

        /// @brief Fired when a brand-new @ref Models.HeightLayer has been allocated.
        public event Action<Models.HeightLayer> NewHeightLayerCreated;

        /// @brief Fired when a property on the active image layer changes.
        /// @details The second argument is the property name (e.g. @c "name", @c "path", @c "opacity", @c "loaded").
        public event Action<Models.ImageLayer, string> ImageLayerChanged;

        /// @brief Fired when a property on the active height layer changes.
        /// @details The second argument is the property name (e.g. @c "name", @c "path", @c "multiplier", @c "loaded").
        public event Action<Models.HeightLayer, string> HeightLayerChanged;

        private Models.ImageLayer _activeImageMapLayer = null;
        private Models.HeightLayer _activeHeightMapLayer = null;
        private readonly int textureMaxSize = SystemInfo.maxTextureSize;

        // ─── Image Layer API ──────────────────────────────────────────────────────

        /// @brief Allocates a new @ref Models.ImageLayer and makes it the active layer.
        /// @details Fires @ref NewImageLayerCreated so that @ref RasterDataManager can register it.
        public void createNewImageLayer() {
            _activeImageMapLayer = new Models.ImageLayer();
            NewImageLayerCreated?.Invoke(_activeImageMapLayer);
        }

        /// @brief Switches the active image layer to an already-registered layer.
        /// @param imageMapLayer The layer to make active.
        public void setActiveImageLayer(Models.ImageLayer imageMapLayer) {
            _activeImageMapLayer = imageMapLayer;
        }

        /// @brief Sets the display name of the active image layer.
        /// @param name New name; no-op if unchanged.
        public void setActiveImageLayerName(string name) {
            if (_activeImageMapLayer != null && _activeImageMapLayer.name != name) {
                _activeImageMapLayer.name = name;
                ImageLayerChanged?.Invoke(_activeImageMapLayer, "name");
            }
        }

        /// @brief Sets the absolute file path of the active image layer.
        /// @details Fires @ref ImageLayerChanged with @c "path" so that @ref ChunkManager
        ///          can remove the existing overlay and wait for the new file to load.
        /// @param absolutePath Full path to the raster file.
        public void setActiveImageLayerAbsoluteFilePath(string absolutePath) {
            if (_activeImageMapLayer != null && _activeImageMapLayer.absoluteFilePath != absolutePath) {
                _activeImageMapLayer.absoluteFilePath = absolutePath;
                ImageLayerChanged?.Invoke(_activeImageMapLayer, "path");
            }
        }

        /// @brief Sets the opacity of the active image layer.
        /// @param opacity Value in [0, 1].
        public void setActiveImageLayerOpacity(float opacity) {
            if (_activeImageMapLayer.opacity != opacity) {
                _activeImageMapLayer.opacity = opacity;
                ImageLayerChanged?.Invoke(_activeImageMapLayer, "opacity");
            }
        }

        /// @brief Reads and decodes the active image layer from disk.
        ///
        /// @details Opens the file with GDAL, reprojects it to Web Mercator via an in-memory
        ///          VRT, reads the RGBA bands into a @c Texture2D, and fires @ref ImageLayerChanged
        ///          with @c "loaded" on success.
        public void loadActiveImageLayer() {
            if (!Utils.Layer.IsImageMapLayerValid(_activeImageMapLayer)) {
                return;
            }
            _activeImageMapLayer.isLoaded = false;

            Models.MapLayer mapLayer = _activeImageMapLayer;
            ProcessLayer(ref mapLayer, out Dataset dataset);
            SetupImageLayer(dataset);
            dataset.Dispose();

            _activeImageMapLayer.isLoaded = true;
            ImageLayerChanged?.Invoke(_activeImageMapLayer, "loaded");
            ImageLayerChanged?.Invoke(_activeImageMapLayer, "opacity");
        }

        /// @brief Reads RGBA bands from @p dataSet and populates the layer's @ref Models.ImageLayer.textureChunks list.
        ///
        /// @details Rows are vertically flipped because GDAL stores rasters top-to-bottom
        ///          while Unity textures are bottom-to-top.  The alpha band is modulated by
        ///          the layer's opacity setting.
        ///
        ///          If the decoded image fits within @c SystemInfo.maxTextureSize in both
        ///          dimensions, a single @ref Models.TextureChunk covering the whole image is
        ///          added to @ref Models.ImageLayer.textureChunks.  Otherwise the pixel buffer
        ///          is recursively split into power-of-two quadrants via @ref SplitIntoChunks
        ///          and each quadrant becomes its own @ref Models.TextureChunk.  One
        ///          @ref OverlayChunk will be spawned per @ref Models.TextureChunk by
        ///          @ref ChunkManager.AddOverlayChunk.
        ///
        /// @param dataSet An already-warped (Web Mercator) GDAL dataset.
        private void SetupImageLayer(Dataset dataSet) {
            int width = _activeImageMapLayer.mapWidth;
            int height = _activeImageMapLayer.mapHeight;
            int total = width * height;

            Color32[] pixels = new Color32[total];
            Band alphaBand = null;
            for (int i = 1; i <= dataSet.RasterCount; i++) {
                Band b = dataSet.GetRasterBand(i);
                if (b.GetColorInterpretation() == ColorInterp.GCI_AlphaBand) {
                    alphaBand = b;
                    break;
                }
            }

            byte[] alpha = new byte[total];
            if (alphaBand != null) {
                alphaBand.ReadRaster(0, 0, width, height, alpha, width, height, 0, 0);
            } else {
                Array.Fill(alpha, (byte)255);
            }

            Band band1 = dataSet.GetRasterBand(1);
            ColorTable colorTable = band1.GetColorTable();

            if (colorTable != null && colorTable.GetPaletteInterpretation() == PaletteInterp.GPI_RGB) {
                // palette / single-band raster
                byte[] indices = new byte[total];
                band1.ReadRaster(0, 0, width, height, indices, width, height, 0, 0);

                for (int i = 0; i < total; i++) {
                    ColorEntry entry = colorTable.GetColorEntry(indices[i]);
                    // ColorEntry: c1=R, c2=G, c3=B, c4=A (all 0-255).
                    byte a = (byte)((entry.c4 * alpha[i]) / 255);
                    pixels[i] = new Color32((byte)entry.c1, (byte)entry.c2, (byte)entry.c3, a);
                }
            } else {
                // multi-band raster (RGB or RGBA)
                Band redBand = null;
                Band greenBand = null;
                Band blueBand = null;

                int dataBandIndex = 0;
                for (int i = 1; i <= dataSet.RasterCount; ++i) {
                    Band b = dataSet.GetRasterBand(i);
                    if (b.GetColorInterpretation() == ColorInterp.GCI_AlphaBand) {
                        continue; // already handled above
                    }
                    ++dataBandIndex;
                    switch (dataBandIndex) {
                        case 1:
                            redBand = b;
                            break;

                        case 2:
                            greenBand = b;
                            break;

                        case 3:
                            blueBand = b;
                            break;
                    }
                }
                greenBand ??= redBand;
                blueBand ??= redBand;

                byte[] red = new byte[total];
                byte[] green = new byte[total];
                byte[] blue = new byte[total];

                redBand.ReadRaster(0, 0, width, height, red, width, height, 0, 0);
                greenBand.ReadRaster(0, 0, width, height, green, width, height, 0, 0);
                blueBand.ReadRaster(0, 0, width, height, blue, width, height, 0, 0);

                for (int i = 0; i < total; i++) {
                    pixels[i] = new Color32(red[i], green[i], blue[i], alpha[i]);
                }
            }

            List<Models.TextureChunk> chunks = new();
            SplitIntoChunks(pixels, 0, 0, width, height, width, ref chunks);
            _activeImageMapLayer.textureChunks = chunks;
        }

        /// @brief Recursively splits a pixel region into @ref Models.TextureChunk objects that each
        ///        fit within the GPU texture size limit.
        ///
        /// @details If the requested region fits within @c textureMaxSize in both dimensions a
        ///          single @ref Models.TextureChunk is created via @ref Utils.Texture.BuildTexture
        ///          and appended to @p chunks.  Otherwise the region is divided into four equal
        ///          quadrants (top-left, top-right, bottom-left, bottom-right) and each quadrant
        ///          is processed recursively.
        ///
        ///          All coordinates are in the full-layer pixel space so that each chunk's
        ///          @c originX / @c originY can be used by @ref ChunkManager to derive the
        ///          geographic sub-extent and position the matching @ref OverlayChunk.
        ///
        /// @param pixels  Full-layer pixel buffer (bottom-to-top, flipped by @ref SetupImageLayer).
        /// @param originX Left edge of the current region in full-layer pixel coordinates.
        /// @param originY Top edge of the current region in full-layer pixel coordinates.
        /// @param regionW Width of the current region in pixels.
        /// @param regionH Height of the current region in pixels.
        /// @param width   Total width of the full layer (stride of the @p pixels array).
        /// @param chunks  [in/out] Accumulator list; completed chunks are appended here.
        private void SplitIntoChunks(Color32[] pixels, int originX, int originY, int regionW, int regionH, int width, ref List<Models.TextureChunk> chunks) {
            if (regionW <= textureMaxSize && regionH <= textureMaxSize) {
                Color32[] regionPixels = ExtractRegion(pixels, originX, originY, regionW, regionH, width);

                Models.TextureChunk textureChunk = new() {
                    texture = Utils.Texture.BuildTexture(regionPixels, regionW, regionH),
                    originX = originX,
                    originY = originY,
                    width = regionW,
                    height = regionH
                };

                chunks.Add(textureChunk);
                return;
            }

            int halfW = regionW / 2;
            int halfH = regionH / 2;

            SplitIntoChunks(pixels, originX, originY, halfW, halfH, width, ref chunks);
            SplitIntoChunks(pixels, originX + halfW, originY, halfW, halfH, width, ref chunks);
            SplitIntoChunks(pixels, originX, originY + halfH, halfW, halfH, width, ref chunks);
            SplitIntoChunks(pixels, originX + halfW, originY + halfH, halfW, halfH, width, ref chunks);
        }

        /// @brief Copies a rectangular sub-region out of the full-layer pixel buffer.
        ///
        /// @details Iterates row-by-row, copying @p regionW pixels per row from the source
        ///          buffer into a freshly allocated destination array.  The resulting array
        ///          is suitable for passing directly to @ref Utils.Texture.BuildTexture.
        ///
        /// @param pixels  Source pixel buffer spanning the entire layer (row-major).
        /// @param originX Left edge of the region to extract (full-layer pixel coordinates).
        /// @param originY Top edge of the region to extract (full-layer pixel coordinates).
        /// @param regionW Width of the region to extract in pixels.
        /// @param regionH Height of the region to extract in pixels.
        /// @param width   Total width of the full layer (stride of the @p pixels array).
        /// @return A new @c Color32[] of size @p regionW × @p regionH containing the extracted pixels.
        private Color32[] ExtractRegion(Color32[] pixels, int originX, int originY, int regionW, int regionH, int width) {
            Color32[] region = new Color32[regionW * regionH];
            for (int row = 0; row < regionH; ++row) {
                int srcIndex = (originY + row) * width + originX;
                // Flip Y for GPU upload (OpenGL expects bottom-to-top)
                int destRow = regionH - 1 - row;
                int destIndex = destRow * regionW;
                Array.Copy(pixels, srcIndex, region, destIndex, regionW);
            }
            return region;
        }

        // ─── Height Layer API ─────────────────────────────────────────────────────

        /// @brief Allocates a new @ref Models.HeightLayer and makes it the active layer.
        /// @details Fires @ref NewHeightLayerCreated and @ref HeightLayerChanged (@c "created").
        public void createNewHeightLayer() {
            _activeHeightMapLayer = new Models.HeightLayer();
            NewHeightLayerCreated?.Invoke(_activeHeightMapLayer);
            HeightLayerChanged?.Invoke(_activeHeightMapLayer, "created");
        }

        /// @brief Switches the active height layer to an already-registered layer.
        /// @param heightMapLayer The layer to make active.
        public void setActiveHeightLayer(Models.HeightLayer heightMapLayer) {
            if (_activeHeightMapLayer != heightMapLayer) {
                _activeHeightMapLayer = heightMapLayer;
            }
        }

        /// @brief Sets the display name of the active height layer.
        /// @param name New name; no-op if unchanged.
        public void setActiveHeightLayerName(string name) {
            if (_activeHeightMapLayer != null && _activeHeightMapLayer.name != name) {
                _activeHeightMapLayer.name = name;
                HeightLayerChanged?.Invoke(_activeHeightMapLayer, "name");
            }
        }

        /// @brief Sets the absolute file path of the active height layer.
        /// @param filePath Full path to the DEM raster file.
        public void setActiveHeightLayerAbsoluteFilePath(string filePath) {
            if (_activeHeightMapLayer != null && _activeHeightMapLayer.absoluteFilePath != filePath) {
                _activeHeightMapLayer.absoluteFilePath = filePath;
                HeightLayerChanged?.Invoke(_activeHeightMapLayer, "path");
            }
        }

        /// @brief Sets the height multiplier of the active height layer.
        /// @param multiplier Scale factor applied to raw elevation values.
        public void setActiveHeightLayerMultiplier(float multiplier) {
            if (_activeHeightMapLayer != null && _activeHeightMapLayer.heightMultiplier != multiplier) {
                _activeHeightMapLayer.heightMultiplier = multiplier;
                HeightLayerChanged?.Invoke(_activeHeightMapLayer, "multiplier");
            }
        }

        /// @brief Reads and decodes the active height layer from disk.
        ///
        /// @details Opens the DEM with GDAL, reprojects to Web Mercator, reads the first band
        ///          into a @c float[] array, and computes min/max statistics.  Fires
        ///          @ref HeightLayerChanged with @c "loaded" on success.
        public void loadActiveHeightLayer() {
            if (!Utils.Layer.IsHeightMapLayerValid(_activeHeightMapLayer)) {
                return;
            }

            _activeHeightMapLayer.isLoaded = false;

            Models.MapLayer mapLayer = _activeHeightMapLayer;
            ProcessLayer(ref mapLayer, out Dataset dataset);
            SetupHeightLayer(dataset);
            dataset.Dispose();

            _activeHeightMapLayer.isLoaded = true;
            HeightLayerChanged?.Invoke(_activeHeightMapLayer, "loaded");
        }

        /// @brief Reads the first raster band, computes min/max, and populates the layer's @c heightData.
        /// @param ds An already-warped Web Mercator GDAL dataset.
        private void SetupHeightLayer(Dataset ds) {
            Band band = ds.GetRasterBand(1);
            double[] minMax = new double[2];
            int approx = 0;     // 0 for exact calculation, 1 for estimate

            band.ComputeRasterMinMax(minMax, approx);
            _activeHeightMapLayer.heightMinimum = minMax[0];
            _activeHeightMapLayer.heightMaximum = minMax[1];

            _activeHeightMapLayer.heightData = new float[_activeHeightMapLayer.mapWidth * _activeHeightMapLayer.mapHeight];
            band.ReadRaster(0, 0, _activeHeightMapLayer.mapWidth, _activeHeightMapLayer.mapHeight, _activeHeightMapLayer.heightData,
                            _activeHeightMapLayer.mapWidth, _activeHeightMapLayer.mapHeight, 0, 0);

            int hasNd;
            double ndVal;
            band.GetNoDataValue(out ndVal, out hasNd);
            _activeHeightMapLayer.hasNoData = hasNd == 1;
            _activeHeightMapLayer.noDataValue = ndVal;

            if (_activeHeightMapLayer.heightMultiplier == -1.0f) {
                _activeHeightMapLayer.heightMultiplier = 1.0f;
            }
        }

        // ─── Shared helpers ───────────────────────────────────────────────────────

        /// @brief Clears the active image and height layer references.
        public void clearActiveLayers() {
            _activeImageMapLayer = null;
            _activeHeightMapLayer = null;
        }

        /// @brief Opens a raster file, reprojects it to Web Mercator, and extracts geo-extents.
        ///
        /// @details The reprojection is performed by @ref GetWebMercatorDataset using GDAL Warp
        ///          into an in-memory MEM dataset.  The spatial extents and pixel dimensions
        ///          are written back into @p layer via @ref GetDefaultInfoFromMap.
        ///
        /// @param layer   [in/out] The layer whose @c mapWidth, @c mapHeight, @c min, and @c max
        ///                fields are populated.
        /// @param dataset [out]    The warped GDAL dataset (caller is responsible for @c Dispose).
        private void ProcessLayer(ref Models.MapLayer layer, out Dataset dataset) {
            dataset = null;
            if (!File.Exists(layer.absoluteFilePath)) {
                Debug.LogError("Map not found!");
                return;
            }

            Dataset srcDataset = Gdal.Open(layer.absoluteFilePath, Access.GA_ReadOnly);
            if (srcDataset == null) {
                Debug.LogError("GDAL Can't open the dataset.");
                return;
            }

            Dataset webMercatorDataset = GetWebMercatorDataset(srcDataset);
            if (webMercatorDataset == null) {
                srcDataset.Dispose();
                Debug.LogError("Failed to create warped Web Mercator VRT.");
                return;
            }

            GetDefaultInfoFromMap(ref layer, webMercatorDataset);
            srcDataset.Dispose();
            dataset = webMercatorDataset;
        }

        /// @brief Reads pixel dimensions and geographic extents from a GDAL dataset into @p layer.
        /// @param layer   [in/out] Target layer; @c mapWidth, @c mapHeight, @c min, and @c max are set.
        /// @param dataset A GDAL dataset in Web Mercator projection.
        private void GetDefaultInfoFromMap(ref Models.MapLayer layer, Dataset dataset) {
            layer.mapWidth = dataset.RasterXSize;
            layer.mapHeight = dataset.RasterYSize;

            layer.min = new Models.MapPoint { };
            layer.max = new Models.MapPoint { };

            double[] geoTransform = new double[6];
            dataset.GetGeoTransform(geoTransform);
            CoordinateTransformation transformation = Utils.Projection.SetupCoordinateTransformation(dataset.GetSpatialRef());

            double[] p1 = { geoTransform[0], geoTransform[3], 0 };
            double[] p2 = { geoTransform[0] + layer.mapWidth * geoTransform[1],
                            geoTransform[3] + layer.mapHeight * geoTransform[5],
                            0 };

            transformation.TransformPoint(p1);
            transformation.TransformPoint(p2);

            layer.min.Lon = p1[0];
            layer.max.Lat = p1[1];
            layer.max.Lon = p2[0];
            layer.min.Lat = p2[1];
        }

        /// @brief Reprojects @p srcDataset to Web Mercator (EPSG:3857) using GDAL Warp.
        ///
        /// @details An in-memory MEM dataset is created at the suggested warp output resolution.
        ///          An extra alpha band is added and @c INIT_DEST=0 is used so that areas outside
        ///          the source projection appear fully transparent rather than blending with nodata.
        ///
        /// @param srcDataset The source dataset in its original projection.
        /// @return A new in-memory GDAL dataset in EPSG:3857, or @c null on failure.
        private Dataset GetWebMercatorDataset(Dataset srcDataset) {
            string srcWkt = srcDataset.GetProjection();
            if (string.IsNullOrEmpty(srcWkt)) {
                Debug.LogError("Can't transform the dataset to web mercator, empty projection!");
                return null;
            }

            SpatialReference srcRef = new(srcWkt);
            string srcSrs = srcWkt;
            if (srcRef.IsProjected() == 0 && srcRef.IsGeographic() == 0) {
                int epsgCode = Utils.Projection.GetEPSGCode(srcRef.GetName());
                if (epsgCode == -1) {
                    Debug.LogError($"Broken embedded CRS and unrecognised projection name: {srcRef.GetName()}");
                    return null;
                }
                Debug.LogWarning($"Broken embedded CRS '{srcRef.GetName()}', rebuilding from EPSG:{epsgCode}");
                srcRef = new SpatialReference("");
                srcRef.ImportFromEPSG(epsgCode);
                srcSrs = $"EPSG:{epsgCode}";
            }

            srcRef.SetAxisMappingStrategy(AxisMappingStrategy.OAMS_TRADITIONAL_GIS_ORDER);
            srcRef.ExportToWkt(out srcWkt, null);

            SpatialReference dstRef = new("");
            dstRef.ImportFromEPSG(3857);
            dstRef.SetAxisMappingStrategy(AxisMappingStrategy.OAMS_TRADITIONAL_GIS_ORDER);
            dstRef.ExportToWkt(out string dstWkt, null);

            string[] transformerOptions = new string[] {
                "SRC_SRS=" + srcWkt,
                "DST_SRS=" + dstWkt,
            };
            Transformer transformer = new(srcDataset, null, transformerOptions);
            SuggestedWarpOutputRes warpOutput = Gdal.SuggestedWarpOutput(srcDataset, transformer);
            if (warpOutput == null) {
                Debug.LogError("SuggestedWarpOutput failed.");
                return null;
            }

            int width = warpOutput.width;
            int height = warpOutput.height;
            double[] gt = new double[6];
            warpOutput.GetGeotransform(gt);
            warpOutput.Dispose();

            int bandCount = srcDataset.RasterCount;
            Driver memDriver = Gdal.GetDriverByName("MEM");
            DataType sourceDataType = srcDataset.GetRasterBand(1).DataType;

            Dataset dstDataset = memDriver.Create("", width, height, bandCount + 1, sourceDataType, null);
            dstDataset.SetGeoTransform(gt);
            dstDataset.SetProjection(dstWkt);

            for (int i = 1; i <= bandCount + 1; ++i) {
                dstDataset.GetRasterBand(i).Fill(0, 0);
            }
            dstDataset.GetRasterBand(bandCount + 1).SetColorInterpretation(ColorInterp.GCI_AlphaBand);

            string[] warpArgs = new string[] {
                "-s_srs", srcSrs,                // source projection
                "-t_srs", "EPSG:3857",           // target projection
                "-r", "bilinear",                // resampling
                "-dstalpha",                     // generates alpha band for edge transparency
                "-wo", "INIT_DEST=0",            // pre-fill edges with 0 (transparent)
                "-wo", "UNIFIED_SRC_NODATA=YES", // prevents bilinear from blending edge pixels with nodata
            };
            GDALWarpAppOptions options = new(warpArgs);

            int result = Gdal.Warp(dstDataset, new Dataset[] { srcDataset }, options, null, null);
            if (result != 1) {
                Debug.LogError($"GDALWarp failed, result={result}");
                dstDataset.Dispose();
                return null;
            }

            return dstDataset;
        }

        /// @brief Debug helper that logs detailed band information for a GDAL dataset.
        /// @details Prints size, band count, colour interpretation, mask flags, nodata value,
        ///          and pixel samples from each corner.  Only useful during development.
        /// @param ds    The dataset to inspect.
        /// @param label A label prepended to every log message for easy identification.
        private void DebugDataset(Dataset ds, string label) {
            Debug.Log($"=== {label} ===");
            Debug.Log($"Size: {ds.RasterXSize} x {ds.RasterYSize}");
            Debug.Log($"Band count: {ds.RasterCount}");

            for (int i = 1; i <= ds.RasterCount; i++) {
                Band b = ds.GetRasterBand(i);

                Debug.Log($"  Band {i} ColorInterp: {b.GetColorInterpretation()}");

                int flags = b.GetMaskFlags();
                // GMF_ALL_VALID  = 0x01, GMF_PER_DATASET = 0x02, GMF_ALPHA = 0x04, GMF_NODATA = 0x08
                Debug.Log($"  Band {i} MaskFlags: {flags} " +
                        $"(ALL_VALID={((flags & 0x01) != 0)}, " +
                        $"PER_DATASET={((flags & 0x02) != 0)}, " +
                        $"ALPHA={((flags & 0x04) != 0)}, " +
                        $"NODATA={((flags & 0x08) != 0)})");

                double ndVal;
                int hasNd;
                b.GetNoDataValue(out ndVal, out hasNd);
                Debug.Log($"  Band {i} NoData: hasNoData={hasNd}, value={ndVal}");

                Band mask = b.GetMaskBand();
                int w = ds.RasterXSize;
                int h = ds.RasterYSize;
                int sampleSize = 5;

                byte[] topLeft = new byte[sampleSize * sampleSize];
                byte[] topRight = new byte[sampleSize * sampleSize];
                byte[] bottomLeft = new byte[sampleSize * sampleSize];
                byte[] bottomRight = new byte[sampleSize * sampleSize];

                mask.ReadRaster(0, 0, sampleSize, sampleSize, topLeft, sampleSize, sampleSize, 0, 0);
                mask.ReadRaster(w - sampleSize, 0, sampleSize, sampleSize, topRight, sampleSize, sampleSize, 0, 0);
                mask.ReadRaster(0, h - sampleSize, sampleSize, sampleSize, bottomLeft, sampleSize, sampleSize, 0, 0);
                mask.ReadRaster(w - sampleSize, h - sampleSize, sampleSize, sampleSize, bottomRight, sampleSize, sampleSize, 0, 0);

                Debug.Log($"  Band {i} Mask corners (should be 0 at edges):");
                Debug.Log($"    TopLeft[0,0]={topLeft[0]}  TopRight[0,0]={topRight[0]}");
                Debug.Log($"    BotLeft[0,0]={bottomLeft[0]}  BotRight[0,0]={bottomRight[0]}");

                byte[] rgbTopLeft = new byte[sampleSize * sampleSize];
                b.ReadRaster(0, 0, sampleSize, sampleSize, rgbTopLeft, sampleSize, sampleSize, 0, 0);
                Debug.Log($"  Band {i} RGB TopLeft corner sample[0]={rgbTopLeft[0]}");
            }
        }
    }
}

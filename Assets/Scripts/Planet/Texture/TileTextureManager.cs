using SQLite;
using System.IO;
using System.Threading;
using UnityEngine;

/// @file TileTextureManager.cs
/// @brief Thread-safe tile cache that persists images to the file system and
///        stores only metadata in a local SQLite database.

namespace GIS {
    /// @brief Persists downloaded tile images to the persistent data folder and
    ///        records their file paths in a SQLite database for fast lookup.
    ///
    /// @details Image bytes are written to individual files under
    ///          <c>Application.persistentDataPath/TileCache/</c>.
    ///          SQLite stores only the lightweight metadata row (zoom, x, y,
    ///          provider, mapType, relative path) – never the raw pixel data –
    ///          which keeps the database small and queries fast.
    ///
    ///          All public methods are safe to call from background threads; a
    ///          <c>ReaderWriterLockSlim</c> serialises writes while allowing
    ///          concurrent reads.
    public class TileTextureManager : MonoBehaviour {
        /// @brief Whether the database and tile directory have been successfully set up.
        /// @details Set to <c>true</c> at the end of a successful @ref InitializeDatabase()
        ///          call and back to <c>false</c> on @ref CloseConnection().
        private bool isInitialized = false;

        /// @brief Absolute file-system path to the SQLite database file.
        /// @details Populated during @ref InitializeDatabase(); <c>null</c> until then.
        private string dbPath = null;

        /// @brief File name of the SQLite database stored in the persistent data folder.
        private const string DB_NAME = "MapTileCache.sqlite";

        /// @brief Sub-folder inside <c>Application.persistentDataPath</c> where tile
        ///        image files are written.
        private const string TILE_FOLDER = "TileCache";

        private SQLiteConnection dbConnection = null;

        /// @brief Absolute path to the tile image directory on this device.
        private string _tileFolderPath = null;

        /// @brief Reader/writer lock that protects <c>dbConnection</c> from concurrent access.
        private readonly ReaderWriterLockSlim dbLock = new();

        /// @brief Shared application settings, injected via @ref Init().
        private Settings _settings = null;

        /// @brief Initialises the file system directory, SQLite connection, and schema.
        /// @details Must be called once before any other public method.
        ///          Stores the supplied settings reference and delegates all setup
        ///          work to @ref InitializeDatabase().
        /// @param settings Shared @ref Settings instance used for debug logging.
        /// @note Calling any cache method before @ref Init() is a no-op because
        public void Init(Settings settings) {
            _settings = settings;
            InitializeDatabase();
        }

        /// @brief Opens (or creates) the SQLite database, creates the tile directory,
        ///        and ensures the schema is up to date.
        /// @details Called once from @ref Init(); guarded by a write lock so it is
        ///          safe even if multiple threads race at startup.
        private void InitializeDatabase() {
            dbLock.EnterWriteLock();
            try {
                if (isInitialized && dbConnection != null) {
                    Debug.LogWarning("[TileCache] Trying to initialize already initialized database!.");
                    return;
                }

                // Create the folder that will hold the tile image files.
                _tileFolderPath = Path.Combine(Application.persistentDataPath, TILE_FOLDER);
                Directory.CreateDirectory(_tileFolderPath);

                // Open (or create) the SQLite database that holds tile metadata.
                dbPath = Path.Combine(Application.persistentDataPath, DB_NAME);
                dbConnection = new SQLiteConnection(dbPath);

                dbConnection.CreateTable<Models.TileRecord>();
                isInitialized = true;

                if (_settings.debugMode) {
                    Debug.Log($"[TileCache] Initialized.\n  DB   : {dbPath}\n  Files: {_tileFolderPath}");
                }

            } catch (System.Exception e) {
                Debug.LogError($"[TileCache] Initialization failed: {e}");
                isInitialized = false;
            } finally {
                dbLock.ExitWriteLock();
            }
        }

        /// @brief Looks up a tile in the cache and returns its raw image bytes.
        /// @param metaData Identifies the tile by provider, map type, zoom, X and Y.
        /// @return The cached image bytes, or <c>null</c> if the tile is absent or
        ///         the image file has been deleted from disk.
        /// @note Thread-safe; acquires a read lock for the DB query, then reads the
        ///       file outside the lock so other reads are not blocked during I/O.
        public byte[] GetTile(Models.TileMetaData metaData) {
            if (!isInitialized) {
                return null;
            }
            string relativePath = null;

            dbLock.EnterReadLock();
            try {
                if (dbConnection == null) {
                    return null;
                }

                Models.TileRecord record = dbConnection.Table<Models.TileRecord>().FirstOrDefault(r =>
                    r.zoom == metaData.zoom &&
                    r.tileX == metaData.tileX &&
                    r.tileY == metaData.tileY &&
                    r.mapType == metaData.mapType &&
                    r.provider == metaData.provider);

                if (record == null) {
                    if (_settings.debugMode) {
                        Debug.Log($"<color=orange>CACHE MISS</color>: {TileKey(metaData)}");
                    }
                    return null;
                }
                relativePath = record.imagePath;

            } catch (System.Exception e) {
                Debug.LogError($"[TileCache] GetTile DB query failed {TileKey(metaData)}: {e.Message}");
                return null;
            } finally {
                dbLock.ExitReadLock();
            }

            string fullPath = Path.Combine(_tileFolderPath, relativePath);
            if (!File.Exists(fullPath)) {
                Debug.LogWarning($"[TileCache] Metadata found but file missing: {fullPath}");
                DeleteMetadataRow(metaData);
                return null;
            }

            try {
                byte[] data = File.ReadAllBytes(fullPath);
                if (_settings.debugMode) {
                    Debug.Log($"<color=green>CACHE HIT</color>: {TileKey(metaData)}");
                }
                return data;

            } catch (System.Exception e) {
                Debug.LogError($"[TileCache] GetTile file read failed {fullPath}: {e.Message}");
                return null;
            }
        }

        /// @brief Persists a tile image to disk and records its metadata in SQLite.
        /// @param metaData Identifies the tile by provider, map type, zoom, X and Y.
        /// @param imageData Raw image bytes to persist (PNG or JPEG).
        /// @note Thread-safe. The file is written first; the DB row is inserted or
        ///       updated only after the file write succeeds, so the two are never
        ///       out of sync in the failure case.
        public void SetTile(Models.TileMetaData metaData, byte[] imageData) {
            if (!isInitialized || imageData == null) {
                return;
            }

            // Build a deterministic relative path for this tile.
            // e.g. "provider/mapType/zoom/x_y.jpg"
            string relativePath = BuildRelativePath(metaData);
            string fullPath = Path.Combine(_tileFolderPath, relativePath);

            try {
                string dir = Path.GetDirectoryName(fullPath);
                if (!Directory.Exists(dir)) {
                    Directory.CreateDirectory(dir);
                }

                File.WriteAllBytes(fullPath, imageData);
                if (_settings.debugMode) {
                    Debug.Log($"<color=cyan>FILE WRITTEN</color>: {relativePath}");
                }

            } catch (System.Exception e) {
                Debug.LogError($"[TileCache] SetTile file write failed {fullPath}: {e.Message}");
                return; // Do not update DB if the file didn't land on disk.
            }

            dbLock.EnterWriteLock();
            try {
                if (dbConnection == null) return;

                var existing = dbConnection.Table<Models.TileRecord>().FirstOrDefault(r =>
                    r.zoom == metaData.zoom &&
                    r.tileX == metaData.tileX &&
                    r.tileY == metaData.tileY &&
                    r.mapType == metaData.mapType &&
                    r.provider == metaData.provider);

                if (existing != null) {
                    existing.imagePath = relativePath;
                    dbConnection.Update(existing);
                    Debug.Log($"<color=yellow>METADATA UPDATED</color>: {TileKey(metaData)}");
                } else {
                    dbConnection.Insert(new Models.TileRecord {
                        zoom = metaData.zoom,
                        tileX = metaData.tileX,
                        tileY = metaData.tileY,
                        mapType = metaData.mapType,
                        provider = metaData.provider,
                        imagePath = relativePath
                    });

                    if (_settings.debugMode) {
                        Debug.Log($"<color=cyan>METADATA INSERTED</color>: {TileKey(metaData)}");
                    }
                }

            } catch (System.Exception e) {
                Debug.LogError($"[TileCache] SetTile DB write failed {TileKey(metaData)}: {e.Message}");
            } finally {
                dbLock.ExitWriteLock();
            }
        }

        /// @brief Deletes all cached tile files and removes every metadata row from
        ///        the database.
        /// @details Safe to call at startup when <c>Settings.startWithCleanDatabase</c>
        ///          is <c>true</c>.
        public void ClearCache() {
            // Delete all image files.
            try {
                if (Directory.Exists(_tileFolderPath)) {
                    Directory.Delete(_tileFolderPath, recursive: true);
                    Directory.CreateDirectory(_tileFolderPath);
                    if (_settings.debugMode) {
                        Debug.Log("[TileCache] Tile files deleted.");
                    }
                }
            } catch (System.Exception e) {
                Debug.LogError($"[TileCache] ClearCache file deletion failed: {e.Message}");
            }

            // Wipe the metadata table.
            dbLock.EnterWriteLock();
            try {
                if (!isInitialized || dbConnection == null) {
                    return;
                }
                dbConnection.DeleteAll<Models.TileRecord>();
                if (_settings.debugMode) {
                    Debug.Log("[TileCache] Metadata cleared.");
                }
            } catch (System.Exception e) {
                Debug.LogError($"[TileCache] ClearCache DB failed: {e.Message}");
            } finally {
                dbLock.ExitWriteLock();
            }
        }

        /// @brief Closes the SQLite connection gracefully on application quit.
        /// @details Attempts to acquire the write lock with a 1-second timeout.  If the
        ///          lock cannot be obtained the connection is closed anyway to avoid
        ///          resource leaks.
        public void Close() {
            const int timeoutMs = 1000;
            if (dbLock.TryEnterWriteLock(timeoutMs)) {
                try {
                    if (dbConnection != null) {
                        CloseConnection();

                        if (_settings.debugMode) {
                            Debug.Log("[TileCache] Connection closed.");
                        }
                    }
                } finally {
                    dbLock.ExitWriteLock();
                }
            } else {
                if (dbConnection != null) {
                    CloseConnection();
                    Debug.LogError("[TileCache] Could not acquire lock; forced close.");
                }
            }
        }

        /// @brief Builds the relative file path for a tile image under the tile cache folder.
        /// @details The path follows the pattern
        ///          <c>provider/mapType/zoom/tileX_tileY.jpg</c>.
        ///          Each path segment is sanitised via @ref SanitizePathSegment()
        ///          to strip characters that are illegal on common file systems.
        /// @param m Tile metadata whose fields are used to construct the path.
        /// @return A relative path string suitable for combining with @c _tileFolderPath.
        private static string BuildRelativePath(Models.TileMetaData m) {
            return Path.Combine(
                SanitizePathSegment(m.provider),
                SanitizePathSegment(m.mapType),
                m.zoom.ToString(),
                $"{m.tileX}_{m.tileY}.jpg");
        }

        /// @brief Replaces file-system–unsafe characters in a path segment with underscores.
        /// @details Converts forward slashes, backslashes, and colons to <c>'_'</c>.
        ///          Returns <c>"_"</c> for null or empty input so the resulting path
        ///          is always valid.
        /// @param segment Raw string value (e.g. a provider or map-type name).
        /// @return A sanitised string safe to use as a single path segment.
        private static string SanitizePathSegment(string segment) {
            return string.IsNullOrEmpty(segment)
                ? "_"
                : segment.Replace('/', '_').Replace('\\', '_').Replace(':', '_');
        }

        /// @brief Removes the SQLite metadata row for a tile whose image file no longer exists.
        /// @details Called by @ref GetTile() when the database record is found but the
        ///          corresponding file is missing, keeping the database consistent with
        ///          the file system. Acquires a write lock; any failure is swallowed
        ///          silently as this is a best-effort cleanup operation.
        /// @param metaData Identifies the orphaned tile to remove.
        private void DeleteMetadataRow(Models.TileMetaData metaData) {
            dbLock.EnterWriteLock();
            try {
                if (dbConnection == null) {
                    return;
                }
                var orphan = dbConnection.Table<Models.TileRecord>().FirstOrDefault(r =>
                    r.zoom == metaData.zoom &&
                    r.tileX == metaData.tileX &&
                    r.tileY == metaData.tileY &&
                    r.mapType == metaData.mapType &&
                    r.provider == metaData.provider);

                if (orphan != null) {
                    dbConnection.Delete(orphan);
                }

            } catch {
                /* best-effort */
            } finally {
                dbLock.ExitWriteLock();
            }
        }

        /// @brief Closes the SQLite connection and resets the initialisation state.
        /// @details Always call while holding the write lock. After this method returns
        ///          <c>dbConnection</c> is <c>null</c> and <c>isInitialized</c> is
        ///          <c>false</c>, preventing any further cache operations.
        private void CloseConnection() {
            dbConnection.Close();
            dbConnection = null;
            isInitialized = false;
        }

        /// @brief Formats a human-readable cache key string for log messages.
        /// @details Produces a <c>/</c>-separated string in the form
        ///          <c>provider/mapType/zoom/tileX/tileY</c>. Used exclusively
        ///          for diagnostic output; not stored in the database.
        /// @param m Tile metadata to format.
        /// @return A compact string identifying the tile, e.g. <c>"osm/road/14/8741/5493"</c>.
        private static string TileKey(Models.TileMetaData m) {
            return $"{m.provider}/{m.mapType}/{m.zoom}/{m.tileX}/{m.tileY}";
        }
    }
}

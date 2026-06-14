using System;
using System.Collections.Generic;
using System.Threading.Tasks;

using UnityEngine;
using UnityEngine.Networking;

/// @file DownloadManager.cs
/// @brief Priority-sorted, concurrent tile download queue with SQLite cache integration.

namespace GIS {
    /// @brief MonoBehaviour that manages prioritised asynchronous tile image downloads.
    ///
    /// @details Each @c Update tick, the manager picks the highest-priority pending request
    ///          and starts an async download if a slot is free (controlled by
    ///          @ref Settings.maximumConcurentDownloads).  Before hitting the network the
    ///          manager checks the @ref TileTextureManager SQLite cache; on a hit the tile
    ///          is served immediately without a network round-trip.  Successful downloads are
    ///          written back to the cache asynchronously.
    ///
    ///          Requests for the same URL are deduplicated: duplicate calls merge their
    ///          callbacks into the existing pending request rather than queuing a second download.
    public class DownloadManager : MonoBehaviour {
        /// @brief Number of downloads currently in progress.
        private int _activeDownloads = 0;

        private TileTextureManager _tileTextureManager = null;
        private Settings _settings = null;

        /// @brief Ordered list of requests waiting to be dispatched.
        private readonly List<TileRequest> requestQueue = new();

        /// @brief Map from URL to the corresponding in-flight or queued @ref TileRequest.
        /// @details Used to detect and merge duplicate requests before they start downloading.
        private readonly Dictionary<string, TileRequest> pendingRequests = new();

        /// @brief Describes a single tile image download, including its priority context and callbacks.
        public class TileRequest {
            /// @brief Tile metadata (zoom, X, Y, provider, map type) used for cache lookup.
            public Models.TileMetaData metaData;

            /// @brief Fully-expanded URL from which the tile will be downloaded.
            public string url;

            /// @brief Whether the owning chunk is currently inside the camera frustum.
            /// @details Invisible chunks are deprioritised in the queue.
            public bool isVisible;

            /// @brief Whether the tile request is beeing prefetch.
            public bool isPrefetch;

            /// @brief World-space centre position of the chunk, used to compute camera distance priority.
            public Vector3 worldPosition;

            /// @brief Called on the main thread when the tile image has been decoded.
            public Action<Texture2D> onComplete;

            /// @brief Called on the main thread when the download fails.
            public Action onError;

            /// @brief Computes a priority score for this request relative to a camera position.
            /// @details Lower score = higher priority.  Invisible and prefetch requests are
            ///          penalised so that visible, non-prefetch tiles are always served first.
            /// @param cameraPosition World-space position of the main camera.
            /// @return Floating-point priority score (lower is better).
            public float GetPriority(Vector3 cameraPosition) {
                float distance = Vector3.Distance(cameraPosition, worldPosition);
                float score = distance;

                if (!isVisible) {
                    score += 100000f; // Penalize invisible chunks
                }
                if (isPrefetch) {
                    score += 50000f;  // Prefetches happen after visible chunks
                }

                return score;
            }
        }

        /// @brief Stores references to shared subsystems.
        /// @param tileTextureManager The SQLite cache used to check for and store tiles.
        /// @param settings           Shared settings (e.g. maximum concurrent downloads).
        public void Init(TileTextureManager tileTextureManager, Settings settings) {
            _tileTextureManager = tileTextureManager;
            _settings = settings;
        }

        /// @brief Enqueues a tile request, or merges it with an existing pending request for the same URL.
        /// @details If a request for @p request.url is already pending the callbacks and visibility
        ///          flags from @p request are merged into it rather than creating a duplicate entry.
        /// @param request The tile request to enqueue or merge.
        public void RequestTile(TileRequest request) {
            if (pendingRequests.TryGetValue(request.url, out TileRequest existing)) {
                if (!request.isPrefetch) {
                    existing.isPrefetch = false;
                }

                if (request.isVisible) {
                    existing.isVisible = true;
                }

                if (request.onComplete != null) {
                    existing.onComplete += request.onComplete;
                }

                if (request.onError != null) {
                    existing.onError += request.onError;
                }
                return;
            }

            pendingRequests[request.url] = request;
            requestQueue.Add(request);
        }

        /// @brief Every frame: sort the queue by priority and dispatch the next request if a slot is free.
        private void Update() {
            if (requestQueue.Count > 0 && _activeDownloads < _settings.download.maximumConcurentDownloads) {
                Vector3 camPos = Camera.main != null ? Camera.main.transform.position : Vector3.zero;
                requestQueue.Sort((a, b) => a.GetPriority(camPos).CompareTo(b.GetPriority(camPos)));

                TileRequest nextRequest = requestQueue[0];
                requestQueue.RemoveAt(0);

                ProcessRequestAsync(nextRequest);
            }
        }

        /// @brief Resolves a single tile request: cache hit → texture, cache miss → network download.
        /// @details Checks the SQLite cache on a background thread first.  On a miss, issues a
        ///          @c UnityWebRequest and saves the result to the cache asynchronously once complete.
        /// @param request The tile request to process.
        private async void ProcessRequestAsync(TileRequest request) {
            ++_activeDownloads;
 
            try {
                byte[] dbData = await Task.Run(() =>
                    _tileTextureManager.GetTile(request.metaData)
                );
 
                if (dbData != null && dbData.Length > 0) {
                    if (_settings.debugMode) {
                        Debug.Log($"[DownloadManager] <color=green>Cache HIT</color> for Tile: {request.metaData.zoom}/{request.metaData.tileX}/{request.metaData.tileY}");
                    }
 
                    Texture2D texture = new(2, 2);
                    if (texture.LoadImage(dbData)) {
                        await Task.Yield();
                        request.onComplete?.Invoke(texture);
                        return;
                    }
                }
 
                Settings.DownloadSettings download = _settings.download;
                string finalUrl = Utils.URL.BuildUrl(request.url, download.apiKey);
                using UnityWebRequest uwr = UnityWebRequestTexture.GetTexture(finalUrl);
                uwr.SetRequestHeader("User-Agent", Utils.URL.BuildUserAgent(download.userAgent, download.contactEmail));
                // Header-based auth (URL-based is already baked into finalUrl)
                if (!string.IsNullOrEmpty(download.apiKey)) {
                    switch (download.apiKeyMethod) {
                        case Models.ApiKeyMethod.BearerHeader:
                            uwr.SetRequestHeader("Authorization", $"Bearer {download.apiKey}");
                            break;

                        case Models.ApiKeyMethod.CustomHeader:
                            uwr.SetRequestHeader("X-Api-Key", download.apiKey);
                            break;

                        // QueryParameter is already in finalUrl — nothing to do here
                    }
                }
                await SendWebRequestAsync(uwr);

                if (uwr.result != UnityWebRequest.Result.Success) {
                    Debug.LogError($"[DownloadManager] Error downloading {request.metaData.zoom}/{request.metaData.tileX}/{request.metaData.tileY}: {uwr.error}");
                    request.onError?.Invoke();
                } else {
                    if (_settings.debugMode) {
                        Debug.Log($"[DownloadManager] <color=cyan>Download SUCCESS</color> for Tile: {request.metaData.zoom}/{request.metaData.tileX}/{request.metaData.tileY}");
                    }

                    Texture2D texture = DownloadHandlerTexture.GetContent(uwr);
                    request.onComplete?.Invoke(texture);

                    byte[] rawBytes = uwr.downloadHandler.data;
                    await Task.Run(() => {
                        byte[] dataToSave = (rawBytes != null && rawBytes.Length > 0) ? rawBytes : texture.EncodeToPNG();
                        _tileTextureManager.SetTile(request.metaData, dataToSave);
                    });

                }
            } catch (Exception e) {
                Debug.LogError($"[DownloadManager] Unhandled exception for {request.metaData.zoom}/{request.metaData.tileX}/{request.metaData.tileY}: {e}");
                request.onError?.Invoke();
            } finally {
                FinishRequest(request.url);
            }
        }

        /// @brief Wraps @c UnityWebRequest.SendWebRequest in a @c Task for use with @c await.
        /// @param request The web request to send.
        /// @return A task that completes when the request finishes (success or failure).
        private Task<UnityWebRequest> SendWebRequestAsync(UnityWebRequest request) {
            var tcs = new TaskCompletionSource<UnityWebRequest>();
            request.SendWebRequest().completed += (op) => {
                tcs.SetResult(request);
            };
            return tcs.Task;
        }

        /// @brief Removes the completed request from the pending dictionary and decrements the active counter.
        /// @param url The URL of the request that has just finished.
        private void FinishRequest(string url) {
            pendingRequests.Remove(url);
            --_activeDownloads;
        }
    }
}

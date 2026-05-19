using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;

/// @file CameraMovement.cs
/// @brief Orbit camera controller for navigating the GIS planet globe.

/// @brief Orbital camera controller that lets the user rotate around and zoom in on the planet.
///
/// @details The controller provides three interaction modes driven by the mouse:
///  - **Left-button drag** — rotates the orbit point (latitude/longitude pan).
///  - **Right-button drag** — offsets the look direction within a clamped FOV window,
///    simulating a "look around" gesture; the offset springs back when the button is released.
///  - **Scroll wheel** — zooms the camera in and out.
///
/// Both sensitivity and zoom speed scale logarithmically with the current camera–planet distance
/// so that movement feels natural from orbital altitude down to ground level.
///
/// The minimum camera altitude is clamped to the terrain height at the current look position
/// plus @ref GIS.Settings.minAltitude, preventing the camera from clipping through the surface.
///
/// @note This class accesses @ref GIS.Planet private fields via reflection to avoid exposing
///       internal state in the public API.
[RequireComponent(typeof(Camera))]
public class MouseLookAround : MonoBehaviour {
    /// @brief The planet that the camera orbits.
    public GIS.Planet target;

    private Camera cam;

    /// @brief Shared planet settings accessed via reflection from @ref target.
    private GIS.Settings _settings = null;

    /// @brief Fraction of the camera FOV that the right-button look offset may reach in any direction.
    private readonly float fovMarginMultiplier = 0.5f;

    /// @brief Current radial distance from the planet centre (world units).
    private float currentRadius = 0f;

    /// @brief Maximum allowed radial distance (5× the initial radius).
    private float maxRadius = 0f;

    /// @brief Accumulated horizontal orbit angle (yaw around the world Y axis), in degrees.
    private float rotationX = 0f;

    /// @brief Accumulated vertical orbit angle (pitch), in degrees; clamped to [−89.9°, +89.9°].
    private float rotationY = 0f;

    /// @brief Horizontal look-around offset in degrees (right-button drag); springs to zero.
    private float localYaw = 0f;

    /// @brief Vertical look-around offset in degrees (right-button drag); springs to zero.
    private float localPitch = 0f;

    /// @brief Caches the camera component and reads initial settings from the target planet.
    private void Start() {
        cam = GetComponent<Camera>();
        Cursor.lockState = CursorLockMode.Locked;

        FieldInfo fieldInfo = typeof(GIS.Planet).GetField("_settings", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        if (fieldInfo != null) {
            _settings = fieldInfo.GetValue(target) as GIS.Settings;
        }

        Vector3 angles = transform.eulerAngles;
        rotationX = angles.y;
        rotationY = angles.x;

        if (target != null) {
            currentRadius = (float)_settings.radius * 2;
            maxRadius = currentRadius * 5;
        }
    }

    /// @brief Processes mouse input and updates the camera's position and orientation each frame.
    ///
    /// @details The update order is:
    ///  1. Read mouse delta and scroll input.
    ///  2. Compute logarithmically-scaled sensitivity and zoom speed.
    ///  3. Apply left-button drag to orbit angles.
    ///  4. Apply right-button drag to local look-around offset (or spring back).
    ///  5. Apply scroll to @ref currentRadius, clamped between terrain + @c minAltitude and @ref maxRadius.
    ///  6. Position the camera along the computed orbit direction.
    ///  7. Compose the final rotation from the orbit quaternion and the local offset.
    private void LateUpdate() {
        if (target == null) return;

        float baseRadius = (float)_settings.radius;
        Vector2 mouseDelta = Mouse.current.delta.ReadValue();
        float scroll = Mouse.current.scroll.ReadValue().y;

        // Logarithmic interpolation of sensitivity and zoom speed with altitude.
        float logMin = Mathf.Log(baseRadius);
        float logMax = Mathf.Log(maxRadius);
        float safeRadius = Mathf.Max(currentRadius, baseRadius);
        float logCurrent = Mathf.Log(safeRadius);
        float logFactor = Mathf.InverseLerp(logMin, logMax, logCurrent);

        float dynamicSensitivity = Mathf.Lerp(_settings.minSensitivity, _settings.maxSensitivity, logFactor);
        float dynamicZoomSpeed = Mathf.Lerp(_settings.minZoomSpeed, _settings.maxZoomSpeed, logFactor);

        // Left-button: orbit (pan the globe).
        if (Mouse.current.leftButton.isPressed) {
            rotationX += mouseDelta.x * dynamicSensitivity;
            rotationY -= mouseDelta.y * dynamicSensitivity;
            rotationY = Mathf.Clamp(rotationY, -89.9f, 89.9f);
        }

        // Right-button: look-around offset clamped to a fraction of the FOV.
        if (Mouse.current.rightButton.isPressed) {
            localYaw += mouseDelta.x * 0.175f;
            localPitch -= mouseDelta.y * 0.175f;

            float verticalLimit = cam.fieldOfView * fovMarginMultiplier;
            float horizontalLimit = cam.fieldOfView * cam.aspect * fovMarginMultiplier;

            localYaw = Mathf.Clamp(localYaw, -horizontalLimit, horizontalLimit);
            localPitch = Mathf.Clamp(localPitch, -verticalLimit, verticalLimit);
        } else {
            // Spring the look-around offset back to centre.
            localYaw = Mathf.Lerp(localYaw, 0, Time.deltaTime * 5f);
            localPitch = Mathf.Lerp(localPitch, 0, Time.deltaTime * 5f);
        }

        currentRadius -= scroll * dynamicZoomSpeed;

        // Compute the camera direction from the accumulated orbit angles.
        Quaternion orbitRotation = Quaternion.Euler(rotationY, rotationX, 0);
        Vector3 lookDir = orbitRotation * Vector3.back;

        // Sample terrain height at the current look position to enforce minimum altitude.
        GIS.Models.MapPoint point = new() {
            Lat = Mathf.Asin(Mathf.Clamp(lookDir.y, -1f, 1f)) * Mathf.Rad2Deg,
            Lon = Mathf.Atan2(lookDir.z, lookDir.x) * Mathf.Rad2Deg
        };
        float terrainHeight = 0;
        FieldInfo fieldInfo = typeof(GIS.Planet).GetField("_dataManager", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);

        if (fieldInfo != null) {
            GIS.DataManager dataManager = fieldInfo.GetValue(target) as GIS.DataManager;
            terrainHeight = dataManager.RasterDataManager.GlobalHeight(point) * (float)target.RadiusRatio;
        }

        float surfaceRadius = baseRadius + terrainHeight;
        currentRadius = Mathf.Clamp(currentRadius, surfaceRadius + _settings.minAltitude, maxRadius);

        // Place the camera and apply the composed rotation.
        transform.position = target.transform.position + (lookDir * currentRadius);

        Quaternion localRot = Quaternion.Euler(localPitch, localYaw, 0);
        transform.rotation = orbitRotation * localRot;
    }
}

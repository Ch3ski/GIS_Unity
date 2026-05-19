using OSGeo.GDAL;
using OSGeo.OGR;
using OSGeo.OSR;
using System.IO;
using UnityEngine;

namespace GIS {

    /// @brief Initialises GDAL/OGR drivers and the PROJ projection library on
    ///        application start-up.
    ///
    /// Attach this component to a persistent GameObject (e.g. a dedicated
    /// <em>GIS Manager</em> object) so that all geospatial subsystems are ready
    /// before any other script attempts to open raster/vector data or perform
    /// coordinate transformations.
    ///
    /// @details
    /// The initialisation is split into two independent steps:
    /// -# <b>GDAL / OGR</b> – registers all compiled-in raster and vector
    ///    format drivers via Gdal.AllRegister() and Ogr.RegisterAll().
    /// -# <b>PROJ</b> – points the PROJ library at the bundled datum and
    ///    projection grid files located under
    ///    <tt>Assets/StreamingAssets/proj/</tt>, ensuring that coordinate
    ///    reference system look-ups work correctly at runtime on all platforms.
    ///
    /// @note The PROJ search path must be set <em>before</em> any
    ///       SpatialReference or CoordinateTransformation object is created.
    ///       Awake() guarantees this ordering when the component is present in
    ///       the opening scene.
    ///
    /// @warning Removing or relocating the <tt>StreamingAssets/proj</tt>
    ///          directory will cause all CRS operations to fail silently or
    ///          throw at runtime.
    public class Setup : MonoBehaviour {

        /// @brief Unity lifecycle callback – runs before Start() on any
        ///        GameObject in the scene.
        ///
        /// Calls SetupGdal() and SetupProj() in order so that every geospatial
        /// API is fully configured by the time other Awake() / Start() methods
        /// execute.
        private void Awake() {
            SetupProj();
            SetupGdal();
        }

        /// @brief Registers all available GDAL raster drivers and OGR vector
        ///        drivers.
        ///
        /// Equivalent to calling the GDAL C API functions
        /// <tt>GDALAllRegister()</tt> and <tt>OGRRegisterAll()</tt>.  After
        /// this call, Dataset.Open() and DataSource.Open() can open any format
        /// that was compiled into the native GDAL library shipped with the
        /// project.
        ///
        /// @see OSGeo.GDAL.Gdal.AllRegister()
        /// @see OSGeo.OGR.Ogr.RegisterAll()
        private void SetupGdal() {
            Gdal.AllRegister();
            Ogr.RegisterAll();
        }

        /// @brief Configures the PROJ library search path to the bundled grid
        ///        and datum files inside <tt>StreamingAssets</tt>.
        ///
        /// @details
        /// The method performs the following steps:
        /// -# Builds an absolute path to
        ///    <tt>&lt;dataPath&gt;/StreamingAssets/proj</tt> using
        ///    Application.dataPath so the path is valid on every target
        ///    platform (Windows, macOS, Android, etc.).
        /// -# Sets the <tt>PROJ_LIB</tt> GDAL config option so that GDAL
        ///    internally can locate the PROJ resource files.
        /// -# Calls Osr.SetPROJSearchPath() which directly informs the
        ///    underlying PROJ C library of the search directory.
        /// -# Enables verbose PROJ debug output (level&nbsp;3) via the
        ///    <tt>PROJ_DEBUG</tt> config option to assist during development.
        ///    Consider disabling or reducing this level in production builds.
        /// -# Logs the resolved path to the Unity console for verification.
        ///
        /// @note Path.GetFullPath() is used to normalise any
        ///       platform-specific directory separators before the path is
        ///       handed to the native library.
        ///
        /// @see OSGeo.GDAL.Gdal.SetConfigOption(string, string)
        /// @see OSGeo.OSR.Osr.SetPROJSearchPath(string)
        private void SetupProj() {
            string projPath = Path.Combine(
                Application.dataPath,
                "StreamingAssets",
                "proj"
            );

            projPath = Path.GetFullPath(projPath);
            Gdal.SetConfigOption("PROJ_LIB", projPath);
            Osr.SetPROJSearchPath(projPath);
            Gdal.SetConfigOption("PROJ_DEBUG", "3");
            Debug.Log("PROJ_LIB = " + projPath);
        }
    }
}

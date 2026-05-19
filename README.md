# GIS Unity

![Version](https://img.shields.io/badge/version-1.0.0-blue.svg)
![Unity](https://img.shields.io/badge/unity-2021.3%2B-green.svg)
![GDAL](https://img.shields.io/badge/dependency-GDAL%203.x-orange.svg)

**GIS Unity** is a high-performance geographic information system (GIS) rendering engine framework designed specifically for the Unity game engine. It enables developers to visualize massive, real-world geospatial datasets—including satellite imagery, digital elevation models (DEM), and vector layers—on a planetary scale using an adaptive quad-tree level-of-detail (LoD) system.

---

## Documentation

For detailed API references, class hierarchies, please refer to the full project documentation:
**[View Documentation Here](docs/latex/refman.pdf)**

---

## Features

*   **Adaptive Quad-Tree Terrain**: Dynamic splitting and merging of terrain chunks based on camera proximity to optimize GPU performance.
*   **Multi-Source Raster Support**: Load imagery and elevation data from local files or web services (TMS/Web Mercator).
*   **High-Performance Vector Rendering**: Visualize points, lines, and polygons using GPU instancing and optimized mesh generation.
*   **GDAL/OGR Integration**: Powered by the industry-standard GDAL library for robust coordinate re-projection and support for dozens of file formats (GeoTIFF, Shapefile, GeoJSON, etc.).
*   **Smart Caching System**: Integrated SQLite-backed tile cache to reduce bandwidth and improve performance for web-based map layers.
*   **Professional Editor Tools**: Custom Unity Editor windows for managing data layers, configuring system settings, and inspecting tile metadata.

---

## Project Structure

The project is organized into modular subsystems:

```text
Assets/Scripts/
├── Camera/           # Navigation and orbital camera controls
├── GUI/              # Editor windows (Raster/Vector Managers, Global Settings)
├── Planet/
│   ├── Chunks/       # Quad-tree logic (GIS.Chunk, GIS.OverlayChunk)
│   ├── Data/         # Runtime data orchestration and managers
│   ├── Loaders/      # GDAL/OGR file parsing and re-projection logic
│   ├── Render/       # Mesh building and GPU draw call management
│   ├── Texture/      # Download manager and SQLite caching (GIS.DownloadManager)
│   ├── Models.cs     # Shared data structures (Layers, Tiles, Bounds)
│   ├── Planet.cs     # Main system entry point and lifecycle manager
│   ├── Settings.cs   # Global configuration (Radius, API keys, Folders)
│   └── Utils.cs      # Math, Projections (WGS-84), and GIS helper functions
└── StartUp/          # Driver initialization scripts (GDAL/PROJ setup)
```

---

## Requirements
Unity 2021.3 LTS or newer.  

GDAL Runtime: This project utilizes MaxRev.Gdal.Core. Ensure the native binaries for your target platform are included in your project.  

PROJ Data: Geographic transformation data must be located in Assets/StreamingAssets/proj

---

## Installation
 
Clone the repository into your Unity project's Assets directory.
 
**NuGet Dependencies**: This project uses the NuGet package manager for Unity. The following packages are required and should be restored automatically. If they are not, install them manually via the NuGet package manager:
 
| Package | Version |
|---|---|
| `LibTessDotNet` | 1.1.15 |
| `MaxRev.Gdal.Universal` | 3.12.0.427 |
 
**Unity Package Manager Dependencies**: The following package must be installed via the Unity Package Manager (UPM). If not installed automatically, add it manually through **Window → Package Manager**:
 
| Package | Version |
|---|---|
| `sqlite-net` | 1.3.2 |
 
Driver Initialization: Attach the `GdalSetup` and `ProjSetup` components to a GameObject in your initial scene to ensure drivers are loaded before the GIS engine starts.

---

## Getting Started
### Basic Setup
Add the GIS.Planet component to a new GameObject. This component serves as the "Global Controller" for the engine.

### Configure Settings
In the Inspector for GIS.Planet, you can define:

Planet Radius, Tile Provider: Input your URL template, LoD Sensitivity.

### Adding Layers
Use the GIS Tools top-level menu in Unity:

Raster Manager: Add localized raster data files for high-res imagery or terrain.

Vector Manager: Import vector data file. Configure styling (colors, line widths) per layer.
 
### Layer Configuration
 
Every layer — whether raster or vector — requires two base properties to be set before it will be loaded by the engine:
 
| Property | Description |
|---|---|
| **Name** | A identifier for the layer, used internally and displayed in the editor. |
| **Path** | The file system path to the data source (e.g. `Assets/GISData/roads.shp` or an absolute path). |
  
#### Raster Image Map
 
Used for data sources containing visual imagery (e.g. satellite photos, street maps, orthophotos).
 
| Property | Description |
|---|---|
| **Opacity** | Blending opacity of the imagery layer (0.0 = fully transparent, 1.0 = fully opaque). |
 
#### Raster Height Map
 
Used for data sources containing elevation data.
 
| Property | Description |
|---|---|
| **Height Multiplier** | Scalar applied to the raw elevation values from the source file. Use this to exaggerate or reduce terrain relief in world units. |
 
#### Point Layers
 
Used for data sources whose features are individual point locations (e.g. city markers, POIs).
 
| Property | Description |
|---|---|
| **Point Prefab** | The `GameObject` prefab instantiated at each point feature's coordinates. |
| **Material** | The `Material` used to render the generated point meshes, must have enabled GPU instancing. |
| **Scale** | Uniform scale factor applied to each spawned prefab instance. |
| **Surface Offset** | Vertical offset (in world units) applied above the terrain surface to avoid z-fighting. |
 
#### Line Layers
 
Used for data sources whose features are polylines (e.g. roads, rivers, borders).
 
| Property | Description |
|---|---|
| **Material** | The `Material` used to render the generated line meshes. |
| **Scale** | Width scale of the rendered line geometry. |
| **Surface Offset** | Vertical offset (in world units) applied above the terrain surface to avoid z-fighting. |
| **Line Interpolation** | Interpolation method applied along the line segments (e.g. linear, curved). Controls the smoothness of the rendered path. |
 
#### Polygon Layers
 
Used for data sources whose features are closed polygons (e.g. land use zones, building footprints, country borders).
 
| Property | Description |
|---|---|
| **Material** | The `Material` used to render the generated polygon meshes. |
| **Surface Offset** | Vertical offset (in world units) applied above the terrain surface to avoid z-fighting. |
| **Polygon Interpolation** | Interpolation method applied to polygon edges. Controls the smoothness of the tessellated boundary mesh. |

---

## License

This project is licensed under the MIT License.

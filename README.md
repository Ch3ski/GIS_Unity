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

## Requirements
Unity 2021.3 LTS or newer.  

GDAL Runtime: This project utilizes MaxRev.Gdal.Core. Ensure the native binaries for your target platform are included in your project.  

PROJ Data: Geographic transformation data must be located in Assets/StreamingAssets/proj

## Installation
Clone the repository into your Unity project's Assets directory.  

Verify Dependencies: Ensure LibTessDotNet and SQLite dependencies are present in your project.  

Driver Initialization: Attach the GdalSetup and ProjSetup components to a GameObject in your initial scene to ensure drivers are loaded before the GIS engine starts.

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

## License

This project is licensed under the MIT License.

# Changelog

All notable changes to Tritone are documented in this file. The format follows Keep a Changelog and package versions follow Semantic Versioning.

## [Unreleased]

### Added

- Feature Playground with 25 interactive feature scenes, a multilingual Hub and automatic Editor preparation.
- Editor content builds for a single bundle from explicit asset mappings.
- A Windows PlayMode runner that builds sample content in a temporary project and verifies each scene from the Hub.

### Changed

- Each feature scene shows localized controls, an expected outcome and a live result. The Hub keeps its position when switching languages or returning from a scene.
- Bundle registration validates the dependency graph once and caches load orders on demand. Update checks now read matching local files to detect corruption even when file sizes agree.
- Tween scheduling skips idle scans and removes completed handles without searching all owned tweens. Pool, audio and UI paths reuse more of their existing state.
- Table and network generation stage output as one batch, preserve unrelated files and report invalid input before publishing.

### Fixed

- Sample registration preserves host scene order and enabled flags.
- Demo bundles use an isolated output folder and recover from missing target settings or truncated files.
- English, Chinese and Japanese demo instructions now match automatic setup.
- Application startup, flow transitions and shutdown now release owned resources even when individual callbacks fail.
- Entity handles stay bound to their world. Timer replacement, listener removal and input dispatch keep consistent state during callbacks.
- Network sessions isolate reconnects, handshakes, pending requests and late transport completions.
- Window activation, asynchronous asset and scene loading, cancellation, save recovery and content rollback preserve ownership across failures.

## [0.2.0] - 2026-10-29

### Added

- Generated strongly typed UI prefab views with deterministic sorting preprocessing.
- Window-owned reusable items, single-instance panels, and nested composition lifetimes.
- Extensible table compilation with inferred schemas, directory discovery, transactional output, and CI fixtures.
- End-to-end package guides for generated UI composition and configuration-table authoring.

### Changed

- Table diagnostics now report precise inferred source locations, distinguish duplicate names from conflicting schemas, and process multiple source directories deterministically.

### Fixed

- Invalid UI item and panel prefabs now release their asset references immediately.
- Generated C# output no longer writes indentation to otherwise empty lines.

## [0.1.0] - 2026-07-21

### Added

- Pure C# application kernel with deterministic module lifecycle, services, scopes, flows, models, entities, events, timers, tweening, dispatching, and diagnostics.
- Unity adapters for bootstrap, assets, scenes, UI, input, audio, pooling, saves, settings, localization, and configuration tables.
- Network sessions with reconnect support, request-response routing, protocol descriptors, compatibility checks, and connection handshakes.
- Resources, AssetBundle, and Addressables providers with scoped ownership and shared asynchronous requests.
- Transactional remote content updates, dependency-aware AssetBundle loading, and editor content builds.
- Addressables remote catalog updates, dependency preloading, progress reporting, cancellation, and cache cleanup.
- Table and network message code generation.
- EditMode and PlayMode test suites plus Unity Package CI validation.

[Unreleased]: https://github.com/TristinOrg/Tritone/compare/v0.2.0...HEAD
[0.2.0]: https://github.com/TristinOrg/Tritone/compare/v0.1.0...v0.2.0
[0.1.0]: https://github.com/TristinOrg/Tritone/releases/tag/v0.1.0

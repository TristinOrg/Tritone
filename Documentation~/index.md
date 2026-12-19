# Tritone Framework

Tritone is a modular Unity framework whose Kernel remains independent of `UnityEngine`. Applications compose only the services they need through `GameApplicationBuilder`, and every module owns a deterministic scope that releases resources during shutdown.

## Requirements

- Unity 2022.3 or newer
- Addressables 1.21.21 or a compatible newer release

## Installation

In Unity Package Manager, choose **Add package from git URL** and enter:

```text
https://github.com/TristinOrg/Tritone.git
```

For a reproducible production project, append a release tag:

```text
https://github.com/TristinOrg/Tritone.git#v0.2.0
```

## Minimal setup

Create a `TritoneBootstrap` subclass and register the required modules:

```csharp
using Tritone.Dispatching;
using Tritone.Kernel;
using Tritone.Timing;
using Tritone.Unity;
using Tritone.Unity.Assets;

public sealed class GameBootstrap : TritoneBootstrap
{
    protected override void Configure(GameApplicationBuilder builder)
    {
        builder.UseMainThreadDispatcher();
        builder.UseAddressableAssets();
        builder.UseTimers();
        // Register your own modules here after their services.
    }
}
```

Attach the bootstrap to one object in the startup scene. It starts before normal behaviours, survives scene changes, forwards Unity update stages, and disposes the application when destroyed.

## Building one demo bundle

Use `ContentBuildPipeline.BuildSingleBundle(options, "demo")` in Editor code
when a tool needs only the assets mapped in `ContentBuildOptions.Assets`.
Supply at least one mapping and a dedicated output folder. The generated
manifest uses those public addresses. Project bundle assignments are preserved.
The Feature Playground uses this path for `ContentBuilds/AfterHours/Current`.

## Validation

The package contains EditMode tests and package-level PlayMode smoke tests. The repository CI also verifies manifest metadata, unique Unity GUIDs, matching `.meta` files, and the absence of `UnityEditor` references from runtime source.

See the repository [README](https://github.com/TristinOrg/Tritone#readme) for feature-specific examples and architecture details.

## Guides

- [UI authoring and composition](ui-authoring.md)
- [Configuration table authoring](table-authoring.md)

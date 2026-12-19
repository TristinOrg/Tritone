# Unity package tests

Open `.ci/TestProject` using the Editor version in its `ProjectSettings/ProjectVersion.txt`.
Run the package's EditMode or PlayMode suite in Unity Test Runner.

For sample tests, run `./.ci/Prepare-Sample.ps1` from the repository root before opening the test project. Then run the `AfterHours.Tests` namespace in EditMode. To prepare a separate Unity project, pass its path with `-ProjectPath`.

Make sample changes in `Samples~/AfterHours`. The test project's local sample, Addressables settings, screenshots, and content builds are generated for local testing. The preparation script protects an existing sample copy from being overwritten.

## Run the 25 feature scenes on Windows

Use PowerShell 7.4 or later, Node.js on `PATH` and an activated Unity Editor matching
`.ci/TestProject/ProjectSettings/ProjectVersion.txt`. Leave loopback ports 27831 and
27832 free. From the repository root, run the following command with your Editor path.

```powershell
./.ci/Run-SceneTests.ps1 -UnityPath 'C:\Program Files\Unity\Hub\Editor\2022.3.62f3\Editor\Unity.exe'
```

The runner creates a fresh temporary project using the local package and sample.
It isolates save data, registers the scenes, builds Addressables and local bundles,
and starts the sample relay and content host. The PlayMode suite exercises each
feature from the Hub, checks its result, resets it and returns to the Hub.

The command fails if Unity or a service fails, or if fewer than all 25 cases pass.
It stops its own services and removes the temporary project and test saves.
The printed `%TEMP%\TritoneSceneTests-<id>` folder retains `Setup.log`, `PlayMode.log`,
`PlayMode.xml` and both services' output and error logs for diagnosis.

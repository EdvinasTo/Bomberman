# Client performance benchmark

Run this from the repository root in an unlocked Windows desktop session. You need JDK 17 or later and the .NET 9 build and runtime components. The script starts its own local server on port 5000 and opens the game window. Leave that window focused during each run.

```powershell
powershell -NoProfile -File .\benchmarks\client\Measure-Client.ps1
```

The script builds the current source and runs the **Hard** arena three times by default. Each run starts a fresh server and client. It measures startup, waits five seconds, measures fifteen seconds with the player standing still, then measures twenty seconds of movement and one bomb. The runner verifies that the server sent the Hard arena and that the client received movement, bomb and explosion updates. The client readings include the small Swing probe that automates the test. The build is outside the measurement.

The script prints the output directory and saves `results.md`, `summary.csv`, and `runs.csv` there. The summary includes every completed run. Each run also has client and server logs and raw process and Java heap measurements. Results go in `benchmarks/client/target/results` by default, which Git ignores.

## Compare a change

Save a baseline before changing the code, then run again with that directory as the baseline. The new tables show the baseline value and the absolute change for each metric. CPU changes are shown in percentage points.

```powershell
# Before the change
powershell -NoProfile -File .\benchmarks\client\Measure-Client.ps1 -OutputDirectory .\benchmarks\client\target\results\before

# After the change
powershell -NoProfile -File .\benchmarks\client\Measure-Client.ps1 -Baseline .\benchmarks\client\target\results\before
```

For a quick run, use `-Runs 1`. For comparisons, use the same run count, JDK, .NET setup, and machine. Set `-JdkHome` if `JAVA_HOME` and `PATH` do not point to the JDK you want.

## Background activity

The script measures CPU and memory for the client process. Other applications can still compete for system resources. To reduce that variation, pause downloads and builds, leave the game window focused, and use the same Windows power mode for the baseline and comparison.

# Performance tools

## Baseline scripts (ORVEX 1.0, phase 01)

Results and method: `docs/custom/PERFORMANCE-1.0.md`. Run with nothing else building on the PC.

```powershell
# agent: isolated instance on port 18765, stops only what it started (about 25 min with the defaults)
powershell -ExecutionPolicy Bypass -File tools\perf\Measure-Agent.ps1 -AgentExe <published PhoneBoxAgent.exe> -OutDir <dir> -IgnoreSerial <tablet serial>
# optional attribution: dotnet tool install dotnet-counters --tool-path <dir>  (same for dotnet-trace), then add -DiagnosticsDir <dir>
# tablet: panel connected and screen on
powershell -ExecutionPolicy Bypass -File tools\perf\Measure-Tablet.ps1 -OutDir <dir> -Label usb -ColdStarts 5 -TraceSec 10
```

`Install-Candidate.ps1` (owner-run, with `-Rollback`) puts a candidate on the PC and tablet: see `docs/custom/VALIDATION-1.0.md`.

## Panel profiling on the tablet (Phase 03, read-only)

Attach to the panel's WebView of a **debug build** (`WebView.setWebContentsDebuggingEnabled(BuildConfig.DEBUG)`) through the
Chrome DevTools protocol. Nothing here changes the page, the app, the agent or any reverse mapping; the one change to the
shared ADB server is a temporary `forward` that you remove afterwards.

```powershell
$pid_ = adb -t <transport_id> shell pidof net.oxog.phonebox.deskpanel
adb -t <transport_id> forward tcp:39222 localabstract:webview_devtools_remote_$pid_
node tools/perf/tablet-metrics.mjs 12 10000   # layouts, style recalcs, task/script time and DOM nodes per 10 s
node tools/perf/tablet-network.mjs 30         # requests and their status codes (paths only, no bodies)
node tools/perf/tablet-hooks.mjs 20           # who rebuilds the DOM / sets timers / fetches (counts only; hooks are removed after)
adb -t <transport_id> forward --remove tcp:39222
```

Needs Node 22+ (global `WebSocket`). No session content is read or printed: the scripts count calls and sizes.
The desktop idle probe is `tools/ui-tests/perf-idle.js`.

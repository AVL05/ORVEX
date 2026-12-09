# Panel profiling on the tablet (Phase 03, read-only)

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

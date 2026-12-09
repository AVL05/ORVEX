// Which dashboard this build opens with: 'jarvis' is the built-in five-section dashboard (jarvis.js), 'custom' the pages
// designed in the agent's settings. tools/pages/build.py writes 'custom' into the web demo, so the demo and its tests keep
// the designed pages; a panel can still choose per device with ?dashboard=jarvis|custom or localStorage 'pb-dashboard'.
export const DASHBOARD = 'jarvis';

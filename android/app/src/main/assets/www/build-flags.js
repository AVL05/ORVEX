// Which dashboard this build opens with: 'orvex' is the built-in five-section dashboard (orvex.js), 'custom' the pages
// designed in the agent's settings. tools/pages/build.py writes 'custom' into the web demo, so the demo and its tests keep
// the designed pages; a panel can still choose per device with ?dashboard=orvex|custom or localStorage 'orvex-dashboard'.
export const DASHBOARD = 'orvex';

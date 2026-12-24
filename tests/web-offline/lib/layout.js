'use strict';
// EVERY CANVAS COORDINATE OF THE SUITE IS HERE. The app is one <canvas>, so the tests tap by
// position. The positions depend on the layout at this viewport: home screen order
// (CompositionRoot.Modules), tile heights, texts, fonts and the settings tabs. When one of those
// changes, take new screenshots (they are written to out/web-offline-shots/) and correct this file.

const viewport = { width: 390, height: 844 };

// Wheel distance from the top of the home screen at which the tiles below stand where listed.
const scrolls = { top: 0, middle: 600, bottom: 5000 };

const helpers = [
  ['Schaummittel', 'top', 153],
  ['Baustoffe im Brand', 'top', 246],
  ['Hydrantenkarte', 'top', 330],
  ['RTH-Landeplatz', 'top', 466],
  ['Sandsack', 'top', 550],
  ['Seilwinde', 'top', 634],
  ['Motorsäge', 'top', 718],
  ['Elektro', 'middle', 210],
  ['Gefahrgut-Erstmaßnahmen', 'middle', 355],
  ['Kennzeichnungen', 'middle', 456],
  ['TUIS', 'middle', 565],
  ['Strahlenschutz', 'middle', 657],
  ['Dekon-Platz', 'middle', 742],
  ['Stoppuhr', 'bottom', 442],
  ['Buchstabieralphabet', 'bottom', 526],
  ['ZMZ', 'bottom', 627],
  ['Dokumente', 'bottom', 727],
].map(([name, at, y]) => ({ name, scroll: at, tap: [195, y] }));

module.exports = {
  viewport,
  scrolls,
  helpers,
  back: [28, 30],
  // Title bar without the TEST button: "FwAssist" on the home screen, arrow and name on a page.
  titleBar: [0, 6, 320, 43],
  hydrantenTile: [195, 330],
  // Hydrantenkarte without a map: ZU DEN KARTENPAKETEN.
  toMapPacks: [195, 143],
  // Einstellungen, tab KARTEN.
  loadCatalog: [195, 267],
  downloadPack: [102, 381],
  loadRoads: [195, 487],
  // [left, top, right, bottom] of the map that no banner or button covers.
  mapArea: [0, 140, 320, 500],
};

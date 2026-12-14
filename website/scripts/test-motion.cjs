// Exercise motion preferences and visibility in the shipped script without a browser.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const root = path.resolve(__dirname, '..');
const read = file => fs.readFileSync(path.join(root, file), 'utf8');
const script = read('assets/site.js');
const css = read('assets/site.css');

for (const lang of ['en', 'ar']) {
  const home = read(lang + '/index.html');
  const flows = [...home.matchAll(/data-flow="([a-z]+)" style="([^"]+)"/g)];
  assert.equal(flows.length, 8 + 14);
  assert.equal((home.match(/class="gs-trace"/g) || []).length, 14);
  const timelines = new Map();
  for (const [, name, style] of flows) {
    assert.ok(css.includes('@keyframes gs-' + name + '{') || css.includes('@keyframes gs-' + name + ' {'));
    if (timelines.has(name)) assert.equal(style, timelines.get(name));
    timelines.set(name, style);
  }
  assert.equal(timelines.size, 15);
  assert.ok(!/[↗↖]/.test(home));
  assert.equal((home.match(/class="up-right"/g) || []).length, 9 + 14 + 4 + 3);
  assert.equal((home.match(/class="frame"/g) || []).length, 3);
  assert.match(home, /aria-controls="scene-ask" aria-pressed="true"/);
  assert.match(home, /class="btn btn-primary" href="demo\/"/);
  for (const theme of ['light','dark'])
    for (const screen of ['ask','workflow','audio'])
      assert.ok(fs.existsSync(path.join(root, 'assets/tour/' + screen + '-' + lang + '-' + theme + '.png')));
  assert.match(home, /id="theme"[^>]+data-theme-toggle/);
  for (const [route, steps] of [['demo', 4], ['start', 5]]) {
    const page = read(lang + '/' + route + '/index.html');
    assert.equal((page.match(/class="walk-panel"/g) || []).length, steps);
    assert.ok(page.includes('../../' + (lang === 'ar' ? 'en' : 'ar') + '/' + route + '/'));
  }
}

const preferences = new Map();
function boot(lang, reduce = false) {
  const classes = new Set();
  const classList = { add: name => classes.add(name), toggle: (name, active) => active ? classes.add(name) : classes.delete(name) };
  const mark = { classList };
  const events = {};
  const listen = (name, fn) => { events[name] = fn; };
  const media = { matches: reduce, addEventListener: listen };
  const control = { dataset: {pause:'pause', play:'play', reduced:'system'}, addEventListener: listen };
  const document = {
    documentElement: { classList, lang, dataset: {} }, addEventListener: listen,
    querySelector: selector => selector === '[data-tech-motion]' ? control : null,
    querySelectorAll: selector => selector === '[data-flow]' ? [mark] : [],
  };
  class IntersectionObserver {
    constructor(fn) { events.intersect = ratio => fn([{target:mark, isIntersecting:ratio > 0, intersectionRatio:ratio}]); }
    observe(item) { assert.equal(item, mark); }
  }
  vm.runInNewContext(script, {
    document, IntersectionObserver, location: {hash:''},
    window: { IntersectionObserver, matchMedia: () => media },
    localStorage: { getItem: k => preferences.get(k), setItem: (k,v) => preferences.set(k,v) },
  }, {timeout:1000});
  return {classes, events, media, control, document};
}

const home = boot('ar');
home.events.intersect(1);
assert.ok(home.classes.has('flowing'));
home.document.hidden = true;
home.events.visibilitychange();
assert.ok(!home.classes.has('flowing'));
home.document.hidden = false;
home.events.visibilitychange();
assert.ok(home.classes.has('flowing'));
home.events.intersect(0);
assert.ok(!home.classes.has('flowing'));
home.events.click();
assert.ok(home.classes.has('motion-paused'));
const next = boot('en');
assert.equal(next.control.textContent, 'play');
next.events.click();
assert.ok(!next.classes.has('motion-paused'));
next.media.matches = true;
next.events.change();
assert.ok(next.control.disabled && next.classes.has('motion-paused'));
assert.equal(next.control.textContent, 'system');
next.media.matches = false;
next.events.change();
assert.ok(!next.control.disabled && !next.classes.has('motion-paused'));
assert.ok(boot('ar', true).control.disabled);
console.log('PASS: shared timelines, diagonal arrows, visibility, pause across languages and device changes.');

// Run the demo and guided setup against the same generated pages.
require('./test-walk.cjs');

const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const { test } = require('node:test');

// Exercise the shipped controller with deferred image loads and a deterministic clock.
// Layout and actual image rendering are checked separately in the browser.
const html = fs.readFileSync(path.join(__dirname, '../preview/index.html'), 'utf8');
const source = html.slice(html.indexOf('      const spritePlayers ='), html.indexOf('      const formatCompanionText ='));
assert.ok(source.includes('loadSpriteSheet'), 'Locate the shipped animation controller');

function fixture() {
  function element(dataset = {}) {
    return { dataset, style: {}, attrs: {}, events: {},
      setAttribute(key, value) { this.attrs[key] = value; },
      addEventListener(key, fn) { this.events[key] = fn; }
    };
  }
  const play = element(), sheet = element(), poster = element();
  const modes = [element({ motion: 'idle' }), element({ motion: 'attack' })];
  const player = element({ character: 'caster', motion: 'idle', loaded: 'false' });
  player.querySelector = s => ({ '[data-sprite-play]': play, '[data-sprite-sheet]': sheet, '.inspector-sprite-poster': poster })[s];
  player.querySelectorAll = () => modes;
  const images = [], raf = [], events = {}, media = {};
  const document = { hidden: false, addEventListener: (k, fn) => { events[k] = fn; } };
  let observer, now = 10000;
  class Image { constructor() { images.push(this); } }
  class IntersectionObserver { constructor(fn) { observer = fn; } observe() {} }
  const context = {
    root: { querySelectorAll: () => [player] }, select: { value: 'ko' },
    copy: { ko: { playMotion: 'play', pauseMotion: 'pause', loadingMotion: 'loading', retryMotion: 'retry' } },
    window: { IntersectionObserver, matchMedia: () => ({ addEventListener: (k, fn) => { media[k] = fn; } }), requestAnimationFrame: fn => { raf.push(fn); return raf.length; } },
    Image, IntersectionObserver, document, performance: { now: () => now }
  };
  vm.runInNewContext(source, context);
  return { player, play, sheet, poster, images, document,
    click: () => play.events.click(),
    motion: name => modes.find(m => m.dataset.motion === name).events.click(),
    visibility: visible => observer([{ target: player, isIntersecting: visible }]),
    hide: () => { document.hidden = true; events.visibilitychange(); },
    reduce: () => media.change({ matches: true }),
    tick: elapsed => { now = 10000 + elapsed; assert.ok(raf.length); raf.shift()(now); }
  };
}

test('initial state is static and does not request an animation sheet', () => {
  const f = fixture();
  assert.equal(f.player.dataset.playing, 'false');
  assert.equal(f.images.length, 0);
});
test('explicit play loads the selected sheet and advances all eight frames', () => {
  const f = fixture(); f.click();
  assert.match(f.images[0].src, /caster-idle.webp$/);
  assert.equal(f.play.disabled, true);
  f.images[0].onload();
  assert.equal(f.player.dataset.playing, 'true');
  for (let i = 0; i < 8; i++) { f.tick(i * 200); assert.equal(f.player.dataset.frame, String(i)); }
  f.click();
  assert.equal(f.player.dataset.playing, 'false');
  assert.equal(f.player.dataset.frame, '7');
});
test('changing motion rejects the previous image even when it loads last', () => {
  const f = fixture(); f.click(); const old = f.images[0];
  f.motion('attack'); f.click(); const current = f.images[1];
  current.onload(); old.onload();
  assert.match(f.sheet.style.backgroundImage, /caster-attack.webp/);
  assert.equal(f.player.dataset.motion, 'attack');
  assert.equal(f.player.dataset.playing, 'true');
});
test('changing motion without pressing play keeps the new poster static', () => {
  const f = fixture(); f.click(); f.motion('attack'); f.images[0].onload();
  assert.equal(f.player.dataset.loaded, 'false');
  assert.equal(f.player.dataset.playing, 'false');
  assert.match(f.poster.src, /caster-attack-poster.webp$/);
});
test('leaving the viewport cancels pending playback and does not auto-resume', () => {
  const f = fixture(); f.click(); f.visibility(false); f.images[0].onload(); f.visibility(true);
  assert.equal(f.player.dataset.playing, 'false');
  assert.equal(f.player.dataset.loading, 'false');
  assert.equal(f.player.dataset.loaded, 'false');
});
test('a hidden document cancels a late image load', () => {
  const f = fixture(); f.click(); f.hide(); f.images[0].onload();
  assert.equal(f.player.dataset.playing, 'false');
  assert.equal(f.player.dataset.loading, 'false');
});
test('enabling reduced motion cancels pending and active playback', () => {
  const f = fixture(); f.click(); f.reduce(); f.images[0].onload();
  assert.equal(f.player.dataset.playing, 'false');
  f.click(); f.images[1].onload(); f.reduce();
  assert.equal(f.player.dataset.playing, 'false');
});
test('load failure preserves the poster and allows retry', () => {
  const f = fixture(); f.click(); f.images[0].onerror();
  assert.equal(f.player.dataset.loaded, 'false');
  assert.equal(f.player.dataset.playing, 'false');
  assert.equal(f.play.disabled, false);
  assert.equal(f.player.dataset.error, 'true');
  f.click(); f.images[1].onload();
  assert.equal(f.player.dataset.error, 'false');
  assert.equal(f.player.dataset.playing, 'true');
});
test('a stale failure cannot stop a successfully loaded new motion', () => {
  const f = fixture(); f.click(); f.motion('attack'); f.click();
  f.images[1].onload(); f.images[0].onerror();
  assert.equal(f.player.dataset.playing, 'true');
  assert.equal(f.player.dataset.error, 'false');
});
test('switching away from a failed motion restores the play label', () => {
  const f = fixture(); f.click(); f.images[0].onerror(); f.motion('attack');
  assert.equal(f.play.textContent, 'play');
  assert.equal(f.player.dataset.error, 'false');
});

test('short cycles stay on row one and wrap at their Unity durations', () => {
  for (const [name, motion, ms] of [['attacker','idle',767], ['attacker','attack',517], ['crow','idle',517], ['attacker','brace',517], ['caster','fireball',517]]) {
    const f = fixture();
    f.player.dataset.character = name;
    f.player.dataset.motion = motion;
    f.click();
    f.images[0].onload();
    for (let frame = 0; frame <= 4; frame++) {
      f.tick(Math.ceil(frame * ms / 4));
      assert.equal(f.player.dataset.frame, String(frame % 4));
      assert.match(f.sheet.style.backgroundPosition, / 0%$/);
    }
  }
});

test('enemy release and hold use the original nonuniform key times', () => {
  for (const name of ['goblin', 'raider']) {
    const f = fixture();
    f.player.dataset.character = name;
    f.player.dataset.motion = 'ranged';
    f.click();
    assert.match(f.images[0].src, new RegExp(name + '-ranged.webp$'));
    f.images[0].onload();
    for (const [ms, frame] of [[141,0],[142,1],[223,1],[224,2],[306,3],[516,3],[517,0]]) {
      f.tick(ms);
      assert.equal(f.player.dataset.frame, String(frame));
    }
  }
});

test('all Reaper previews reach pose eight and wrap without spilling into a third row', () => {
  for (const [motion, ms] of Object.entries({idle:1600, swing:1000, summon:1350, teleport:650, harvest:1000})) {
    const f = fixture();
    f.player.dataset.character = 'reaper';
    f.player.dataset.motion = motion;
    f.click(); f.images[0].onload();
    f.tick(ms - 1);
    assert.equal(f.sheet.style.backgroundPosition, '100% 100%');
    f.tick(ms);
    assert.equal(f.sheet.style.backgroundPosition, '0% 0%');
  }
});

test('all shipped animation files match their manifest and expose both sheet and poster', () => {
  const manifest = JSON.parse(fs.readFileSync(path.join(__dirname, '../animation-assets.json'), 'utf8'));
  const crypto = require('node:crypto');
  const names = new Set();
  for (const item of manifest.items) {
    assert.equal(item.frame_count, item.grid[0] * item.grid[1]);
    assert.equal(names.has(item.sheet), false);
    names.add(item.sheet);
    for (const type of ['sheet', 'poster']) {
      const data = fs.readFileSync(path.join(__dirname, '../preview', item[type]));
      assert.equal(data.byteLength, item[type + '_bytes']);
      const expected = item[type + '_sha256'];
      assert.equal(crypto.createHash('sha256').update(data).digest('hex'), expected);
    }
  }
  assert.equal(names.size, 24);
});

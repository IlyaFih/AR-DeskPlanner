'use strict';

const { test } = require('node:test');
const assert = require('node:assert/strict');
require('../web/layout.js');
const { create, validate, serialize, parse, pick } = globalThis.DeskLayout;

test('Начальное расположение корректно и не зависит от предыдущего запуска', () => {
  const first = create();
  first.items.mouse.x = 0;
  assert.equal(create().items.mouse.x, 0.25);
  assert.deepEqual(validate(create()), { ok: true, errors: [], gap: 7.5 });
});

test('Замена экрана 24 → 27 → 32 дюйма и перенос на 4 см влево', () => {
  const state = create();
  assert.equal(validate(state).gap, 7.5);
  state.size = 27;
  assert.deepEqual(validate(state), { ok: true, errors: [], gap: 4 });
  state.size = 32;
  assert.deepEqual(validate(state), {
    ok: false, gap: -1.5,
    errors: [{ kind: 'overlap', ids: ['monitor', 'pc'], cm: 1.5 }]
  });
  state.items.monitor.x -= 0.04;
  assert.deepEqual(validate(state), { ok: true, errors: [], gap: 2.5 });
});

test('Касание разрешено, пересечение даже на 0,1 мм обнаруживается', () => {
  const state = create();
  state.size = 32;
  state.items.monitor.x = -0.015;
  assert.deepEqual(validate(state), { ok: true, errors: [], gap: 0 });
  state.items.monitor.x += 0.0001;
  assert.equal(validate(state).gap, -0.01);
  assert.equal(validate(state).ok, false);
});

test('За край может свисать дисплей, но не опора', () => {
  const state = create();
  state.items.monitor.x = -0.48;
  assert.equal(validate(state).ok, true);
  state.items.monitor.x -= 0.01;
  assert.deepEqual(validate(state).errors, [{ kind: 'edge', ids: ['monitor'], cm: 1 }]);
  state.items.monitor.x = 0;
  state.items.monitor.z = -0.21;
  assert.equal(validate(state).ok, true);
  state.size = 27;
  assert.deepEqual(validate(state).errors, [{ kind: 'edge', ids: ['monitor'], cm: 2 }]);
});

test('При повороте клавиатуры опора выступает за переднюю кромку на 8 см', () => {
  const state = create();
  state.items.keyboard.a = Math.PI / 2;
  assert.ok(validate(state).errors.some(e =>
    e.kind === 'edge' && e.ids[0] === 'keyboard' && e.cm === 8));
});

test('Проверяются объёмы по высоте и разворот дисплея', () => {
  const state = create();
  state.items.monitor.a = Math.PI / 2;
  // The keyboard is under the display but does not touch the stand.
  assert.equal(validate(state).ok, true);
  state.items.pc = { x: 0, z: 0.25, a: Math.PI / 2 };
  // The back edge of the PC at z=0.14 intersects the display ending at z=0.155.
  assert.equal(validate(state).gap, -1.5);
  assert.ok(validate(state).errors.some(e => e.kind === 'overlap' && e.ids.join() === 'monitor,pc'));
});

test('SAT отличает разнесённые диагональные опоры от пересекающихся', () => {
  const state = create();
  // Rectangles with overlapping axis-aligned bounds and a 1 cm gap along local Z.
  const a = Math.PI / 4;
  state.items.monitor = { x: -0.18, z: -0.09, a };
  const move = d => {
    state.items.keyboard = { x: -0.18 + d * Math.sin(a), z: -0.09 + d * Math.cos(a), a };
    return validate(state).errors.filter(e => e.kind === 'overlap' && e.ids.join() === 'monitor,keyboard');
  };
  assert.deepEqual(move(0.175), []);
  assert.deepEqual(move(0.155), [{ kind: 'overlap', ids: ['monitor', 'keyboard'], cm: 1 }]);
});

test('Зона мыши учитывает край, клавиатуру и ПК независимо от корпуса мыши', () => {
  const state = create();
  state.items.mouse.z = 0.21;
  assert.deepEqual(validate(state).errors, [{ kind: 'zone', ids: ['mouse'], cm: 1 }]);
  state.items.mouse.z = 0.16;
  state.items.mouse.x = 0.26;
  assert.deepEqual(validate(state).errors, [{ kind: 'zone', ids: ['mouse', 'pc'], cm: 1 }]);
  state.items.mouse.x = 0.23;
  assert.deepEqual(validate(state).errors, [{ kind: 'zone', ids: ['mouse', 'keyboard'], cm: 1 }]);
  state.items.mouse.x = 0.24;
  state.items.mouse.a = Math.PI / 4;
  assert.equal(validate(state).ok, true);
});

test('Восстанавливаются размер, отделка, все координаты и углы', () => {
  const state = create();
  state.size = 27;
  state.finish = 2;
  state.yaw = 2.6;
  state.items.monitor.a = -0.12;
  const saved = serialize(state);
  assert.deepEqual(parse(saved), state);
  state.items.pc.x = 1;
  assert.equal(parse(saved).items.pc.x, 0.46);
});

test('Ошибки размещения блокируют запись и чтение', () => {
  const state = create();
  state.size = 32;
  assert.throws(() => serialize(state), RangeError);
  assert.throws(() => parse(JSON.stringify(state)), RangeError);
  state.size = 24;
  state.items.keyboard.x = -0.06;
  assert.throws(() => serialize(state), RangeError);
});

test('Некорректный JSON, пропуски и неверные типы данных отклоняются', () => {
  assert.throws(() => parse('{'), SyntaxError);
  for (const edit of [
    s => { delete s.items.pc; },
    s => { s.size = '24'; },
    s => { s.size = 29; },
    s => { s.finish = -1; },
    s => { s.yaw = Infinity; },
    s => { s.items.mouse.a = NaN; },
    s => { s.items.monitor.z = null; }
  ]) {
    const state = create();
    edit(state);
    assert.throws(() => serialize(state), TypeError);
    assert.throws(() => parse(JSON.stringify(state)), TypeError);
  }
});

test('Луч выбирает предметы, не реагирует на пустую зону мыши и стол', () => {
  const state = create();
  for (const [id, item] of Object.entries(state.items)) {
    assert.equal(pick(state, [item.x, 1, item.z], [0, -2, 0]), id);
  }
  assert.equal(pick(state, [0.18, 1, 0.16], [0, -1, 0]), null);
  assert.equal(pick(state, [0, 1, 0.28], [0, -1, 0]), null);
  assert.equal(pick(state, [0, 1, -0.12], [0, 1, 0]), null);
  assert.equal(pick(state, [0, 0.25, -0.12], [0, 0, 0]), null);
});

test('При нескольких попаданиях выбирается ближайший предмет на луче', () => {
  const state = create();
  assert.equal(pick(state, [0.8, 0.2, -0.12], [-1, 0, 0]), 'pc');
  assert.equal(pick(state, [-0.8, 0.2, -0.12], [1, 0, 0]), 'monitor');
  assert.equal(pick(state, [0.8, 0.01, 0.16], [-1, 0, 0]), 'pc');
});

test('Локальные оси и размер экрана учитываются при выборе лучом', () => {
  const state = create();
  const down = new Float32Array([0, -1, 0]);
  assert.equal(pick(state, [0.29, 1, -0.12], down), null);
  state.size = 27;
  assert.equal(pick(state, [0.29, 1, -0.12], down), 'monitor');
  state.items.monitor.a = Math.PI / 4;
  assert.equal(pick(state, [-0.20, 1, 0.08], down), 'monitor');
  assert.equal(pick(state, [0.20, 1, 0.08], down), null);
  assert.equal(pick(state, [0, 0.075, 0.4], [0, 0, -1]), 'monitor');
  assert.equal(pick(state, [0.08, 0.075, 0.4], [0, 0, -1]), null);
});

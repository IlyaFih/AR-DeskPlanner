// Coordinates in metres relative to the centre of the desk top. +Y is up, +Z faces the user.
// The caller transforms the picking ray into this frame (including the desk's yaw).
(function () {
  'use strict';

  const ids = ['monitor', 'pc', 'keyboard', 'mouse'];
  const widths = { 24: 0.55, 27: 0.62, 32: 0.73 };
  const baseDepths = { 24: 0.18, 27: 0.22, 32: 0.24 };
  const EPS = 1e-9; // shared boundaries are allowed
  const X = [1, 0], Z = [0, 1];

  function create() {
    return {
      size: 24, finish: 0, yaw: 0,
      items: {
        monitor: { x: 0, z: -0.12, a: 0 },
        pc: { x: 0.46, z: 0, a: 0 },
        keyboard: { x: -0.08, z: 0.16, a: 0 },
        mouse: { x: 0.25, z: 0.16, a: 0 }
      }
    };
  }

  // Only persist the layout. No transient UI state, camera data or AR anchors.
  function snapshot(state) {
    if (!state || ![24, 27, 32].includes(state.size) ||
        ![0, 1, 2].includes(state.finish) || !Number.isFinite(state.yaw) || !state.items) {
      throw new TypeError('Неверные параметры рабочего места');
    }
    const items = {};
    for (const id of ids) {
      const item = state.items[id];
      if (!item || ![item.x, item.z, item.a].every(Number.isFinite)) {
        throw new TypeError('Неверное положение предмета: ' + id);
      }
      items[id] = { x: item.x, z: item.z, a: item.a };
    }
    const copy = { size: state.size, finish: state.finish, yaw: state.yaw, items };
    if (!validate(copy).ok) throw new RangeError('В расстановке есть конфликты');
    return copy;
  }

  function serialize(state) { return JSON.stringify(snapshot(state)); }
  function parse(str) { return snapshot(JSON.parse(str)); }

  function box({ x, z, a }, width, depth, height, bottom = 0) {
    const c = Math.cos(a), s = Math.sin(a);
    return {
      x, z, u: [c, -s], v: [s, c],
      w: width / 2, d: depth / 2, bottom, top: bottom + height
    };
  }

  // The first box of each object is its support on the desk.
  function solids({ size, items }) {
    const w = widths[size];
    return {
      monitor: [
        box(items.monitor, 0.24, baseDepths[size], 0.018),
        box(items.monitor, 0.04, 0.04, 0.087, 0.018),
        box(items.monitor, w, 0.036, w * 0.5625, 0.105)
      ],
      pc: [box(items.pc, 0.22, 0.44, 0.45)],
      keyboard: [box(items.keyboard, 0.44, 0.15, 0.032)],
      mouse: [box(items.mouse, 0.068, 0.115, 0.04)]
    };
  }

  function projection(x, z, axis) { return x * axis[0] + z * axis[1]; }
  function radius(b, axis) {
    return b.w * Math.abs(projection(b.u[0], b.u[1], axis)) +
           b.d * Math.abs(projection(b.v[0], b.v[1], axis));
  }

  function overhang(b) {
    return Math.max(Math.abs(b.x) + radius(b, X) - 0.60,
                    Math.abs(b.z) + radius(b, Z) - 0.30);
  }

  // Separating-axis test for boxes with a common vertical axis. The result is a
  // horizontal clearance to the most separating axis. For diagonal separation
  // it is a lower bound on the Euclidean distance, not a corner-to-corner length.
  function separation(a, b) {
    if (a.bottom >= b.top - EPS || b.bottom >= a.top - EPS) return Infinity;
    let gap = -Infinity;
    for (const axis of [a.u, a.v, b.u, b.v]) {
      const distance = Math.abs(projection(b.x - a.x, b.z - a.z, axis));
      gap = Math.max(gap, distance - radius(a, axis) - radius(b, axis));
    }
    return gap;
  }

  function minGap(left, right) {
    let gap = Infinity;
    for (const a of left) for (const b of right) gap = Math.min(gap, separation(a, b));
    return gap;
  }

  function cm(metres) {
    return Math.abs(metres) <= EPS ? 0 : Math.round(metres * 1e8) / 1e6;
  }

  function validate(state) {
    const parts = solids(state);
    const errors = [];
    let gap;
    for (let i = 0; i < ids.length; ++i) {
      const id = ids[i];
      const outside = overhang(parts[id][0]);
      if (outside > EPS) errors.push({ kind: 'edge', ids: [id], cm: cm(outside) });
      for (let j = i + 1; j < ids.length; ++j) {
        const other = ids[j];
        const distance = minGap(parts[id], parts[other]);
        if (id === 'monitor' && other === 'pc') gap = cm(distance);
        if (distance < -EPS) {
          errors.push({ kind: 'overlap', ids: [id, other], cm: cm(-distance) });
        }
      }
    }

    // The mouse needs room to slide on the desk, even when its own body fits.
    const zone = box({ ...state.items.mouse, a: 0 }, 0.20, 0.20, 0.04);
    const outside = overhang(zone);
    if (outside > EPS) errors.push({ kind: 'zone', ids: ['mouse'], cm: cm(outside) });
    for (const id of ids) {
      if (id === 'mouse') continue;
      const distance = minGap([zone], parts[id]);
      if (distance < -EPS) errors.push({ kind: 'zone', ids: ['mouse', id], cm: cm(-distance) });
    }
    return { ok: errors.length === 0, errors, gap };
  }

  // Ray vs. an oriented box: project into its local frame, then intersect slabs.
  function hit(box, origin, dir) {
    const x = origin[0] - box.x, z = origin[2] - box.z;
    const p = [projection(x, z, box.u), origin[1], projection(x, z, box.v)];
    const d = [projection(dir[0], dir[2], box.u), dir[1], projection(dir[0], dir[2], box.v)];
    const lo = [-box.w, box.bottom, -box.d], hi = [box.w, box.top, box.d];
    let near = 0, far = Infinity;
    for (let i = 0; i < 3; ++i) {
      if (Math.abs(d[i]) < EPS) {
        if (p[i] < lo[i] - EPS || p[i] > hi[i] + EPS) return Infinity;
        continue;
      }
      const t0 = (lo[i] - p[i]) / d[i], t1 = (hi[i] - p[i]) / d[i];
      near = Math.max(near, Math.min(t0, t1));
      far = Math.min(far, Math.max(t0, t1));
      if (near > far + EPS) return Infinity;
    }
    return near;
  }

  function pick(state, origin, dir) {
    if (!origin || !dir || origin.length !== 3 || dir.length !== 3 ||
        !origin.every(Number.isFinite) || !dir.every(Number.isFinite)) return null;
    const length = Math.hypot(...dir);
    if (!length) return null;
    const unit = [dir[0] / length, dir[1] / length, dir[2] / length];
    let nearest = Infinity, result = null;
    const parts = solids(state);
    for (const id of ids) {
      for (const part of parts[id]) {
        const t = hit(part, origin, unit);
        if (t < nearest) {
          nearest = t;
          result = id;
        }
      }
    }
    return result;
  }

  globalThis.DeskLayout = Object.freeze({ create, validate, serialize, parse, pick });
})();

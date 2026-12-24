// Bộ đồ dùng chung cho mọi bản đồ văn phòng (design-system.md 6h): nền dịu / tối / đường phố / vệ tinh, nhãn có đường dẫn tự né nhau,
// khung ngắm chỗ đang xem, thanh tua thời gian. Nền dịu và nền tối là cùng một bản đồ đường phố, đổi màu bằng CSS nên không cần thêm nguồn hay khóa nào.
(() => {
  if (window.bsMap || typeof L === 'undefined') return;
  const calm = matchMedia('(prefers-reduced-motion: reduce)').matches;
  const KEY = 'bs-map-base';
  const esc = (t) => String(t ?? '').replace(/[&<>"']/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
  const BASES = [['diu', 'Nền dịu', 'Số liệu nổi rõ nhất'], ['toi', 'Nền tối', 'Hợp phòng ít sáng, trình chiếu'], ['duong', 'Đường phố', 'Đủ màu, dễ tìm đường'], ['vetinh', 'Vệ tinh', 'Ảnh chụp thật']];
  const saved = () => { try { return localStorage.getItem(KEY); } catch { return null; } };

  // Thẻ gợi ý khi rê chuột luôn xem trọn được: không bị khung bản đồ cắt, không nằm dưới các thanh nổi
  // (nút phóng to, đổi nền, thanh tua, hàng lọc, bảng khu vực). Sau khi Leaflet đặt chỗ, đo thẻ thật; thử bốn phía,
  // mỗi phía thử thêm chỗ né sát cạnh từng vật cản; chọn chỗ ít bị cắt và bị che nhất. Không che chính quân cờ.
  const shown = (e) => { const s = getComputedStyle(e); return s.display !== 'none' && s.visibility !== 'hidden' && e.offsetWidth > 0; };
  const blockers = (c) => {
    const own = [...c.querySelectorAll('.leaflet-control, .bm-tl')];
    const wrap = c.parentElement, near = wrap ? [...wrap.querySelectorAll('*')].filter((e) => !c.contains(e) && !e.contains(c) && /absolute|fixed/.test(getComputedStyle(e).position)) : [];
    return [...own, ...near.filter((e) => !near.some((o) => o !== e && o.contains(e)))].filter(shown).map((e) => e.getBoundingClientRect());
  };
  const area = (a, b) => Math.max(0, Math.min(a.right, b.right) - Math.max(a.left, b.left)) * Math.max(0, Math.min(a.bottom, b.bottom) - Math.max(a.top, b.top));
  const place = L.Tooltip.prototype._setPosition;
  L.Tooltip.prototype._setPosition = function (pos) {
    const o = this.options, map = this._map, el = this._container;
    if (o.permanent || !map || !el || o.direction === 'center') return place.call(this, pos);
    const want = (o.bsWant ??= o.direction === 'auto' ? 'top' : o.direction), base = (o.bsOff ??= L.point(o.offset));
    const pad = 8, c = map.getContainer(), box = c.getBoundingClientRect(), src = this._source?.getElement?.()?.getBoundingClientRect(), obs = blockers(c);
    const at = (dir, dx, dy, moved) => { o.direction = dir; o.offset = base.add([dx, dy]); el.classList.toggle('tip-moved', moved); place.call(this, pos); return el.getBoundingClientRect(); };
    const cost = (r) => (Math.max(0, box.top + pad - r.top) + Math.max(0, r.bottom - box.bottom + pad) + Math.max(0, box.left + pad - r.left) + Math.max(0, r.right - box.right + pad)) * 1000
      + obs.reduce((s, b) => s + area(r, b), 0) + (src ? area(r, src) * 4 : 0);
    let best = null;
    for (const dir of [...new Set([want, { top: 'bottom', bottom: 'top', left: 'right', right: 'left' }[want] || 'bottom', 'right', 'left'])]) {
      const vert = dir === 'top' || dir === 'bottom';
      let r = at(dir, 0, 0, false), dy0 = 0;
      // Phía trên / dưới: đẩy thẻ qua hẳn hình quân cờ
      if (dir === 'bottom' && src && r.top < src.bottom + 4) dy0 = src.bottom + 4 - r.top;
      if (dir === 'top' && src && r.bottom > src.top - 4) dy0 = src.top - 4 - r.bottom;
      if (dy0) r = at(dir, 0, dy0, false);
      // Các chỗ trượt theo trục còn lại: vào trong khung, và né sát cạnh từng vật cản
      const lo = vert ? box.left + pad - r.left : box.top + pad - r.top, hi = vert ? box.right - pad - r.right : box.bottom - pad - r.bottom;
      const shifts = [0, Math.max(lo, Math.min(hi, 0)), lo];
      for (const b of obs) shifts.push(vert ? b.right + pad - r.left : b.bottom + pad - r.top, vert ? b.left - pad - r.right : b.top - pad - r.bottom);
      for (const s of new Set(shifts.map(Math.round))) {
        if (lo <= hi ? s < lo - 1 || s > hi + 1 : s !== Math.round(lo)) continue; // thẻ to hơn khung: canh mép đầu
        const dx = vert ? s : 0, dy = dy0 + (vert ? 0 : s), w = { left: r.left + dx, right: r.right + dx, top: r.top + (dy - dy0), bottom: r.bottom + (dy - dy0) };
        const k = cost(w) + Math.abs(s) * 0.5; // trượt ít thì thẻ gần quân cờ hơn
        if (!best || k < best.k) best = { dir, dx, dy, moved: s !== 0, k };
      }
    }
    if (best) at(best.dir, best.dx, best.dy, best.moved); else at(want, 0, 0, false);
  };

  function create(box, o = {}) {
    window.bsMapFit?.();
    const map = L.map(box, { scrollWheelZoom: true, maxZoom: 19, ...o.map }).setView(o.center || [21.6, 106.3], o.zoom || 8);
    const tile = (url, by) => L.tileLayer(url, { maxZoom: 19, referrerPolicy: 'strict-origin-when-cross-origin', attribution: by });
    const street = tile(box.dataset.street, box.dataset.streetAttr), sat = box.dataset.sat ? tile(box.dataset.sat, box.dataset.satAttr) : null;
    [street, sat].forEach((l) => l?.on('load', () => box.classList.add('tiles-ok')));
    const list = BASES.filter(([k]) => k !== 'vetinh' || sat);
    box.classList.add('bsmap');
    map.attributionControl?.setPrefix(false);
    let bar = null;
    map.setBase = (k, keep) => {
      if (!list.some(([x]) => x === k)) k = 'diu';
      const [on, off] = k === 'vetinh' ? [sat, street] : [street, sat];
      off?.remove(); on.addTo(map); box.dataset.base = k;
      bar?.querySelectorAll('button').forEach((b) => b.setAttribute('aria-pressed', String(b.dataset.base === k)));
      if (keep) try { localStorage.setItem(KEY, k); } catch { /* không lưu được thì thôi */ }
      map.fire('bs:base', { base: k });
    };
    if (o.switcher !== false) {
      const C = L.Control.extend({ options: { position: 'bottomright' }, onAdd: () => {
        bar = L.DomUtil.create('div', 'bm-base'); bar.setAttribute('role', 'group'); bar.setAttribute('aria-label', 'Nền bản đồ');
        bar.innerHTML = list.map(([k, t, tip]) => `<button type="button" data-base="${k}" aria-label="${t}" data-tt="${t}|${tip}"><i class="bm-sw ${k}"></i></button>`).join('');
        L.DomEvent.disableClickPropagation(bar); bar.addEventListener('click', (e) => { const b = e.target.closest('button'); if (b) map.setBase(b.dataset.base, true); });
        return bar;
      } });
      new C().addTo(map);
    }
    L.control.scale({ imperial: false, position: o.scale || 'bottomleft' }).addTo(map);
    map.setBase(saved() || 'diu');
    return map;
  }

  // ----- Nhãn có đường dẫn: mỗi nơi một thẻ nhỏ, đặt ở phía trống quanh hình, nối bằng đường gấp khúc. Tính lại mỗi khi đổi mức phóng hoặc kéo xong.
  // items: { id, latlng, r (nửa bề rộng hình), dy (tâm hình cao hơn tọa độ bao nhiêu px), band, html, href, weight }
  function labels(map, items) {
    const pane = map.getPane('bslab') || map.createPane('bslab'); pane.replaceChildren(); pane.style.zIndex = 620;
    const NS = 'http://www.w3.org/2000/svg', svg = document.createElementNS(NS, 'svg'); svg.setAttribute('class', 'bl-lines'); svg.setAttribute('aria-hidden', 'true'); pane.append(svg);
    const all = [...items].sort((a, b) => b.weight - a.weight).map((it) => {
      const el = document.createElement(it.href ? 'a' : 'div'); el.className = 'bl'; if (it.href) { el.href = it.href; el.setAttribute('aria-label', it.label || ''); }
      el.innerHTML = it.html; el.dataset.band = it.band;
      const g = document.createElementNS(NS, 'g'); g.innerHTML = '<path/><circle r="2.5"/>'; g.setAttribute('class', 'bl-g'); g.dataset.band = it.band;
      svg.append(g); pane.append(el);
      return { it, el, g };
    });
    const cut = (a, b) => Math.max(0, Math.min(a[2], b[2]) - Math.max(a[0], b[0])) * Math.max(0, Math.min(a[3], b[3]) - Math.max(a[1], b[1]));
    function place() {
      if (!all.length) return;
      const size = map.getSize(), o = map.containerPointToLayerPoint([0, 0]), view = [o.x + 8, o.y + 8, o.x + size.x - 8, o.y + size.y - 64];
      const at = all.map(({ it }) => { const p = map.latLngToLayerPoint(it.latlng); return { x: p.x, y: p.y - it.dy }; });
      const mid = { x: at.reduce((s, p) => s + p.x, 0) / at.length, y: at.reduce((s, p) => s + p.y, 0) / at.length };
      const bodies = at.map((p, i) => [p.x - all[i].it.r, p.y - all[i].it.r, p.x + all[i].it.r, p.y + all[i].it.r]), done = [];
      all.forEach(({ it, el, g }, i) => {
        const p = at[i], w = el.offsetWidth, h = el.offsetHeight, out = Math.atan2(p.y - mid.y, p.x - mid.x);
        const seen = p.x > view[0] - 20 && p.x < view[2] + 20 && p.y > view[1] - 20 && p.y < view[3] + 60; el.hidden = !seen; g.style.display = seen ? '' : 'none'; if (!seen) return;
        let best = null;
        for (const gap of [16, 38, 64]) for (const deg of [0, 180, -32, -148, 32, 148, -90, 90]) {
          const a = deg * Math.PI / 180, cx = p.x + Math.cos(a) * (it.r + gap + w / 2), cy = p.y + Math.sin(a) * (it.r + gap + h / 2) * (Math.abs(deg) === 90 ? 1 : 1.25);
          const b = [cx - w / 2 - 5, cy - h / 2 - 4, cx + w / 2 + 5, cy + h / 2 + 4], area = (b[2] - b[0]) * (b[3] - b[1]);
          const hit = done.reduce((s, d) => s + cut(b, d), 0) * 4 + bodies.reduce((s, d) => s + cut(b, d), 0) * 3 + (area - cut(b, view)) * 6;
          const turn = Math.abs(Math.atan2(Math.sin(a - out), Math.cos(a - out)));
          const cost = hit + gap * 12 + turn * 160; if (!best || cost < best.cost) best = { cost, b, cx, cy, side: Math.abs(deg) === 90 ? 0 : Math.sign(Math.cos(a)) };
        }
        done.push(best.b); el.style.transform = `translate(${Math.round(best.cx - w / 2)}px,${Math.round(best.cy - h / 2)}px)`;
        // Đường dẫn: ra khỏi mép hình, gấp một lần, chạm cạnh thẻ
        const { side, cx, cy } = best, ex = side ? cx - side * w / 2 : cx, ey = side ? cy : cy + (cy < p.y ? h / 2 : -h / 2);
        const sx = side ? p.x + side * (it.r - 4) : p.x, sy = side ? p.y : p.y + (cy < p.y ? -1 : 1) * (it.r - 4);
        g.firstChild.setAttribute('d', side ? `M${sx},${sy}L${ex - side * 9},${ey}L${ex},${ey}` : `M${sx},${sy}L${ex},${ey}`);
        g.lastChild.setAttribute('cx', sx); g.lastChild.setAttribute('cy', sy);
      });
      pane.classList.add('on');
    }
    const hide = () => pane.classList.remove('on');
    map.on('zoomstart', hide); map.on('zoomend moveend resize', place); document.fonts?.ready.then(place); place();
    return { all, place, of: (id) => all.find((x) => x.it.id === id) };
  }

  // ----- Thanh tua: mỗi bước một cột, kéo hoặc bấm để xem lại, phát lần lượt, "Về hiện tại" để thoát. Người xem tự bấm, không tự chạy.
  // steps: [{ label, value, text }]; onStep(i) với i = null là về hiện tại
  function timeline(box, { steps, title, note, every = 1100, onStep }) {
    if (steps.length < 2) return null;
    const max = Math.max(1, ...steps.map((s) => s.value)), el = document.createElement('div'); el.className = 'bm-tl';
    const icon = (n) => `<svg class="i" aria-hidden="true"><use href="/img/icons.svg#${n}"/></svg>`;
    el.innerHTML = `<button type="button" class="bm-play" aria-label="Phát lần lượt" data-tt="Phát lần lượt|${esc(title)}">${icon('play')}</button>
      <div class="bm-bars">${steps.map((s) => `<i style="--h:${Math.max(6, Math.round(100 * s.value / max))}%"></i>`).join('')}<input type="range" min="0" max="${steps.length - 1}" value="${steps.length - 1}" aria-label="${esc(title)}"></div>
      <div class="bm-now"><b>${esc(title)}</b><small>Kéo để xem lại</small></div><button type="button" class="bm-x" hidden>Về hiện tại</button>`;
    L.DomEvent.disableClickPropagation(el); L.DomEvent.disableScrollPropagation(el); box.append(el);
    const [play, bars, range, b, small, x] = [el.querySelector('.bm-play'), el.querySelectorAll('.bm-bars i'), el.querySelector('input'), el.querySelector('.bm-now b'), el.querySelector('.bm-now small'), el.querySelector('.bm-x')];
    let timer = 0, cur = null;
    const face = (on) => { play.querySelector('use').setAttribute('href', `/img/icons.svg#${on ? 'pause' : 'play'}`); play.setAttribute('aria-label', on ? 'Dừng' : 'Phát lần lượt'); };
    const stop = () => { clearInterval(timer); timer = 0; face(false); };
    const go = (i) => {
      cur = i; el.classList.toggle('on', i != null); x.hidden = i == null;
      bars.forEach((s, k) => { s.classList.toggle('past', i != null && k < i); s.classList.toggle('now', k === i); });
      range.value = i ?? steps.length - 1; range.setAttribute('aria-valuetext', i == null ? 'Hiện tại' : `${steps[i].label}, ${steps[i].text}`);
      b.textContent = i == null ? title : steps[i].label; small.textContent = i == null ? 'Kéo để xem lại' : steps[i].text + (note ? `, ${note}` : ''); onStep(i);
    };
    range.addEventListener('input', () => { stop(); go(+range.value); });
    range.addEventListener('pointerup', () => { if (cur == null) go(+range.value); });
    x.addEventListener('click', () => { stop(); go(null); });
    play.addEventListener('click', () => {
      if (timer) return stop();
      go(cur == null || cur >= steps.length - 1 ? 0 : cur); face(true);
      timer = setInterval(() => { if (!el.isConnected) return stop(); if (cur >= steps.length - 1) return stop(); go(cur + 1); }, every);
    });
    window.bsPage?.signal?.addEventListener('abort', stop);
    return { el, now: () => cur, reset: () => { stop(); if (cur != null) go(null); } };
  }

  // Đổi số mượt trong 0,4 giây (vòng sản lượng khi tua)
  function tween(from, to, fn) {
    if (calm || from === to) return fn(to);
    const t0 = performance.now(), step = (t) => { const k = Math.min(1, (t - t0) / 400), e = 1 - (1 - k) ** 3; fn(from + (to - from) * e); if (k < 1) requestAnimationFrame(step); };
    requestAnimationFrame(step);
  }

  window.bsMap = { create, labels, timeline, tween, esc, calm };
})();

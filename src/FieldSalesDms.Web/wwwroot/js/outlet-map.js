// A2 Bản đồ điểm bán (BR-100..107). Dữ liệu bản đồ chỉ có số; mọi chữ người dùng nhập (tên điểm…) đến từ partial Razor đã mã hóa HTML.
// Không dùng thư viện gom cụm: máy chủ gom theo lưới (GridCluster).
(() => {
  const box = document.getElementById('omap');
  if (!box || typeof L === 'undefined') return;
  const base = '/admin/diem-ban';
  const $ = (s, r = document) => r.querySelector(s);
  const $$ = (s, r = document) => Array.from(r.querySelectorAll(s));

  // ----- Quân cờ kiểu "cờ tỷ phú" (design-system 6a2): nhà mái dốc (tạp hóa, cửa hàng), nhà 2 tầng (đại lý) -----
  const dk = (hex, f) => { const n = parseInt(hex.slice(1), 16); return '#' + [n >> 16, n >> 8 & 255, n & 255].map((v) => Math.round(v * f).toString(16).padStart(2, '0')).join(''); };
  const SH = '<ellipse cx="24" cy="49" rx="15" ry="3.2" fill="rgba(15,23,42,.28)"/>';
  const cube = (x, y, w, h, d, wall, roof) =>
    `<polygon points="${x + w},${y} ${x + w + d},${y - d * .6} ${x + w + d},${y + h - d * .6} ${x + w},${y + h}" fill="${dk(wall, .82)}"/>` +
    `<rect x="${x}" y="${y}" width="${w}" height="${h}" fill="${wall}"/>` +
    `<polygon points="${x},${y} ${x + d},${y - d * .6} ${x + w + d},${y - d * .6} ${x + w},${y}" fill="${roof}"/>`;
  const KIND = {
    shop: (c) => `${SH}<polygon points="31,27 37,23 37,44 31,48" fill="#E7DCC9"/><rect x="11" y="27" width="20" height="21" fill="#FFF8EC"/>
      <polygon points="8,28 21,13 34,28" fill="${c}" stroke="#fff" stroke-width="1.5"/><polygon points="21,13 27,9 40,24 34,28" fill="${dk(c, .72)}"/>
      <rect x="10" y="29" width="22" height="5" fill="#fff"/><g fill="${c}"><rect x="10" y="29" width="3.7" height="5"/><rect x="17.3" y="29" width="3.7" height="5"/><rect x="24.6" y="29" width="3.7" height="5"/></g>
      <rect x="18" y="37" width="7" height="11" rx="1" fill="${dk(c, .6)}"/><rect x="12.5" y="37" width="4" height="4" fill="#BFDBFE"/>`,
    agent: (c) => `${SH}${cube(9, 19, 22, 29, 8, '#FFF6E8', dk(c, .9))}<rect x="8" y="14" width="24" height="6" rx="1.5" fill="${c}" stroke="#fff" stroke-width="1.5"/>
      <g fill="#BFDBFE"><rect x="12" y="23" width="5" height="5"/><rect x="23" y="23" width="5" height="5"/></g><rect x="16.5" y="35" width="8" height="13" fill="${dk(c, .6)}"/>`,
  };
  // Thứ tự enum OutletType: Wholesaler2 = 0, Grocery = 1, Store = 2. OutletTier: None, Bronze, Silver, Gold, Diamond.
  const TIER = ['#94A3B8', '#9A4D24', '#64748B', '#B7791F', '#0E7490'];
  const healthColor = (h) => h == null ? '#94A3B8' : h >= 70 ? '#15803D' : h >= 40 ? '#B45309' : '#B91C1C';
  // Nhãn (cờ OutletLabels) → biểu tượng huy hiệu, theo thứ tự ưu tiên
  const BADGES = [[16, 'help', '#C2410C'], [1, 'spark', '#047857'], [4, 'moon', '#475569'], [2, 'clock', '#B45309'], [64, 'refresh', '#6D28D9']];
  const svgIcon = (id) => `<svg class="i" aria-hidden="true"><use href="/img/icons.svg#${id}"/></svg>`;

  let colorMode = 'tier';
  const tokenHtml = (p) => {
    const [, , , type, tier, health, labels] = p;
    const c = colorMode === 'health' ? healthColor(health) : TIER[tier] || TIER[0];
    const b = BADGES.find(([f]) => (labels & f) !== 0);
    const badge = b ? `<b class="tk-b" style="--c:${b[2]}">${svgIcon(b[1])}</b>` : '';
    return `<div class="tk">${badge}<svg viewBox="0 0 48 52" width="34" height="37">${KIND[type === 0 ? 'agent' : 'shop'](c)}</svg></div>`;
  };
  $$('[data-legend]').forEach((s) => { s.innerHTML = KIND[s.dataset.legend](TIER[3]); });

  // ----- Nền bản đồ (BR-100) -----
  const center = box.dataset.center.split(',').map(Number);
  const map = bsMap.create(box, { center, zoom: 11, map: { minZoom: 6 } });

  const markers = L.layerGroup().addTo(map);
  const heat = L.layerGroup();
  const route = L.layerGroup().addTo(map);
  // Giám sát mở sẵn phân hiệu được giao, bấm "Tất cả phân hiệu" để xem cả phòng (BR-51)
  const filters = { Type: '', Tier: '', Label: '', Stage: '', RepId: '', BranchId: box.dataset.branch || '', AreaId: '' };
  let page = 1;

  const query = (withBox = true) => {
    const q = new URLSearchParams();
    if (withBox) {
      const b = map.getBounds();
      q.set('West', b.getWest().toFixed(5)); q.set('South', b.getSouth().toFixed(5));
      q.set('East', b.getEast().toFixed(5)); q.set('North', b.getNorth().toFixed(5));
    }
    q.set('Zoom', Math.round(map.getZoom()));
    Object.entries(filters).forEach(([k, v]) => { if (v !== '') q.set(k, v); });
    return q;
  };
  const getJson = (url) => fetch(url, { credentials: 'same-origin', headers: { Accept: 'application/json' } }).then((r) => r.ok ? r.json() : null);
  const getHtml = (url) => fetch(url, { credentials: 'same-origin' }).then((r) => r.ok ? r.text() : '');

  // ----- Điểm và cụm -----
  let last = null, picked = null, pickedAt = null;
  const byId = new Map();
  // Khung ngắm điểm đang mở hồ sơ hoặc đang rê trong danh sách
  // Điểm đang nằm trong cụm thì vẽ khung tại đúng vị trí của nó (at = "vĩ độ,kinh độ")
  const sight = L.marker([0, 0], { icon: L.divIcon({ className: 'omap-sight aim', html: '<div class="tk"></div>', iconSize: [30, 30] }), interactive: false, keyboard: false });
  const aim = (id, at) => {
    byId.forEach((m, k) => m.getElement()?.classList.toggle('aim', k === id));
    if (id && at && !byId.has(id)) sight.setLatLng(at.split(',').map(Number)).addTo(map); else sight.remove();
  };
  function draw(data) {
    markers.clearLayers(); byId.clear();
    if (!data) return;
    data.c.forEach(([lat, lng, n]) => {
      const s = n < 10 ? 34 : n < 100 ? 40 : 48;
      L.marker([lat, lng], { icon: L.divIcon({ className: 'omap-cl', html: `<span style="width:${s}px;height:${s}px">${n}</span>`, iconSize: [s, s], iconAnchor: [s / 2, s / 2] }), keyboard: false, title: `${n} điểm bán` })
        .on('click', () => map.flyTo([lat, lng], Math.min(map.getZoom() + 2, 17)))
        .addTo(markers);
    });
    data.p.forEach((p) => {
      const m = L.marker([p[1], p[2]], { icon: L.divIcon({ className: 'lf', html: tokenHtml(p), iconSize: [34, 37], iconAnchor: [17, 34], tooltipAnchor: [0, -30] }), riseOnHover: true });
      m.on('mouseover', () => hover(m, p[0]));
      m.on('click', () => openCard(p[0]));
      m.addTo(markers); byId.set(p[0], m);
    });
    aim(picked, pickedAt);
    const n = data.c.reduce((a, c) => a + c[2], 0) + data.p.length;
    $('#omap-count').textContent = `${n.toLocaleString('vi-VN')} điểm bán trong khung` + (data.c.length ? `, ${data.c.length} cụm` : '');
  }

  const cards = new Map();
  function hover(m, id) {
    if (m.getTooltip()) return;
    const show = (html) => { if (html) m.bindTooltip(html, { className: 'omap-tip', direction: 'top', opacity: 1 }).openTooltip(); };
    if (cards.has(id)) return show(cards.get(id));
    getHtml(`${base}/the/${id}`).then((html) => { cards.set(id, html); if (m._map && m.getElement()?.matches(':hover')) show(html); });
  }

  const det = $('#omap-det');
  function openCard(id, lat, lng, at = null) {
    picked = Number(id); pickedAt = at; aim(picked, at);
    if (lat != null && lng != null && Number.isFinite(lat) && Number.isFinite(lng)) map.flyTo([lat, lng], Math.max(map.getZoom(), 16));
    getHtml(`${base}/the/${id}?full=true`).then((html) => {
      if (!html) return;
      det.innerHTML = html;
      det.hidden = false;
    });
  }
  det.addEventListener('click', (e) => { if (e.target.closest('[data-card-close]')) { det.hidden = true; det.innerHTML = ''; picked = pickedAt = null; aim(null); } });

  // ----- Tải lại khi đổi khung hoặc bộ lọc -----
  let timer = 0, seq = 0;
  function reload(resetPage = true) {
    clearTimeout(timer);
    timer = setTimeout(() => {
      const my = ++seq;
      if (resetPage) page = 1;
      const q = query();
      getJson(`${base}?handler=Data&${q}`).then((d) => { if (my === seq) { last = d; draw(d); } });
      getJson(`${base}?handler=Summary&${q}`).then((s) => { if (my === seq && s) summary(s); });
      loadInView();
      if (heatOn) loadHeat();
    }, 200);
  }
  function loadInView() {
    const q = query(); q.set('p', page);
    getHtml(`${base}?handler=InView&${q}`).then((html) => { $('#omap-inview').innerHTML = html; });
  }
  function summary(s) {
    const set = (k, v) => $$(`[data-k="${k}"],[data-c="${k}"]`).forEach((e) => { e.textContent = Number(v).toLocaleString('vi-VN'); });
    set('t', s.t); set('stale', s.stale);
    s.tier.forEach((v, i) => set(`tier-${i}`, v));
    s.stage.forEach((v, i) => set(`stage-${i}`, v));
    Object.entries(s.lbl).forEach(([k, v]) => set(`lbl-${k}`, v));
    $('#omap-n').textContent = Number(s.t).toLocaleString('vi-VN');
  }
  map.on('moveend', () => reload());

  // ----- Lớp nhiệt doanh số (BR-107): ô lưới tô màu, không bấm được -----
  let heatOn = false;
  function loadHeat() {
    getJson(`${base}?handler=Heat&${query()}`).then((cells) => {
      heat.clearLayers();
      if (!cells || !cells.length) return;
      const max = Math.max(...cells.map((c) => c[4]));
      cells.forEach(([s, w, n, e, rev]) => {
        const t = Math.sqrt(rev / max);
        L.rectangle([[s, w], [n, e]], { stroke: false, fillColor: t > .66 ? '#B91C1C' : t > .33 ? '#F59E0B' : '#FDE68A', fillOpacity: .25 + .35 * t, interactive: false }).addTo(heat);
      });
    });
  }
  $('[data-layer="heat"]').addEventListener('click', (e) => {
    heatOn = !heatOn;
    e.currentTarget.setAttribute('aria-pressed', heatOn);
    e.currentTarget.classList.toggle('on', heatOn);
    if (heatOn) { heat.addTo(map); loadHeat(); } else heat.remove();
  });

  // ----- Thanh công cụ: loại điểm, màu mái, bỏ lọc -----
  $$('[data-type]').forEach((b) => b.addEventListener('click', () => {
    $$('[data-type]').forEach((x) => x.classList.toggle('on', x === b));
    filters.Type = b.dataset.type; reload();
  }));
  $$('[data-color]').forEach((b) => b.addEventListener('click', () => {
    colorMode = b.dataset.color;
    $$('[data-color]').forEach((x) => x.classList.toggle('on', x === b));
    $('.omap-legend-tier').hidden = colorMode !== 'tier';
    $('.omap-legend-health').hidden = colorMode !== 'health';
    draw(last);
  }));
  $('[data-reset]').addEventListener('click', () => {
    Object.keys(filters).forEach((k) => { filters[k] = ''; });
    $$('.omap-chips button').forEach((x) => x.classList.remove('on'));
    $$('[data-type]').forEach((x) => x.classList.toggle('on', x.dataset.type === ''));
    $$('.omap-node').forEach((x) => x.classList.toggle('on', x.dataset.node === 'all'));
    $('[data-filter="RepId"]').value = '';
    reload();
  });

  // ----- Chip lọc (mỗi nhóm chọn một) -----
  $$('[data-chip-group]').forEach((g) => g.addEventListener('click', (e) => {
    const b = e.target.closest('button'); if (!b) return;
    const on = !b.classList.contains('on');
    $$('button', g).forEach((x) => x.classList.remove('on'));
    b.classList.toggle('on', on);
    filters[g.dataset.chipGroup] = on ? b.dataset.v : '';
    reload();
  }));
  $('[data-filter="RepId"]').addEventListener('change', (e) => { filters.RepId = e.target.value; reload(); });

  // ----- Cây khu vực: bấm để lọc và phóng tới vùng -----
  const tree = $('#omap-tree');
  $('[data-tree-toggle]').addEventListener('click', (e) => {
    const open = tree.classList.toggle('closed');
    e.currentTarget.setAttribute('aria-expanded', !open);
  });
  $('[data-tree-q]').addEventListener('input', (e) => {
    const t = e.target.value.trim().toLowerCase();
    $$('.omap-node[data-name]').forEach((n) => { n.hidden = t !== '' && !n.dataset.name.includes(t); });
  });
  tree.addEventListener('click', (e) => {
    const n = e.target.closest('.omap-node'); if (!n) return;
    $$('.omap-node').forEach((x) => x.classList.toggle('on', x === n));
    filters.BranchId = n.dataset.branch || '';
    filters.AreaId = n.dataset.area || '';
    getJson(`${base}?handler=Bounds&${query(false)}`).then((b) => {
      if (b) map.fitBounds([[b[0], b[1]], [b[2], b[3]]], { padding: [40, 40], maxZoom: 16 });
      else reload();
    });
  });

  // ----- Thanh bên: tab, danh sách trong khung, bảng tin -----
  $$('.omap-tabs [data-tab]').forEach((t) => t.addEventListener('click', () => {
    $$('.omap-tabs [data-tab]').forEach((x) => { x.classList.toggle('on', x === t); x.setAttribute('aria-selected', x === t); });
    $$('.omap-p').forEach((p) => p.classList.toggle('on', p.dataset.panel === t.dataset.tab));
  }));
  document.querySelector('.omap-side').addEventListener('click', (e) => {
    const pg = e.target.closest('[data-page]');
    if (pg && !pg.disabled) { page = Number(pg.dataset.page); loadInView(); return; }
    const row = e.target.closest('[data-open],[data-key]');
    if (!row || e.target.closest('a')) return;
    const id = row.dataset.open || row.dataset.id;
    if (id) openCard(id, parseFloat(row.dataset.lat), parseFloat(row.dataset.lng), row.dataset.at);
    else if (row.dataset.lat) map.flyTo([parseFloat(row.dataset.lat), parseFloat(row.dataset.lng)], 15);
  });
  const side = document.querySelector('.omap-side');
  side.addEventListener('pointerover', (e) => { const r = e.target.closest('[data-open],[data-key]'); if (r) aim(Number(r.dataset.open || r.dataset.id), r.dataset.at); else aim(picked, pickedAt); });
  side.addEventListener('pointerleave', () => aim(picked, pickedAt));
  document.querySelector('.omap-side').addEventListener('keyup', (e) => { if (e.key === 'Enter' && e.target.matches('.omap-fi')) e.target.click(); });

  // Bảng tin: dòng mới chèn lên đầu; hai lần hỏi chồng lấn 20 giây nên bỏ dòng trùng theo data-key
  document.addEventListener('htmx:afterSwap', (e) => {
    if (e.target.id !== 'feed') return;
    const seen = new Set();
    $$('#feed [data-key]').forEach((r) => { if (seen.has(r.dataset.key)) r.remove(); else seen.add(r.dataset.key); });
    $('#omap-feed-n').textContent = seen.size;
    $('#feed-empty')?.remove();
  }, { signal: window.bsPage?.signal });

  // ----- Lộ trình ngày (BR-107) -----
  const rf = $('[data-route-form]');
  if (rf) {
    rf.addEventListener('submit', (e) => {
      e.preventDefault();
      const q = new URLSearchParams(new FormData(rf));
      getHtml(`${base}?handler=Route&${q}`).then((html) => {
        $('#omap-route').innerHTML = html;
        route.clearLayers();
        const pts = $$('#omap-route li').map((li) => [parseFloat(li.dataset.lat), parseFloat(li.dataset.lng), li.dataset.sold === '1']);
        if (!pts.length) return;
        L.polyline(pts.map((p) => [p[0], p[1]]), { color: '#1C3F94', weight: 3, dashArray: '6 6', opacity: .8, interactive: false }).addTo(route);
        pts.forEach(([lat, lng, sold], i) => {
          const m = L.marker([lat, lng], { icon: L.divIcon({ className: 'omap-stop' + (sold ? '' : ' no'), html: '<span></span>', iconSize: [26, 26], iconAnchor: [13, 13] }), zIndexOffset: 1000 }).addTo(route);
          m.getElement().querySelector('span').textContent = String(i + 1);
        });
        map.fitBounds(pts.map((p) => [p[0], p[1]]), { padding: [40, 40], maxZoom: 16 });
      });
    });
    $('[data-route-clear]').addEventListener('click', () => { route.clearLayers(); $('#omap-route').innerHTML = ''; });
  }

  // Lần đầu: phóng tới mọi điểm trong phạm vi
  getJson(`${base}?handler=Bounds&${query(false)}`).then((b) => {
    if (b) map.fitBounds([[b[0], b[1]], [b[2], b[3]]], { padding: [40, 40], maxZoom: 15 });
    reload();
  });
})();

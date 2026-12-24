// Bản đồ trực tiếp (BR-142, 143): chấm chuyên viên theo độ cũ của lần dùng phần mềm gần nhất, thẻ thông báo tại điểm bán khi có việc mới,
// việc ngoài khung đang xem báo ở mép trên (bấm để bay tới), bấm một chuyên viên xem hành trình hôm nay (thứ tự các điểm đã đến, không phải đường đi thật).
// Bảng tin do htmx chèn (hx-trigger every n giây); trùng khóa trong 20 giây chồng lấn thì bỏ (nhớ tối đa 500 khóa).
(() => {
  const box = document.getElementById('lmap');
  const feed = document.getElementById('feed');
  if (!box || !feed) return;
  const esc = (t) => String(t ?? '').replace(/[&<>"']/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
  const calm = matchMedia('(prefers-reduced-motion: reduce)').matches;
  const FRESH = { fresh: '#15803D', stale: '#B45309', silent: '#94A3B8' };
  const KIND = { sold: '#15803D', nosale: '#B91C1C', recv: '#1D4ED8', new: '#7C3AED', close: '#475569', ack: '#0E7490' };
  const seen = new Set(), order = [];
  const remember = (k) => { if (seen.has(k)) return false; seen.add(k); order.push(k); if (order.length > 500) seen.delete(order.shift()); return true; };
  const evOf = (li) => { try { return JSON.parse(li.dataset.ev); } catch { return null; } };

  let map = null, reps = null, evs = null, trip = null;
  if (typeof L !== 'undefined') {
    map = bsMap.create(box);
    evs = L.layerGroup().addTo(map);
    reps = L.layerGroup().addTo(map);
  }

  const card = (e) => `<div class="lcard">${e.photo ? `<img src="${esc(e.photo)}" alt="" loading="lazy" />` : ''}<div><b>${esc(e.outlet || e.rep)}</b><strong>${esc(e.text)}</strong>`
    + (e.onSite ? `<span class="ok">Đúng vị trí, cách ${Math.round(e.dist)} m</span>` : e.dist != null ? `<span class="far">Cách điểm ${Math.round(e.dist)} m</span>` : '')
    + `<small>${esc(e.rep)} · ${esc(e.at)}</small></div></div>`;

  // Sóng lan một lần tại chỗ vừa có việc
  const ping = (e) => { const p = L.marker([e.lat, e.lng], { icon: L.divIcon({ className: 'bm-ping', html: `<i style="--c:${KIND[e.kind] || '#64748B'}"></i>`, iconSize: [0, 0] }), interactive: false, keyboard: false }).addTo(map); setTimeout(() => p.remove(), 2600); };
  function dot(e, fresh) {
    if (!map || e.lat == null || e.lng == null) return null;
    const m = L.circleMarker([e.lat, e.lng], { radius: 6, color: '#fff', weight: 1.5, fillColor: KIND[e.kind] || '#64748B', fillOpacity: .9 }).addTo(evs);
    m.bindPopup(card(e), { maxWidth: 280 }); m.ev = e;
    if (fresh && !calm) ping(e);
    return m;
  }

  // Sự kiện ngoài khung đang xem: báo ở mép trên, bấm để bay tới
  const off = box.querySelector('.live-off'), offBtn = off && off.querySelector('[data-off]');
  let offTarget = null;
  if (offBtn) offBtn.addEventListener('click', () => { if (offTarget) { map.flyTo(offTarget.getLatLng(), Math.max(map.getZoom(), 14)); offTarget.openPopup(); } off.hidden = true; });

  function announce(e, m) {
    if (!map || !m) return;
    if (map.getBounds().contains(m.getLatLng())) { m.openPopup(); return; }
    offTarget = m; offBtn.textContent = `Việc mới ngoài khung: ${e.rep}, ${e.text}. Bấm để xem`; off.hidden = false;
  }

  function drawReps() {
    const el = document.getElementById('live-pos');
    if (!map || !el) return;
    let list = [];
    try { list = JSON.parse(el.textContent); } catch { return; }
    reps.clearLayers();
    const none = box.querySelector('[data-map-empty]'); if (none) none.hidden = list.some((r) => r.lat != null && r.lng != null);
    list.forEach((r) => {
      if (r.lat == null || r.lng == null) return;
      const icon = L.divIcon({ className: 'lrep-pin', html: `<b style="background:${FRESH[r.fresh]}">${esc(r.name.split(' ').slice(-1)[0])}</b>`, iconSize: null, iconAnchor: [20, 12] });
      L.marker([r.lat, r.lng], { icon, zIndexOffset: 1000 }).addTo(reps)
        .bindTooltip(`<b>${esc(r.name)}</b><br>${esc(r.state)}${r.ago ? ', lần cuối ' + esc(r.ago) : ''}<br>${r.visits} phiếu · ${r.qty} bao`)
        .on('click', () => journey(r.id));
    });
  }

  function journey(id) {
    if (!map) return;
    fetch(box.dataset.journey + encodeURIComponent(id), { credentials: 'same-origin', headers: { Accept: 'application/json' } })
      .then((r) => r.ok ? r.json() : null).then((j) => {
        if (trip) trip.remove();
        if (!j) return;
        trip = L.layerGroup().addTo(map);
        const pts = j.stops.filter((s) => s.lat != null && s.lng != null);
        for (let i = 1; i < pts.length; i++) {
          const a = pts[i - 1], b = pts[i], long = (new Date(b.atUtc) - new Date(a.atUtc)) / 60000 > 120;
          L.polyline([[a.lat, a.lng], [b.lat, b.lng]], { color: '#2A55BD', weight: 3, opacity: .75, dashArray: long ? '6 8' : null }).addTo(trip);
        }
        pts.forEach((s) => L.marker([s.lat, s.lng], { icon: L.divIcon({ className: 'jstop', html: `<b style="background:${s.kind === 'Visit' ? (s.sold ? '#15803D' : '#B45309') : s.kind === 'Receipt' ? '#2A55BD' : '#64748B'}">${s.seq}</b>`, iconSize: [26, 26], iconAnchor: [13, 13] }) })
          .bindPopup(`<b>${esc(s.at)}</b> · ${esc(s.kindText)}${s.outletName ? '<br>' + esc(s.outletName) : ''}`).addTo(trip));
        if (pts.length) map.flyToBounds(L.latLngBounds(pts.map((s) => [s.lat, s.lng])).pad(0.25), { maxZoom: 16, duration: calm ? 0 : .6 });
        document.querySelectorAll('[data-jnote]').forEach((n) => { n.hidden = false; });
      });
  }
  document.addEventListener('click', (ev) => { const b = ev.target.closest('[data-rep]'); if (b) journey(b.dataset.rep); }, { signal: window.bsPage?.signal });
  document.querySelectorAll('[data-jclear]').forEach((b) => b.addEventListener('click', () => { if (trip) trip.remove(); trip = null; b.closest('[data-jnote]').hidden = true; }));

  // Lần đầu: vẽ sự kiện đã có, khung bản đồ ôm các chấm
  const pts = [];
  feed.querySelectorAll('li[data-ev]').forEach((li) => { const e = evOf(li); if (!e) return; remember(e.key); const m = dot(e); if (m) pts.push(m.getLatLng()); });
  drawReps();
  if (map) {
    const el = document.getElementById('live-pos');
    try { JSON.parse(el.textContent).forEach((r) => { if (r.lat != null) pts.push(L.latLng(r.lat, r.lng)); }); } catch { /* bỏ qua */ }
    if (pts.length) map.fitBounds(L.latLngBounds(pts).pad(0.2), { maxZoom: 14 });
  }

  // Xem lại trong ngày: gom việc theo nửa giờ, kéo tới đâu bản đồ hiện tới đó. Chỉ gồm các việc đang có ở bảng "Vừa xảy ra"
  let tl = null;
  function replay() {
    tl?.reset(); tl?.el.remove(); tl = null; if (!map) return;
    const slot = (m) => { const [h, mi] = m.ev.at.split(':').map(Number); return h * 2 + (mi >= 30 ? 1 : 0); };
    const ms = evs.getLayers().filter((m) => m.ev?.at); if (!ms.length) return;
    const lo = Math.min(...ms.map(slot)), hi = Math.max(...ms.map(slot)), hm = (s) => `${String(s >> 1).padStart(2, '0')}:${s & 1 ? '30' : '00'}`;
    tl = bsMap.timeline(box, {
      title: 'Xem lại hôm nay', every: 900,
      steps: Array.from({ length: hi - lo + 1 }, (_, i) => { const now = ms.filter((m) => slot(m) === lo + i), q = now.filter((m) => m.ev.kind === 'sold').reduce((a, m) => a + m.ev.qty, 0); return { label: `${hm(lo + i)} đến ${hm(lo + i + 1)}`, value: now.length, text: `${now.length} việc${q ? `, bán ${q} bao` : ''}` }; }),
      onStep: (i) => {
        map.closePopup(); box.classList.toggle('replaying', i != null);
        ms.forEach((m) => { const s = slot(m) - lo, show = i == null || s <= i; if (show) m.addTo(evs); else evs.removeLayer(m); if (show) m.setStyle({ fillOpacity: i == null || s === i ? .9 : .35, opacity: i == null || s === i ? 1 : .5 }); if (i != null && s === i && !calm) ping(m.ev); });
      },
    });
  }
  replay();

  // Mỗi lần htmx chèn sự kiện mới: bỏ dòng trùng, vẽ chấm, mở thẻ thông báo cho việc mới nhất
  document.body.addEventListener('htmx:afterSwap', (ev) => {
    if (ev.detail.target !== feed) return;
    let newest = null;
    if (feed.querySelector('li[data-ev]:not([data-done])')) tl?.reset();
    feed.querySelectorAll('li[data-ev]:not([data-done])').forEach((li) => {
      const e = evOf(li); li.dataset.done = '1';
      if (!e || !remember(e.key)) { li.remove(); return; }
      const m = dot(e, true);
      if (!newest) newest = { e, m };
      li.classList.add('lev-fresh');
    });
    while (feed.children.length > 200) feed.lastElementChild.remove();
    const empty = document.querySelector('[data-empty]');
    if (empty && feed.children.length) empty.remove();
    drawReps();
    if (newest) { replay(); announce(newest.e, newest.m); }
  }, { signal: window.bsPage?.signal });
  feed.querySelectorAll('li[data-ev]').forEach((li) => { li.dataset.done = '1'; });
})();

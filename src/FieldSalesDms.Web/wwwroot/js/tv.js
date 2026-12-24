// Trình chiếu TV (BR-198): bản đồ là phần chính; lớp điểm bán hôm nay, nhà phân phối, chuyên viên, phân hiệu bật/tắt được;
// xem xa chỉ hiện phân hiệu và nhà phân phối, phóng gần mới hiện điểm bán và chuyên viên. Người xem tự bấm, không tự xoay vòng.
// Phím: Space tạm dừng, 1–5 đổi bảng, F toàn cảnh, Esc thoát. Không hiện số tiền của từng người.
(() => {
  const root = document.querySelector('.tvw');
  const box = document.getElementById('tvmap');
  const data = document.getElementById('tv-data');
  if (!root || !box || !data) return;
  const esc = (t) => String(t ?? '').replace(/[&<>"']/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
  const fmt = new Intl.NumberFormat('vi-VN');
  const calm = matchMedia('(prefers-reduced-motion: reduce)').matches;
  const FRESH = { fresh: '#15803D', stale: '#B45309', silent: '#94A3B8' };
  const KIND = { sold: '#15803D', nosale: '#B91C1C', new: '#7C3AED' };
  const NEAR = 11; // từ mức phóng này mới hiện từng điểm bán và chuyên viên
  let tab = 'feed', paused = false, trip = null, seen = null;

  let map = null; const L1 = {};
  if (typeof L !== 'undefined') {
    map = bsMap.create(box, { switcher: false, scale: 'bottomright', map: { zoomControl: false } });
    L.control.zoom({ position: 'bottomright', zoomInTitle: 'Phóng to', zoomOutTitle: 'Thu nhỏ' }).addTo(map);
    L1.ev = L.layerGroup(); L1.npp = L.layerGroup(); L1.rep = L.layerGroup(); L1.br = L.layerGroup();
    Object.values(L1).forEach((g) => g.addTo(map));
    // Xem xa: ẩn điểm bán và chuyên viên (người xem vẫn tắt/bật được từng lớp)
    map.on('zoomend', () => { const near = map.getZoom() >= NEAR; box.classList.toggle('tv-far', !near); });
  }

  const read = () => { const el = data.querySelector('[data-tvmap]'); try { return el ? JSON.parse(el.textContent) : null; } catch { return null; } };

  function draw(first) {
    const d = read();
    if (!d || !map) return d;
    L1.ev.clearLayers(); L1.npp.clearLayers(); L1.rep.clearLayers(); L1.br.clearLayers();
    d.events.forEach((e) => L.circleMarker([e.lat, e.lng], { radius: 7, color: '#fff', weight: 1.5, fillColor: KIND[e.kind] || '#64748B', fillOpacity: .9, className: 'tv-near' })
      .bindTooltip(`<b>${esc(e.outlet || '')}</b><br>${esc(e.at)} · ${esc(e.text)}<br>${esc(e.rep)}`).on('click', () => journey(e.repId)).addTo(L1.ev));
    d.distributors.forEach((n) => L.marker([n.lat, n.lng], { icon: L.divIcon({ className: 'tv-npp', html: `<b>+${fmt.format(n.qty)}</b><span>${esc(n.name)}</span>`, iconSize: null, iconAnchor: [20, 14] }), zIndexOffset: 500 })
      .bindTooltip(`<b>${esc(n.name)}</b><br>Hôm nay chuyên viên nhập ${fmt.format(n.qty)} bao, ${n.n} lượt`).addTo(L1.npp));
    d.reps.forEach((r) => L.marker([r.lat, r.lng], { icon: L.divIcon({ className: 'tv-rep-pin tv-near', html: `<b style="background:${FRESH[r.fresh]}">${esc(r.name.split(' ').slice(-1)[0])} · ${fmt.format(r.qty)}</b>`, iconSize: null, iconAnchor: [24, 14] }), zIndexOffset: 1000 })
      .bindTooltip(`<b>${esc(r.name)}</b><br>${esc(r.state)}${r.ago ? ', lần cuối ' + esc(r.ago) : ''}<br>${r.visits} phiếu · ${fmt.format(r.qty)} bao`).on('click', () => journey(r.id)).addTo(L1.rep));
    d.branches.forEach((b) => L.circleMarker([b.lat, b.lng], { radius: 22, color: '#1C3F94', weight: 3, fillColor: '#1C3F94', fillOpacity: .15 })
      .bindTooltip(esc(b.name), { permanent: true, direction: 'top', className: 'tv-br' }).addTo(L1.br));
    if (first) overview(d);
    return d;
  }

  // Toàn cảnh: khung vừa mọi phân hiệu, chuyên viên, nhà phân phối; bỏ hành trình đang xem
  function overview(d, fly) {
    d = d || read(); if (!d || !map) return;
    const pts = [...d.branches, ...d.reps, ...d.distributors].map((p) => [p.lat, p.lng]);
    if (pts.length) { const b = L.latLngBounds(pts).pad(0.2); if (fly && !calm) map.flyToBounds(b, { maxZoom: 13, duration: .8 }); else map.fitBounds(b, { maxZoom: 13 }); }
    box.classList.toggle('tv-far', map.getZoom() < NEAR);
  }
  const clearTrip = () => { if (trip) { trip.remove(); trip = null; } root.querySelector('[data-jnote]').hidden = true; };

  // Bảng công cụ trên bản đồ: nền bản đồ / vệ tinh, bật tắt từng lớp, bay theo việc mới, toàn cảnh
  const press = (b, on) => b.setAttribute('aria-pressed', on ? 'true' : 'false');
  const baseNow = () => root.querySelectorAll('.tv-tools [data-base]').forEach((x) => press(x, x.dataset.base === box.dataset.base)); baseNow();
  root.querySelector('.tv-tools').addEventListener('click', (ev) => {
    const t = (sel) => ev.target.closest(sel);
    let b;
    if ((b = t('[data-base]')) && map) {
      map.setBase(b.dataset.base, true); baseNow();
    } else if ((b = t('[data-ly]')) && map) {
      const on = b.getAttribute('aria-pressed') !== 'true'; press(b, on);
      if (on) L1[b.dataset.ly].addTo(map); else L1[b.dataset.ly].remove();
    } else if ((b = t('[data-lyh]'))) {
      const open = b.getAttribute('aria-expanded') !== 'true'; b.setAttribute('aria-expanded', open ? 'true' : 'false'); b.parentElement.classList.toggle('shut', !open);
    } else if ((b = t('[data-follow]'))) {
      press(b, !following()); say(following() ? 'Bản đồ sẽ bay tới từng việc mới' : 'Đã tắt bay theo việc mới');
    } else if (t('[data-fit]')) { clearTrip(); overview(null, true); }
  });
  if (innerWidth <= 1500) root.querySelector('[data-lyh]')?.click(); // màn nhỏ: gập sẵn danh sách lớp để không che bản đồ
  const say = (text) => { toast.innerHTML = `<b>${esc(text)}</b>`; toast.classList.add('on'); clearTimeout(say.t); say.t = setTimeout(() => toast.classList.remove('on'), 2600); };

  // Lọc bảng "Vừa xảy ra": Tất cả, Bán, Nhập hàng, Không bán (giữ lựa chọn qua mỗi lần làm mới)
  let ft = 'all';
  const filter = () => {
    data.querySelectorAll('[data-ft]').forEach((b) => press(b, b.dataset.ft === ft));
    data.querySelectorAll('.tv-feed li[data-k]').forEach((li) => { li.hidden = ft !== 'all' && li.dataset.k !== ft; });
  };
  data.addEventListener('click', (ev) => { const b = ev.target.closest('[data-ft]'); if (b) { ft = b.dataset.ft; filter(); } });

  // Việc mới: thông báo nhỏ, tùy chọn bay tới
  const toast = root.querySelector('.tv-toast'), follow = root.querySelector('[data-follow]');
  const following = () => follow && follow.getAttribute('aria-pressed') === 'true';
  function news(d) {
    if (!d) return;
    const keys = new Set(d.feed.map((e) => e.key));
    if (seen) {
      const fresh = d.feed.filter((e) => !seen.has(e.key));
      if (fresh.length) {
        const e = fresh[fresh.length - 1];
        toast.innerHTML = `<i class="${esc(e.kind || '')}"></i><b>${esc(e.rep || '')}</b> ${esc(e.text)}${e.outlet ? ` <span>· ${esc(e.outlet)}</span>` : ''}${fresh.length > 1 ? ` <span>(+${fresh.length - 1} việc khác)</span>` : ''}`;
        toast.classList.add('on'); setTimeout(() => toast.classList.remove('on'), 5000);
        if (following() && map && e.lat != null) map.flyTo([e.lat, e.lng], Math.max(map.getZoom(), 14), { duration: calm ? 0 : 1 });
      }
    }
    seen = keys;
  }

  function journey(id) {
    if (!map || !id) return;
    fetch(root.dataset.journey + encodeURIComponent(id), { credentials: 'same-origin', headers: { Accept: 'application/json' } }).then((r) => r.ok ? r.json() : null).then((j) => {
      if (trip) trip.remove();
      if (!j) return;
      trip = L.layerGroup().addTo(map);
      const pts = j.stops.filter((s) => s.lat != null && s.lng != null);
      for (let i = 1; i < pts.length; i++) {
        const a = pts[i - 1], b = pts[i], long = (new Date(b.atUtc) - new Date(a.atUtc)) / 60000 > 120;
        L.polyline([[a.lat, a.lng], [b.lat, b.lng]], { color: '#2A55BD', weight: 4, opacity: .8, dashArray: long ? '6 8' : null }).addTo(trip);
      }
      pts.forEach((s) => L.marker([s.lat, s.lng], { icon: L.divIcon({ className: 'jstop', html: `<b style="background:${s.kind === 'Visit' ? (s.sold ? '#15803D' : '#B45309') : s.kind === 'Receipt' ? '#2A55BD' : '#64748B'}">${s.seq}</b>`, iconSize: [26, 26], iconAnchor: [13, 13] }) })
        .bindTooltip(`${esc(s.at)} · ${esc(s.kindText)}${s.outletName ? '<br>' + esc(s.outletName) : ''}`).addTo(trip));
      if (pts.length) map.flyToBounds(L.latLngBounds(pts.map((s) => [s.lat, s.lng])).pad(0.25), { maxZoom: 16, duration: calm ? 0 : .8 });
      root.querySelector('[data-jnote]').hidden = false;
    });
  }

  function show(k) {
    tab = k;
    data.querySelectorAll('[data-tab]').forEach((b) => b.setAttribute('aria-selected', b.dataset.tab === k ? 'true' : 'false'));
    data.querySelectorAll('[data-panel]').forEach((p) => { p.hidden = p.dataset.panel !== k; });
  }
  data.addEventListener('click', (ev) => {
    const t = ev.target.closest('[data-tab],[data-open]'); if (t) show(t.dataset.tab || t.dataset.open);
    const r = ev.target.closest('[data-rep]'); if (r) journey(r.dataset.rep);
  });

  const pauseBtn = root.querySelector('[data-pause]');
  function pause(on) { paused = on; pauseBtn.setAttribute('aria-pressed', on ? 'true' : 'false'); pauseBtn.querySelector('span').textContent = on ? 'Tiếp tục' : 'Tạm dừng'; root.classList.toggle('tv-paused', on); }
  pauseBtn.addEventListener('click', () => pause(!paused));
  document.body.addEventListener('htmx:beforeRequest', (ev) => { if (paused && ev.detail.elt === data) ev.preventDefault(); });
  document.body.addEventListener('htmx:afterSwap', (ev) => { if (ev.detail.target !== data) return; show(tab); filter(); news(draw(false)); });

  const full = () => { if (!document.fullscreenElement && root.requestFullscreen) root.requestFullscreen().catch(() => {}); else if (document.exitFullscreen) document.exitFullscreen(); };
  root.querySelector('[data-full]').addEventListener('click', full);
  document.addEventListener('keydown', (ev) => {
    if (ev.target.closest('input, select, textarea')) return;
    if (ev.key === ' ') { ev.preventDefault(); pause(!paused); }
    else if (/^[1-5]$/.test(ev.key)) { const b = data.querySelectorAll('[data-tab]')[+ev.key - 1]; if (b) show(b.dataset.tab); }
    else if (ev.key === 'f' || ev.key === 'F') { clearTrip(); overview(null, true); }
    else if (ev.key === 'Escape' && !document.fullscreenElement) location.href = root.querySelector('[data-exit]').href;
  });

  const clock = root.querySelector('[data-clock]');
  setInterval(() => { clock.textContent = new Date().toLocaleTimeString('vi-VN', { hour: '2-digit', minute: '2-digit', timeZone: 'Asia/Ho_Chi_Minh' }); }, 15000);

  show(tab);
  filter();
  news(draw(true));
})();

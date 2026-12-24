// Bản đồ điều hành (navigation.md §3): quân cờ phân hiệu, khu vực, điểm bán hoặc điểm dừng hành trình; bấm chấm để đi sâu.
// Có file ranh giới (GeoJSON) thì vẽ thêm đường viền; không có thì chỉ vẽ chấm tại trọng tâm, không tự vẽ ranh giới.
(() => {
  const box = document.getElementById('omap');
  if (!box || typeof L === 'undefined') return;
  const colors = { good: '#15803D', watch: '#B45309', weak: '#B91C1C', none: '#94A3B8' };
  const map = bsMap.create(box, { map: { zoomSnap: .25 } }), esc = bsMap.esc;
  const fmt = new Intl.NumberFormat('vi-VN');
  const dk = (hex, f) => '#' + [16, 8, 0].map((b) => Math.round((parseInt(hex.slice(1), 16) >> b & 255) * f).toString(16).padStart(2, '0')).join('');
  const SH = '<ellipse cx="24" cy="49" rx="15" ry="3.2" fill="rgba(15,23,42,.28)"/>';
  const box3 = (x, y, w, h, d, wall, roof) =>
    `<polygon points="${x + w},${y} ${x + w + d},${y - d * .6} ${x + w + d},${y + h - d * .6} ${x + w},${y + h}" fill="${dk(wall, .82)}"/>` +
    `<rect x="${x}" y="${y}" width="${w}" height="${h}" fill="${wall}"/>` +
    `<polygon points="${x},${y} ${x + d},${y - d * .6} ${x + w + d},${y - d * .6} ${x + w},${y}" fill="${roof}"/>`;
  const KIND = {
    branch: (c) => `${SH}${box3(6, 16, 28, 32, 9, c, dk(c, .8))}<g fill="rgba(255,255,255,.85)"><rect x="10" y="21" width="5" height="5"/><rect x="18" y="21" width="5" height="5"/><rect x="26" y="21" width="5" height="5"/><rect x="10" y="30" width="5" height="5"/><rect x="18" y="30" width="5" height="5"/><rect x="26" y="30" width="5" height="5"/></g><rect x="16.5" y="39" width="8" height="9" fill="${dk(c, .55)}"/>`,
    area: (c) => `${SH}${box3(4, 28, 15, 20, 6, '#FFF6E8', c)}${box3(21, 22, 16, 26, 7, '#FFFDF7', dk(c, .8))}<g fill="#BFDBFE"><rect x="8" y="33" width="4" height="4"/><rect x="25" y="27" width="4" height="4"/><rect x="31" y="27" width="4" height="4"/><rect x="25" y="35" width="4" height="4"/></g>`,
    outlet: (c) => `${SH}<polygon points="31,27 37,23 37,44 31,48" fill="#E7DCC9"/><rect x="11" y="27" width="20" height="21" fill="#FFF8EC"/><polygon points="8,28 21,13 34,28" fill="${c}"/><polygon points="21,13 27,9 40,24 34,28" fill="${dk(c, .72)}"/><rect x="10" y="29" width="22" height="5" fill="#fff"/><g fill="${c}"><rect x="10" y="29" width="3.7" height="5"/><rect x="17.3" y="29" width="3.7" height="5"/><rect x="24.6" y="29" width="3.7" height="5"/></g><rect x="18" y="37" width="7" height="11" rx="1" fill="${dk(c, .6)}"/>`,
  };
  const SIZE = { branch: 52, area: 48, outlet: 28 };
  // Thẻ xem nhanh khi rê chuột (như bản mẫu): tên, sản lượng, so cùng kỳ, gợi ý bấm. Điểm bán: thẻ có ảnh lấy từ máy chủ
  const BAND = { good: 'Bằng hoặc hơn cùng kỳ', watch: 'Hơi thấp hơn cùng kỳ', weak: 'Thấp hơn rõ so cùng kỳ', none: 'Chưa có số so sánh' };
  const HEALTH = { good: 'Ổn định', watch: 'Cần chú ý', weak: 'Sắp mất', none: 'Chưa đủ dữ liệu' };
  const KINDTXT = { branch: 'Phân hiệu', area: 'Khu vực', outlet: 'Điểm bán', stop: 'Điểm dừng' };
  const cardHtml = (n, c) => {
    const row = (k, v) => `<div class="tkt-r"><span>${k}</span><b>${v}</b></div>`, outlet = n.kind === 'outlet';
    const pct = n.badge && /%$/.test(n.badge) ? parseFloat(n.badge) : null;
    return `<div class="tkt"><div class="tkt-b"><div class="tkt-h"><b>${esc(n.name)}</b><span class="tkt-k" style="--c:${c}">${KINDTXT[n.kind] || ''}</span></div>`
      + `<div class="tkt-s"><i class="dot" style="background:${c}"></i> ${outlet ? HEALTH[n.band] || '' : BAND[n.band] || ''}</div>`
      + (n.value ? row(n.kind === 'stop' ? 'Bán' : 'Sản lượng', fmt.format(n.value) + ' bao') : '')
      + (pct != null ? row('So cùng kỳ', esc(n.badge)) : '')
      + (pct != null ? `<div class="tkt-bar"><i style="width:${Math.min(100, pct)}%;background:${c}"></i></div>` : '')
      + (n.href ? `<div class="tkt-f">${n.kind === 'outlet' ? 'Bấm để mở hồ sơ điểm bán' : 'Bấm để đi sâu'}</div>` : '') + '</div></div>';
  };
  const full = new Map();
  const hoverCard = (m, n, c) => {
    m.bindTooltip(cardHtml(n, c), { direction: 'top', opacity: 1, className: 'omap-tip' });
    if (n.kind !== 'outlet' || !/^\d+$/.test(n.id)) return;
    m.once('mouseover', () => {
      if (full.has(n.id)) return;
      full.set(n.id, fetch(`/admin/diem-ban/the/${n.id}`, { credentials: 'same-origin', headers: { 'HX-Request': 'true' } }).then((r) => (r.ok ? r.text() : null)).then((h) => { if (h) { m.setTooltipContent(h); if (m.isTooltipOpen()) m.openTooltip(); } }).catch(() => {}));
    });
  };

  const bandOf = (p) => (p >= 97 ? 'good' : p >= 85 ? 'watch' : 'weak');
  // Nhãn "% so cùng kỳ" có màu theo chính con số đó; nhãn khác theo mức tô của bản đồ
  const pctBand = (n) => { const p = parseInt(n.badge, 10); return isNaN(p) || !box.dataset.pct ? n.band : bandOf(p); };
  const plate = (n, big, small) => `<b>${esc(n.name)}</b><strong>${esc(big ?? '–')}</strong><small>${esc(small)}</small>`;

  // Thẻ tên, khung ngắm nối với bảng bên phải, thanh tua 8 tuần
  function overlay(places, d, ringOf, big) {
    const now = (n) => plate(n, n.badge, fmt.format(n.value) + ' bao');
    const lab = bsMap.labels(map, places.map(({ n, kind, band }) => ({ id: n.id, latlng: [n.lat, n.lng], r: SIZE[kind] / 2, dy: SIZE[kind] / 2, band, href: n.href, weight: n.value, html: now(n), label: `${n.name}, ${n.badge ?? ''}, ${fmt.format(n.value)} bao` })));
    const rows = [...document.querySelectorAll('.ops-rank a.rk2')];
    const aim = (id) => {
      box.classList.toggle('aiming', id != null);
      places.forEach(({ n, m }) => { m.getElement()?.classList.toggle('aim', n.id === id); const l = lab.of(n.id); l.el.classList.toggle('aim', n.id === id); l.g.classList.toggle('aim', n.id === id); });
      rows.forEach((r) => r.classList.toggle('aim', id != null && r.getAttribute('href') === places.find((p) => p.n.id === id)?.n.href));
    };
    const wire = (el, id) => { el.addEventListener('pointerenter', () => aim(id)); el.addEventListener('pointerleave', () => aim(null)); el.addEventListener('focus', () => aim(id)); el.addEventListener('blur', () => aim(null)); };
    places.forEach(({ n, m }) => {
      m.on('mouseover', () => aim(n.id)).on('mouseout', () => aim(null));
      const l = lab.of(n.id).el; wire(l, n.id); l.addEventListener('click', (e) => { if (!n.href || e.ctrlKey || e.metaKey || e.shiftKey) return; e.preventDefault(); bsGo(n.href); });
      const r = rows.find((x) => x.getAttribute('href') === n.href); if (r) wire(r, n.id);
    });

    const weeks = places.filter((p) => p.n.weeks?.length), from = d.weeksFrom && new Date(d.weeksFrom + 'T00:00:00Z');
    if (!from || !weeks.length) return;
    const day = (i, plus) => { const t = new Date(+from + (i * 7 + plus) * 864e5); return String(t.getUTCDate()).padStart(2, '0') + '/' + String(t.getUTCMonth() + 1).padStart(2, '0'); };
    const top = Math.max(1, ...weeks.flatMap((p) => p.n.weeks));
    const paint = ({ n, m, ring, kind, r }, band, html, radius) => {
      const l = lab.of(n.id), c = colors[band] || colors.none; l.el.innerHTML = html; l.el.dataset.band = l.g.dataset.band = band;
      m.getElement().querySelector('svg').innerHTML = KIND[kind](c); ring.setStyle({ color: c, fillColor: c }); bsMap.tween(ring.getRadius(), radius, (v) => ring.setRadius(v));
    };
    bsMap.timeline(box, {
      title: 'Xem lại 8 tuần', note: '% so với tuần thường',
      steps: weeks[0].n.weeks.map((_, i) => ({ label: `Tuần ${day(i, 0)} đến ${day(i, 6)}`, value: weeks.reduce((s, p) => s + p.n.weeks[i], 0) })).map((s) => ({ ...s, text: fmt.format(s.value) + ' bao' })),
      onStep: (i) => {
        weeks.forEach((p) => {
          if (i == null) { paint(p, p.n.band, now(p.n), p.n.value > 0 ? ringOf(p.n.value, big) : 0); lab.of(p.n.id).el.dataset.band = p.band; return; }
          const v = p.n.weeks[i], usual = p.n.weeks.reduce((a, b) => a + b, 0) / p.n.weeks.length, pct = usual > 0 ? Math.round(100 * v / usual) : null;
          paint(p, pct == null ? 'none' : bandOf(pct), plate(p.n, pct == null ? null : pct + '%', fmt.format(v) + ' bao'), v > 0 ? ringOf(v, top) : 0);
        });
        lab.place();
      },
    });
  }

  fetch(box.dataset.url, { credentials: 'same-origin', headers: { Accept: 'application/json' } }).then((r) => r.ok ? r.json() : null).then((d) => {
    if (!d) return;
    if (d.boundary) {
      fetch(d.boundary, { credentials: 'same-origin' }).then((r) => r.ok ? r.json() : null).then((g) => {
        if (g) L.geoJSON(g, { style: { color: '#475569', weight: 1, fillOpacity: 0.04 }, interactive: false }).addTo(map).bringToBack();
      }).catch(() => {});
    }
    const pts = [];
    const stops = d.nodes.filter((n) => n.kind === 'stop').sort((a, b) => a.seq - b.seq);
    if (stops.length > 1) L.polyline(stops.map((n) => [n.lat, n.lng]), { color: '#2A55BD', weight: 3, opacity: .6 }).addTo(map);
    // Vòng sản lượng: diện tích tỷ lệ với số bao, đơn vị lớn nhất bán kính 46 px
    const big = Math.max(1, ...d.nodes.filter((n) => n.kind === 'branch' || n.kind === 'area').map((n) => n.value));
    const places = [], ringOf = (v, top) => 14 + 32 * Math.sqrt(v / top);
    d.nodes.forEach((n) => {
      pts.push([n.lat, n.lng]);
      const c = colors[n.band] || colors.none;
      let m;
      if (n.kind === 'stop') {
        m = L.marker([n.lat, n.lng], { icon: L.divIcon({ className: 'jstop', html: `<b style="background:${c}">${n.seq}</b>`, iconSize: [26, 26], iconAnchor: [13, 13] }) });
      } else {
        // Quân cờ theo design-system.md 6a2: phân hiệu = tòa nhà, khu vực = cụm 2 nhà, điểm bán = nhà mái dốc; màu = so cùng kỳ / sức khỏe
        const kind = KIND[n.kind] ? n.kind : 'outlet', s = SIZE[kind], h = Math.round(s * 52 / 48);
        const ring = kind === 'outlet' ? null : L.circleMarker([n.lat, n.lng], { radius: n.value > 0 ? ringOf(n.value, big) : 0, color: c, weight: 1.5, opacity: .55, fillColor: c, fillOpacity: .14, interactive: false }).addTo(map);
        m = L.marker([n.lat, n.lng], { icon: L.divIcon({ className: 'lf', html: `<div class="tk"><svg viewBox="0 0 48 52" width="${s}" height="${h}">${KIND[kind](c)}</svg></div>`, iconSize: [s, h], iconAnchor: [s / 2, h - 3], tooltipAnchor: [0, -h + 6] }), riseOnHover: true });
        // Tên và % nằm ở thẻ có đường dẫn (map-kit.js), tự né nhau khi các nơi nằm sát
        if (ring) places.push({ n, m, ring, kind, band: pctBand(n) });
      }
      m.addTo(map);
      hoverCard(m, n, c);
      if (n.href) m.on('click', () => { bsGo(n.href); });
    });
    if (places.length) overlay(places, d, ringOf, big);
    // Không phóng sát mức đường phố: cấp tỉnh/phân hiệu nhìn cả vùng, cấp khu vực mới tới mức xã
    const zoom = { company: 9, branch: 11 }[d.level] || 14;
    if (pts.length === 1) map.setView(pts[0], zoom);
    else if (pts.length) map.fitBounds(L.latLngBounds(pts), { paddingTopLeft: [48, 56], paddingBottomRight: [48, places.length ? (innerWidth > 900 ? 128 : 176) : 48], maxZoom: zoom });
  });
})();

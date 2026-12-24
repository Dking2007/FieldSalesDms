// Hành trình một ngày (BR-121..123): điểm đánh số theo giờ, nối thành đường (nét đứt khi cách nhau hơn 2 giờ), thanh phát lại chạy lần lượt theo thứ tự.
// Thứ tự các điểm đã đến, không phải đường đi thật. Bản đồ không tải được thì danh sách bên dưới vẫn xem được.
(() => {
  const box = document.getElementById('jmap');
  if (!box || typeof L === 'undefined') return;
  const seek = document.querySelector('[data-seek]'), play = document.querySelector('[data-play]'), now = document.querySelector('[data-now]');
  const map = bsMap.create(box, { center: [21.85, 106.76], zoom: 11 });
  const group = L.layerGroup().addTo(map);
  const color = (s) => s.kind === 'Visit' ? (s.sold ? '#15803D' : '#B45309') : s.kind === 'Receipt' ? '#2A55BD' : '#64748B';
  const esc = (t) => String(t ?? '').replace(/[&<>"']/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
  let stops = [], markers = {}, timer = null;

  function draw(upto) {
    group.clearLayers(); markers = {};
    const shown = stops.filter((s) => s.seq <= upto && s.lat != null && s.lng != null);
    for (let i = 1; i < shown.length; i++) {
      const a = shown[i - 1], b = shown[i];
      const long = (new Date(b.atUtc) - new Date(a.atUtc)) / 60000 > 120;
      L.polyline([[a.lat, a.lng], [b.lat, b.lng]], { color: '#2A55BD', weight: 3, opacity: .7, dashArray: long ? '6 8' : null }).addTo(group);
    }
    shown.forEach((s) => {
      const icon = L.divIcon({ className: 'jstop', html: `<b style="background:${color(s)}">${s.seq}</b>`, iconSize: [26, 26], iconAnchor: [13, 13] });
      markers[s.seq] = L.marker([s.lat, s.lng], { icon }).addTo(group)
        .bindPopup(`<b>${esc(s.at)}</b> · ${esc(s.kindText)}${s.outletName ? '<br>' + esc(s.outletName) : ''}${s.dwellMinutes != null ? '<br>Tại điểm khoảng ' + s.dwellMinutes + ' phút' : ''}`);
    });
    const cur = stops.find((s) => s.seq === upto);
    if (now) now.textContent = cur ? `${cur.seq}. ${cur.at} · ${cur.kindText}${cur.outletName ? ', ' + cur.outletName : ''}` : '';
    document.querySelectorAll('tr[data-seq]').forEach((tr) => tr.classList.toggle('on', +tr.dataset.seq === upto));
    return shown;
  }

  fetch(box.dataset.url, { credentials: 'same-origin', headers: { Accept: 'application/json' } }).then((r) => r.ok ? r.json() : null).then((j) => {
    if (!j) return;
    stops = j.stops;
    const shown = draw(stops.length);
    if (shown.length) map.fitBounds(L.latLngBounds(shown.map((s) => [s.lat, s.lng])).pad(0.2), { maxZoom: 16 });
  });

  if (seek) seek.addEventListener('input', () => { stop(); const v = +seek.value; draw(v); if (markers[v]) map.panTo(markers[v].getLatLng()); });
  window.bsPage?.signal.addEventListener('abort', stop);
  function stop() { if (timer) { clearInterval(timer); timer = null; } }
  if (play) play.addEventListener('click', () => {
    if (timer) return stop();
    let i = +seek.value >= stops.length ? 0 : +seek.value;
    timer = setInterval(() => {
      i++; seek.value = i; draw(i);
      if (markers[i]) { map.panTo(markers[i].getLatLng()); markers[i].openPopup(); }
      if (i >= stops.length) stop();
    }, 1200);
  });
  document.querySelectorAll('tr[data-seq]').forEach((tr) => tr.addEventListener('click', () => {
    const m = markers[+tr.dataset.seq];
    if (m) { map.flyTo(m.getLatLng(), Math.max(map.getZoom(), 15)); m.openPopup(); }
  }));
})();

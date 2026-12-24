// A19: bản đồ nhỏ điểm mới cạnh điểm có thể trùng, hộp xác nhận "Gộp hai điểm". Tên điểm chỉ đặt bằng textContent.
(() => {
  const sig = { signal: window.bsPage?.signal };
  const tiles = 'https://tile.openstreetmap.org/{z}/{x}/{y}.png';
  const pin = (n, first) => L.divIcon({ className: 'vf-pin' + (first ? ' new' : ''), html: '<span></span>', iconSize: [26, 26], iconAnchor: [13, 13] });

  function maps(root) {
    root.querySelectorAll('[data-verify-map]').forEach((box) => {
      if (box._map || typeof L === 'undefined') return;
      const pts = box.dataset.points.split(';').map((p) => p.split(',').map(Number)).filter((p) => p.every(Number.isFinite));
      if (!pts.length) return;
      window.bsMapFit?.();
      const map = L.map(box, { scrollWheelZoom: false, attributionControl: true });
      box._map = map;
      // Đặt khung trước khi thêm điểm: Leaflet chỉ tạo phần tử của điểm khi bản đồ đã có khung
      if (pts.length > 1) map.fitBounds(pts, { padding: [30, 30], maxZoom: 18 }); else map.setView(pts[0], 17);
      L.tileLayer(tiles, { maxZoom: 19, referrerPolicy: 'strict-origin-when-cross-origin', attribution: '&copy; OpenStreetMap' }).addTo(map);
      L.circle(pts[0], { radius: 300, color: '#1D4ED8', weight: 1, dashArray: '4 4', fillOpacity: 0.05 }).addTo(map);
      pts.forEach((p, i) => {
        const m = L.marker(p, { icon: pin(i + 1, i === 0), keyboard: false }).addTo(map);
        m.getElement().querySelector('span').textContent = String(i + 1);
      });
    });
  }

  document.addEventListener('click', (e) => {
    const open = e.target.closest('[data-merge-open]');
    if (open) {
      const dlg = document.getElementById('merge-dlg');
      const f = dlg.querySelector('form');
      f.dataset.source = open.dataset.source;
      f.dataset.target = open.dataset.target;
      dlg.querySelector('[data-name="source"]').textContent = open.dataset.sourceName;
      dlg.querySelector('[data-name="target"]').textContent = open.dataset.targetName;
      f.querySelector('input[value="target"]').checked = true;
      fill(f);
      dlg.showModal();
      return;
    }
    if (e.target.closest('[data-dlg-close]')) e.target.closest('dialog').close();
  }, sig);

  // Giữ lại điểm đã có (mặc định): nguồn = điểm mới. Chọn giữ điểm mới thì đảo lại.
  function fill(f) {
    const keepNew = f.querySelector('input[name="keep"]:checked').value === 'source';
    f.querySelector('[name="sourceId"]').value = keepNew ? f.dataset.target : f.dataset.source;
    f.querySelector('[name="targetId"]').value = keepNew ? f.dataset.source : f.dataset.target;
  }
  document.addEventListener('change', (e) => { if (e.target.name === 'keep') fill(e.target.form); }, sig);
  document.addEventListener('htmx:beforeRequest', (e) => { const d = e.target.closest?.('dialog'); if (d?.open) d.close(); }, sig);
  document.addEventListener('htmx:afterSwap', (e) => maps(e.target), sig);
  maps(document);
})();

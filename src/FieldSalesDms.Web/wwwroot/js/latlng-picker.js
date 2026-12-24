// Chọn vị trí trên bản đồ (_LatLngPicker.cshtml). Không có mạng ra ngoài thì vẫn gõ được tọa độ.
document.querySelectorAll('[data-latlng-picker]').forEach((box) => {
  const $ = (s) => box.querySelector(s), lat = $('[data-lat]'), lng = $('[data-lng]'), off = lat.matches(':disabled');
  const read = () => { const p = [lat.value, lng.value].map((v) => parseFloat(v)); return p.every(Number.isFinite) ? p : null; };
  const at = read(), map = L.map($('[data-map]'), { scrollWheelZoom: false }).setView(at ?? box.dataset.center.split(',').map(Number), at ? 16 : 10);
  L.tileLayer('https://tile.openstreetmap.org/{z}/{x}/{y}.png', { maxZoom: 19, referrerPolicy: 'strict-origin-when-cross-origin', attribution: '&copy; OpenStreetMap' }).addTo(map);
  let pin;
  const show = (p) => {
    if (!p) { pin?.remove(); pin = null; return; }
    if (pin) pin.setLatLng(p);
    else pin = L.marker(p, { draggable: !off, alt: 'Vị trí đã chọn' }).addTo(map).on('dragend', () => write(pin.getLatLng()));
  };
  const write = (p) => { lat.value = p.lat.toFixed(6); lng.value = p.lng.toFixed(6); show(p); };
  show(at);
  if (off) return;
  map.on('click', (e) => write(e.latlng));
  [lat, lng].forEach((i) => i.addEventListener('change', () => { const p = read(); show(p); if (p) map.setView(p, 16); }));
  $('[data-clear]').addEventListener('click', () => { lat.value = lng.value = ''; show(null); });
});

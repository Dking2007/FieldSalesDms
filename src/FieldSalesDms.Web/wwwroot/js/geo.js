// Vị trí một lần (BR-120): getCurrentPosition khi mở trang, không theo dõi liên tục, không gửi nền.
// BsGeo.once() → {lat, lng, accuracy} hoặc null. BsGeo.label(m) → "cách 150 m", "cách 1,2 km".
// <div data-geo-load="/duong-dan">: lấy vị trí rồi htmx tải đường dẫn kèm lat, lng, acc vào khung đó (data-geo-always: tải cả khi
// không có vị trí, để hiện nút Thử lại); nút [data-geo-retry] thử lại.
(() => {
  const once = (o = {}) => new Promise((ok) => {
    if (!navigator.geolocation) { ok(null); return; }
    navigator.geolocation.getCurrentPosition(
      (p) => ok({ lat: p.coords.latitude, lng: p.coords.longitude, accuracy: p.coords.accuracy }),
      () => ok(null), { enableHighAccuracy: true, maximumAge: 0, timeout: o.timeout || 15000 });
  });
  const label = (m) => m < 1000 ? `cách ${Math.round(m / 10) * 10} m`
    : `cách ${(m / 1000).toLocaleString('vi-VN', { maximumFractionDigits: 1 })} km`;
  window.BsGeo = { once, label };
  const marks = [...document.querySelectorAll('[data-geo-load]')];
  if (!marks.length) return;
  const run = async () => {
    const p = await once();
    const q = p ? `lat=${p.lat.toFixed(6)}&lng=${p.lng.toFixed(6)}&acc=${Math.round(p.accuracy)}` : '';
    marks.forEach((m) => {
      const u = m.dataset.geoLoad;
      if (window.htmx && (p || m.hasAttribute('data-geo-always'))) htmx.ajax('GET', q ? u + (u.includes('?') ? '&' : '?') + q : u, { target: m, swap: 'innerHTML' });
    });
    document.dispatchEvent(new CustomEvent('geo:once', { detail: p }));
  };
  document.addEventListener('click', (e) => { if (e.target.closest('[data-geo-retry]')) run(); });
  run();
})();

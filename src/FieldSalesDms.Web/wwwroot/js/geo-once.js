// Lấy vị trí đúng một lần (BR-120): getCurrentPosition, không theo dõi liên tục.
// <span data-geo-once> trong form: điền ô Lat, Lng của form. Có data-geo-reload và người dùng chưa chọn gì thì mở lại trang kèm ?lat=&lng=
// để máy chủ chọn sẵn nơi gần nhất (BR-194).
// <div data-geo-once="/duong-dan">: lấy vị trí rồi htmx tải đường dẫn kèm ?lat=&lng=&acc= vào chính khung đó (thẻ nơi quen, BR-191);
// bị từ chối hoặc hết giờ thì tải đường dẫn không tọa độ để hiện nút Thử lại.
(() => {
  const mark = document.querySelector('[data-geo-once]'); if (!mark) return;
  const url = mark.getAttribute('data-geo-once');
  const opts = { enableHighAccuracy: true, timeout: 15000, maximumAge: 60000 };

  if (url) {
    const load = (q) => { if (window.htmx) htmx.ajax('GET', url + q, { target: mark, swap: 'innerHTML' }); };
    const once = () => {
      if (!navigator.geolocation) { load(''); return; }
      navigator.geolocation.getCurrentPosition(
        (p) => load(`?lat=${p.coords.latitude.toFixed(6)}&lng=${p.coords.longitude.toFixed(6)}&acc=${Math.round(p.coords.accuracy)}`),
        () => load(''), opts);
    };
    mark.addEventListener('click', (e) => { if (e.target.closest('[data-geo-retry]')) { mark.innerHTML = '<p class="f-near muted">Đang lấy vị trí…</p>'; once(); } });
    once();
    return;
  }

  if (!navigator.geolocation) return;
  const f = mark.closest('form') || document;
  let touched = false; f.addEventListener('change', () => { touched = true; });
  navigator.geolocation.getCurrentPosition((p) => {
    const lat = p.coords.latitude.toFixed(6), lng = p.coords.longitude.toFixed(6);
    f.querySelectorAll('input[name=Lat]').forEach((i) => { i.value = lat; });
    f.querySelectorAll('input[name=Lng]').forEach((i) => { i.value = lng; });
    document.dispatchEvent(new CustomEvent('geo:once', { detail: { lat, lng } }));
    const u = new URL(location.href);
    if (mark.hasAttribute('data-geo-reload') && !touched && !u.searchParams.has('lat')) {
      u.searchParams.set('lat', lat); u.searchParams.set('lng', lng); location.replace(u);
    }
  }, () => {}, opts);
})();

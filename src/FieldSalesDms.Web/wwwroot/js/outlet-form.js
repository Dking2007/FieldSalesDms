// Thêm điểm bán F8: GPS một lần (hoặc lấy từ thẻ nơi quen), ảnh mặt tiền trong trang, chủ điểm đồng ý (BR-207); lưu qua BsOutbox (BR-199).
(() => {
  const f = document.querySelector('form[data-outlet-form]');
  if (!f) return;
  const $ = (s) => f.querySelector(s), v = (n) => (f.elements[n]?.value || '').trim();
  let gps = f.dataset.lat ? { lat: +f.dataset.lat, lng: +f.dataset.lng, accuracy: null } : null, photo = null;
  const say = (t) => { const p = $('[data-err]'); p.textContent = t || ''; p.hidden = !t; };
  const box = $('[data-gps]');
  const located = () => { box.className = gps ? 'f-gps ok' : 'f-gps far'; box.innerHTML = gps ? 'Đã lấy vị trí của điểm bán.' : 'Không lấy được vị trí. <button type="button" class="f-link" data-gps-retry>Thử lại</button>'; };
  const locate = async () => { box.className = 'f-gps'; box.textContent = 'Đang lấy vị trí…'; gps = (await BsGeo.once()) || gps; located(); };
  if (gps) located(); else locate();

  const view = $('[data-cam-view]'), video = $('[data-cam-video]'), file = $('[data-cam-fallback]');
  const stamp = () => ({ outlet: v('Name') || 'Điểm mới', rep: f.dataset.rep, lat: gps?.lat, lng: gps?.lng });
  const took = (p) => { photo = p; const img = $('[data-cam-pic]'); img.src = URL.createObjectURL(p.thumb); img.hidden = false; $('[data-cam-label]').textContent = 'Chụp lại'; };
  // Màn camera phủ kín: dấu xem trước đúng chữ sẽ in lên ảnh
  let tick = null;
  const preview = () => { const b = $('[data-cam-stamp]'); if (!b) return; b.replaceChildren(...BsCamera.lines(stamp()).map((t) => Object.assign(document.createElement('span'), { textContent: t }))); };
  const shut = () => { BsCamera.close(); view.hidden = true; clearInterval(tick); document.body.classList.remove('f-cam-on'); };
  $('[data-cam-open]').addEventListener('click', async () => {
    if (!BsCamera.can()) { file.click(); return; }
    try {
      view.hidden = false; document.body.classList.add('f-cam-on'); preview(); tick = setInterval(preview, 1000);
      await BsCamera.open(video); $('[data-cam-shot]').focus();
    } catch { shut(); file.click(); }
  });
  $('[data-cam-shot]').addEventListener('click', async () => { took(await BsCamera.capture(video, { stamp: stamp() })); shut(); });
  $('[data-cam-close]').addEventListener('click', shut);
  document.addEventListener('keydown', (e) => { if (e.key === 'Escape' && !view.hidden) shut(); });
  file.addEventListener('change', async () => { if (file.files[0]) took(await BsCamera.fromFile(file.files[0], { stamp: stamp() })); file.value = ''; });
  f.addEventListener('click', (e) => { if (e.target.closest('[data-gps-retry]')) locate(); });

  const done = (title, text, outletId) => {
    f.hidden = true;
    const s = document.querySelector('[data-done]'); s.hidden = false;
    s.querySelector('[data-done-title]').textContent = title; s.querySelector('[data-done-text]').textContent = text;
    const a = s.querySelector('[data-done-visit]'); if (outletId) { a.href = `/field/phieu-don/${outletId}`; a.hidden = false; }
    scrollTo(0, 0);
  };
  f.addEventListener('submit', async (e) => {
    e.preventDefault();
    const digits = v('Phone').replace(/\D/g, '').replace(/^84(?=\d{9}$)/, '0');
    const err = !/^0\d{9}$/.test(digits) ? 'Số điện thoại phải có 10 số, bắt đầu bằng 0'
      : v('Name').length < 3 ? 'Nhập tên điểm bán, từ 3 đến 150 ký tự.' : !v('CommuneId') ? 'Chọn xã, phường.'
      : !f.elements.OwnerConsent.checked ? 'Cần chủ điểm đồng ý trước khi lưu' : null;
    say(err); if (err) return;
    const body = {
      clientId: VisitCalcUuid(), phone: digits, name: v('Name'), ownerName: v('OwnerName') || null, address: v('Address') || null, communeId: +v('CommuneId'),
      type: (f.querySelector('input[name=Type]:checked') || {}).value || 'Grocery', latitude: gps?.lat ?? null, longitude: gps?.lng ?? null,
      accuracyMeters: gps?.accuracy ?? null, frontPhotoId: null, ownerConsent: true, label: `Điểm mới: ${v('Name')}`,
    };
    const meta = photo && { blob: photo.blob, thumb: photo.thumb, meta: { takenAt: photo.takenAt.toISOString(), lat: gps?.lat ?? null, lng: gps?.lng ?? null, dHash: photo.dhash, fallback: photo.fallback } };
    $('[data-save]').disabled = true;
    try {
      let got = null;
      const on = (ev) => { if (ev.detail.clientId === body.clientId) got = ev.detail.result; };
      document.addEventListener('outbox:sent', on);
      await BsOutbox.enqueue('outlet', body, meta);
      document.removeEventListener('outbox:sent', on);
      if (got) { done('Đã lưu điểm bán', 'Dùng được ngay, chờ Giám sát xác minh.', got.outletId); return; }
      const left = (await BsOutbox.items()).find((x) => x.clientId === body.clientId);
      if (left && left.state === 'error') { await BsOutbox.remove(body.clientId); throw new Error(left.lastError); }
      done('Đã lưu trong máy', 'Đang mất mạng. Điểm bán tự gửi khi có mạng.');
    } catch (ex) { say(ex.message || 'Không lưu được, thử lại.'); } finally { $('[data-save]').disabled = false; }
  });
  function VisitCalcUuid() {
    if (crypto.randomUUID) return crypto.randomUUID();
    return ([1e7] + -1e3 + -4e3 + -8e3 + -1e11).replace(/[018]/g, (c) => (c ^ crypto.getRandomValues(new Uint8Array(1))[0] & 15 >> c / 4).toString(16));
  }
})();

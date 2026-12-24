// Phiếu nhận hàng: kho theo nhà phân phối, nút −/+, chip cộng thêm vào sản phẩm đang chọn, tổng số bao, khóa nút khi chưa đủ.
// Máy chủ vẫn kiểm lại mọi thứ khi lưu.
(() => {
  const f = document.querySelector('form.f-receive'); if (!f) return;
  const num = (i) => parseInt(i.value, 10) || 0;
  const rows = () => [...f.querySelectorAll('[data-prod]')];
  let current = rows()[0];
  const mark = () => rows().forEach((r) => r.classList.toggle('on', r === current));
  const total = () => {
    const n = rows().reduce((s, r) => s + num(r.querySelector('input[inputmode]')), 0);
    const t = f.querySelector('[data-total]'); if (t) t.textContent = n.toLocaleString('vi-VN');
    const save = f.querySelector('[data-save]'); if (save) save.disabled = n <= 0;
  };
  const add = (row, d) => {
    if (!row) return;
    const i = row.querySelector('input[inputmode]'); const v = Math.max(0, num(i) + d);
    i.value = v || ''; current = row; mark(); total();
  };
  f.addEventListener('click', (e) => {
    const b = e.target.closest('[data-add],[data-chip]'); if (!b) return;
    if (b.dataset.chip) add(current, +b.dataset.chip); else add(b.closest('[data-prod]'), +b.dataset.add);
  });
  f.addEventListener('focusin', (e) => { const r = e.target.closest('[data-prod]'); if (r) { current = r; mark(); } });
  f.addEventListener('input', total);
  f.addEventListener('change', (e) => {
    if (e.target.name !== 'DistributorId') return;
    f.querySelectorAll('[data-wh-of]').forEach((g) => {
      const on = g.dataset.whOf === e.target.value; const boxes = [...g.querySelectorAll('input[name=WarehouseId]')];
      g.hidden = !on; if (!on) boxes.forEach((b) => { b.checked = false; });
      if (on && boxes.length === 1) boxes[0].checked = true;
    });
  });
  const photo = f.querySelector('#PhotoId'), next = f.querySelector('[data-need-photo]');
  if (photo && next) { const sync = () => { next.disabled = !photo.value; }; photo.addEventListener('change', sync); sync(); }
  if (current) mark();

  // Bước 3, nút Lưu: đi qua hàng đợi trong máy (BR-185, BR-199) để mất mạng lúc bấm vẫn không mất phiếu.
  // Máy chủ báo lỗi thì gửi form như cũ để hiện lỗi dưới ô; trình duyệt không có IndexedDB thì cũng gửi form như cũ.
  f.addEventListener('submit', async (e) => {
    if (!e.submitter || !e.submitter.hasAttribute('data-save') || !window.BsOutbox || !window.indexedDB || f.dataset.plain) return;
    e.preventDefault();
    const v = (n) => f.querySelector(`[name="${n}"]`)?.value || '';
    const lines = rows().map((r) => ({ productId: +r.querySelector('input[type=hidden]').value, quantity: num(r.querySelector('input[inputmode]')) })).filter((l) => l.quantity > 0);
    let device = localStorage.getItem('bs.device');
    if (!device && window.crypto && crypto.randomUUID) { device = crypto.randomUUID(); localStorage.setItem('bs.device', device); }
    const lat = parseFloat(v('Lat')), lng = parseFloat(v('Lng'));
    const body = {
      clientId: v('ClientId'), distributorId: +v('DistributorId'), warehouseId: +v('WarehouseId'), photoId: v('PhotoId'), documentNo: v('DocumentNo') || null,
      note: v('Note') || null, lines, latitude: isNaN(lat) ? null : lat, longitude: isNaN(lng) ? null : lng, deviceId: device,
      createdAtDevice: new Date().toISOString(), label: `Nhận hàng, ${lines.reduce((s, l) => s + l.quantity, 0).toLocaleString('vi-VN')} bao`,
    };
    let got = null;
    const on = (ev) => { if (ev.detail.clientId === body.clientId) got = ev.detail.result; };
    document.addEventListener('outbox:sent', on);
    await BsOutbox.enqueue('receipt', body);
    document.removeEventListener('outbox:sent', on);
    if (got) { location.href = `/field/hang?vua-nhan=${got.receiptId}`; return; }
    const left = (await BsOutbox.items()).find((x) => x.clientId === body.clientId);
    if (left && left.state === 'error') { await BsOutbox.remove(body.clientId); f.dataset.plain = '1'; e.submitter.click(); return; }
    f.insertAdjacentHTML('beforebegin', '<p class="f-note" role="status">Đã lưu phiếu nhận trong máy. Phiếu tự gửi khi có mạng, giữ đúng giờ lập.</p><a class="btn btn-primary f-big w-100" href="/field">Về Hôm nay</a>');
    f.hidden = true;
  });
})();

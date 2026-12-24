// Ký tay trên canvas (F5, BR-40), tự viết, không thư viện: pointer events, nút Xóa, isEmpty() khi chưa đủ 8 điểm vẽ, toDataURL('image/png').
// Dùng chung cho chốt ngày, bổ sung theo yêu cầu (F13), kiểm kê (F14). Trang chốt ngày: hỏi BsOutbox số phiếu chờ gửi; còn phiếu thì khóa nút và vẫn gửi số này lên để máy chủ chặn lần nữa (BR-185). GPS một lần (BR-120).
(() => {
  const c = document.querySelector('canvas[data-sign]');
  if (!c) return;
  const ctx = c.getContext('2d');
  let points = 0, down = false;
  const fit = () => {
    const r = c.getBoundingClientRect(), k = window.devicePixelRatio || 1;
    c.width = Math.round(r.width * k); c.height = Math.round(r.height * k);
    ctx.setTransform(k, 0, 0, k, 0, 0); ctx.lineWidth = 2.5; ctx.lineCap = 'round'; ctx.lineJoin = 'round'; ctx.strokeStyle = '#0F172A';
    points = 0;
  };
  const at = (e) => { const r = c.getBoundingClientRect(); return [e.clientX - r.left, e.clientY - r.top]; };
  c.addEventListener('pointerdown', (e) => { down = true; c.setPointerCapture(e.pointerId); ctx.beginPath(); ctx.moveTo(...at(e)); points++; e.preventDefault(); });
  c.addEventListener('pointermove', (e) => { if (!down) return; ctx.lineTo(...at(e)); ctx.stroke(); points++; e.preventDefault(); });
  ['pointerup', 'pointercancel', 'pointerleave'].forEach((t) => c.addEventListener(t, () => { down = false; }));
  const pad = { isEmpty: () => points < 8, clear: () => { ctx.clearRect(0, 0, c.width, c.height); points = 0; }, toDataURL: () => c.toDataURL('image/png') };
  window.BsSignature = pad;
  fit();
  addEventListener('resize', () => { if (pad.isEmpty()) fit(); });

  const f = c.closest('form');
  document.querySelector('[data-sign-clear]')?.addEventListener('click', pad.clear);
  const save = f.querySelector('[data-close-save]');
  // Trang khác (bổ sung, kiểm kê): chỉ cần chữ ký, không hỏi phiếu chờ gửi, không lấy GPS
  if (!save) {
    f.addEventListener('submit', (e) => {
      const empty = pad.isEmpty();
      f.querySelector('[data-sign-err]').hidden = !empty;
      if (empty) { e.preventDefault(); return; }
      f.querySelector('[data-sign-value]').value = pad.toDataURL();
    });
    return;
  }
  const warn = document.querySelector('[data-close-pending]');
  const check = async () => {
    const n = window.BsOutbox ? await BsOutbox.pendingCount().catch(() => 0) : 0;
    f.querySelector('[data-pending-value]').value = n;
    warn.hidden = !n; warn.textContent = n ? `Còn ${n} phiếu chờ gửi. Có mạng để gửi xong rồi mới chốt được.` : '';
    save.disabled = n > 0;
    return n;
  };
  check(); setInterval(check, 5000);
  if (window.BsGeo) BsGeo.once().then((p) => { if (!p) return; f.Lat.value = p.lat.toFixed(6); f.Lng.value = p.lng.toFixed(6); f.Acc.value = Math.round(p.accuracy); });
  // Chặn gửi ngay (hàm async không kịp preventDefault sau await), kiểm xong mới gửi bằng f.submit()
  f.addEventListener('submit', async (e) => {
    e.preventDefault();
    const empty = pad.isEmpty();
    f.querySelector('[data-sign-err]').hidden = !empty;
    if (empty || await check() > 0) return;
    f.querySelector('[data-sign-value]').value = pad.toDataURL();
    save.disabled = true;
    f.submit();
  });
})();

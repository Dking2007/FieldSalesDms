// Hồ sơ cần xử lý: chọn tất cả và đếm số người đã chọn trên nút gửi. Gắn một lần trên document vì htmx thay lại #hs sau mỗi lần gửi.
(() => {
  if (window.BsHoSo) { window.BsHoSo.sync(); return; }
  const sync = () => {
    const form = document.getElementById('hs-req');
    const btn = form?.querySelector('[data-send]');
    if (!btn) return;
    const picked = [...form.querySelectorAll('input[name="pick"]:checked')];
    const people = new Set(picked.map(i => i.value.split('|')[1])).size;
    btn.disabled = picked.length === 0;
    btn.textContent = picked.length === 0 ? 'Gửi yêu cầu cho người đã chọn' : `Gửi yêu cầu cho ${people} người`;
  };
  document.addEventListener('change', e => {
    if (!e.target.closest('#hs-req')) return;
    if (e.target.matches('[data-check-all]'))
      document.querySelectorAll('#hs-req input[name="pick"]').forEach(i => { i.checked = e.target.checked; });
    sync();
  });
  window.BsHoSo = { sync };
  sync();
})();

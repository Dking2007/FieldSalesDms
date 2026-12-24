// Khu /field (điện thoại), dùng chung mọi trang của _FieldLayout.
// 1. Bàn phím ảo: khi đang gõ thì ẩn thanh dưới và đẩy ô đang gõ lên trên thanh nút cố định (.f-foot), không để nút che chữ.
// 2. Gửi biểu mẫu thường (không htmx, không JS riêng): khóa nút ngay lần bấm đầu để không gửi hai lần.
(() => {
  const vv = window.visualViewport;
  let tall = vv ? vv.height : innerHeight;
  const typing = (el) => el && el.matches && el.matches('input:not([type=checkbox]):not([type=radio]):not([type=file]):not([type=hidden]),textarea,select');
  const fit = () => {
    const el = document.activeElement;
    if (!typing(el)) return;
    const bottom = vv ? vv.height + vv.offsetTop : innerHeight;
    const foot = document.querySelector('.f-foot');
    let limit = bottom;
    if (foot && !foot.contains(el) && getComputedStyle(foot).position === 'fixed') limit = Math.min(limit, foot.getBoundingClientRect().top);
    const r = el.getBoundingClientRect(), head = 64;
    if (r.bottom > limit - 12) scrollBy({ top: r.bottom - limit + 12 });
    else if (r.top < head) scrollBy({ top: r.top - head - 8 });
  };
  const sense = () => {
    const h = vv ? vv.height : innerHeight;
    if (h > tall) tall = h;
    document.body.classList.toggle('f-kb', h < tall * 0.75 && typing(document.activeElement));
    requestAnimationFrame(fit); // sau khi ẩn thanh dưới, nút cố định đã đổi chỗ
    clearTimeout(sense.t); sense.t = setTimeout(fit, 400); // nội dung phía trên có thể vừa đổi (dòng vị trí, ảnh)
  };
  (vv || window).addEventListener('resize', sense);
  document.addEventListener('focusin', (e) => { if (typing(e.target)) setTimeout(sense, 250); });
  document.addEventListener('focusout', () => setTimeout(() => { if (!typing(document.activeElement)) document.body.classList.remove('f-kb'); }, 100));

  document.addEventListener('submit', (e) => {
    const f = e.target;
    if (e.defaultPrevented || f.hasAttribute('data-visit-form') || f.hasAttribute('data-outlet-form') || f.hasAttribute('hx-post') || f.hasAttribute('data-close-form')) return;
    if (f.dataset.sent) { e.preventDefault(); return; }
    f.dataset.sent = '1';
    const b = e.submitter;
    if (b) setTimeout(() => { b.disabled = true; b.setAttribute('aria-busy', 'true'); }, 0);
    // Trang không đổi (lỗi kiểm tra phía máy chủ trả về cùng trang) thì mở lại sau vài giây
    setTimeout(() => { delete f.dataset.sent; if (b) { b.disabled = false; b.removeAttribute('aria-busy'); } }, 8000);
  });
  addEventListener('pageshow', (e) => { if (e.persisted) document.querySelectorAll('form[data-sent]').forEach((f) => { delete f.dataset.sent; f.querySelectorAll('[aria-busy]').forEach((b) => { b.disabled = false; b.removeAttribute('aria-busy'); }); }); });
})();

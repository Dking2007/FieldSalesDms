// Kiểm kê cuối tháng (F14): nút − / + đổi số đếm, dòng khác sổ sách tô vàng và ghi "lệch".
(() => {
  const list = document.querySelector('[data-count]');
  if (!list) return;
  const show = (li) => {
    const input = li.querySelector('input[name^="Counted"]'), book = +li.dataset.book;
    const n = parseInt(input.value, 10), d = (isNaN(n) ? book : n) - book;
    li.classList.toggle('diff', d !== 0);
    li.querySelector('[data-diff]').textContent = d === 0 ? '' : ` · lệch ${d > 0 ? '+' : '−'}${Math.abs(d)}`;
  };
  list.addEventListener('click', (e) => {
    const b = e.target.closest('[data-step]');
    if (!b) return;
    e.preventDefault(); // site.js không cộng thêm lần nữa
    const li = b.closest('li'), input = li.querySelector('input[name^="Counted"]');
    input.value = Math.max(0, (parseInt(input.value, 10) || 0) + +b.dataset.step);
    show(li);
  });
  list.addEventListener('input', (e) => { const li = e.target.closest('li'); if (li) show(li); });
})();

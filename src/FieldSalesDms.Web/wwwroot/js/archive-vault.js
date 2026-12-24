// Kho gói lưu trữ có khóa: mở hộp thoại theo nút, đo độ mạnh mật khẩu (JS thuần, không gửi đi đâu), in khóa khôi phục.
(() => {
  const sig = { signal: window.bsPage?.signal };
  // Độ mạnh ước lượng theo độ dài và số loại ký tự; câu dài có dấu cách được tính cao
  function strength(pw) {
    if (!pw) return { score: 0, label: 'chưa nhập' };
    const kinds = [/[a-zà-ỹ]/, /[A-ZÀ-Ỹ]/, /\d/, /[^\p{L}\d]/u].filter((r) => r.test(pw)).length;
    let s = Math.min(pw.length, 24) * 4 + kinds * 10;
    if (pw.length < 10) s = Math.min(s, 30);
    if (/^(.)\1+$/.test(pw)) s = 10;
    s = Math.min(100, s);
    return { score: s, label: s < 50 ? 'Yếu' : s < 80 ? 'Trung bình' : 'Tốt' };
  }

  document.addEventListener('click', (e) => {
    const open = e.target.closest('[data-vault-dlg]');
    if (open) {
      const dlg = document.getElementById(open.dataset.vaultDlg);
      if (!dlg) return;
      dlg.querySelector('form').reset();
      const id = dlg.querySelector('input[name="id"]');
      if (id) id.value = open.dataset.id || '';
      dlg.querySelectorAll('[data-dlg-name]').forEach((n) => { n.textContent = open.dataset.name || ''; });
      dlg.querySelectorAll('[data-pw]').forEach(meter);
      dlg.showModal();
      return;
    }
    if (e.target.closest('[data-dlg-close]')) { e.target.closest('dialog').close(); return; }
  }, sig);

  function meter(input) {
    const f = input.form, r = strength(input.value), bar = f.querySelector('[data-pw-bar]'), label = f.querySelector('[data-pw-label]');
    if (bar) { bar.style.width = r.score + '%'; bar.className = r.score >= 80 ? 'good' : r.score >= 50 ? 'mid' : ''; }
    if (label) label.textContent = 'Độ mạnh: ' + r.label;
  }

  document.addEventListener('input', (e) => {
    if (e.target.matches('[data-pw]')) meter(e.target);
    if (e.target.matches('[data-pw], [data-pw-again]')) {
      const f = e.target.form, a = f.querySelector('[data-pw]'), b = f.querySelector('[data-pw-again]');
      b.setCustomValidity(b.value && a.value !== b.value ? 'Hai lần nhập mật khẩu không khớp.' : '');
    }
  }, sig);

  document.addEventListener('change', (e) => {
    if (!e.target.matches('[data-key-ack]')) return;
    const done = document.querySelector('[data-key-done]');
    done.classList.toggle('disabled', !e.target.checked);
    done.setAttribute('aria-disabled', String(!e.target.checked));
  }, sig);
})();

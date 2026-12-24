// A25 Trọng số KPI: nút −/+ và tổng trọng số trực tiếp. Máy chủ vẫn kiểm tổng = 100 khi lưu.
(() => {
    const form = document.getElementById('kpi-weights');
    if (!form) return;
    const rows = [...form.querySelectorAll('.kpi-row')];
    const totalEl = form.querySelector('[data-kpi-total]');
    const sum = () => {
        let total = 0;
        const groups = {};
        for (const r of rows) {
            const on = r.querySelector('[data-kpi-on]').checked;
            const w = parseInt(r.querySelector('[data-kpi-w]').value, 10) || 0;
            r.classList.toggle('off', !on);
            if (!on) continue;
            total += w;
            groups[r.dataset.group] = (groups[r.dataset.group] || 0) + w;
        }
        for (const h of form.querySelectorAll('.kpi-grp')) h.querySelector('.kpi-grp-sum').textContent = groups[h.dataset.group] || 0;
        for (const i of form.querySelectorAll('[data-stk]')) { const v = groups[i.dataset.stk] || 0; i.style.flexGrow = v; i.textContent = v ? v : ''; }
        totalEl.textContent = total === 100 ? 'Tổng đúng 100.' : `Tổng đang là ${total}, phải bằng 100 mới lưu được.`;
        totalEl.classList.toggle('need', total !== 100);
    };
    form.addEventListener('click', e => {
        const b = e.target.closest('[data-step]');
        if (!b) return;
        e.preventDefault(); // site.js không cộng thêm lần nữa
        const input = b.parentElement.querySelector('[data-kpi-w]');
        input.value = Math.max(0, Math.min(100, (parseInt(input.value, 10) || 0) + parseInt(b.dataset.step, 10)));
        input.dispatchEvent(new Event('input', { bubbles: true })); // tính lại tổng và báo thanh "chưa lưu"
    });
    form.addEventListener('input', sum);
    form.addEventListener('change', sum);
    sum();
})();

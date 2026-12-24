// Thị trường (A30): biểu đồ cột đi sâu theo kỳ. Số liệu do máy chủ tính sẵn trong thẻ script#mk-data; bấm cột thì mở kỳ đó.
// Cột đã bán tô đặc, dự kiến tô kẻ chéo, vạch dọc là khoảng có thể lệch, gạch ngang là cùng kỳ năm trước. Không có Chart.js thì bảng số vẫn xem được.
(function () {
    'use strict';
    const fmt = (v) => Math.round(v).toLocaleString('vi-VN');

    // Chọn khu vực thì tải lại trang
    document.querySelectorAll('form[data-autosubmit] select').forEach((s) => s.addEventListener('change', () => s.form.requestSubmit()));

    const el = document.getElementById('mk-chart');
    const src = document.getElementById('mk-data');
    if (!el || !src || !window.Chart) return;
    const d = JSON.parse(src.textContent);

    function hatch(color) {
        const c = document.createElement('canvas');
        c.width = c.height = 8;
        const x = c.getContext('2d');
        x.fillStyle = color + '33';
        x.fillRect(0, 0, 8, 8);
        x.strokeStyle = color;
        x.lineWidth = 1.6;
        x.beginPath(); x.moveTo(0, 8); x.lineTo(8, 0); x.moveTo(-2, 2); x.lineTo(2, -2); x.moveTo(6, 10); x.lineTo(10, 6); x.stroke();
        return x.createPattern(c, 'repeat');
    }

    let datasets, labels = d.labels;
    if (d.stack) {
        labels = d.stackLabels;
        const tones = ['#94A3B8', '#64748B', '#334155', d.color];
        datasets = d.stack.map((s, i) => ({ type: 'line', label: 'Năm ' + s.year, data: s.values, borderColor: tones[Math.max(0, tones.length - d.stack.length + i)], backgroundColor: 'transparent', borderWidth: i === d.stack.length - 1 ? 3 : 2, pointRadius: 3, tension: 0.25 }));
    } else if (d.split) {
        datasets = d.split.map((p) => ({ label: p.name, data: p.values, backgroundColor: p.color, stack: 's', borderRadius: 2 }));
    } else {
        datasets = [
            { label: 'Đã bán', data: d.sold, backgroundColor: d.color, stack: 's', borderRadius: 6 },
            { label: 'Dự kiến', data: d.projected.map((v) => v || null), backgroundColor: hatch(d.color), borderColor: d.color, borderWidth: { top: 1, left: 1, right: 1, bottom: 0 }, stack: 's', borderRadius: 6 },
        ];
        if (d.lastYear.some((v) => v !== null)) datasets.push({ type: 'line', label: 'Cùng kỳ năm trước', data: d.lastYear, showLine: false, pointStyle: 'line', pointRadius: 12, pointHoverRadius: 14, borderColor: '#0F172A', borderWidth: 2, backgroundColor: '#0F172A' });
    }

    // Vạch khoảng lệch của cột có dự kiến
    const band = {
        id: 'mkBand',
        afterDatasetsDraw(chart) {
            if (d.stack || d.split) return;
            const { ctx, scales: { x, y } } = chart;
            ctx.save();
            ctx.strokeStyle = '#334155';
            ctx.lineWidth = 1.5;
            d.low.forEach((lo, i) => {
                const hi = d.high[i];
                if (lo === null || hi === null) return;
                const px = x.getPixelForValue(i), a = y.getPixelForValue(lo), b = y.getPixelForValue(hi);
                ctx.beginPath(); ctx.moveTo(px, a); ctx.lineTo(px, b); ctx.moveTo(px - 5, a); ctx.lineTo(px + 5, a); ctx.moveTo(px - 5, b); ctx.lineTo(px + 5, b); ctx.stroke();
            });
            ctx.restore();
        },
    };

    const go = (i) => { const h = d.hrefs && d.hrefs[i]; if (h && !d.stack) bsGo(h); };
    const chart = new window.Chart(el, {
        type: 'bar',
        data: { labels, datasets },
        options: {
            responsive: true, maintainAspectRatio: false, animation: false, locale: 'vi-VN',
            interaction: { mode: 'index', intersect: false },
            scales: { x: { stacked: true, grid: { display: false } }, y: { stacked: !d.stack, beginAtZero: true, ticks: { callback: (v) => fmt(v) } } },
            plugins: {
                legend: { display: !!(d.split || d.stack), position: 'bottom' },
                tooltip: {
                    callbacks: {
                        title: (it) => (d.stack ? labels[it[0].dataIndex] : d.titles[it[0].dataIndex]),
                        label: (it) => it.dataset.label + ': ' + (it.raw === null ? '–' : fmt(it.raw) + ' bao'),
                        afterBody: (it) => {
                            if (d.stack || d.split) return '';
                            const i = it[0].dataIndex;
                            return d.low[i] !== null ? 'Có thể từ ' + fmt(d.low[i]) + ' đến ' + fmt(d.high[i]) + ' bao' : '';
                        },
                    },
                },
            },
            onClick: (_, els) => { if (els.length) go(els[0].index); },
            onHover: (e, els) => { e.native.target.style.cursor = els.length && d.hrefs[els[0].index] && !d.stack ? 'pointer' : 'default'; },
        },
        plugins: [band],
    });

    // Bàn phím: mũi tên chọn cột, Enter mở kỳ
    let at = -1;
    el.addEventListener('keydown', (e) => {
        const n = labels.length;
        if (e.key === 'ArrowRight' || e.key === 'ArrowLeft') {
            at = (at + (e.key === 'ArrowRight' ? 1 : n - 1)) % n;
            chart.tooltip.setActiveElements(chart.data.datasets.map((_, k) => ({ datasetIndex: k, index: at })), { x: 0, y: 0 });
            chart.update();
            e.preventDefault();
        } else if (e.key === 'Enter' && at >= 0) go(at);
    });
})();

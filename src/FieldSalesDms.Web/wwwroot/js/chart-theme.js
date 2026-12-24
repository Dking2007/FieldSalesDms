// Kiểu chung cho mọi biểu đồ Chart.js (theo ui.css): phông trang, chữ xám, lưới rất nhạt, không viền trục, cột bo đầu, khung gợi ý màu mực.
// Nạp ngay sau chart.umd.min.js, trước charts.js / market.js / trend.js. Từng biểu đồ vẫn tự đặt đè được.
(function (C) {
    'use strict';
    if (!C) return;
    const d = C.defaults;
    d.font.family = getComputedStyle(document.body).fontFamily;
    d.font.size = 12;
    d.color = '#5D6B82';
    d.borderColor = '#EEF1F6';
    d.scale.grid.color = '#EEF1F6';
    d.scale.border.display = false;
    // Cột chồng bo nhẹ để các khúc không tách rời; cột đơn bo đầu rõ hơn
    d.elements.bar.borderRadius = (c) => (c.chart.options.scales?.y?.stacked ? 2 : 6);
    d.elements.line.borderWidth = 2;
    d.elements.point.hoverRadius = 5;
    d.plugins.legend.labels.usePointStyle = true;
    d.plugins.legend.labels.boxWidth = 8;
    d.plugins.legend.labels.boxHeight = 8;
    d.plugins.legend.labels.padding = 14;
    Object.assign(d.plugins.tooltip, { backgroundColor: '#151E35', titleColor: '#fff', bodyColor: '#D6DDEB', padding: 10, cornerRadius: 10, boxPadding: 4, usePointStyle: true });
})(window.Chart);

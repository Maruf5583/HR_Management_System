// Draws every element with a data-chart description (see Infrastructure/ChartSpec.cs).
(function () {
    if (!window.ApexCharts) return;

    const palette = ['#25a194', '#ff7a2c', '#ab0ce0', '#00c31d', '#2b55ff', '#04b4ff', '#dc2626', '#9aa4b2'];
    // en-IN groups the Bangladeshi way (12,34,567)
    const number = value => Number(value).toLocaleString('en-IN', { maximumFractionDigits: 1 });
    const short = value => Math.abs(value) >= 1e7 ? number(value / 1e7) + 'Cr'
        : Math.abs(value) >= 1e5 ? number(value / 1e5) + 'L'
        : Math.abs(value) >= 1e3 ? number(value / 1e3) + 'K' : number(value);

    function options(spec) {
        const format = spec.money ? value => '৳' + number(value) : number;
        const base = {
            chart: { fontFamily: 'Inter, sans-serif', toolbar: { show: false }, zoom: { enabled: false }, height: spec.height || 300 },
            colors: spec.colors || (spec.series.some(s => s.color) ? spec.series.map((s, i) => s.color || palette[i]) : palette),
            dataLabels: { enabled: false },
            legend: { position: 'top', markers: { radius: 2 } },
            tooltip: { y: { formatter: format } }
        };

        if (spec.type === 'donut') {
            return Object.assign(base, {
                chart: Object.assign(base.chart, { type: 'donut' }),
                series: spec.series[0].data,
                labels: spec.labels,
                colors: spec.colors || palette,
                stroke: { width: 3 },
                legend: { position: 'bottom', markers: { radius: 2 } },
                plotOptions: { pie: { donut: { size: '68%', labels: { show: true, total: { show: true, label: spec.series[0].name } } } } }
            });
        }

        const horizontal = spec.type === 'hbar';
        const area = spec.type === 'area';
        const whole = spec.series.every(s => s.data.every(Number.isInteger));
        const max = Math.max(1, ...spec.series.flatMap(s => s.data));
        const axis = { labels: { formatter: value => spec.money ? short(value) : number(value) } };
        // Small counts would otherwise repeat tick labels (0, 1, 1, 2)
        if (whole && !spec.money && max < 5) axis.tickAmount = max;

        Object.assign(base, {
            series: spec.series.map(s => ({ name: s.name, data: s.data })),
            grid: { borderColor: '#ebecef', strokeDashArray: 4 },
            xaxis: { categories: spec.labels, axisBorder: { show: false }, axisTicks: { show: false } },
            yaxis: axis
        });
        base.chart.type = area ? 'area' : 'bar';
        base.chart.stacked = spec.type === 'stacked';

        if (area) {
            base.stroke = { curve: 'smooth', width: 3 };
            base.fill = { type: 'gradient', gradient: { opacityFrom: 0.35, opacityTo: 0.02 } };
        } else {
            base.plotOptions = { bar: { horizontal, borderRadius: 3, columnWidth: spec.labels.length < 5 ? '30%' : '55%', barHeight: '55%', distributed: !!spec.distributed } };
            if (spec.distributed) base.legend = { show: false };
        }
        if (horizontal) {
            base.xaxis.labels = { formatter: value => spec.money ? short(value) : number(value) };
            if (whole && !spec.money && max < 5) base.xaxis.tickAmount = max;
            base.yaxis = {};
        }
        return base;
    }

    document.querySelectorAll('[data-chart]').forEach(element => {
        try {
            new ApexCharts(element, options(JSON.parse(element.dataset.chart))).render();
        } catch (error) {
            console.error('Chart could not be drawn', error);
        }
    });
})();

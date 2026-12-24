// Bottom pagination for lists the server does not page itself.
// Works with the in-page filters: whatever they hide is left out of the pages.
// Opt out with data-no-pager; server paged tables carry data-server-paged.
(function () {
    const SIZES = [10, 25, 50, 100];

    const isPlaceholder = el => el.id === 'emptyRow' || el.id === 'noResultsRow'
        || (el.tagName === 'TR' && el.cells.length === 1 && el.cells[0].colSpan > 1);
    const isFilteredOut = el => el.style.display === 'none' || el.classList.contains('d-none');
    const el = (tag, className, text) => {
        const node = document.createElement(tag);
        if (className) node.className = className;
        if (text !== undefined) node.textContent = text;
        return node;
    };

    function attach(watched, anchor, getItems) {
        const bar = el('div', 'list-pager d-none');
        const sizeBox = el('label', 'list-pager-size', 'Rows per page ');
        const select = el('select', 'form-select form-select-sm');
        SIZES.forEach(n => select.append(new Option(n, n)));
        sizeBox.append(select);
        const info = el('span', 'list-pager-info');
        const nav = el('nav', 'list-pager-nav');
        nav.setAttribute('aria-label', 'Pagination');
        bar.append(sizeBox, info, nav);
        anchor.after(bar);

        let page = 1, shown = [];

        const button = (label, target, pages, title) => {
            const b = el('button', 'list-pager-btn' + (target === page && !title ? ' active' : ''), label);
            b.type = 'button';
            if (title) b.setAttribute('aria-label', title);
            b.disabled = target < 1 || target > pages;
            b.addEventListener('click', () => { page = target; draw(); });
            return b;
        };

        function draw() {
            const size = Number(select.value);
            const pages = Math.max(1, Math.ceil(shown.length / size));
            page = Math.min(Math.max(page, 1), pages);
            const first = (page - 1) * size;

            getItems().forEach(item => item.classList.remove('pg-hidden'));
            shown.forEach((item, i) => item.classList.toggle('pg-hidden', i < first || i >= first + size));

            bar.classList.toggle('d-none', hidden() || shown.length <= SIZES[0]);
            info.textContent = `Showing ${first + 1}–${Math.min(first + size, shown.length)} of ${shown.length}`;

            nav.replaceChildren(button('‹', page - 1, pages, 'Previous page'));
            let previous = 0;
            for (let p = 1; p <= pages; p++) {
                if (p !== 1 && p !== pages && Math.abs(p - page) > 1) continue;
                if (p - previous > 1) nav.append(el('span', 'list-pager-gap', '…'));
                nav.append(button(String(p), p, pages));
                previous = p;
            }
            nav.append(button('›', page + 1, pages, 'Next page'));
        }

        // A card grid can be switched off (table view); its pager goes with it
        const hidden = () => watched.classList.contains('d-none');

        // Back to the first page only when a filter or sort changed which rows there are
        function refresh() {
            bar.classList.toggle('d-none', hidden() || shown.length <= SIZES[0]);
            const now = getItems().filter(item => !isPlaceholder(item) && !isFilteredOut(item));
            if (now.length === shown.length && now.every((item, i) => item === shown[i])) return;
            shown = now;
            page = 1;
            draw();
        }

        select.addEventListener('change', () => { page = 1; draw(); });
        new MutationObserver(refresh).observe(watched, { subtree: true, childList: true, attributes: true, attributeFilter: ['style', 'class'] });
        refresh();
    }

    document.querySelectorAll('main table').forEach(table => {
        if (table.closest('.modal, .offcanvas, [data-no-pager]') || table.hasAttribute('data-server-paged')) return;
        const body = table.tBodies[0];
        if (!body) return;
        attach(body, table.closest('.table-responsive') || table, () => Array.from(body.rows));
    });

    document.querySelectorAll('main [data-paginate]').forEach(grid => {
        attach(grid, grid, () => Array.from(grid.children));
    });
})();

// Lists the server pages: search as you type, across every page of results.
(function () {
    const KEY = 'hrms-live-search';

    document.querySelectorAll('main input[data-live-search]').forEach(input => {
        const initial = input.value.trim();
        let timer;
        input.addEventListener('input', () => {
            clearTimeout(timer);
            timer = setTimeout(() => {
                if (input.value.trim() === initial) return;
                sessionStorage.setItem(KEY, location.pathname);
                input.form.requestSubmit();
            }, 600);
        });
    });

    // Put the cursor back after the reload
    if (sessionStorage.getItem(KEY) === location.pathname) {
        sessionStorage.removeItem(KEY);
        const input = document.querySelector('main input[data-live-search]');
        if (input) {
            input.focus();
            input.setSelectionRange(input.value.length, input.value.length);
        }
    }
})();
